using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Sorted {
    /// <summary>
    /// Finds out whether there is a newer Sorted. This is the only place where the app goes online by itself: one
    /// plain question to GitHub, with nothing in it about this PC or its apps. It never downloads or runs anything: that
    /// takes a click, and is the job of <see cref="Updater"/>.
    /// </summary>
    public static class Releases {
        const string List = "https://api.github.com/repos/yyppsk/sorted/releases?per_page=20";
        const int MostBytes = 2 * 1024 * 1024;

        /// <summary>GitHub's list of releases, as JSON. Throws when there is no answer.</summary>
        public static string Fetch() { string list = null; Try(3, () => list = Fetch(List)); return list; }

        /// <summary>Some connections to GitHub drop now and then. An answer, even a no, ends it; only silence is worth another try.</summary>
        public static void Try(int times, Action act) {
            while (true) {
                try { act(); return; }
                catch (WebException e) { if (--times == 0 || e.Response != null) throw; }
                catch (IOException) { if (--times == 0) throw; }
            }
        }


        public static string Fetch(string address) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; // .NET leaves this off for a program built without a project file
            var ask = (HttpWebRequest)WebRequest.Create(address);
            ask.UserAgent = App.Name; ask.Accept = "application/vnd.github+json"; ask.Timeout = ask.ReadWriteTimeout = 10000;
            using (var answer = ask.GetResponse())
            using (var from = answer.GetResponseStream()) {
                var all = new MemoryStream(); var part = new byte[16384]; int n;
                while ((n = from.Read(part, 0, part.Length)) > 0) {
                    all.Write(part, 0, n);
                    if (all.Length > MostBytes) throw new InvalidDataException("GitHub's answer is too long.");
                }
                return Encoding.UTF8.GetString(all.ToArray());
            }
        }

        /// <summary>
        /// The newest version worth telling someone about who has <paramref name="mine"/>, or "" when there is none.
        /// Betas are only for people who already use one.
        /// </summary>
        public static string Newest(string json, string mine) {
            var have = Order(mine);
            if (have == null) return "";
            var best = Read(json).Elements("item").Where(Counts).Select(e => ((string)e.Element("tag_name")).Substring(1))
                .Where(v => IsBeta(mine) || !IsBeta(v)).OrderByDescending(Order).FirstOrDefault();
            return best != null && Order(best).CompareTo(have) > 0 ? best : "";
        }

        static XElement Read(string json) {
            using (var r = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max)) return XElement.Load(r);
        }

        public static string SetupName(string version) { return "Sorted-" + version + "-setup.exe"; }

        /// <summary>The SHA-256 that GitHub worked out for a version's installer, or "" when it doesn't say.</summary>
        public static string Fingerprint(string json, string version) {
            var file = Read(json).Elements("item").Where(e => (string)e.Element("tag_name") == "v" + version && e.Element("assets") != null)
                .SelectMany(e => e.Element("assets").Elements("item")).FirstOrDefault(f => (string)f.Element("name") == SetupName(version));
            var m = Regex.Match(file == null ? "" : (string)file.Element("digest") ?? "", @"^sha256:([0-9a-f]{64})\z");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>
        /// Published, properly named, and with an installer to get. A full release that is marked as a pre-release on GitHub
        /// was taken back, so it doesn't count.
        /// </summary>
        static bool Counts(XElement e) {
            var tag = (string)e.Element("tag_name") ?? "";
            if (!tag.StartsWith("v") || tag.Contains("+") || Order(tag.Substring(1)) == null) return false;
            var files = e.Element("assets");
            return (string)e.Element("draft") == "false" && (string)e.Element("prerelease") == (IsBeta(tag) ? "true" : "false")
                && files != null && files.Elements("item").Any(f => ((string)f.Element("name") ?? "").EndsWith("-setup.exe"));
        }

        static bool IsBeta(string version) { return version.Contains("-beta."); }

        /// <summary>1.2.0-beta.3 comes before 1.2.0. Null when it isn't one of our versions. What follows a plus sign doesn't count.</summary>
        static Version Order(string version) {
            var m = Regex.Match(version, @"^([0-9]{1,6})\.([0-9]{1,6})\.([0-9]{1,6})(?:-beta\.([0-9]{1,6}))?(?:\+[0-9A-Za-z.-]+)?\z");
            if (!m.Success) return null;
            return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : int.MaxValue);
        }

        /// <summary>Made here from the version, never taken from GitHub's answer, so it can't lead anywhere else.</summary>
        public static string Page(string version) { return "https://github.com/yyppsk/sorted/releases/tag/v" + version; }
    }
}
