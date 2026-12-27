using System;
using System.Linq;

namespace Sorted.Tests {
    /// <summary>Finding a newer Sorted. GitHub's answers are made up here, and nothing goes online.</summary>
    static class ReleasesTests {
        /// <summary>One release in the shape GitHub sends, with some of the fields Sorted doesn't use.</summary>
        static string One(string tag, bool pre = false, bool draft = false, string file = "Sorted-x-setup.exe") {
            return "{\"url\":\"https://example.com/\",\"tag_name\":\"" + tag + "\",\"name\":null,\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false")
                + ",\"author\":{\"login\":\"x\",\"id\":1},\"assets\":[" + (file == null ? "" : "{\"name\":\"" + file + "\",\"size\":5}") + "],\"body\":\"- **Fixes** \\u2192 \\\"it\\\"\\r\\n\"}";
        }
        static string All(params string[] releases) { return "[" + string.Join(",", releases) + "]"; }
        static string Beta(string version) { return One("v" + version, true); }
        static string Full(string version) { return One("v" + version); }

        public static void TheNewestVersionWinsWhateverTheOrder() {
            Check.Equal("0.10.0", Releases.Newest(All(Full("0.9.0"), Full("0.10.0"), Full("0.2.0")), "0.2.0"), "10 is more than 9");
            Check.Equal("0.1.0-beta.10", Releases.Newest(All(Beta("0.1.0-beta.10"), Beta("0.1.0-beta.9")), "0.1.0-beta.2"));
            Check.Equal("0.1.0", Releases.Newest(All(Beta("0.1.0-beta.3"), Full("0.1.0")), "0.1.0-beta.2"), "the full version comes after its betas");
        }

        public static void NothingIsSaidWithoutANewerOne() {
            Check.Equal("", Releases.Newest(All(Beta("0.1.0-beta.2"), Beta("0.1.0-beta.1")), "0.1.0-beta.2"));
            Check.Equal("", Releases.Newest(All(Beta("0.1.0-beta.3")), "0.1.0-beta.3+local"), "a build of the same version");
            Check.Equal("", Releases.Newest(All(Beta("0.1.0-beta.3")), "0.1.0"));
            Check.Equal("", Releases.Newest("[]", "0.1.0"));
        }

        public static void OnlyBetaUsersHearAboutBetas() {
            var list = All(Beta("0.3.0-beta.1"), Full("0.2.0"));
            Check.Equal("0.2.0", Releases.Newest(list, "0.1.0")); Check.Equal("0.3.0-beta.1", Releases.Newest(list, "0.1.0-beta.2"));
        }

        public static void UnfinishedAndWithdrawnReleasesDontCount() {
            foreach (var bad in new[] { One("v9.0.0", draft: true), One("v9.0.0", pre: true), One("v9.0.0", file: null), One("v9.0.0", file: "Sorted-9.0.0.zip"), One("v9.0.0-beta.1", pre: false) })
                Check.Equal("", Releases.Newest(All(bad), "0.1.0-beta.2"), bad);
        }

        public static void StrangeNamesDontCount() {
            foreach (var tag in new[] { "9.0.0", "v9", "v9.0", "v9.0.0/../../evil", "v9.0.0?x", "v9.0.0+evil", "v9.0.0-rc.1", "v9999999.0.0", "v9.0.0\\n", "v\\u0669.0.0", "", "v" })
                Check.Equal("", Releases.Newest(All(One(tag)), "0.1.0"), tag);
            Check.Equal("https://github.com/yyppsk/sorted/releases/tag/v0.2.0-beta.1", Releases.Page("0.2.0-beta.1"));
        }

        // ---------- what the user sees ----------

        static Session With(Func<string> ask, Store store = null) { return new Session(new FakeEngine().Add(Group.Routine, "a"), a => a(), a => a(), store) { AskReleases = ask }; }

        public static void HomeAndSettingsShowIt() {
            var s = With(() => All(Full("99.0.0")));
            Check.True(!s.NewOnHome && !s.HasNew, "nothing before the first check"); s.Check();
            Check.True(s.NewOnHome && s.HasNew, "after a check"); Check.Equal("Sorted 99.0.0 is available", s.NewText); Check.Equal("1 routine update is ready", s.Home.Head, "the updates stay the main thing");
        }

