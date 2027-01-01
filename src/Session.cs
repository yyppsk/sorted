using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace Sorted {
    public enum Page { Home, Updates, History, Settings }
    /// <summary>What Sorted is doing, whichever page is open.</summary>
    public enum Screen { Idle, Checking, CheckFailed, Updates, Updating, Refused, Summary }

    /// <summary>
    /// What the window shows and what its buttons do, without any window code. All state changes happen on the UI
    /// thread; only calls to the engine run in the background. Tests pass in "run it right here" for both.
    /// </summary>
    public class Session : Notifier {
        readonly IEngine engine;
        readonly Action<Action> background, ui;
        readonly Store store;

        List<AppItem> items = new List<AppItem>();
        readonly Dictionary<Group, bool> opened = new Dictionary<Group, bool>(); // groups the user opened or closed
        string problem = "";
        DateTime when;
        bool known; // false until a check worked, so that "none waiting" is never a guess

        // The run in progress
        Queue<AppItem> todo = new Queue<AppItem>();
        AppItem current;
        int total;
        readonly List<AppItem> held = new List<AppItem>(); // apps that are open. They come last, each as soon as it is closed
        ManualResetEvent enough = new ManualResetEvent(false); // set when the user doesn't want to wait for them any longer
        bool stopping, closeAtEnd, copied, elevated, waiting, toldWaiting;
        UpgradeResult noAdmin; // why admin rights aren't available, once that is known
        PastRun record; // this run's entry in the history, so that a retry updates it instead of adding another

        public Session(IEngine engine, Action<Action> background, Action<Action> ui, Store store = null) {
            this.engine = engine; this.background = background; this.ui = ui; this.store = store ?? new Store();
            Home = new Top(); Updates = new Top();
            Run = new List<AppItem>(); Groups = new List<Section>();
            Tiles = new[] { Group.Routine, Group.Check, Group.Unclear }.Select(g => new Tile(g)).ToList();
            History = new ObservableCollection<PastRunView>(this.store.Runs.Select((r, i) => new PastRunView(r, this.store, i == 0)));
            ListRecent(); ListSkips(); OfferBack();
            Describe();
        }

        // ---------- what the window shows ----------

        public Page Page { get; private set; }
        public Screen Screen { get; private set; }
        /// <summary>The headline and buttons of the first two pages.</summary>
        public Top Home { get; private set; }
        public Top Updates { get; private set; }
        public List<Tile> Tiles { get; private set; }
        /// <summary>How many updates wait, beside "Updates" in the sidebar. Empty when there is nothing to say.</summary>
        public string NavCount { get; private set; }
        public string NavSpoken { get { return "Updates" + (NavCount == "" ? "" : ", " + NavCount + " waiting"); } }
        public bool Busy { get { return Screen == Screen.Updating; } }
        public bool Checking { get { return Screen == Screen.Checking; } }
        public bool ShowsGroups { get { return Screen == Screen.Updates || Screen == Screen.Checking; } }
        public bool ShowsRun { get { return Screen == Screen.Updating || Screen == Screen.Summary; } }
        /// <summary>The run has nothing left to do but wait for the user to close an app.</summary>
        public bool Waiting { get { return waiting; } }
        /// <summary>Progress of the run, from 0 to 1.</summary>
        public double Part { get; private set; }

        /// <summary>The sorted updates, without empty groups.</summary>
        public List<Section> Groups { get { return groups; } private set { groups = value; Changed("Groups"); } }
        List<Section> groups;
        /// <summary>The apps in this run, and later on its summary.</summary>
        public List<AppItem> Run { get { return run; } private set { run = value; Changed("Run"); } }
        List<AppItem> run;

        public ObservableCollection<PastRunView> History { get; private set; }
        public bool NoHistory { get { return History.Count == 0; } }
        /// <summary>The last few apps that were updated.</summary>
        public List<Line> Recent { get; private set; }
        public bool NoRecent { get { return Recent.Count == 0; } }
        public List<Line> Skips { get; private set; }
        public bool NoSkips { get { return Skips.Count == 0; } }

        /// <summary>Said aloud by screen readers: only starts, failures and finishes.</summary>
        public string Say { get; private set; }
        /// <summary>True while asking whether to close during an install.</summary>
        public bool Closing { get; private set; }
        public string CloseHead { get { return current == null ? "" : current.Name + " is still installing"; } }
        /// <summary>A question covers the window.</summary>
        public bool Asking { get { return Closing || GoingBack; } }
        public string CloseText {
            get { return App.Name + " will close when it finishes" + (todo.Count + held.Count == 0 ? "." : ", and skip the " + Count(todo.Count + held.Count, "app", "apps") + " after it."); }
        }

        /// <summary>Raised when the user chose to close once the current app finished.</summary>
        public event Action CloseNow;
        /// <summary>Raised with a headline and a line when a run ends, or needs the user. The window passes it on when nobody is looking.</summary>
        public event Action<string, string> News;

        // ---------- settings ----------

        public string Theme { get { return store.Theme; } set { if (store.Theme == value) return; store.Theme = value; Keep("Theme"); } }
        public bool Animations { get { return store.Animations; } set { store.Animations = value; Keep("Animations"); } }
        public bool Sounds { get { return store.Sounds; } set { store.Sounds = value; Keep("Sounds"); } }
        public bool CheckOnOpen { get { return store.CheckOnOpen; } set { store.CheckOnOpen = value; Keep("CheckOnOpen"); } }
        /// <summary>Tells Windows to start Sorted once a day, or not to any more.</summary>
        public Action<bool> SetDaily = on => { };
        public bool CheckDaily {
            get { return store.CheckDaily; }
            set {
                if (store.CheckDaily == value) return;
                store.CheckDaily = value; Keep("CheckDaily");
                background(() => {
                    try { SetDaily(store.CheckDaily); } // as it is by now, in case it was switched back meanwhile
                    catch (Exception) { ui(() => { if (store.CheckDaily != value) return; store.CheckDaily = !value; Keep("CheckDaily"); Toast(value ? "Couldn\u2019t set that up. Try again later." : "Couldn\u2019t turn that off. Try again later.", null); }); }
                });
            }
        }
        public bool TickRoutine {
            get { return store.TickRoutine; }
            set {
                store.TickRoutine = value; Keep("TickRoutine");
                if (Screen == Screen.Updates) foreach (var a in Live(Group.Routine)) a.Selected = value;
            }
        }

        /// <summary>Permission for every run at once. Windows keeps this one, not Sorted, so it takes a moment and can be refused.</summary>
        public bool AskOnce {
            get { return askOnce; }
            set {
                if (!CanAskOnce || askOnce == value) { Changed("AskOnce"); return; }
                askOnce = value; switching = true; Changed("AskOnce"); Changed("CanAskOnce");
                background(() => {
                    bool agreed = false, trouble = false, now = !value;
                    try { agreed = engine.AskOnce(value); } catch (Exception) { trouble = true; }
                    try { now = engine.AsksOnce; } catch (Exception) { }
                    ui(() => {
                        askOnce = now; switching = false; Describe(); Changed("AskOnce");
                        if (trouble) Toast(value ? "Couldn\u2019t set that up. Windows will keep asking." : "Couldn\u2019t turn that off. Try again in a moment.", null);
                        else if (!agreed) Toast("No permission given. Windows will keep asking.", null);
                    });
                });
            }
        }
        bool askOnce, switching;
        /// <summary>Not while the helper is at work, or being set up.</summary>
        public bool CanAskOnce { get { return !Busy && !switching; } }

        void Keep(string name) {
            Changed(name);
            if (!store.Save()) Toast("Couldn\u2019t save that. It may reset when you close Sorted.", null);
        }

        // ---------- a newer Sorted ----------

        /// <summary>Asks GitHub for the list of releases. Nothing goes online while this is empty, as in the tests.</summary>
        public Func<string> AskReleases;
        DateTime asked;

        /// <summary>The version that is out, or empty. Shown in Settings for as long as it's newer than this one.</summary>
        public string NewVersion { get { return newVersion; } }
        string newVersion = "";
        public bool HasNew { get { return newVersion != ""; } }
        /// <summary>Home shows it until the user hides it, and again when the next version is out.</summary>
        public bool NewOnHome { get { return HasNew && store.HiddenVersion != newVersion; } }
        /// <summary>The panel floats over Home. It makes way for a short message and for the question about closing.</summary>
        public bool ShowNew { get { return NewOnHome && Page == Page.Home && !Asking && !ToastUp && !Busy; } }
        public string NewName { get { return getting ? got < 0 ? "Starting" : got < 100 ? "Downloading, " + got + "%" : "Restarting" : App.Name + " " + newVersion; } }
        public string NewText { get { return getting ? NewName : App.Name + " " + newVersion + " is available"; } }
        public string NewSpoken { get { return "Update now to " + App.Name + " " + newVersion + ". " + NewHint; } }
        public string NewHint { get { return InstallsNew ? "Downloads it, then restarts Sorted" : "Opens the download page"; } }
        /// <summary>Not during a run, which would have to stop halfway, and not twice.</summary>
        public bool CanGetNew { get { return HasNew && !Busy && !getting; } }
        /// <summary>One click does it all. Without this, the button leads to the download page.</summary>
        public bool InstallsNew { get { return updater != null && fingerprint != "" && updater.CanInstall; } }

        /// <summary>Empty in tests that have nothing to do with it.</summary>
        public Updater Updater { set { updater = value; } }
        Updater updater;
        string fingerprint = "";
        bool getting; int got;

        public void InstallNew() {
            if (!CanGetNew || !InstallsNew) return;
            string version = newVersion, print = fingerprint;
            Getting(true, -1);
            background(() => {
                string file = null;
                try { file = updater.Get(version, n => ui(() => { if (getting) Getting(true, n); })); } catch (Exception) { }
                ui(() => {
                    // A run may have started in the meantime, and that one mustn't be cut short
                    bool ok = file != null && !Busy;
                    if (ok) try { updater.Start(file, print); } catch (Exception) { ok = false; }
                    if (ok) { Getting(true, 100); if (CloseNow != null) CloseNow(); return; }
                    Getting(false, 0);
                    Toast(file != null && Busy ? "Your apps are still updating. Try again when they\u2019re done." : "Couldn\u2019t update Sorted. Try again later.", null);
                });
            });
        }

        void Getting(bool on, int percent) {
            getting = on; got = percent;
            foreach (var name in new[] { "NewName", "NewText", "CanGetNew" }) Changed(name);
        }

        /// <summary>Said by the new version when it first opens, or by the old one when the installer gave up.</summary>
        public void AfterUpdate(bool worked) { Toast(worked ? "Sorted is now version " + App.Version + "." : "Couldn\u2019t update Sorted. You still have version " + App.Version + ".", null); }

        public bool TellNew {
            get { return store.TellNew; }
            set { store.TellNew = value; Keep("TellNew"); if (value) LookForNew(); else { asked = new DateTime(); SetNew(""); } }
        }
        public void HideNew() { store.HiddenVersion = newVersion; Changed("NewOnHome"); Changed("ShowNew"); Keep("HiddenVersion"); }
        public void CouldNotOpenNotes() { Toast("Couldn\u2019t open your browser.", null); }
        public void CouldNotOpenPage() { Toast("Couldn\u2019t open your browser. The download is at github.com/yyppsk/sorted.", null); }

        /// <summary>Runs beside a check for updates and never holds it up. No answer is no news: it asks again at the next check.</summary>
        void LookForNew() {
            if (AskReleases == null || !TellNew || Math.Abs((DateTime.UtcNow - asked).TotalHours) < 1) return;
            asked = DateTime.UtcNow;
            background(() => {
                string found = null, print = "";
                try { var list = AskReleases(); found = Releases.Newest(list, App.Version); if (found != "") print = Releases.Fingerprint(list, found); } catch (Exception) { found = null; }
                ui(() => { if (found == null) asked = new DateTime(); else if (TellNew && !getting) { fingerprint = print; SetNew(found); } });
            });
        }

        void SetNew(string version) {
            newVersion = version;
            foreach (var name in new[] { "NewVersion", "HasNew", "NewName", "NewText", "NewSpoken", "NewHint", "CanGetNew", "NewOnHome", "ShowNew" }) Changed(name);
        }

        // ---------- moving around ----------

        /// <summary>Called once at the start.</summary>
        public void Open() {
            background(() => { bool now = false; try { now = engine.AsksOnce; } catch (Exception) { } ui(() => { if (switching) return; askOnce = now; Changed("AskOnce"); Describe(); }); });
            if (CheckDaily) background(() => { try { SetDaily(true); } catch (Exception) { } }); // in case this copy has moved
            if (CheckOnOpen) Check();
        }

        public void Go(Page page) {
            if (page == Page.Home) ListRecent(); // "Today" may have become "Yesterday"
            if (page == Page.History) foreach (var h in History) h.Refresh();
            if (Page == page) return;
            Page = page; Changed("Page"); Changed("ShowNew");
        }

        /// <summary>A tile on Home: shows that group on the Updates page.</summary>
        public void Show(Group group) {
            foreach (var g in Groups) g.Open = g.Group == group;
            Go(Page.Updates);
        }

        // ---------- what the user can do ----------

        public void Check() {
            if (Screen == Screen.Updating || Screen == Screen.Checking) return;
            Screen = Screen.Checking; Say = "Checking for updates"; Describe();
            LookForNew();
            background(() => {
                CheckResult result;
                try { result = engine.Check(); }
                catch (Exception) { result = new CheckResult { Problem = "Something went wrong while asking winget. Try again in a moment." }; }
                ui(() => Checked(result));
            });
        }

        void Checked(CheckResult result) {
            known = result.Problem == null;
            if (!known) { problem = result.Problem; items = new List<AppItem>(); Regroup(); Screen = Screen.CheckFailed; Say = "Couldn\u2019t check for updates"; Describe(); return; }
            when = DateTime.Now; items = result.Items.Where(a => !JustDone(a)).ToList();
            foreach (var a in items) {
                var app = a;
                // A version that was skipped has done its job once a newer one is out
                if (store.Skips.RemoveAll(s => Same(s, app) && s.Version != "" && s.Version != app.To) > 0) store.Save();
                a.Skipped = store.Skips.Any(s => Same(s, app));
                a.Selected = a.Group == Group.Routine && !a.Skipped && TickRoutine; a.Ticked = Describe;
            }
            ListSkips(); Regroup();
            Screen = Screen.Updates; Say = ""; Describe();
            FindNotes(items.Where(a => a.FindNotes != null).ToList());
        }

        /// <summary>
        /// Some apps never say which version they are, so they would come back right after every update. The same version
        /// isn't offered twice; a newer one is.
        /// </summary>
        bool JustDone(AppItem a) {
            if (Rules.Numbers(a.From) != null) return false;
            var last = store.Runs.SelectMany(r => r.Apps).FirstOrDefault(p => p.Ok && string.Equals(p.Id, a.Id, StringComparison.OrdinalIgnoreCase));
            return last != null && !last.Back && last.To == a.To && Rules.Numbers(last.From) == null;
        }

        /// <summary>Takes a moment for each app, so it runs beside everything else. The menus have the link once it's there.</summary>
        void FindNotes(List<AppItem> apps) {
            if (apps.Count == 0) return;
            background(() => {
                foreach (var a in apps) {
                    string found = null;
                    try { found = a.FindNotes(); } catch (Exception) { }
                    Uri page;
                    // The address comes from the catalog, which anybody can add to. Only a web page may be opened.
                    if (Uri.TryCreate(found, UriKind.Absolute, out page) && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp)) a.Notes = page.AbsoluteUri;
                }
            });
        }

        void Regroup() {
            var kinds = items.Where(a => a.Live).Select(a => a.Group).Distinct().Count();
            Groups = items.GroupBy(a => a.Group).OrderBy(g => g.Key).Select(g => {
                bool open;
                // Routine starts closed so it doesn't push the apps that need attention off the screen
                if (!opened.TryGetValue(g.Key, out open)) open = g.Key == Group.Check || kinds == 1;
                return new Section(g.Key, g.ToList(), open, value => opened[g.Key] = value);
            }).ToList();
        }

        /// <summary>The buttons in the panel on Home.</summary>
        public void HomeMain() {
            if (!Home.MainOn) return;
            if (Screen == Screen.Updates && Picks().Count == 0 || Screen == Screen.Updating || Screen == Screen.Summary) Go(Page.Updates);
            else UpdatesMain();
        }
        public void HomeSecond() {
            if (Screen == Screen.Refused) Go(Page.Updates);
            Check();
        }

        /// <summary>The buttons at the top of the Updates page.</summary>
        public void UpdatesMain() {
            if (!Updates.MainOn) return;
            if (Screen == Screen.Updates) { Run = Picks().OrderByDescending(a => a.AllUsers).ToList(); record = null; Start(Run); } // admin apps first, so Windows asks while the user is still here
            else if (Screen == Screen.Refused) Start(Run);
            else if (Screen == Screen.Summary) { Go(Page.Home); Check(); }
            else Check();
        }
        public void UpdatesSecond() {
            if (!Updates.SecondOn) return;
            if (waiting) { enough.Set(); Describe(); }
            else if (Screen == Screen.Updating) { stopping = true; Describe(); }
            else Check(); // the summary's "Copy summary" is the window's job, because it owns the clipboard
        }

        public void Retry(AppItem app) { if (Screen == Screen.Summary && app.CanRetry) Start(new List<AppItem> { app }); }

        /// <summary>Goes on without an app that is still downloading.</summary>
        public void Skip(AppItem app) {
            if (Screen != Screen.Updating || app != current || !app.CanSkip) return;
            app.Skip(); Say = "Skipping " + app.Name; Describe();
            background(engine.Skip);
        }

        /// <summary>The window wants to close. False means the user is asked first.</summary>
        public bool MayClose() {
            if (Screen != Screen.Updating) return true;
            if (waiting) { stopping = closeAtEnd = true; enough.Set(); return false; } // nothing is installing, so there is nothing to ask
            GoingBack = false; Closing = true; Describe();
            return false;
        }
        public void KeepUpdating() { Closing = closeAtEnd = false; Describe(); }
        public void CloseWhenDone() { Closing = false; stopping = closeAtEnd = true; Describe(); }

        public void Copied() { copied = true; Say = "Summary copied"; Describe(); }

        // ---------- skipping ----------

        static bool Same(SkippedApp s, AppItem a) { return string.Equals(s.Id, a.Id, StringComparison.OrdinalIgnoreCase); }

        public void Skip(AppItem app, bool always) {
            bool ticked = app.Selected;
            store.Skips.RemoveAll(s => Same(s, app));
            store.Skips.Add(new SkippedApp { Id = app.Id, Name = app.Name, Version = always ? "" : app.To });
            store.KeepIcon(app.Id, app.Icon);
            app.Skipped = true; app.Selected = false;
            ListSkips(); Describe();
            Toast(always ? app.Name + " will always be skipped" : "Skipping this version of " + app.Name, () => Unskip(app.Id, a => ticked));
            Keep("Skips");
        }

        public void StopSkipping(string id) { Unskip(id, a => TickRoutine && a.Group == Group.Routine); }

        void Unskip(string id, Func<AppItem, bool> tick) {
            store.Skips.RemoveAll(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            foreach (var a in items.Where(a => a.Skipped && string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase))) { a.Skipped = false; a.Selected = tick(a); }
            ListSkips(); Describe(); Keep("Skips");
        }

        void ListSkips() {
            Skips = store.Skips.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new Line { Id = s.Id, Name = s.Name, Icon = store.Icon(s.Id), Note = s.Version == "" ? "Always" : "Version " + s.Version }).ToList();
            Changed("Skips"); Changed("NoSkips");
        }

        // ---------- the meter in the sidebar ----------

        /// <summary>How fast the current download goes. Empty when nothing is being downloaded.</summary>
        public string Speed { get { return speed < 0 ? "" : speed < 1 << 20 ? speed / 1024 + " KB/s" : (speed / 1048576.0).ToString("0.0") + " MB/s"; } }
        public bool HasSpeed { get { return speed >= 0; } }
        long speed = -1;
        /// <summary>Everything downloaded for updates so far.</summary>
        public string Downloaded { get { double gb = store.Downloaded / 1073741824.0; return (gb < 0.01 ? "Under " + 0.01.ToString("0.00") : gb.ToString(gb < 100 ? "0.00" : "0")) + " GB downloaded"; } }
        public bool HasDownloaded { get { return store.Downloaded > 0; } }

        void Meter(long speed, long more) {
            if (more > 0) { store.Downloaded += more; Changed("Downloaded"); Changed("HasDownloaded"); }
            if (speed == this.speed) return;
            // The last speed stays in the text while it fades out
            this.speed = speed; if (speed >= 0) Changed("Speed"); Changed("HasSpeed");
        }

        // ---------- the short message at the bottom ----------

        public string ToastText { get; private set; }
        public bool ToastUp { get; private set; }
        public bool ToastUndo { get { return undo != null; } }
        /// <summary>Goes up with every message, so the window knows to start counting again.</summary>
        public int Toasts { get; private set; }
        Action undo;

        void Toast(string text, Action undo) {
            ToastText = Say = text; this.undo = undo; ToastUp = true; Toasts++;
            foreach (var name in new[] { "ToastText", "ToastUndo", "ToastUp", "Toasts", "Say", "ShowNew" }) Changed(name);
        }
        public void HideToast() { ToastUp = false; Changed("ToastUp"); Changed("ShowNew"); }
        public void UndoToast() { var act = undo; if (!ToastUp || act == null) return; HideToast(); act(); }

        // ---------- updating ----------

        void Start(List<AppItem> apps) {
            foreach (var a in Run) a.Finished = false;
            held.Clear(); enough = new ManualResetEvent(false); waiting = toldWaiting = false;
            foreach (var a in apps) { a.Problem = a.Detail = ""; a.Outcome = Outcome.Waiting; }
            todo = new Queue<AppItem>(apps); total = apps.Count;
            stopping = closeAtEnd = copied = elevated = false; noAdmin = null;
            Screen = Screen.Updating; Say = total == 1 && apps[0].Back ? "Going back to " + apps[0].Name + " " + apps[0].To : "Updating " + Count(total, "app", "apps");
            Go(Page.Updates);
            Next();
        }

        void Next() {
            if (stopping) { while (todo.Count > 0) todo.Dequeue().Outcome = Outcome.Stopped; foreach (var a in held) a.Outcome = Outcome.WasOpen; held.Clear(); }
            if (todo.Count == 0 && held.Count > 0) { WaitForClose(); return; }
            if (todo.Count == 0) { background(() => { try { engine.EndRun(); } catch (Exception) { } ui(Finish); }); return; }
            var app = current = todo.Dequeue();
            Describe();
            long counted = 0; // of this app's download
            background(() => {
                UpgradeResult result;
                try { result = Update(app, phase => ui(() => { app.Outcome = phase; Describe(); }), state => ui(() => {
                    Meter(app == current && app.Outcome == Outcome.Downloading ? state.Speed : -1, state.Bytes - counted); counted = Math.Max(counted, state.Bytes);
                    if (app == current && app.Downloaded(state)) { DescribeUpdating(); Changed("Part"); }
                })); }
                catch (Exception e) { result = new UpgradeResult { Outcome = Outcome.Failed, Problem = "The update stopped unexpectedly", Detail = e.Message }; }
                ui(() => {
                    Meter(-1, 0);
                    if (result.Outcome == Outcome.Held) { app.Outcome = Outcome.Held; held.Add(app); Next(); return; }
                    app.Problem = result.Problem; app.Detail = result.Detail; app.Outcome = result.Outcome;
                    if (app.Outcome == Outcome.WasOpen) Say = app.Name + " was skipped because it\u2019s open";
                    else if (app.Outcome == Outcome.NoPermission) Say = "Windows didn\u2019t get permission";
                    else if (app.Outcome == Outcome.Failed) Say = app.Name + (app.Back ? " couldn\u2019t go back. " : " couldn\u2019t be updated. ") + app.Problem;
                    Next();
                });
            });
        }

        /// <summary>Everything else is done. Goes on with the first of these apps that gets closed.</summary>
        void WaitForClose() {
            var apps = held.ToList(); var stop = enough;
            current = null; waiting = true; Closing = false; // that question was about an install
            Say = "Close " + Names(apps, 2) + (apps[0].Back ? " to go back" : " to update " + (apps.Count == 1 ? "it" : "them")); Describe();
            if (!toldWaiting) { toldWaiting = true; Tell(); }
            background(() => {
                AppItem closed = null;
                try { closed = engine.WaitForClose(apps, stop); } catch (Exception) { }
                ui(() => {
                    waiting = false;
                    if (closed == null) { foreach (var a in held) a.Outcome = Outcome.WasOpen; held.Clear(); }
                    else { held.Remove(closed); closed.Outcome = Outcome.Waiting; todo.Enqueue(closed); }
                    Next();
                });
            });
        }

        void Tell() { if (News != null) News(Updates.Head, Updates.Sub.Replace('\u00A0', ' ')); }

        UpgradeResult Update(AppItem app, Action<Outcome> phase, Action<DownloadState> download) {
            if (engine.IsOpen(app)) return new UpgradeResult { Outcome = Outcome.Held };
            if (app.AllUsers && !elevated && noAdmin == null) {
                phase(Outcome.Asking);
                try { elevated = engine.Elevate(Run.Where(a => a == app || a.AllUsers && (a.Outcome == Outcome.Waiting || a.Outcome == Outcome.Held)).ToList()); if (!elevated) noAdmin = new UpgradeResult { Outcome = Outcome.NoPermission }; }
                catch (Exception e) { noAdmin = new UpgradeResult { Outcome = Outcome.Failed, Problem = "Couldn\u2019t get admin rights", Detail = e.Message }; }
            }
            return app.AllUsers && !elevated ? noAdmin : engine.Upgrade(app, phase, download);
        }

        void Finish() {
            when = DateTime.Now; current = null; Closing = false;
            foreach (var a in Run) a.Finished = true;
            bool nothing = Run.All(a => a.Outcome == Outcome.NoPermission || a.Outcome == Outcome.WasOpen || a.Outcome == Outcome.Stopped);
            Screen = nothing && Run.Any(a => a.Outcome == Outcome.NoPermission) ? Screen.Refused : Screen.Summary;
            Run = Run.OrderBy(a => a.Outcome == Outcome.Updated ? 3 : a.Outcome == Outcome.Stopped ? 2 : a.Outcome == Outcome.NeedsRestart ? 1 : 0).ToList();
            items = items.Where(a => !Done(a)).ToList(); Regroup();
            Say = "Finished"; Describe();
            if (Screen == Screen.Summary) Record();
            foreach (var a in Run.Where(a => a.Back && Done(a))) LeaveOut(a);
            if (!closeAtEnd) Tell();
            else if (CloseNow != null) CloseNow();
        }

        /// <summary>The version the user just left would be offered again at the next check.</summary>
        void LeaveOut(AppItem a) {
            store.Skips.RemoveAll(s => Same(s, a) && s.Version != "");
            if (!store.Skips.Any(s => Same(s, a))) store.Skips.Add(new SkippedApp { Id = a.Id, Name = a.Name, Version = a.Newest });
            foreach (var i in items.Where(i => string.Equals(i.Id, a.Id, StringComparison.OrdinalIgnoreCase))) { i.Skipped = true; i.Selected = false; }
            ListSkips(); Describe(); Keep("Skips");
        }

        // ---------- going back a version ----------

        /// <summary>The app that may go back, while the user is asked about it.</summary>
        AppItem back; bool planning;
        public bool GoingBack { get { return goingBack; } private set { goingBack = value; foreach (var name in new[] { "GoingBack", "Asking", "ShowNew" }) Changed(name); } }
        bool goingBack;
        public string BackHead { get { return back == null ? "" : "Go back to " + back.Name + " " + back.To + "?"; } }
        public string BackText { get { return back == null ? "" : "Settings or files from " + back.From + " may not work in the older version. Sorted will skip " + back.Newest + " from now on."; } }

        /// <summary>Asks winget first whether the version before is still to be had, then asks the user.</summary>
        public void AskBack(Line line) {
            if (Busy || Checking || planning) { Toast("Sorted is busy. Try again in a moment.", null); return; }
            planning = true; Toast("Looking for " + line.Name + " " + line.From, null);
            background(() => {
                BackPlan plan;
                try { plan = engine.PlanBack(line.Id, line.Name, line.From); } catch (Exception) { plan = new BackPlan { Problem = "winget didn\u2019t answer. Try again in a moment." }; }
                ui(() => {
                    planning = false;
                    if (Busy || Checking || Closing) { Toast("Sorted is busy. Try again in a moment.", null); return; }
                    if (plan.App == null) { Toast(plan.Problem, null); return; }
                    back = plan.App; back.Back = true; HideToast();
                    foreach (var name in new[] { "BackHead", "BackText" }) Changed(name);
                    GoingBack = true;
                });
            });
        }
        public void StayHere() { GoingBack = false; }
        public void GoBack() {
            if (!GoingBack) return;
            GoingBack = false;
            if (Busy || Checking) return;
            Run = new List<AppItem> { back }; record = null; Start(Run);
        }

        void OfferBack() {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in History) h.Offer(seen);
        }

        static bool Done(AppItem a) { return a.Outcome == Outcome.Updated || a.Outcome == Outcome.NeedsRestart; }

        void Record() {
            bool again = record != null;
            if (!again) { record = new PastRun(); store.Runs.Insert(0, record); }
            record.When = when;
            record.Apps = Run.Select(a => new PastApp { Id = a.Id, Name = a.Name, From = a.FromText, To = a.To, Ok = Done(a), Note = PastNote(a), Back = a.Back }).ToList();
            foreach (var a in Run) store.KeepIcon(a.Id, a.Icon);
            if (again) History.RemoveAt(0);
            History.Insert(0, new PastRunView(record, store, true));
            ListRecent(); OfferBack(); Changed("NoHistory"); Keep("History");
        }

        static string PastNote(AppItem a) {
            switch (a.Outcome) {
                case Outcome.Updated: case Outcome.NeedsRestart: return "";
                case Outcome.WasOpen: return "Skipped because it was open";
                case Outcome.NoPermission: return "Didn\u2019t get permission";
                default: return a.Note;
            }
        }

        void ListRecent() {
            Recent = store.Runs.SelectMany(r => r.Apps.Where(a => a.Ok).Select(a => new Line { Id = a.Id, Name = a.Name, From = a.From, To = a.To, Icon = store.Icon(a.Id), When = Day(r.When, "d MMM") })).Take(3).ToList();
            Changed("Recent"); Changed("NoRecent");
        }

        // ---------- wording ----------

        IEnumerable<AppItem> Live(Group group) { return items.Where(a => a.Live && a.Group == group); }
        List<AppItem> Picks() { return items.Where(a => a.Selected && a.Live).ToList(); }

        // Never "everything changed": WPF would rebuild every row of both lists, which drops the keyboard focus and
        // leaves screen readers holding rows that no longer count.
        static readonly string[] Shown = { "Screen", "Busy", "Checking", "ShowsGroups", "ShowsRun", "Part", "NavCount", "NavSpoken", "Say", "Closing", "Asking", "Waiting", "CloseHead", "CloseText", "ShowNew", "CanGetNew", "CanAskOnce" };

        void Describe() {
            Part = 0;
            switch (Screen) {
                case Screen.Idle:
                    Home.Set(Badge.None, "Ready to check", "Sorted hasn\u2019t looked for updates yet.", "Check for updates");
                    Updates.Set(Badge.None, "Updates", "Sorted hasn\u2019t looked for updates yet.", "Check for updates");
                    break;
                case Screen.Checking:
                    Home.Set(Badge.Busy, "Checking for updates", "This usually takes a few seconds.");
                    Updates.Set(Badge.Busy, "Updates", "Checking for updates", "", "Check again", secondOn: false);
                    break;
                case Screen.CheckFailed: Both(Badge.Heads, "Couldn\u2019t check for updates", problem, "Try again", ""); break;
                case Screen.Refused: Both(Badge.Heads, "Nothing was changed", "Windows asked for permission and didn\u2019t get it.", "Try again", "Back to updates"); break;
                case Screen.Updates: DescribeUpdates(); break;
                case Screen.Updating: DescribeUpdating(); break;
                case Screen.Summary: DescribeSummary(); break;
            }
            int waiting = Live(Group.Routine).Count() + Live(Group.Check).Count();
            NavCount = !known || waiting == 0 || Checking || Busy ? "" : waiting.ToString();
            foreach (var t in Tiles) t.Set(Live(t.Group).ToList(), known, Checking);
            foreach (var g in Groups) g.Refresh();
            foreach (var name in Shown) Changed(name);
        }

        void Both(Badge badge, string head, string sub, string main, string second) { Home.Set(badge, head, sub, main, second); Updates.Set(badge, head, sub, main, second); }

        void DescribeUpdates() {
            int routine = Live(Group.Routine).Count(), check = Live(Group.Check).Count(), unclear = Live(Group.Unclear).Count(), skipped = items.Count(a => a.Skipped);
            if (routine + check + unclear == 0) {
                // Never green while the user holds an update back
                Home.Set(skipped == 0 ? Badge.Good : Badge.Heads, skipped == 0 ? "Everything is up to date" : "No updates waiting", skipped > 0 ? Count(skipped, "app is", "apps are") + " skipped." : "Checked at " + when.ToShortTimeString() + ".", "", "Check again");
                Updates.Set(Badge.None, "Updates", "Nothing is waiting.", "", "Check again");
                return;
            }
            var picks = Picks(); var risky = picks.Where(a => a.Group != Group.Routine).ToList();
            var button = "Update " + Count(picks.Count, "app", "apps");
            var warning = risky.Count == 0 ? "" : "Includes " + Names(risky, 2) + ". Read the " + (risky.Count == 1 ? "note" : "notes") + " first.";
            var rest = string.Join(", ", new[] { check > 0 ? check + " to check first" : "", unclear > 0 ? unclear + " with an unclear version" : "" }.Where(s => s != ""));

            if (routine + check == 0) {
                // Nor green while winget holds one back. An app that merely won't say its version is no reason to worry
                int left = Live(Group.Unclear).Count(a => !a.Listed);
                Home.Set(skipped + left == 0 && picks.Count == 0 ? Badge.Good : Badge.Heads, left > 0 ? "Only unclear updates left" : "No updates waiting",
                    warning != "" ? warning : left > 0 ? "winget leaves " + Count(left, "update", "updates") + " out of its own list." : Count(unclear, "app has", "apps have") + " an unclear version.",
                    picks.Count > 0 ? button : "See " + (unclear == 1 ? "app" : "apps"), "Check again", warns: warning != "");
            }
            else Home.Set(Badge.Heads, routine > 0 ? Count(routine, "routine update is ready", "routine updates are ready") : Count(check, "update to check first", "updates to check first"),
                warning != "" ? warning : routine == 0 ? "Read the note beside each one, then choose." : rest == "" ? "Nothing else is waiting." : rest + ".",
                picks.Count > 0 ? button : "See updates", "Check again", warns: warning != "");
            Updates.Set(Badge.None, "Updates", warning != "" ? warning : picks.Count + " of " + (routine + check + unclear) + " selected" + (!askOnce && picks.Any(a => a.AllUsers) ? ". Windows will ask for permission." : ""),
                picks.Count > 0 ? button : "Nothing selected", "Check again", mainOn: picks.Count > 0, warns: warning != "");
        }

        void DescribeUpdating() {
            if (waiting) {
                bool one = held.Count == 1;
                Part = (double)(total - held.Count) / total;
                string close = "Close " + Names(held, 2) + (held[0].Back ? " to go back" : " to update " + (one ? "it" : "them")), then = (total > held.Count ? total - held.Count + " of " + total + " done. " : "") + "Sorted carries on by itself after that.";
                Home.Set(Badge.Heads, close, then, "See progress");
                Updates.Set(Badge.None, close, then, "", "Don\u2019t wait", secondOn: !enough.WaitOne(0));
                return;
            }
            int number = total - todo.Count - held.Count; // the app being updated, counting from 1
            string head = current == null ? "Finishing" : current.Back ? "Going back to " + current.Name + " " + current.To : "Updating " + current.Name, sub = number + " of " + total + ". " + (current == null || current.Outcome == Outcome.Waiting ? "You can keep using your PC" : current.Note) + ".";
            Part = Math.Max(0, number - 1 + (current == null ? 0.1 : current.Part)) / total;
            Home.Set(Badge.Busy, head, sub, "See progress");
            Updates.Set(Badge.None, head, sub, "", stopping ? "Stopping after this app" : "Stop after this app", secondOn: !stopping && todo.Count + held.Count > 0);
        }

        void DescribeSummary() {
            Func<Outcome, List<AppItem>> by = o => Run.Where(a => a.Outcome == o).ToList();
            List<AppItem> open = by(Outcome.WasOpen), failed = by(Outcome.Failed), refused = by(Outcome.NoPermission), stopped = by(Outcome.Stopped).Where(a => !a.LetGo).ToList(), let = by(Outcome.Stopped).Where(a => a.LetGo).ToList(), restart = by(Outcome.NeedsRestart);
            int done = by(Outcome.Updated).Count + restart.Count, n = Run.Count;
            var left = items.Where(a => a.Live && a.Group != Group.Unclear).ToList();
            bool went = n == 1 && Run[0].Back;
            var head = went ? done == 1 ? "Back on " + Run[0].Name + " " + Run[0].To : Run[0].Name + " didn\u2019t go back" : done == 0 ? "Nothing was updated" : done < n ? done + " of " + n + " apps updated" : n == 1 ? Run[0].Name + " updated" : n + " apps updated";

            // Most important first, because only two sentences are shown. The rows below hold the rest.
            var say = new List<string>();
            if (restart.Count > 0) say.Add("Restart your PC to finish " + (went ? "going back" : restart.Count == 1 ? "updating " + restart[0].Name : restart.Count + " of them") + ".");
            if (failed.Count > 0) say.Add(went ? failed[0].Problem + "." : Names(failed, 2) + " couldn\u2019t be updated.");
            if (open.Count > 0) say.Add(Names(open, 2) + (open.Count == 1 ? " was open, so it was skipped." : " were open, so they were skipped."));
            if (refused.Count > 0) say.Add(Names(refused, 2) + (refused.Count == 1 ? " still needs permission." : " still need permission."));
            if (went && done == 1) say.Add("Sorted will skip " + Run[0].Newest + ".");
            if (let.Count > 0) say.Add("You skipped " + Names(let, 2) + ".");
            if (stopped.Count > 0) say.Add("You stopped early, so " + Count(stopped.Count, "app was", "apps were") + " skipped.");
            if (restart.Count == 0 && done > 0) say.Add("No\u00A0restart\u00A0needed."); // stays together when the line wraps
            if (done == n && left.Count > 0) say.Add(left.Count + (left.All(a => a.Group == Group.Check) ? " more to check before updating." : " more waiting."));
            var sub = string.Join(" ", say.Take(2));

            bool good = !went && done == n && restart.Count == 0 && left.Count == 0 && !items.Any(a => a.Skipped || !a.Listed);
            Home.Set(good ? Badge.Good : Badge.Heads, head, sub, "See summary", "Check again");
            Updates.Set(Badge.None, head, sub, "Done", copied ? "Copied" : "Copy summary");
        }

        /// <summary>The update summary as plain text, with winget's own words for anything that failed.</summary>
        public string SummaryText() {
            var t = new StringBuilder();
            t.AppendLine(App.Name + " update summary, " + when.ToString("yyyy-MM-dd HH:mm")).AppendLine(Updates.Head + ". " + Updates.Sub.Replace('\u00A0', ' ')).AppendLine();
            foreach (var a in Run) {
                var versions = a.FromText + " \u2192 " + a.To;
                t.AppendLine(a.Name + ": " + (a.Outcome == Outcome.Updated ? versions : a.Note + " (" + versions + ")"));
                if (a.Outcome == Outcome.Failed && !string.IsNullOrEmpty(a.Detail)) t.AppendLine("    " + a.Detail);
            }
            return t.ToString();
        }

        public static string Count(int n, string one, string many) { return n + " " + (n == 1 ? one : many); }

        /// <summary>"A", "A and B", or "A, B and 3 more".</summary>
        public static string Names(List<AppItem> apps, int max) {
            var shown = apps.Take(max).Select(a => a.Name).ToList();
            if (apps.Count > max) shown.Add(apps.Count - max + " more");
            return shown.Count < 2 ? string.Concat(shown) : string.Join(", ", shown.Take(shown.Count - 1)) + " and " + shown.Last();
        }

        public static string Day(DateTime when, string format) {
            int days = (DateTime.Today - when.Date).Days;
            return days == 0 ? "Today" : days == 1 ? "Yesterday" : when.ToString(when.Year == DateTime.Today.Year ? format : format + " yyyy", CultureInfo.InvariantCulture);
        }
        public static string TitleOf(Group group) { return group == Group.Routine ? "Routine" : group == Group.Check ? "Check before updating" : "Version unclear"; }
    }
}
