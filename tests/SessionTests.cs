using System;
using System.Collections.Generic;
using System.Linq;

namespace Sorted.Tests {
    /// <summary>Stands in for winget. Nothing here touches the real one.</summary>
    class FakeEngine : IEngine {
        public List<AppItem> Updates = new List<AppItem>();
        public string Problem;
        public HashSet<string> Open = new HashSet<string>();
        public Dictionary<string, UpgradeResult> Results = new Dictionary<string, UpgradeResult>();
        public Func<bool> OnElevate = () => true; public string Elevated = "";
        public Action<AppItem> OnUpgrade = a => { };
        public List<string> Log = new List<string>();

        public CheckResult Check() { Log.Add("check"); return new CheckResult { Items = Updates.Select(Copy).ToList(), Problem = Problem }; }
        public bool Elevate(List<AppItem> apps) { Log.Add("elevate"); Elevated = string.Join(",", apps.Select(a => a.Name)); return OnElevate(); }
        public bool AsksOnce { get; set; }
        public Func<bool> OnAskOnce = () => true;
        public bool AskOnce(bool on) { Log.Add("ask once " + on); if (!OnAskOnce()) return false; AsksOnce = on; return true; }
        public bool IsOpen(AppItem app) { return Open.Contains(app.Id); }
        /// <summary>Who gets closed while Sorted waits. Nobody, unless a test says so.</summary>
        public Func<List<AppItem>, AppItem> OnWait = apps => null;
        public AppItem WaitForClose(List<AppItem> apps, System.Threading.WaitHandle enough) { Log.Add("wait " + string.Join("+", apps.Select(a => a.Name))); var closed = OnWait(apps); if (enough.WaitOne(0)) return null; if (closed != null) Open.Remove(closed.Id); return closed; }
        public Func<string, string, BackPlan> OnPlan = (id, version) => new BackPlan { App = new AppItem { Id = id, Name = id, From = "1.1", To = version, Newest = "1.1" } };
        public BackPlan PlanBack(string id, string name, string version) { Log.Add("plan " + id + " " + version); return OnPlan(id, version); }
        public Action<Action<DownloadState>> OnDownload = d => { };
        public UpgradeResult Upgrade(AppItem app, Action<Outcome> phase, Action<DownloadState> download) {
            Log.Add("upgrade " + app.Id); phase(Outcome.Downloading); OnDownload(download);
            if (skipped) { skipped = false; return new UpgradeResult { Outcome = Outcome.Stopped }; }
            phase(Outcome.Installing); OnUpgrade(app);
            UpgradeResult r;
            if (!Results.TryGetValue(app.Id, out r)) r = new UpgradeResult { Outcome = Outcome.Updated };
            if (r.Outcome == Outcome.Updated || r.Outcome == Outcome.NeedsRestart) Updates.RemoveAll(a => a.Id == app.Id);
            return r;
        }
        bool skipped; public void Skip() { Log.Add("skip"); skipped = true; }
        public void EndRun() { Log.Add("end"); }

        static AppItem Copy(AppItem a) { return new AppItem { Id = a.Id, Name = a.Name, From = a.From, To = a.To, AllUsers = a.AllUsers, Group = a.Group, Why = a.Why, Icon = a.Icon, Listed = a.Listed, FindNotes = a.FindNotes }; }

        public FakeEngine Add(Group group, string name, string from = "1.0", string to = "1.1", bool admin = false, string why = "") {
            Updates.Add(new AppItem { Id = name, Name = name, From = from, To = to, AllUsers = admin, Group = group, Why = why });
            return this;
        }
        public int Times(string what) { return Log.Count(l => l == what); }
    }

    static class SessionTests {
        static Session Open(FakeEngine e, Store store = null) { var s = new Session(e, a => a(), a => a(), store); s.Check(); return s; }
        static FakeEngine Three() { return new FakeEngine().Add(Group.Routine, "a").Add(Group.Routine, "b").Add(Group.Routine, "c"); }
        static AppItem Row(Session s, string name) { return s.Run.Single(a => a.Name == name); }

        public static void OnlyRoutineStartsTicked() {
            var s = Open(new FakeEngine().Add(Group.Unclear, "u").Add(Group.Check, "c").Add(Group.Routine, "r"));
            Check.Equal("Routine,Check before updating,Version unclear", string.Join(",", s.Groups.Select(g => g.Title)));
            Check.Equal("1 selected,1,1", string.Join(",", s.Groups.Select(g => g.Count)));
            Check.Equal("False,True,False", string.Join(",", s.Groups.Select(g => g.Open)));
            Check.Equal("1 routine update is ready", s.Home.Head);
            Check.Equal("1 to check first, 1 with an unclear version.", s.Home.Sub);
            Check.Equal("Update 1 app", s.Home.Main); Check.Equal("Update 1 app", s.Updates.Main); Check.Equal("1 of 3 selected", s.Updates.Sub);
            Check.Equal(Badge.Heads, s.Home.Badge); Check.Equal("2", s.NavCount);
            Check.Equal("1,1,1", string.Join(",", s.Tiles.Select(t => t.Count)));
        }

