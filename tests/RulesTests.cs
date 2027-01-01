using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sorted.Tests {
    static class RulesTests {
        const string Text = @"
# a comment
[always]
Data.* = Holds data.
Exact.App = Exact.
[open]
Open.Known = Known app is open.
[feature]
Art.* = Projects saved in {new} may not open in {old}.
Data.Art = Never reached.
";
        static readonly Rules rules = new Rules(Text);

        static AppItem Sort(Rules r, string id, string from, string to, bool open = false, bool listed = true) {
            var a = new AppItem { Id = id, Name = id, From = from, To = to, Listed = listed };
            r.Sort(a, open);
            return a;
        }
        static void Lands(Group group, string why, string id, string from, string to, bool open = false, bool listed = true) {
            var a = Sort(rules, id, from, to, open, listed);
            var what = id + " " + from + " to " + to;
            Check.Equal(group, a.Group, what);
            Check.Equal(why, a.Why, what);
        }

        public static void SmallUpdatesAreRoutine() {
            Lands(Group.Routine, "", "Some.App", "1.3.2", "1.4.0");
            Lands(Group.Routine, "", "Some.App", "14.52.37025.0", "14.52.37029.0");
            Lands(Group.Routine, "", "Some.App", "v2.1", "v2.2");
            Lands(Group.Routine, "", "Some.App", "1.0-beta", "1.0");
        }

        public static void UnknownVersionsAreUnclear() {
            foreach (var from in new[] { "Unknown", "", null, "latest" }) {
                var a = new AppItem { Id = "Some.App", Name = "x", From = from ?? "", To = "1.1" };
                rules.Sort(a, false);
                Check.Equal(Group.Unclear, a.Group, "from '" + from + "'");
                Check.Equal("Windows doesn\u2019t say which version you have. It may be 1.1 already.", a.Why);
            }
        }

        public static void NewVersionsWithoutANumberAreUnclear() {
            Lands(Group.Unclear, "The new version has no number.", "Some.App", "1.0", "latest");
        }

        public static void RoughVersionsAreUnclear() {
            Lands(Group.Unclear, "Only a rough version is known. You may already have 3.13.1.", "Some.App", "< 3.12.0", "3.13.1");
            Lands(Group.Unclear, "Only a rough version is known. You may already have 3.13.1.", "Some.App", "> 3.14.7", "3.13.1");
        }

        public static void UpdatesWingetLeavesOutAreUnclear() {
            Lands(Group.Unclear, "winget\u2019s own update list leaves this one out. It may not install.", "Some.App", "1.0", "1.1", listed: false);
        }

        public static void UnclearWinsOverEverything() {
            Lands(Group.Unclear, "Windows doesn\u2019t say which version you have. It may be 2.0 already.", "Data.Base", "Unknown", "2.0", open: true, listed: false);
            Lands(Group.Unclear, "winget\u2019s own update list leaves this one out. It may not install.", "Data.Base", "1.0", "2.0", open: true, listed: false);
        }

        public static void DataComesBeforeOpenAndBigJumps() {
            Lands(Group.Check, "Holds data.", "Data.Base", "1.0", "1.1");
            Lands(Group.Check, "Holds data.", "Data.Base", "1.0", "2.0", open: true);
            Lands(Group.Check, "Holds data.", "Data.Art", "1.0", "1.1");
        }

        public static void OpenComesBeforeBigJumps() {
            Lands(Group.Check, "Known app is open.", "Open.Known", "1.0", "2.0", open: true);
            Lands(Group.Check, "Open right now. Sorted waits until you close it.", "Some.App", "1.0", "2.0", open: true);
            Lands(Group.Routine, "", "Open.Known", "1.0", "1.1");
        }

        public static void BigJumpsNeedALook() {
            Lands(Group.Check, "Big jump, 29 to 33. Check what changed first.", "Some.App", "29.3.0.0", "33.1.0");
            Lands(Group.Check, "Big jump, 0 to 1. Check what changed first.", "Some.App", "0.9", "1.0");
            Lands(Group.Check, "Big jump, 5 to 6. Check what changed first.", "Art.Tool", "5.9", "6.0");
        }

        public static void ANewYearIsNotABigJump() {
            Lands(Group.Routine, "", "Some.App", "2025.4", "2026.1");
            Lands(Group.Routine, "", "Some.App", "2026.7.1", "2026.12.2");
            Lands(Group.Routine, "", "Some.App", "20250101", "20260101");
            // ...but moving from ordinary numbers to years is
            Lands(Group.Check, "Big jump, 11 to 2026. Check what changed first.", "Some.App", "11.2", "2026.1");
        }

        public static void FeatureReleasesOfCreativeToolsNeedALook() {
            Lands(Group.Check, "Projects saved in 5.3 may not open in 5.2.", "Art.Tool", "5.2.0", "5.3.0");
            Lands(Group.Check, "Projects saved in 4.8 may not open in 4.7.", "Art.Tool", "4.7.2", "4.8");
            Lands(Group.Check, "Projects saved in 4.1 may not open in 4.0.", "Art.Tool", "4", "4.1");
            Lands(Group.Check, "Projects saved in 2026.0 may not open in 2025.3.", "Art.Tool", "2025.3", "2026.0");
        }

        public static void PatchReleasesOfCreativeToolsAreRoutine() {
            Lands(Group.Routine, "", "Art.Tool", "5.2.0", "5.2.6");
            Lands(Group.Routine, "", "Art.Tool", "4.8", "4.8.1");
        }

        public static void PatternsMatchWholeIdsInAnyCase() {
            Lands(Group.Check, "Exact.", "exact.app", "1.0", "1.1");
            Lands(Group.Routine, "", "Exact.App.Beta", "1.0", "1.1");
            Lands(Group.Routine, "", "Not.Exact.App", "1.0", "1.1");
            Lands(Group.Routine, "", "ExactxApp", "1.0", "1.1"); // the dot is a dot
        }

        public static void TheFirstMatchingRuleWins() {
            var r = new Rules("[always]\nA.* = First.\nA.B = Second.\n");
            Check.Equal("First.", Sort(r, "A.B", "1.0", "1.1").Why);
        }

        public static void WindowsLineEndingsWork() {
            var r = new Rules("[always]\r\n# note\r\n\r\nA.B = Holds data.\r\n");
            Check.Equal("Holds data.", Sort(r, "A.B", "1.0", "1.1").Why);
        }

        public static void ABrokenRulesFileIsAnError() {
            foreach (var bad in new[] { "[always]\nJust words\n", "[always]\n= No pattern.\n" }) {
                bool threw = false;
                try { new Rules(bad); } catch (FormatException) { threw = true; }
                Check.True(threw, "should refuse: " + bad.Trim());
            }
        }

        public static void VersionNumbers() {
            Check.Equal("18,1", Join("18.1-1"));
            Check.Equal("1,2026,818,0", Join("1.2026.818.0"));
            Check.Equal("3,1", Join(" v3.1rc2"));
            foreach (var none in new[] { null, "", "Unknown", "< 1.2", "beta1" }) Check.True(Rules.Numbers(none) == null, "'" + none + "' has no exact version");
        }
        static string Join(string v) { return string.Join(",", Rules.Numbers(v)); }

        // ---------- the rules that ship with the app ----------

        static List<string[]> Shipped() {
            string text, section = "";
            using (var s = typeof(Rules).Assembly.GetManifestResourceStream("rules.txt"))
            using (var r = new StreamReader(s)) text = r.ReadToEnd();
            var found = new List<string[]>();
            foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')) {
                if (line[0] == '[') { section = line.Trim('[', ']'); continue; }
                int eq = line.IndexOf('=');
                found.Add(new[] { section, line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim() });
            }
            return found;
        }

        public static void ShippedRulesLoadAndReadWell() {
            Rules.Load();
            var all = Shipped();
            Check.True(all.Count > 0, "no rules found");
            foreach (var r in all) {
                string section = r[0], id = r[1], note = r[2];
                Check.True(new[] { "always", "open", "feature" }.Contains(section), id + " is in an unknown section [" + section + "]");
                Check.True(note.Length > 0 && char.IsUpper(note[0]) && note.EndsWith("."), id + ": the note should start with a capital and end with a full stop");
                Check.True(note.Length <= 70, id + ": the note is too long for one line");
                var plain = section == "feature" ? note.Replace("{old}", "").Replace("{new}", "") : note;
                Check.True(!plain.Contains("{") && !plain.Contains("}"), id + ": {old} and {new} only work under [feature]");
                Check.True(id.Trim('*', '.').Length > 2, id + " would match almost everything");
            }
            var twice = all.GroupBy(r => r[0] + " " + r[1].ToLowerInvariant()).FirstOrDefault(g => g.Count() > 1);
            Check.True(twice == null, twice == null ? "" : "listed twice: " + twice.Key);
        }

        public static void ShippedRulesOnRealApps() {
            var r = Rules.Load();
            Check.Equal(Group.Check, Sort(r, "PostgreSQL.PostgreSQL.18", "18.1-1", "18.2-1").Group, "PostgreSQL");
            Check.Equal("Projects saved in 5.3 may not open in 5.2.", Sort(r, "BlenderFoundation.Blender", "5.2.0", "5.3.0").Why);
            Check.Equal("Open right now. Quitting it stops your containers.", Sort(r, "Docker.DockerDesktop", "4.36.0", "4.37.1", open: true).Why);
            Check.Equal(Group.Routine, Sort(r, "Docker.DockerDesktop", "4.36.0", "4.37.1").Group, "Docker, closed");
            Check.Equal(Group.Routine, Sort(r, "GitHub.cli", "2.60.0", "2.61.0").Group, "GitHub CLI");
        }
    }
}