        public static void ThePanelStaysOnHomeAndMakesWay() {
            var s = With(() => All(Full("99.0.0"))); s.Check(); Check.Equal(true, s.ShowNew); Check.Equal("Sorted 99.0.0", s.NewName);
            int told = 0; s.PropertyChanged += (o, e) => { if (e.PropertyName == "ShowNew") told++; };
            s.Go(Page.Updates); Check.Equal(false, s.ShowNew, "it must not cover the list of updates"); s.Go(Page.Home); Check.Equal(true, s.ShowNew);
            s.CouldNotOpenPage(); Check.Equal(false, s.ShowNew, "one message at a time"); s.HideToast(); Check.Equal(true, s.ShowNew);
            Check.True(told >= 4, "the window should hear of each change, but heard " + told);
        }

        public static void HidingLastsUntilTheNextVersion() {
            var store = new Store(); var s = With(() => All(Full("99.0.0")), store); s.Check(); s.HideNew();
            Check.True(!s.NewOnHome && s.HasNew, "Settings keeps showing it");
            s = With(() => All(Full("99.0.0")), store); s.Check(); Check.Equal(false, s.NewOnHome, "still hidden the next time");
            s = With(() => All(Full("99.0.1")), store); s.Check(); Check.Equal(true, s.NewOnHome, "the next version shows again");
        }

        public static void SwitchedOffMeansNobodyIsAsked() {
            int asked = 0; var s = With(() => { asked++; return All(Full("99.0.0")); }, new Store { TellNew = false });
            s.Check(); Check.Equal(0, asked);
            s.TellNew = true; Check.Equal(1, asked); Check.True(s.HasNew, "switching it on looks at once");
            s.TellNew = false; Check.True(!s.HasNew && !s.NewOnHome, "switching it off clears the note"); s.Check(); Check.Equal(1, asked);
        }

        public static void NoAnswerIsQuietAndAsksAgainNextTime() {
            int asked = 0; string answer = null;
            var s = With(() => { asked++; if (answer == null) throw new System.Net.WebException("404"); return answer; });
            s.Check(); Check.Equal(Screen.Updates, s.Screen); Check.Equal("", s.Say); Check.Equal(false, s.HasNew); Check.Equal(false, s.ToastUp);
            answer = "<html>not JSON"; s.Check(); Check.Equal(2, asked); Check.Equal(false, s.HasNew);
            answer = All(Full("99.0.0")); s.Check(); Check.Equal(true, s.HasNew); s.Check(); Check.Equal(3, asked, "asked at most once an hour after an answer");
        }

        // ---------- one click ----------

        const string Print = "abd9a04779a2bc49bd0b4d8228dd3232bf4bf86c26d3250bc58f528cef39f388";
        static string Listed(string file, string digest) { return "[{\"tag_name\":\"v99.0.0\",\"draft\":false,\"prerelease\":false,\"assets\":[{\"name\":\"" + file + "\",\"digest\":" + digest + "}]}]"; }
        static readonly string Good = Listed("Sorted-99.0.0-setup.exe", "\"sha256:" + Print + "\"");

        class FakeUpdater : Updater {
            public bool Can = true, Broken, Wrong; public Action During = () => { }; public string Log = "";
            public override bool CanInstall { get { return Can; } }
            public override string Get(string version, Action<int> percent) { Log += "get " + version + ","; percent(40); During(); if (Broken) throw new System.Net.WebException("gone"); return "file"; }
            public override void Start(string file, string print) { if (Wrong) throw new System.IO.InvalidDataException("no"); Log += "start " + file + " " + print; }
        }

        public static void TheFingerprintComesFromTheRightFile() {
            Check.Equal(Print, Releases.Fingerprint(Good, "99.0.0")); Check.Equal("", Releases.Fingerprint(Good, "98.0.0"));
            foreach (var bad in new[] { "null", "\"\"", "\"md5:abc\"", "\"sha256:abc\"", "\"" + Print + "\"", "\"sha256:" + Print + "\\n\"" }) Check.Equal("", Releases.Fingerprint(Listed("Sorted-99.0.0-setup.exe", bad), "99.0.0"), bad);
            Check.Equal("", Releases.Fingerprint(Listed("Other-99.0.0-setup.exe", "\"sha256:" + Print + "\""), "99.0.0"));
            Check.Equal("https://github.com/yyppsk/sorted/releases/download/v0.2.0/Sorted-0.2.0-setup.exe", Updater.Address("0.2.0"));
        }