        public static void RiskyPicksAreNamedNearTheButton() {
            var s = Open(new FakeEngine().Add(Group.Check, "x").Add(Group.Check, "y").Add(Group.Check, "z"));
            Check.Equal("3 updates to check first", s.Home.Head);
            Check.Equal("Nothing selected", s.Updates.Main); Check.Equal(false, s.Updates.MainOn); Check.Equal("0 of 3 selected", s.Updates.Sub); Check.Equal("See updates", s.Home.Main);
            foreach (var a in s.Groups[0].Items) a.Selected = true;
            Check.Equal("Includes x, y and 1 more. Read the notes first.", s.Updates.Sub); Check.True(s.Updates.Warns, "the warning should stand out");
            Check.Equal(s.Updates.Sub, s.Home.Sub, "Home has the same button, so it needs the same warning");
            s.Groups[0].Items[0].Selected = false;
            Check.Equal("Includes y and z. Read the notes first.", s.Updates.Sub);
        }

        public static void UnclearVersionsAreOnlyUpdatedWhenTicked() {
            var e = new FakeEngine().Add(Group.Unclear, "u", "Unknown").Add(Group.Routine, "r"); var s = Open(e); var u = s.Groups[1].Items[0];
            Check.Equal(false, u.Selected); Check.Equal(false, s.Groups[1].CanAll, "never in one go"); s.Groups[1].All(); Check.Equal(false, u.Selected);
            u.Selected = true; Check.Equal("Update 2 apps", s.Updates.Main); Check.Equal("Includes u. Read the note first.", s.Updates.Sub); Check.True(s.Home.Warns, "Home warns too");
            u.Selected = false; s.UpdatesMain(); Check.Equal(0, e.Times("upgrade u"));
            Check.Equal("No\u00A0restart\u00A0needed.", s.Home.Sub, "an unclear one isn't waiting");
        }

        public static void AnAppThatNeverSaysItsVersionIsNotOfferedTwice() {
            var store = new Store(); var e = new FakeEngine().Add(Group.Unclear, "u", "Unknown", "1.1").Add(Group.Unclear, "v", "< 2.0", "2.1"); var s = Open(e, store);
            foreach (var a in s.Groups[0].Items) a.Selected = true;
            s.UpdatesMain(); Check.Equal("2 apps updated", s.Home.Head);
            e.Add(Group.Unclear, "u", "Unknown", "1.1").Add(Group.Unclear, "v", "< 2.0", "2.2"); s.UpdatesMain();
            Check.Equal("v", string.Join(",", s.Groups.SelectMany(g => g.Items).Select(a => a.Name)), "only the one with a newer version");
            e.Updates.Clear(); e.Add(Group.Routine, "u", "1.0", "1.1"); s.Check(); Check.Equal("1 routine update is ready", s.Home.Head, "a version that is known is believed");
        }

        // ---------- release notes ----------

        public static void OnlyWebPagesCountAsReleaseNotes() {
            var e = new FakeEngine(); var given = new[] { "https://example.com/notes?a=b", "http://example.com/", "file:///C:/Windows/System32/calc.exe", "calc.exe", "javascript:alert(1)", "ms-settings:", "\\\\server\\share", "", null };
            for (int i = 0; i < given.Length; i++) { var url = given[i]; e.Add(Group.Routine, "a" + i); e.Updates[i].FindNotes = () => url; }
            e.Add(Group.Routine, "broken"); e.Updates.Last().FindNotes = () => { throw new InvalidOperationException(); }; e.Add(Group.Routine, "none");
            var s = Open(e); Check.Equal("https://example.com/notes?a=b|http://example.com/", string.Join("|", s.Groups[0].Items.Select(a => a.Notes).Where(n => n != "")));
        }

        // ---------- waiting for open apps ----------

        public static void OpenAppsComeLastAndUpdateOnceClosed() {
            var e = Three(); e.Open.Add("a"); var s = Open(e); var seen = new List<string>();
            e.OnWait = apps => { seen.Add(s.Updates.Head + "|" + s.Updates.Sub + "|" + s.Updates.Second + "|" + s.Waiting + "|" + s.Busy + "|" + apps[0].Note); Check.Equal(2.0 / 3, s.Part); return apps[0]; };
            s.UpdatesMain();
            Check.Equal("Close a to update it|2 of 3 done. Sorted carries on by itself after that.|Don\u2019t wait|True|True|Close it to update", seen.Single());
            Check.Equal("check,upgrade b,upgrade c,wait a,upgrade a,end", string.Join(",", e.Log)); Check.Equal("3 apps updated", s.Home.Head); Check.Equal(false, s.Waiting); Check.Equal(Badge.Good, s.Home.Badge);
        }

        public static void EachOpenAppUpdatesAsSoonAsItIsClosed() {
            var e = Three(); e.Open.UnionWith(new[] { "a", "c" }); var s = Open(e); var heads = new List<string>();
            e.OnWait = apps => { heads.Add(s.Home.Head); return apps.Last(); }; s.UpdatesMain();
            Check.Equal("Close a and c to update them|Close a to update it", string.Join("|", heads)); Check.Equal("check,upgrade b,wait a+c,upgrade c,wait a,upgrade a,end", string.Join(",", e.Log));
        }

