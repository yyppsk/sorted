using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;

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
        bool stopping, closeAtEnd, copied, elevated;
        UpgradeResult noAdmin; // why admin rights aren't available, once that is known
        PastRun record; // this run's entry in the history, so that a retry updates it instead of adding another

        public Session(IEngine engine, Action<Action> background, Action<Action> ui, Store store = null) {
            this.engine = engine; this.background = background; this.ui = ui; this.store = store ?? new Store();
            Home = new Top(); Updates = new Top();
            Run = new List<AppItem>(); Groups = new List<Section>();
            Tiles = new[] { Group.Routine, Group.Check, Group.Unclear }.Select(g => new Tile(g)).ToList();
            History = new ObservableCollection<PastRunView>(this.store.Runs.Select((r, i) => new PastRunView(r, this.store, i == 0)));
            ListRecent(); ListSkips();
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
        public string CloseText {
            get { return App.Name + " will close when it finishes" + (todo.Count == 0 ? "." : ", and skip the " + Count(todo.Count, "app", "apps") + " after it."); }
        }

        /// <summary>Raised when the user chose to close once the current app finished.</summary>
        public event Action CloseNow;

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
        public bool ShowNew { get { return NewOnHome && Page == Page.Home && !Closing && !ToastUp && !Busy; } }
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
            when = DateTime.Now; items = result.Items;
            foreach (var a in items) {
                var app = a;
                // A version that was skipped has done its job once a newer one is out
                if (store.Skips.RemoveAll(s => Same(s, app) && s.Version != "" && s.Version != app.To) > 0) store.Save();
                a.Skipped = store.Skips.Any(s => Same(s, app));
                a.Selected = a.Group == Group.Routine && !a.Skipped && TickRoutine; a.Ticked = Describe;
            }
            ListSkips(); Regroup();
            Screen = Screen.Updates; Say = ""; Describe();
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
            if (Screen == Screen.Updating) { stopping = true; Describe(); }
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
            Closing = true; Describe();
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
            foreach (var a in apps) { a.Problem = a.Detail = ""; a.Outcome = Outcome.Waiting; }
            todo = new Queue<AppItem>(apps); total = apps.Count;
            stopping = closeAtEnd = copied = elevated = false; noAdmin = null;
            Screen = Screen.Updating; Say = "Updating " + Count(total, "app", "apps");
            Go(Page.Updates);
            Next();
        }

        void Next() {
            if (stopping) while (todo.Count > 0) todo.Dequeue().Outcome = Outcome.Stopped;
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
                    app.Problem = result.Problem; app.Detail = result.Detail; app.Outcome = result.Outcome;
                    if (app.Outcome == Outcome.WasOpen) Say = app.Name + " was skipped because it\u2019s open";
                    else if (app.Outcome == Outcome.NoPermission) Say = "Windows didn\u2019t get permission";
                    else if (app.Outcome == Outcome.Failed) Say = app.Name + " couldn\u2019t be updated. " + app.Problem;
                    Next();
                });
            });
        }

        UpgradeResult Update(AppItem app, Action<Outcome> phase, Action<DownloadState> download) {
            if (engine.IsOpen(app)) return new UpgradeResult { Outcome = Outcome.WasOpen };
            if (app.AllUsers && !elevated && noAdmin == null) {
                phase(Outcome.Asking);
                try { elevated = engine.Elevate(Run.Where(a => a == app || a.AllUsers && a.Outcome == Outcome.Waiting).ToList()); if (!elevated) noAdmin = new UpgradeResult { Outcome = Outcome.NoPermission }; }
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
            if (closeAtEnd && CloseNow != null) CloseNow();
        }

        static bool Done(AppItem a) { return a.Outcome == Outcome.Updated || a.Outcome == Outcome.NeedsRestart; }

        void Record() {
            bool again = record != null;
            if (!again) { record = new PastRun(); store.Runs.Insert(0, record); }
            record.When = when;
            record.Apps = Run.Select(a => new PastApp { Id = a.Id, Name = a.Name, From = a.FromText, To = a.To, Ok = Done(a), Note = PastNote(a) }).ToList();
            foreach (var a in Run) store.KeepIcon(a.Id, a.Icon);
            if (again) History.RemoveAt(0);
            History.Insert(0, new PastRunView(record, store, true));
            ListRecent(); Changed("NoHistory"); Keep("History");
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
        List<AppItem> Picks() { return items.Where(a => a.Selected && a.Live && a.CanPick).ToList(); }

        // Never "everything changed": WPF would rebuild every row of both lists, which drops the keyboard focus and
        // leaves screen readers holding rows that no longer count.
        static readonly string[] Shown = { "Screen", "Busy", "Checking", "ShowsGroups", "ShowsRun", "Part", "NavCount", "NavSpoken", "Say", "Closing", "CloseHead", "CloseText", "ShowNew", "CanGetNew", "CanAskOnce" };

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
            if (routine + check == 0) {
                // Never green while an update is known but held back, by the user or by winget
                int held = Live(Group.Unclear).Count(a => !a.Listed);
                Home.Set(skipped + held == 0 ? Badge.Good : Badge.Heads, unclear + skipped == 0 ? "Everything is up to date" : held > 0 ? "Nothing Sorted can update" : "No updates waiting",
                    held > 0 ? "winget leaves " + Count(held, "update", "updates") + " out of its own list." : skipped > 0 ? Count(skipped, "app is", "apps are") + " skipped." : unclear > 0 ? Count(unclear, "app has", "apps have") + " an unclear version." : "Checked at " + when.ToShortTimeString() + ".", "", "Check again");
                Updates.Set(Badge.None, "Updates", "Nothing is waiting.", "", "Check again");
                return;
            }
            var picks = Picks(); var risky = picks.Where(a => a.Group == Group.Check).ToList();
            var button = "Update " + Count(picks.Count, "app", "apps");
            var warning = risky.Count == 0 ? "" : "Includes " + Names(risky, 2) + ". Read the " + (risky.Count == 1 ? "note" : "notes") + " first.";
            var rest = string.Join(", ", new[] { check > 0 ? check + " to check first" : "", unclear > 0 ? unclear + " with an unclear version" : "" }.Where(s => s != ""));

            Home.Set(Badge.Heads, routine > 0 ? Count(routine, "routine update is ready", "routine updates are ready") : Count(check, "update to check first", "updates to check first"),
                warning != "" ? warning : routine == 0 ? "Read the note beside each one, then choose." : rest == "" ? "Nothing else is waiting." : rest + ".",
                picks.Count > 0 ? button : "See updates", "Check again", warns: warning != "");
            Updates.Set(Badge.None, "Updates", warning != "" ? warning : picks.Count + " of " + (routine + check) + " selected" + (!askOnce && picks.Any(a => a.AllUsers) ? ". Windows will ask for permission." : ""),
                picks.Count > 0 ? button : "Nothing selected", "Check again", mainOn: picks.Count > 0, warns: warning != "");
        }

        void DescribeUpdating() {
            int number = total - todo.Count; // the app being updated, counting from 1
            string head = current == null ? "Finishing" : "Updating " + current.Name, sub = number + " of " + total + ". " + (current == null || current.Outcome == Outcome.Waiting ? "You can keep using your PC" : current.Note) + ".";
            Part = (number - 1 + (current == null ? 0.1 : current.Part)) / total;
            Home.Set(Badge.Busy, head, sub, "See progress");
            Updates.Set(Badge.None, head, sub, "", stopping ? "Stopping after this app" : "Stop after this app", secondOn: !stopping && todo.Count > 0);
        }

        void DescribeSummary() {
            Func<Outcome, List<AppItem>> by = o => Run.Where(a => a.Outcome == o).ToList();
            List<AppItem> open = by(Outcome.WasOpen), failed = by(Outcome.Failed), refused = by(Outcome.NoPermission), stopped = by(Outcome.Stopped).Where(a => !a.LetGo).ToList(), let = by(Outcome.Stopped).Where(a => a.LetGo).ToList(), restart = by(Outcome.NeedsRestart);
            int done = by(Outcome.Updated).Count + restart.Count, n = Run.Count;
            var left = items.Where(a => a.Live && a.CanPick).ToList();
            var head = done == 0 ? "Nothing was updated" : done < n ? done + " of " + n + " apps updated" : n == 1 ? Run[0].Name + " updated" : n + " apps updated";

            // Most important first, because only two sentences are shown. The rows below hold the rest.
            var say = new List<string>();
            if (restart.Count > 0) say.Add("Restart your PC to finish " + (restart.Count == 1 ? "updating " + restart[0].Name : restart.Count + " of them") + ".");
            if (failed.Count > 0) say.Add(Names(failed, 2) + " couldn\u2019t be updated.");
            if (open.Count > 0) say.Add(Names(open, 2) + (open.Count == 1 ? " was open, so it was skipped." : " were open, so they were skipped."));
            if (refused.Count > 0) say.Add(Names(refused, 2) + (refused.Count == 1 ? " still needs permission." : " still need permission."));
            if (let.Count > 0) say.Add("You skipped " + Names(let, 2) + ".");
            if (stopped.Count > 0) say.Add("You stopped early, so " + Count(stopped.Count, "app was", "apps were") + " skipped.");
            if (restart.Count == 0 && done > 0) say.Add("No\u00A0restart\u00A0needed."); // stays together when the line wraps
            if (done == n && left.Count > 0) say.Add(left.Count + (left.All(a => a.Group == Group.Check) ? " more to check before updating." : " more waiting."));
            var sub = string.Join(" ", say.Take(2));

            bool good = done == n && restart.Count == 0 && left.Count == 0 && !items.Any(a => a.Skipped || !a.Listed);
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