        public static void OneClickDownloadsStartsAndCloses() {
            var u = new FakeUpdater(); var s = With(() => Good); s.Updater = u; s.Check(); bool closed = false; string during = ""; s.CloseNow += () => closed = true;
            u.During = () => during = s.NewName + "/" + s.CanGetNew;
            Check.True(s.InstallsNew && s.CanGetNew, "ready"); s.InstallNew();
            Check.Equal("get 99.0.0,start file " + Print, u.Log); Check.Equal("Downloading, 40%/False", during); Check.True(closed, "it has to make way for the installer"); Check.Equal("Restarting", s.NewName);
        }

        public static void AFailedDownloadChangesNothing() {
            foreach (var u in new[] { new FakeUpdater { Broken = true }, new FakeUpdater { Wrong = true } }) {
                var s = With(() => Good); s.Updater = u; s.Check(); bool closed = false; s.CloseNow += () => closed = true; s.InstallNew();
                Check.True(!closed && s.CanGetNew && s.ToastUp, "still open, and can try again"); Check.True(!u.Log.Contains("start"), u.Log); Check.Equal("Sorted 99.0.0", s.NewName);
            }
        }

        public static void WithoutAnInstalledCopyOrFingerprintItOpensThePage() {
            var s = With(() => Good); s.Updater = new FakeUpdater { Can = false }; s.Check(); Check.Equal(false, s.InstallsNew); Check.Equal("Opens the download page", s.NewHint);
            s = With(() => All(Full("99.0.0"))); s.Updater = new FakeUpdater(); s.Check(); Check.Equal(false, s.InstallsNew);
        }

        /// <summary>The window closes for the new version, so that must never happen in the middle of a run.</summary>
        public static void ARunIsNeverCutShort() {
            var u = new FakeUpdater(); var e = new FakeEngine().Add(Group.Routine, "a"); bool frozen = false, closed = false; Session s = null;
            s = new Session(e, a => a(), a => { if (!frozen) a(); }) { AskReleases = () => Good, Updater = u }; s.CloseNow += () => closed = true; s.Check();
            e.OnUpgrade = a => frozen = true; u.During = () => { s.UpdatesMain(); frozen = false; };
            s.InstallNew(); Check.Equal(Screen.Updating, s.Screen); Check.True(!closed && !u.Log.Contains("start"), "it must wait"); Check.Equal(false, s.CanGetNew);
        }

        public static void DroppedConnectionsAreTriedAgain() {
            int n = 0; Releases.Try(3, () => { if (++n < 3) throw new System.Net.WebException("timed out"); }); Check.Equal(3, n);
            n = 0; bool threw = false; try { Releases.Try(3, () => { n++; throw new System.IO.IOException("cut off"); }); } catch (System.IO.IOException) { threw = true; } Check.True(threw && n == 3, "gives up in the end, after " + n);
        }

        public static void OnlyTheListedFileIsStarted() {
            var data = new System.IO.MemoryStream(new byte[] { 1, 2, 3 }); const string right = "039058C6F2C0CB492C533B0A4D14EF77CC0F78ABCCCED5287D84A1A2011CFB81";
            Check.True(Updater.Matches(data, right), "right"); data.Position = 0; Check.True(!Updater.Matches(data, Print), "wrong"); data.Position = 0; Check.True(!Updater.Matches(data, ""), "none");
        }

        public static void NothingNewerIsAnAnswerToo() {
            int asked = 0; var s = With(() => { asked++; return "[]"; });
            s.Check(); s.Check(); Check.Equal(1, asked); Check.Equal(false, s.HasNew);
        }

        public static void ItNeverHoldsUpTheListOfUpdates() {
            Action later = null; int n = 0;
            var s = new Session(new FakeEngine().Add(Group.Routine, "a"), a => { if (n++ == 0) later = a; else a(); }, a => a()) { AskReleases = () => All(Full("99.0.0")) };
            s.Check(); Check.Equal(Screen.Updates, s.Screen); Check.Equal(false, s.HasNew); later(); Check.Equal(true, s.HasNew);
        }
    }
}