        public static void AnAppThatOpensAgainIsWaitedForAgain() {
            var e = new FakeEngine().Add(Group.Routine, "a"); e.Open.Add("a"); var s = Open(e); int times = 0;
            e.OnWait = apps => { if (++times == 1) e.Log.Add("reopened"); return apps[0]; };
            var first = true; s.PropertyChanged += (x, y) => { if (first && times == 1 && y.PropertyName == "Waiting" && !s.Waiting) { first = false; e.Open.Add("a"); } };
            s.UpdatesMain(); Check.Equal("a updated", s.Home.Head); Check.True(times >= 1 && times <= 2, times + " times");
        }

        public static void WaitingCanBeCalledOff() {
            var e = Three(); e.Open.UnionWith(new[] { "a", "b" }); var s = Open(e); var told = new List<string>(); s.News += (head, text) => told.Add(head);
            e.OnWait = apps => { s.UpdatesSecond(); Check.Equal(false, s.Updates.SecondOn); return apps[0]; }; s.UpdatesMain();
            Check.Equal(1, e.Log.Count(l => l.StartsWith("wait"))); Check.Equal("1 of 3 apps updated", s.Home.Head); Check.Equal("a and b were open, so they were skipped. No\u00A0restart\u00A0needed.", s.Home.Sub);
            Check.True(Row(s, "a").CanRetry && Row(s, "b").CanRetry, "both can be tried again"); Check.Equal("Close a and b to update them|1 of 3 apps updated", string.Join("|", told));
            e.OnWait = apps => apps[0]; s.Retry(Row(s, "a")); Check.Equal("2 of 3 apps updated", s.Home.Head);
        }

        public static void ClosingWhileWaitingNeedsNoQuestion() {
            var store = new Store(); var e = Three(); e.Open.Add("a"); var s = Open(e, store); bool closed = false; var told = 0; s.CloseNow += () => closed = true;
            e.OnWait = apps => { s.News += (h, t) => told++; Check.Equal(false, s.MayClose(), "the run ends first"); Check.Equal(false, s.Closing); return apps[0]; }; s.UpdatesMain();
            Check.True(closed, "then the window closes"); Check.Equal(0, e.Times("upgrade a")); Check.Equal(3, store.Runs[0].Apps.Count); Check.Equal(0, told, "no news for someone who just closed Sorted");
        }

        public static void PermissionCoversTheAppsThatAreStillOpen() {
            var e = new FakeEngine().Add(Group.Routine, "open", admin: true).Add(Group.Routine, "admin", admin: true).Add(Group.Routine, "user"); e.Open.Add("open"); e.OnWait = apps => apps[0];
            Open(e).UpdatesMain(); Check.Equal("open,admin", e.Elevated); Check.Equal(1, e.Times("elevate"));
        }

        public static void TheEndOfARunIsNews() {
            var s = Open(Three()); var told = ""; s.News += (head, text) => told += head + "|" + text + ";"; s.UpdatesMain(); Check.Equal("3 apps updated|No restart needed.;", told);
        }

        // ---------- going back a version ----------

        static Line Past(Session s, string id) { return s.History.SelectMany(h => h.Lines).First(l => l.Id == id); }

        public static void OnlyTheLatestKnownVersionIsOfferedBack() {
            var store = new Store(); Func<string, string, string, bool, bool, PastApp> app = (id, from, to, ok, back) => new PastApp { Id = id, Name = id, From = from, To = to, Ok = ok, Back = back };
            store.Runs.Add(new PastRun { Apps = { app("a", "2", "3", true, false), app("failed", "1", "2", false, false), app("rough", "Before 3", "4", true, false), app("back", "3", "2", true, true) } });
            store.Runs.Add(new PastRun { Apps = { app("A", "1", "2", true, false), app("failed", "0", "1", true, false), app("back", "2", "3", true, false) } }); store.Runs.Add(new PastRun { Apps = { app("a", "0", "1", true, false) } });
            var s = Open(new FakeEngine(), store);
            Check.Equal("Visible,Hidden,Hidden,Hidden|Hidden,Visible,Hidden|Collapsed", string.Join("|", s.History.Select(h => string.Join(",", h.Lines.Select(l => l.Menu)))));
            Check.Equal("Went back a version", new PastRunView(new PastRun { Apps = { app("x", "2", "1", true, true) } }, store, true).What);
        }

        public static void GoingBackAsksThenInstallsThenSkips() {
            var store = new Store(); var e = new FakeEngine().Add(Group.Routine, "a"); var s = Open(e, store); s.UpdatesMain();
            s.AskBack(Past(s, "a")); Check.True(s.GoingBack && s.Asking, "asks first"); Check.Equal("plan a 1.0", e.Log.Last()); Check.Equal("Go back to a 1.0?", s.BackHead);
            Check.Equal("Settings or files from 1.1 may not work in the older version. Sorted will skip 1.1 from now on.", s.BackText);
            s.StayHere(); Check.Equal(false, s.GoingBack); s.GoBack(); Check.Equal(1, e.Times("upgrade a"), "nothing without a yes");
            s.AskBack(Past(s, "a")); var head = ""; e.OnUpgrade = a => { head = s.Updates.Head; Check.True(a.Back && a.To == "1.0", "the older one"); }; s.GoBack();
            Check.Equal("Going back to a 1.0", head); Check.Equal("Back on a 1.0", s.Home.Head); Check.Equal("Sorted will skip 1.1. No\u00A0restart\u00A0needed.", s.Home.Sub); Check.Equal(Badge.Heads, s.Home.Badge);
            Check.Equal("a 1.1", string.Join(",", store.Skips.Select(k => k.Id + " " + k.Version))); Check.Equal(2, store.Runs.Count); Check.True(store.Runs[0].Apps[0].Back, "history knows"); Check.Equal("Went back a version", s.History[0].What);
            Check.Equal(System.Windows.Visibility.Collapsed, s.History[0].Lines[0].Menu); Check.Equal(System.Windows.Visibility.Collapsed, s.History[1].Lines[0].Menu, "and not back again from the older entry");
            e.Add(Group.Routine, "a"); s.UpdatesMain(); Check.Equal("No updates waiting", s.Home.Head);
            e.Updates.Clear(); e.Add(Group.Routine, "a", "1.0", "1.2"); s.Check(); Check.Equal("1 routine update is ready", s.Home.Head, "the next version is offered again");
        }

