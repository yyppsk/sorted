using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace Sorted {
    /// <summary>An app the user doesn't want to see. An empty version means every version.</summary>
    public class SkippedApp { public string Id = "", Name = "", Version = ""; }

    public class PastApp { public string Id = "", Name = "", From = "", To = "", Note = ""; public bool Ok; /* went back to an older version */ public bool Back; }
    public class PastRun { public DateTime When; public List<PastApp> Apps = new List<PastApp>(); }

    /// <summary>
    /// Settings, skipped apps and history, in one small readable file on this PC. Without a folder it only remembers
    /// until the app closes, which is what the tests use.
    /// </summary>
    public class Store {
        const int MostRuns = 100;
        readonly string folder;
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public string Theme = "auto"; // or "light" or "dark"
        public bool Animations = true, Sounds = true, CheckOnOpen = true, TickRoutine = true, TellNew = true, CheckDaily = false;
        /// <summary>The newer Sorted that the user put out of sight on Home.</summary>
        public string HiddenVersion = "";
        /// <summary>Bytes downloaded for updates so far.</summary>
        public long Downloaded;
        public readonly List<SkippedApp> Skips = new List<SkippedApp>();
        /// <summary>Newest first.</summary>
        public readonly List<PastRun> Runs = new List<PastRun>();

        public Store(string folder = null) { this.folder = folder; }

        string FilePath { get { return Path.Combine(folder, "sorted.xml"); } }

        public static Store Load(string folder) {
            var s = new Store(folder);
            if (!File.Exists(s.FilePath)) return s;
            try { s.Read(XDocument.Load(s.FilePath).Root); return s; }
            catch (Exception) {
                // Never get stuck on a damaged file, and never throw it away either
                try { File.Copy(s.FilePath, Path.Combine(folder, "sorted.damaged.xml"), true); } catch (Exception) { }
                return new Store(folder);
            }
        }

        void Read(XElement root) {
            var set = root.Element("settings");
            if (set != null) {
                var theme = Text(set, "theme"); if (theme == "light" || theme == "dark") Theme = theme;
                Animations = Text(set, "animations") != "off"; Sounds = Text(set, "sounds") != "off"; CheckOnOpen = Text(set, "checkOnOpen") != "off"; TickRoutine = Text(set, "tickRoutine") != "off";
                TellNew = Text(set, "tellNew") != "off"; CheckDaily = Text(set, "checkDaily") == "on"; HiddenVersion = Text(set, "hiddenVersion");
                long.TryParse(Text(set, "downloaded"), NumberStyles.None, CultureInfo.InvariantCulture, out Downloaded);
            }
            foreach (var e in root.Elements("skip")) if (Text(e, "id") != "") Skips.Add(new SkippedApp { Id = Text(e, "id"), Name = Text(e, "name"), Version = Text(e, "version") });
            foreach (var r in root.Elements("run"))
                Runs.Add(new PastRun {
                    When = XmlConvert.ToDateTime(Text(r, "when"), XmlDateTimeSerializationMode.Local),
                    Apps = r.Elements("app").Select(a => new PastApp { Id = Text(a, "id"), Name = Text(a, "name"), From = Text(a, "from"), To = Text(a, "to"), Note = Text(a, "note"), Ok = Text(a, "ok") == "yes", Back = Text(a, "back") == "yes" }).ToList()
                });
        }

        /// <summary>False when Windows wouldn't let the file be written.</summary>
        public bool Save() {
            if (Runs.Count > MostRuns) Runs.RemoveRange(MostRuns, Runs.Count - MostRuns);
            if (folder == null) return true;
            try {
                var root = new XElement("sorted",
                    new XElement("settings", Pair("theme", Theme), Pair("animations", OnOff(Animations)), Pair("sounds", OnOff(Sounds)), Pair("checkOnOpen", OnOff(CheckOnOpen)), Pair("tickRoutine", OnOff(TickRoutine)), Pair("tellNew", OnOff(TellNew)), Pair("checkDaily", OnOff(CheckDaily)), Pair("hiddenVersion", HiddenVersion), Pair("downloaded", Downloaded.ToString(CultureInfo.InvariantCulture))),
                    Skips.Select(s => new XElement("skip", Pair("id", s.Id), Pair("name", s.Name), Pair("version", s.Version))),
                    Runs.Select(r => new XElement("run", Pair("when", XmlConvert.ToString(r.When, XmlDateTimeSerializationMode.Local)),
                        r.Apps.Select(a => new XElement("app", Pair("id", a.Id), Pair("name", a.Name), Pair("from", a.From), Pair("to", a.To), Pair("ok", a.Ok ? "yes" : "no"), Pair("note", a.Note), a.Back ? Pair("back", "yes") : null)))));
                Directory.CreateDirectory(folder);
                // Written beside the old file first, so a crash halfway can't lose what was there
                var fresh = FilePath + ".new";
                new XDocument(root).Save(fresh);
                if (File.Exists(FilePath)) File.Replace(fresh, FilePath, null); else File.Move(fresh, FilePath);
                return true;
            } catch (Exception) { return false; }
        }

        static string OnOff(bool on) { return on ? "on" : "off"; }
        static string Text(XElement e, string name) { return (string)e.Attribute(name) ?? ""; }
        static XAttribute Pair(string name, string value) { return new XAttribute(name, new string((value ?? "").Where(XmlConvert.IsXmlChar).ToArray())); }

        // ---------- icons, so apps in the history still have one after they left the list ----------

        string IconPath(string id) { return folder == null || !WingetText.IsSafeId(id) ? null : Path.Combine(folder, "icons", id + ".png"); }

        public void KeepIcon(string id, ImageSource icon) {
            if (icon == null) return;
            icons[id] = icon;
            var path = IconPath(id);
            if (path == null) return;
            try {
                var drawing = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
                using (var d = drawing.RenderOpen()) d.DrawImage(icon, new Rect(0, 0, 64, 64));
                var picture = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32); picture.Render(drawing);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var f = File.Create(path)) png.Save(f);
            } catch (Exception) { } // an icon is never worth an error
        }

        public ImageSource Icon(string id) {
            ImageSource icon;
            if (icons.TryGetValue(id, out icon)) return icon;
            var path = IconPath(id);
            try {
                if (path != null && File.Exists(path)) using (var f = File.OpenRead(path)) icon = BitmapFrame.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            } catch (Exception) { icon = null; }
            icons[id] = icon;
            return icon;
        }
    }
}
