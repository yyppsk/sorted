using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sorted {
    /// <summary>Sorts updates into Routine, Check before updating, and Version unclear. The first match wins.</summary>
    public class Rules {
        class Rule { public Regex Id; public string Note; }
        readonly Dictionary<string, List<Rule>> sections = new Dictionary<string, List<Rule>>();

        public static Rules Load() {
            using (var s = typeof(Rules).Assembly.GetManifestResourceStream("rules.txt"))
            using (var r = new StreamReader(s)) return new Rules(r.ReadToEnd());
        }

        public Rules(string text) {
            string section = "";
            foreach (var raw in text.Split('\n')) {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] == '[') { section = line.Trim('[', ']'); continue; }
                int eq = line.IndexOf('=');
                if (eq < 1) throw new FormatException("rules.txt: expected 'pattern = note' in: " + line);
                List<Rule> list;
                if (!sections.TryGetValue(section, out list)) sections[section] = list = new List<Rule>();
                var pattern = "^" + Regex.Escape(line.Substring(0, eq).Trim()).Replace("\\*", ".*") + "$";
                list.Add(new Rule { Id = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Note = line.Substring(eq + 1).Trim() });
            }
        }

        string Find(string section, string id) {
            List<Rule> list;
            if (!sections.TryGetValue(section, out list)) return null;
            var hit = list.FirstOrDefault(r => r.Id.IsMatch(id));
            return hit == null ? null : hit.Note;
        }

        /// <summary>The note for apps that hold data, or null.</summary>
        public string Precious(string id) { return Find("always", id); }

        public void Sort(AppItem a, bool open) {
            var from = Numbers(a.From); var to = Numbers(a.To);
            if (from == null) { Put(a, Group.Unclear, a.From.StartsWith("<") || a.From.StartsWith(">") ? "Only a rough version is known. You may already have " + a.To + "." : "Windows doesn\u2019t say which version you have. It may be " + a.To + " already."); return; }
            if (to == null) { Put(a, Group.Unclear, "The new version has no number."); return; }
            if (!a.Listed) { Put(a, Group.Unclear, "winget\u2019s own update list leaves this one out. It may not install."); return; }

            var note = Find("always", a.Id);
            if (note != null) { Put(a, Group.Check, note); return; }
            if (open) { Put(a, Group.Check, Find("open", a.Id) ?? "Open right now. Sorted waits until you close it."); return; }
            // 2025.1 to 2026.1 is a new year, not a big jump
            if (to[0] > from[0] && from[0] < 1990) { Put(a, Group.Check, "Big jump, " + from[0] + " to " + to[0] + ". Check what changed first."); return; }
            note = Find("feature", a.Id);
            if (note != null && Short(from) != Short(to)) { Put(a, Group.Check, note.Replace("{old}", Short(from)).Replace("{new}", Short(to))); return; }
            Put(a, Group.Routine, "");
        }

        static void Put(AppItem a, Group g, string why) { a.Group = g; a.Why = why; }

        /// <summary>The numbers a version starts with, or null when it has no exact version.</summary>
        public static long[] Numbers(string version) {
            var m = Regex.Match(version ?? "", @"^\s*[vV]?(\d{1,15}(?:\.\d{1,15})*)");
            return m.Success ? m.Groups[1].Value.Split('.').Select(long.Parse).ToArray() : null;
        }
        static string Short(long[] v) { return v[0] + "." + (v.Length > 1 ? v[1] : 0); }
    }
}