        public static void WhenGoingBackIsNotPossibleItSaysWhy() {
            var e = new FakeEngine().Add(Group.Routine, "a"); var s = Open(e); s.UpdatesMain();
            e.OnPlan = (id, v) => new BackPlan { Problem = "winget no longer has a 1.0." }; s.AskBack(Past(s, "a")); Check.Equal(false, s.GoingBack); Check.Equal("winget no longer has a 1.0.", s.ToastText);
            e.OnPlan = (id, v) => { throw new InvalidOperationException(); }; s.AskBack(Past(s, "a")); Check.Equal(false, s.GoingBack); Check.True(s.ToastText.StartsWith("winget didn"), s.ToastText);
        }

        public static void AFailedWayBackSkipsNothing() {
            var store = new Store(); var e = new FakeEngine().Add(Group.Routine, "a"); var s = Open(e, store); s.UpdatesMain(); s.AskBack(Past(s, "a"));
            e.Results["a"] = new UpgradeResult { Outcome = Outcome.Failed, Problem = "It\u2019s still on 1.1" }; s.GoBack();
            Check.Equal("a didn\u2019t go back", s.Home.Head); Check.Equal("It\u2019s still on 1.1.", s.Home.Sub); Check.Equal(0, store.Skips.Count); Check.Equal(System.Windows.Visibility.Visible, s.History[1].Lines[0].Menu, "it can be tried again");
        }

        public static void DownloadsShowHowFarTheyAre() {
            var e = new FakeEngine().Add(Group.Routine, "a").Add(Group.Routine, "b"); var s = Open(e); var seen = new List<string>(); double part = 0; Action<DownloadState> late = null;
            e.OnDownload = d => {
                late = late ?? d;
                d(new DownloadState()); seen.Add(s.Updates.Sub); d(new DownloadState { Started = true, Connecting = true }); seen.Add(s.Updates.Sub); d(new DownloadState { Started = true, Connecting = true, Stalled = true }); seen.Add(s.Home.Sub);
                foreach (var n in new[] { -1, 0, 50, 50, 100 }) { d(new DownloadState { Percent = n, Started = true }); seen.Add(s.Updates.Sub); Check.True(s.Part >= part, "progress must not go back"); part = s.Part; }
                d(new DownloadState { Percent = 72, Stalled = true }); seen.Add(s.Home.Sub);
            };
            e.OnUpgrade = a => { late(new DownloadState { Percent = 10 }); seen.Add(s.Updates.Sub); }; // a last word from the download comes too late
            s.UpdatesMain();
            Check.Equal("1 of 2. Getting ready.|1 of 2. Connecting.|1 of 2. Still connecting.|1 of 2. Downloading.|1 of 2. Downloading, 0%.|1 of 2. Downloading, 50%.|1 of 2. Downloading, 50%.|1 of 2. Downloading, 100%.|1 of 2. Download stalled at 72%.|1 of 2. Installing.", string.Join("|", seen.Take(10)));
            Check.Equal("2 of 2. Getting ready.", seen[10]); Check.Equal("1.1", Row(s, "a").To); Check.Equal(Outcome.Updated, Row(s, "a").Outcome);
        }

        public static void TheMeterCountsWhatCameIn() {
            const long mb = 1 << 20; var store = new Store(); var e = new FakeEngine().Add(Group.Routine, "a").Add(Group.Routine, "b"); var s = Open(e, store); var seen = new List<string>();
            Check.Equal("False,False", s.HasSpeed + "," + s.HasDownloaded);
            Action<DownloadState> last = null;
            e.OnDownload = d => {
                last = d;
                d(new DownloadState { Percent = 1, Speed = 300 * 1024, Bytes = mb }); seen.Add(s.Speed + ", " + s.Downloaded);
                d(new DownloadState { Percent = 50, Speed = 5 * mb / 2, Bytes = 512 * mb }); seen.Add(s.Speed + ", " + s.Downloaded);
            };
            e.OnUpgrade = a => { last(new DownloadState { Bytes = 1024 * mb }); seen.Add(s.HasSpeed + ", " + s.Downloaded); }; // the end of it came in unseen
            s.UpdatesMain();
            var dot = 0.5.ToString("0.0").Substring(1, 1);
            Check.Equal("300 KB/s, Under 0.01 GB downloaded|2.5 MB/s, 0.50 GB downloaded|False, 1.00 GB downloaded|300 KB/s, 1.00 GB downloaded|2.5 MB/s, 1.50 GB downloaded|False, 2.00 GB downloaded", string.Join("|", seen).Replace(dot, "."));
            Check.Equal(2048 * mb, store.Downloaded); Check.Equal(false, s.HasSpeed);
        }

