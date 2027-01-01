using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Sorted.Tests {
    static class WingetTextTests {
        static readonly string Dashes = new string('-', 90) + "\r\n";
        const string Header = "Name              Id                     Version      Available    Source\r\n";
        const string Rows =
            "age               FiloSottile.age        1.2.0        1.2.1        winget\r\n" +
            "Docker Desktop    Docker.DockerDesktop   4.36.0      4.37.1      winget\r\n" +
            "Python Launcher   Python.Launcher        < 3.12.0     3.13.1       winget\r\n" +
            "OpenAL            CreativeTechnology.OpenAL Unknown   1.1          winget\r\n";

        static string Ids(string text) { return string.Join(" ", WingetText.Updates(text).Select(a => a.Id)); }
        const string All = "FiloSottile.age Docker.DockerDesktop Python.Launcher CreativeTechnology.OpenAL";

        static string Sample(string name, [CallerFilePath] string me = null) { return File.ReadAllText(Path.Combine(Path.GetDirectoryName(me), "samples", name)); }

        public static void AnInstallerThatRefusesToGoBackIsNamed() {
            Check.Equal("Its installer couldn\u2019t go back (0x8A150049)", WingetText.FromExit(unchecked((int)0x8A150049), "", true).Problem); Check.Equal("Its installer failed (0x8A150049)", WingetText.FromExit(unchecked((int)0x8A150049), "").Problem);
        }

        public static void ReadsTheMainTable() {
            var items = WingetText.Updates(Header + Dashes + Rows + "4 upgrades available.\r\n");
            Check.Equal(4, items.Count, "count");
            Check.Equal("Docker Desktop", items[1].Name);
            Check.Equal("Docker.DockerDesktop", items[1].Id);
            Check.Equal("4.36.0", items[1].From);
            Check.Equal("4.37.1", items[1].To);
        }

        public static void ReadsRoughAndUnknownVersions() {
            var items = WingetText.Updates(Header + Dashes + Rows);
            Check.Equal("Python Launcher", items[2].Name);
            Check.Equal("< 3.12.0", items[2].From);
            Check.Equal("3.13.1", items[2].To);
            Check.Equal("Unknown", items[3].From);
        }

        public static void AsksAgainWhenTheTwoAnswersDisagree() {
            Func<string, Winget.Output> said = text => new Winget.Output { Text = text }; int asked = 0;
            var known = new System.Collections.Generic.List<AppItem> { new AppItem { Id = "FiloSottile.age" } };
            Func<Winget.Output> ask = () => { asked++; return said(Header + Dashes + Rows); };
            Check.Equal(4, WingetText.Updates(WingetEngine.Settle(said("Something went wrong\r\n"), ask, known).Text).Count, "the second answer counts"); Check.Equal(1, asked);
            WingetEngine.Settle(said(Header + Dashes + Rows), ask, known); WingetEngine.Settle(said(""), ask, new System.Collections.Generic.List<AppItem>()); WingetEngine.Settle(said(""), ask, null);
            Check.Equal(1, asked, "no need to ask twice when they agree");
            Check.True(WingetEngine.Contradicts(said(""), known) && !WingetEngine.Contradicts(said(Header + Dashes + Rows), known), "what counts as a contradiction");
        }

        /// <summary>The samples keep winget's exact layout, with made-up versions.</summary>
        public static void ReadsAFullList() { FullList("upgrade.txt"); }

        /// <summary>"winget upgrade --source winget" has no Source column.</summary>
        public static void ReadsAFullListWithoutTheSourceColumn() { FullList("upgrade-source-winget.txt"); }

        static void FullList(string sample) {
            var items = WingetText.Updates(Sample(sample));
            Check.Equal(10, items.Count, "count");
            Check.Equal("Microsoft Visual C++ 2013 Redistributable (x64) - 12.0.30501", items.Single(a => a.Id == "Microsoft.VCRedist.2013.x64").Name);
            Check.Equal("7-Zip 24.08 (x64)", items.Single(a => a.Id == "7zip.7zip").Name);
            Check.Equal("17.0-1", items.Single(a => a.Id == "PostgreSQL.PostgreSQL.17").From);
            Check.Equal("< 3.12.0", items.Single(a => a.Id == "Python.Launcher").From);
            Check.Equal("Unknown", items.Single(a => a.Id == "CreativeTechnology.OpenAL").From);
        }

        public static void IgnoresProgressBeforeTheTable() {
            var noise = "\r   - \r   \\ \r   | \r                    \r  \u2588\u2588\u2588\u2592\u2592\u2592  1024 KB / 5.2 MB\r  \u2588\u2588\u2588\u2588\u2588\u2588  100%\r\n";
            Check.Equal(All, Ids(noise + Header + Dashes + Rows + "4 upgrades available.\r\n"));
        }

        const string Explicit = "The following packages have an upgrade available, but require explicit targeting for upgrade:\r\n";
        const string ExplicitRow = "Discord           Discord.Discord        1.0.9        1.0.10       winget\r\n";

        public static void IgnoresAppsThatNeedExplicitTargeting() {
            Check.Equal(All, Ids(Header + Dashes + Rows + "4 upgrades available.\r\n\r\n" + Explicit + Header + Dashes + ExplicitRow), "after the main table");
            Check.Equal("", Ids(Explicit + Header + Dashes + ExplicitRow), "on their own");
        }

        public static void WorksInOtherLanguages() {
            var german = "Name              ID                     Version      Verf\u00FCgbar    Quelle\r\n";
            Check.Equal(All, Ids(german + Dashes + Rows + "4 Aktualisierungen verf\u00FCgbar.\r\n"), "German");
            var japanese = "\u540D\u524D              ID                     \u30D0\u30FC\u30B8\u30E7\u30F3   \u5229\u7528\u53EF\u80FD       \u30BD\u30FC\u30B9\r\n";
            Check.Equal(All, Ids(japanese + Dashes + Rows + "4 \u30A2\u30C3\u30D7\u30B0\u30EC\u30FC\u30C9\u3092\u5229\u7528\u3067\u304D\u307E\u3059\u3002\r\n"), "Japanese");
        }

        /// <summary>A sentence under the table can have as many words as a row has columns.</summary>
        public static void NeverMistakesAFooterForAnApp() {
            foreach (var footer in new[] {
                "4 mises \u00E0 niveau disponibles.", "4 actualizaciones disponibles en total.",
                "1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.",
                "1 package(s) have pins that prevent upgrade. Use the 'winget pin' command to view and edit pins." })
                Check.Equal(All, Ids(Header + Dashes + Rows + footer + "\r\n"), footer);
        }

        public static void ALongFooterDoesNotLetTheSecondTableIn() {
            Check.Equal(All, Ids(Header + Dashes + Rows + "4 mises \u00E0 niveau disponibles.\r\n" + Explicit + Header + Dashes + ExplicitRow));
        }

        public static void NoTableMeansNoUpdates() {
            foreach (var text in new[] { "", "\r\n", "No installed package found matching input criteria.\r\n", "   - \r   \\ \r", Header, Dashes })
                Check.Equal(0, WingetText.Updates(text).Count, "'" + text.Trim() + "'");
        }

        public static void ACutOffIdIsLeftOut() {
            Check.Equal("", Ids(Header + Dashes + "Some App   Publisher.VeryLongNa\u2026   1.0   1.1   winget\r\n"));
        }

        public static void KnowsItself() { Check.True(WingetText.IsSorted("yyppsk.Sorted") && WingetText.IsSorted("YYPPSK.sorted") && !WingetText.IsSorted("Other.Sorted"), "only Sorted itself"); }

        public static void SafeIds() {
            foreach (var id in new[] { "FiloSottile.age", "Microsoft.VCRedist.2015+.x64", "PostgreSQL.PostgreSQL.18", "Oracle.OCI-CLI", "7zip.7zip", "Foo.Bar_Baz", "\u00C9diteur.Appli" })
                Check.True(WingetText.IsSafeId(id), id + " should be fine");
        }

        public static void UnsafeIds() {
            foreach (var id in new[] { null, "", "-h", "--all", "--id", ".Foo", "+Foo", "Foo Bar", "Foo.Bar --all", "Foo\"Bar", "Foo'Bar", "Foo;Bar", "Foo&Bar", "Foo|Bar", "Foo%PATH%", "Foo$(x)", "Foo`Bar", "Foo^Bar",
                "Foo\\Bar", "Foo/Bar", "Foo<Bar", "Foo>Bar", "Foo\tBar", "Foo\0Bar", "Foo.Bar\n", "Foo\nBar", " Foo", "Foo ", new string('a', 201) })
                Check.True(!WingetText.IsSafeId(id), "should refuse '" + id + "'");
        }

        public static void ExitCodes() {
            Is(0, Outcome.Updated, "");
            Is(0x8A150109, Outcome.NeedsRestart, "");
            Is(0x8A15010B, Outcome.NeedsRestart, "");
            Is(0x8A150101, Outcome.WasOpen, "");
            Is(0x8A150103, Outcome.WasOpen, "");
            Is(0x8A150111, Outcome.WasOpen, "");
            Is(0x8A150008, Outcome.Failed, "Download failed");
            Is(unchecked((uint)Winget.Stalled), Outcome.Failed, "The download stalled");
            Is(0x8A150011, Outcome.Failed, "Blocked: the download didn\u2019t match");
            Is(0x8A150014, Outcome.Failed, "winget couldn\u2019t find it");
            Is(0x8A15002B, Outcome.Failed, "No update fits this install");
            Is(0x8A150102, Outcome.Failed, "Another install is running");
            Is(0x8A150105, Outcome.Failed, "Not enough disk space");
            Is(0x8A150107, Outcome.Failed, "No internet connection");
            Is(0x8A15010A, Outcome.Failed, "Restart your PC first");
            Is(0x8A15010C, Outcome.Failed, "Cancelled");
            Is(0x8A15010F, Outcome.Failed, "Blocked by your organization");
            Is(0x8A150113, Outcome.Failed, "Doesn\u2019t support this PC");
            Is(0x8A150006, Outcome.Failed, "Its installer failed (0x8A150006)");
            Is(1603, Outcome.Failed, "Its installer failed (0x00000643)");
        }
        static void Is(uint code, Outcome outcome, string problem) {
            var r = WingetText.FromExit(unchecked((int)code), "last words");
            var what = "0x" + code.ToString("X8");
            Check.Equal(outcome, r.Outcome, what);
            Check.Equal(problem, r.Problem, what);
            Check.Equal("last words", r.Detail, what);
        }

        public static void FollowsARealInstall() {
            var log = new[] {
                "   - ", "Found GitHub CLI [GitHub.cli] Version 2.61.0", "This application is licensed to you by its owner.",
                "Microsoft is not responsible for, nor does it grant any licenses to, third-party packages.",
                "Downloading https://github.com/cli/cli/releases/download/v2.61.0/gh_2.61.0_windows_amd64.msi",
                "  \u2588\u2588\u2588\u2592\u2592\u2592  1024 KB / 17.4 MB", "  17.4 MB / 17.4 MB", "Successfully verified installer hash", "Starting package install...", "Successfully installed" };
            var current = Outcome.Waiting; var seen = "";
            foreach (var line in log) {
                var next = WingetText.Phase(line, current);
                if (next.HasValue && next.Value != current) { current = next.Value; seen += current + " "; }
            }
            Check.Equal("Downloading Installing ", seen);
        }

        public static void Noise() {
            foreach (var line in new[] { "", "   ", "  - ", "\\", "-----------", "  \u2588\u2588\u2592\u2592  45%", "\u2588 1 MB / 2 MB" }) Check.True(WingetText.IsNoise(line), "'" + line + "' is noise");
            foreach (var line in new[] { "Successfully installed", "\u6210\u529F", "20 upgrades available." }) Check.True(!WingetText.IsNoise(line), "'" + line + "' is not noise");
        }
    }
}
