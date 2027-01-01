using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sorted {
    /// <summary>Reads winget's command-line output. Never relies on words, because winget speaks the user's language.</summary>
    public static class WingetText {
        // No leading dash: an id must never be able to look like an option
        static readonly Regex SafeId = new Regex(@"^[\p{L}\p{N}][\p{L}\p{N}._+-]*\z", RegexOptions.CultureInvariant);
        // winget leaves out the source column when it was asked for one source. A new version always has a digit; footers end in words.
        static readonly Regex Row = new Regex(@"^(?<name>.+?)\s+(?<id>\S+)\s+(?<from>(?:[<>] )?\S+)\s+(?<to>\S*\d\S*)(?:\s+(?:winget|msstore))?\s*$");
        static readonly Regex Dashes = new Regex(@"^-{10,}\s*$");

        public static bool IsSafeId(string id) { return id != null && id.Length <= 200 && SafeId.IsMatch(id); }

        /// <summary>A version that can go on a command line as it is.</summary>
        public static bool IsSafeVersion(string version) { return version != null && version.Length <= 100 && SafeVersion.IsMatch(version); }
        static readonly Regex SafeVersion = new Regex(@"^[0-9A-Za-z][0-9A-Za-z._+-]*\z");

        public static bool IsNoise(string line) { return !line.Any(char.IsLetterOrDigit) || line.Any(c => c >= '\u2580' && c <= '\u259F'); }

        /// <summary>Sorted updates itself. In a run it would have to close halfway, so it stays out of its own list.</summary>
        public static bool IsSorted(string id) { return string.Equals(id, "yyppsk.Sorted", StringComparison.OrdinalIgnoreCase); }

        /// <summary>
        /// Apps in the main table of "winget upgrade". winget can add a second table, introduced by a sentence,
        /// for apps it only updates when asked by name. Those are left out here on purpose.
        /// </summary>
        public static List<AppItem> Updates(string text) {
            var found = new List<AppItem>();
            var lines = text.Split('\r', '\n').Where(l => l.Trim().Length > 0).ToList();
            int dash = lines.FindIndex(l => Dashes.IsMatch(l));
            // Line before the dashes is the header. Any real text above that means this isn't the main table.
            if (dash < 1 || lines.Take(dash - 1).Any(l => !IsNoise(l))) return found;
            foreach (var line in lines.Skip(dash + 1)) {
                var m = Row.Match(line);
                if (!m.Success) break;
                if (IsSafeId(m.Groups["id"].Value))
                    found.Add(new AppItem { Name = m.Groups["name"].Value, Id = m.Groups["id"].Value, From = m.Groups["from"].Value, To = m.Groups["to"].Value });
            }
            return found;
        }

        /// <summary>What a line of install output says about progress, or null.</summary>
        public static Outcome? Phase(string line, Outcome current) {
            if (line.Contains("https://") || line.Contains("http://")) return Outcome.Downloading;
            if (current == Outcome.Downloading && !IsNoise(line) && !Regex.IsMatch(line, @"\d\s*[KMG]?B\s*/")) return Outcome.Installing;
            return null;
        }

        public static UpgradeResult FromExit(int code, string detail, bool back = false) {
            var r = new UpgradeResult { Outcome = Outcome.Failed, Detail = detail };
            switch ((uint)code) {
                case 0: r.Outcome = Outcome.Updated; break;
                case 0x8A150109: case 0x8A15010B: r.Outcome = Outcome.NeedsRestart; break;
                case 0x8A150101: case 0x8A150103: case 0x8A150111: r.Outcome = Outcome.WasOpen; break;
                case 0x8A150008: r.Problem = "Download failed"; break;
                case unchecked((uint)Winget.Stalled): r.Problem = "The download stalled"; break;
                case unchecked((uint)Winget.Skipped): r.Outcome = Outcome.Stopped; r.Detail = ""; break;
                case 0x8A150010: r.Problem = "No installer fits this install"; break;
                case 0x8A15010E: r.Problem = "Its installer won\u2019t replace a newer version"; break;
                case 0x8A150011: r.Problem = "Blocked: the download didn\u2019t match"; break;
                case 0x8A150014: r.Problem = "winget couldn\u2019t find it"; break;
                case 0x8A15002B: r.Problem = "No update fits this install"; break;
                case 0x8A150102: r.Problem = "Another install is running"; break;
                case 0x8A150105: r.Problem = "Not enough disk space"; break;
                case 0x8A150107: r.Problem = "No internet connection"; break;
                case 0x8A15010A: r.Problem = "Restart your PC first"; break;
                case 0x8A15010C: r.Problem = "Cancelled"; break;
                case 0x8A15010F: r.Problem = "Blocked by your organization"; break;
                case 0x8A150113: r.Problem = "Doesn\u2019t support this PC"; break;
                default: r.Problem = (back ? "Its installer couldn\u2019t go back (0x" : "Its installer failed (0x") + ((uint)code).ToString("X8") + ")"; break;
            }
            return r;
        }
    }
}