        public static void ClearAllAndSelectAll() {
            var s = Open(Three()); var g = s.Groups[0];
            Check.Equal("Clear all", g.AllLabel);
            g.All(); Check.Equal("3", g.Count); Check.Equal(false, s.Updates.MainOn); Check.Equal("Select all", g.AllLabel);
            g.All(); Check.Equal("3 selected", g.Count);
        }

        public static void GroupsStayOpenOrClosedAfterACheck() {
            var s = Open(new FakeEngine().Add(Group.Routine, "r").Add(Group.Check, "c"));
            s.Groups[0].Open = true; s.Groups[1].Open = false; s.Check();
            Check.Equal("True,False", string.Join(",", s.Groups.Select(g => g.Open)));
        }

        public static void FailedChecksAreNeverGreen() {
            var e = new FakeEngine { Problem = "You seem to be offline." }; var s = Open(e);
            Check.Equal(Screen.CheckFailed, s.Screen); Check.Equal(Badge.Heads, s.Home.Badge); Check.Equal("You seem to be offline.", s.Home.Sub);
            e.Problem = null; s.UpdatesMain();
            Check.Equal("Everything is up to date", s.Home.Head); Check.Equal(Badge.Good, s.Home.Badge);
        }

        public static void CrashingCheckIsAFailedCheck() {
            var s = new Session(new Throws(), a => a(), a => a()); s.Check();
            Check.Equal(Screen.CheckFailed, s.Screen);
        }
        class Throws : IEngine {
            public CheckResult Check() { throw new InvalidOperationException(); }
            public bool Elevate(List<AppItem> a) { return false; } public bool AsksOnce { get { return false; } } public bool AskOnce(bool on) { return false; } public bool IsOpen(AppItem a) { return false; } public void EndRun() { } public void Skip() { } public AppItem WaitForClose(List<AppItem> a, System.Threading.WaitHandle w) { return null; } public BackPlan PlanBack(string i, string n, string v) { return null; }
            public UpgradeResult Upgrade(AppItem a, Action<Outcome> p, Action<DownloadState> download) { return null; }
        }

        public static void UpdatesWingetHoldsBackAreNeverGreen() {
            var e = new FakeEngine().Add(Group.Unclear, "u").Add(Group.Unclear, "v").Add(Group.Routine, "r"); e.Updates[1].Listed = false; var s = Open(e);
            s.UpdatesMain(); Check.Equal(Badge.Heads, s.Home.Badge, "on the summary");
            s.UpdatesMain(); Check.Equal(Badge.Heads, s.Home.Badge); Check.Equal("winget leaves 1 update out of its own list.", s.Home.Sub);
        }

        public static void UnclearAloneIsGreenButSaysSo() {
            var s = Open(new FakeEngine().Add(Group.Unclear, "u").Add(Group.Unclear, "v"));
            Check.Equal("No updates waiting", s.Home.Head); Check.Equal("2 apps have an unclear version.", s.Home.Sub); Check.Equal("See apps", s.Home.Main); Check.Equal("0 of 2 selected", s.Updates.Sub); Check.Equal("", s.NavCount); Check.Equal(Badge.Good, s.Home.Badge);
        }

        static AppItem Listed(Session s, string id) { return s.Groups.SelectMany(g => g.Items).First(a => a.Id == id); }

        public static void AnAppCanBeSkippedWhileItDownloads() {
            var e = Three(); var s = Open(e); var b = Listed(s, "b"); var said = "";
            e.OnDownload = d => {
                if (e.Times("upgrade b") == 0 || b.LetGo) return;
                d(new DownloadState { Started = true }); Check.Equal(false, b.CanSkip, "an older helper can't"); s.Skip(b); Check.Equal(0, e.Times("skip"));
                d(new DownloadState { Started = true, Percent = 40, CanSkip = true }); Check.Equal(true, b.CanSkip); Check.Equal(false, Listed(s, "a").CanSkip, "only the one that downloads");
                s.Skip(Listed(s, "a")); Check.Equal(0, e.Times("skip"), "another row"); s.Skip(b); s.Skip(b); Check.Equal(1, e.Times("skip"), "once is enough");
                d(new DownloadState { Started = true, Percent = 41, CanSkip = true }); said = b.Note + " " + b.CanSkip;
            };
            s.UpdatesMain();
            Check.Equal("Skipping False", said); Check.Equal("2 of 3 apps updated", s.Home.Head); Check.Equal("You skipped b. No\u00A0restart\u00A0needed.", s.Home.Sub); Check.Equal(Badge.Heads, s.Home.Badge);
            Check.Equal("Skipped", b.Note); Check.Equal(true, b.CanRetry); Check.True(e.Updates.Any(a => a.Id == "b"), "it stays in the list");
            e.OnDownload = d => { }; s.Retry(b); Check.Equal("3 apps updated", s.Home.Head);
        }

        public static void SkippingTooLateChangesNothing() {
            var e = new FakeEngine().Add(Group.Routine, "a"); var s = Open(e); var a = Listed(s, "a");
            e.OnDownload = d => d(new DownloadState { Started = true, CanSkip = true }); e.OnUpgrade = x => { s.Skip(a); Check.Equal(0, e.Times("skip"), "its installer runs"); };
            s.UpdatesMain(); Check.Equal("a updated", s.Home.Head); Check.Equal(false, a.LetGo);
        }

        public static void RetryKeepsTheSameSummary() {
            var e = Three(); e.Open.Add("b"); var s = Open(e); s.UpdatesMain();
            Check.Equal("2 of 3 apps updated", s.Home.Head); Check.Equal("b was open, so it was skipped. No\u00A0restart\u00A0needed.", s.Home.Sub);
            Check.Equal("b,a,c", string.Join(",", s.Run.Select(a => a.Name)), "failures first");
            Check.Equal(Badge.Heads, s.Home.Badge); Check.Equal(0, e.Times("upgrade b"));
            e.Open.Clear(); s.Retry(Row(s, "b"));
            Check.Equal("3 apps updated", s.Home.Head); Check.Equal(3, s.Run.Count); Check.Equal(Badge.Good, s.Home.Badge);
            s.UpdatesMain();
            Check.Equal(2, e.Times("check")); Check.Equal("Everything is up to date", s.Home.Head);
        }

        public static void SummaryIsNotGreenWhileSomethingWaits() {
            var s = Open(new FakeEngine().Add(Group.Routine, "r").Add(Group.Check, "c")); s.UpdatesMain();
            Check.Equal("r updated", s.Home.Head); Check.Equal("No\u00A0restart\u00A0needed. 1 more to check before updating.", s.Home.Sub); Check.Equal(Badge.Heads, s.Home.Badge);
        }

        public static void StopFinishesTheCurrentApp() {
            var e = Three(); var s = Open(e); e.OnUpgrade = a => s.UpdatesSecond(); s.UpdatesMain();
            Check.Equal("1 of 3 apps updated", s.Home.Head); Check.Equal("You stopped early, so 2 apps were skipped. No\u00A0restart\u00A0needed.", s.Home.Sub);
            Check.Equal(1, e.Log.Count(l => l.StartsWith("upgrade"))); Check.Equal(1, e.Times("end")); Check.Equal(false, Row(s, "b").CanRetry);
        }

        public static void RestartIsNeverLeftOut() {
            var e = Three().Add(Group.Routine, "d").Add(Group.Routine, "e"); var s = Open(e);
            e.Results["a"] = new UpgradeResult { Outcome = Outcome.NeedsRestart }; e.Results["b"] = new UpgradeResult { Outcome = Outcome.Failed, Problem = "Download failed", Detail = "0x1" };
            e.Open.Add("c"); e.OnUpgrade = a => { if (a.Id == "d") s.UpdatesSecond(); }; s.UpdatesMain();
            Check.Equal("Restart your PC to finish updating a. b couldn\u2019t be updated.", s.Home.Sub);
            Check.Equal(Badge.Heads, s.Home.Badge);
            Check.True(s.SummaryText().StartsWith("Sorted update summary, "), s.SummaryText()); Check.True(!s.SummaryText().Contains("\u00A0"), "copied text should have ordinary spaces"); Check.Equal("Copy summary", s.Updates.Second);
            Check.True(s.SummaryText().Contains("b: Download failed (1.0 \u2192 1.1)\r\n    0x1"), s.SummaryText());
        }

        public static void RestartAloneIsNotGreen() {
            var e = new FakeEngine().Add(Group.Routine, "a"); e.Results["a"] = new UpgradeResult { Outcome = Outcome.NeedsRestart };
            var s = Open(e); s.UpdatesMain();
            Check.Equal("a updated", s.Home.Head); Check.Equal(Badge.Heads, s.Home.Badge);
        }

        public static void AsksForAdminOnceAndFirst() {
            var e = new FakeEngine().Add(Group.Routine, "user").Add(Group.Routine, "admin1", admin: true).Add(Group.Routine, "admin2", admin: true);
            var s = Open(e); Check.Equal("3 of 3 selected. Windows will ask for permission.", s.Updates.Sub); s.UpdatesMain();
            Check.Equal("check,elevate,upgrade admin1,upgrade admin2,upgrade user,end", string.Join(",", e.Log));
        }

        public static void DoesNotAskForAdminWithoutNeed() {
            var e = Three().Add(Group.Routine, "admin", admin: true); e.Open.Add("admin"); Open(e).UpdatesMain();
            Check.Equal(0, e.Times("elevate"));
        }

        public static void RefusalStillUpdatesTheOthers() {
            var e = new FakeEngine { OnElevate = () => false }.Add(Group.Routine, "user").Add(Group.Routine, "admin", admin: true).Add(Group.Routine, "admin2", admin: true);
            var s = Open(e); s.UpdatesMain();
            Check.Equal(1, e.Times("elevate")); Check.Equal(Screen.Summary, s.Screen); Check.Equal("1 of 3 apps updated", s.Home.Head);
            Check.Equal("admin and admin2 still need permission. No\u00A0restart\u00A0needed.", s.Home.Sub);
            e.OnElevate = () => true; s.Retry(Row(s, "admin"));
            Check.Equal("2 of 3 apps updated", s.Home.Head); Check.Equal(2, e.Times("elevate"));
        }

        public static void RefusalOfEverythingChangesNothing() {
            var e = new FakeEngine { OnElevate = () => false }.Add(Group.Routine, "admin", admin: true); var s = Open(e); s.UpdatesMain();
            Check.Equal(Screen.Refused, s.Screen); Check.Equal("Nothing was changed", s.Home.Head); Check.Equal(1, e.Times("end"));
            e.OnElevate = () => true; s.UpdatesMain();
            Check.Equal("admin updated", s.Home.Head);
        }

        /// <summary>One prompt has to do for the whole run, so the engine hears about every app that may need it.</summary>
        public static void AllAppsThatNeedPermissionAreNamedAtOnce() {
            var e = new FakeEngine().Add(Group.Routine, "admin", admin: true).Add(Group.Routine, "admin2", admin: true).Add(Group.Routine, "user"); var s = Open(e); s.UpdatesMain();
            Check.Equal("admin,admin2", e.Elevated); Check.Equal(1, e.Times("elevate"));
        }

        public static void PermissionOnceIsAskedOnce() {
            var e = new FakeEngine().Add(Group.Routine, "admin", admin: true); var s = Open(e);
            Check.Equal("1 of 1 selected. Windows will ask for permission.", s.Updates.Sub);
            s.AskOnce = true; Check.Equal(true, s.AskOnce); Check.Equal("1 of 1 selected", s.Updates.Sub); Check.Equal(false, s.ToastUp);
            s.AskOnce = true; Check.Equal(1, e.Times("ask once True"));
            s.AskOnce = false; Check.Equal(false, s.AskOnce); Check.Equal(1, e.Times("ask once False")); Check.Equal("1 of 1 selected. Windows will ask for permission.", s.Updates.Sub);
        }

        public static void PermissionOnceCanBeRefusedOrFail() {
            var e = new FakeEngine { OnAskOnce = () => false }; var s = Open(e); s.AskOnce = true; Check.Equal(false, s.AskOnce); Check.True(s.ToastText.Contains("keep asking") && s.CanAskOnce, s.ToastText);
            e.OnAskOnce = () => { throw new InvalidOperationException(); }; s.AskOnce = true; Check.Equal(false, s.AskOnce); Check.True(s.ToastText.StartsWith("Couldn"), s.ToastText);
            e.AsksOnce = true; s.Open(); Check.Equal(true, s.AskOnce, "found at the start"); s.AskOnce = false; Check.Equal(true, s.AskOnce, "the switch shows what is true, not what was asked");
        }

        public static void BrokenHelperIsAPlainFailure() {
            var e = new FakeEngine { OnElevate = () => { throw new TimeoutException("too slow"); } }.Add(Group.Routine, "admin", admin: true).Add(Group.Routine, "admin2", admin: true);
            var s = Open(e); s.UpdatesMain();
            Check.Equal("Nothing was updated", s.Home.Head); Check.Equal("Couldn\u2019t get admin rights", s.Run[0].Note); Check.Equal(1, e.Times("elevate")); Check.Equal(1, e.Times("end"));
        }

        public static void ClosingAsksOnlyDuringAnUpdate() {
            var e = Three(); var s = Open(e); bool closed = false, asked = false; s.CloseNow += () => closed = true;
            Check.True(s.MayClose(), "closing the list needs no question");
            e.OnUpgrade = a => {
                if (a.Id != "a") return;
                asked = !s.MayClose() && s.Closing;
                Check.Equal("a is still installing", s.CloseHead); Check.Equal("Sorted will close when it finishes, and skip the 2 apps after it.", s.CloseText);
                s.CloseWhenDone();
            };
            s.UpdatesMain();
            Check.True(asked, "should ask during an install"); Check.True(closed, "should close when the app finished"); Check.Equal(0, e.Times("upgrade b"));
        }

        public static void KeepUpdatingCarriesOn() {
            var e = Three(); var s = Open(e); bool closed = false; s.CloseNow += () => closed = true;
            e.OnUpgrade = a => { s.MayClose(); s.KeepUpdating(); }; s.UpdatesMain();
            Check.Equal("3 apps updated", s.Home.Head); Check.Equal(false, closed); Check.Equal(false, s.Closing);
        }

        public static void OnlyBigMomentsAreSpoken() {
            var e = Three(); e.Open.Add("b"); var s = Open(e); var said = new List<string>();
            s.PropertyChanged += (x, y) => { if (y.PropertyName == "Say" && said.LastOrDefault() != s.Say) said.Add(s.Say); }; s.UpdatesMain();
            Check.Equal("Updating 3 apps|Close b to update it|Finished", string.Join("|", said));
        }

        // ---------- moving around ----------

        public static void HomeButtonUpdatesWhatIsTicked() {
            var e = Three(); var s = Open(e); s.Groups[0].Items[1].Selected = false;
            Check.Equal("Update 2 apps", s.Home.Main); s.HomeMain();
            Check.Equal(0, e.Times("upgrade b")); Check.Equal(2, s.Run.Count); Check.Equal(Page.Updates, s.Page);
        }

        public static void HomeLeadsToTheUpdatesWhenNothingIsTicked() {
            var e = new FakeEngine().Add(Group.Check, "c"); var s = Open(e); s.HomeMain();
            Check.Equal(Page.Updates, s.Page); Check.Equal(0, e.Times("upgrade c"));
        }

        public static void TilesOpenTheirGroupOnly() {
            var s = Open(new FakeEngine().Add(Group.Routine, "r").Add(Group.Check, "c").Add(Group.Unclear, "u")); s.Show(Group.Unclear);
            Check.Equal("False,False,True", string.Join(",", s.Groups.Select(g => g.Open))); Check.Equal(Page.Updates, s.Page);
        }

        public static void DoneGoesHomeAndChecksAgain() {
            var e = Three(); var s = Open(e); s.UpdatesMain();
            Check.Equal("Done", s.Updates.Main); s.Go(Page.Settings); s.Go(Page.Home);
            Check.Equal("See summary", s.Home.Main, "the summary stays until Done"); s.HomeMain(); Check.Equal(Page.Updates, s.Page);
            s.UpdatesMain(); Check.Equal(Page.Home, s.Page); Check.Equal(2, e.Times("check"));
        }

        public static void CountsAreNeverAGuess() {
            var s = new Session(new FakeEngine { Problem = "offline" }, a => a(), a => a());
            Check.Equal("Ready to check", s.Home.Head); Check.Equal(Badge.None, s.Home.Badge);
            foreach (var step in new[] { "before", "after" }) {
                Check.True(s.Tiles.All(t => t.Count == "\u2013" && t.Text == "Not checked yet" && !t.On), step + " a failed check"); Check.Equal("", s.NavCount);
                s.Check();
            }
        }

        // ---------- skipping ----------

        public static void SkippedAppsLeaveTheListAndCanComeBack() {
            var store = new Store(); var e = Three().Add(Group.Check, "x"); var s = Open(e, store); var b = s.Groups[0].Items[1];
            s.Skip(b, false);
            Check.Equal("2 selected", s.Groups[0].Count); Check.Equal("Update 2 apps", s.Updates.Main); Check.Equal("3", s.NavCount);
            Check.Equal("Skipping this version of b", s.ToastText); Check.True(s.ToastUp && s.ToastUndo, "there should be a way back");
            s.UndoToast();
            Check.Equal("3 selected", s.Groups[0].Count); Check.Equal(0, store.Skips.Count); Check.Equal(false, s.ToastUp);
            var x = s.Groups[1].Items[0]; x.Selected = true; s.Skip(x, true); Check.Equal(false, s.Groups[1].Any); s.UndoToast();
            Check.True(x.Selected, "undo brings the tick back too");
        }

        public static void SkippedAppsAreNeverUpdated() {
            var e = Three(); var s = Open(e); s.Skip(s.Groups[0].Items[0], true); s.Check();
            Check.Equal("2 of 2 selected", s.Updates.Sub); s.UpdatesMain(); Check.Equal(0, e.Times("upgrade a"));
            Check.Equal(Badge.Heads, s.Home.Badge, "not green while one is held back");
            s.UpdatesMain(); Check.Equal("No updates waiting", s.Home.Head); Check.Equal("1 app is skipped.", s.Home.Sub); Check.Equal(Badge.Heads, s.Home.Badge);
        }

        public static void SkippingAVersionEndsWithTheNextOne() {
            var store = new Store(); var e = Three(); var s = Open(e, store);
            s.Skip(s.Groups[0].Items[0], false); s.Skip(s.Groups[0].Items[1], true);
            Check.Equal("Version 1.1,Always", string.Join(",", s.Skips.Select(l => l.Note)));
            foreach (var u in e.Updates) u.To = "1.2"; s.Check();
            Check.Equal("b", string.Join(",", store.Skips.Select(k => k.Id))); Check.Equal("2 selected", s.Groups[0].Count);
            s.StopSkipping("b"); Check.Equal("3 selected", s.Groups[0].Count); Check.True(s.NoSkips, "nothing is skipped any more");
        }

        // ---------- history and settings ----------

        public static void HistoryKeepsOneEntryPerRun() {
            var store = new Store(); var e = Three(); e.Open.Add("b"); var s = Open(e, store); Check.True(s.NoHistory && s.NoRecent, "starts empty");
            s.UpdatesMain();
            Check.Equal("2 of 3 apps updated", s.History[0].What); Check.Equal("a,c", string.Join(",", s.Recent.Select(l => l.Name)));
            Check.Equal("Skipped because it was open", s.History[0].Lines.Single(l => l.Name == "b").Note);
            e.Open.Clear(); s.Retry(Row(s, "b"));
            Check.Equal(1, s.History.Count); Check.Equal("3 apps updated", s.History[0].What);
            e.Add(Group.Routine, "d"); s.UpdatesMain(); s.UpdatesMain(); Check.Equal(2, s.History.Count); Check.Equal("1 app updated", s.History[0].What);
        }

        public static void RefusedRunsAreNotHistory() {
            var e = new FakeEngine { OnElevate = () => false }.Add(Group.Routine, "admin", admin: true); var s = Open(e); s.UpdatesMain(); Check.True(s.NoHistory, "nothing happened");
        }

        public static void SettingsAreFollowed() {
            var e = Three(); var s = new Session(e, a => a(), a => a(), new Store { CheckOnOpen = false }); s.Open(); Check.Equal(0, e.Times("check"));
            s.CheckOnOpen = true; s.TickRoutine = false; s.Open(); Check.Equal("0 of 3 selected", s.Updates.Sub); Check.Equal("See updates", s.Home.Main);
            s.TickRoutine = true; Check.Equal("3 of 3 selected", s.Updates.Sub, "a change counts right away");
        }
    }
}
