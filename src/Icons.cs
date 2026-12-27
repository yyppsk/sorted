using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Sorted {
    /// <summary>What Windows itself recorded about an installed app.</summary>
    static class Installed {
        static IEnumerable<string> Values(AppItem a, string value) {
            foreach (var code in a.ProductCodes)
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                        using (var root = RegistryKey.OpenBaseKey(hive, view))
                        using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + code)) {
                            var text = key == null ? null : key.GetValue(value) as string;
                            if (!string.IsNullOrWhiteSpace(text)) yield return text;
                        }
        }

        public static string IconPath(AppItem a) { return Values(a, "DisplayIcon").FirstOrDefault(); }

        public static void FillIn(AppItem a) {
            if (string.IsNullOrWhiteSpace(a.Folder)) a.Folder = Values(a, "InstallLocation").FirstOrDefault() ?? FolderOnPath(a, (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) ?? "";
        }

        /// <summary>
        /// Many command-line tools never tell Windows where they are, but do add their folder to PATH. A folder counts
        /// when it is named after the app, or after the end of its id and is also inside something named after the publisher.
        /// </summary>
        public static string FolderOnPath(AppItem a, IEnumerable<string> path) {
            string name = Plain(a.Name), publisher = Plain(a.Id.Split('.')[0]), product = Plain(a.Id.Substring(a.Id.LastIndexOf('.') + 1));
            foreach (var entry in path) {
                var folder = (OpenApps.OwnFolder(entry) ?? "").TrimEnd('\\');
                if (Regex.IsMatch(folder, @"\\(bin|cmd)$", RegexOptions.IgnoreCase)) folder = OpenApps.OwnFolder(Path.GetDirectoryName(folder)) ?? "";
                folder = folder.TrimEnd('\\');
                var leaf = Plain(Path.GetFileName(folder));
                if (leaf != "" && (leaf == name || leaf == product && Plain(folder).Contains(publisher))) return folder;
            }
            return null;
        }

        static string Plain(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", ""); }
    }

    /// <summary>Finds an app's own icon on this PC. Nothing is downloaded. Command-line tools without one
    /// get a small terminal picture, and anything else shows its first letter.</summary>
    static class Icons {
        const int Size = 64; // 32 on screen, sharp up to 200% scaling

        public static ImageSource Find(AppItem a) {
            try { return FromFile(Installed.IconPath(a)) ?? FromStoreApp(a.Folder) ?? FromFolder(a, true) ?? FromStartMenu(a.Name) ?? FromFolder(a, false) ?? (IsTool(a.Folder) ? Terminal(a.Id) : null); }
            catch (Exception) { return null; } // an icon is never worth an error
        }

        static ImageSource FromFile(string value) {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var m = Regex.Match(Environment.ExpandEnvironmentVariables(value), "^\\s*\"?(?<path>.+?)\"?\\s*(,\\s*(?<index>-?\\d+))?\\s*$");
            var path = m.Groups["path"].Value; int index;
            int.TryParse(m.Groups["index"].Value, out index);
            // Only local files: opening a network path could send the user's sign-in to someone else's server
            if (path.StartsWith(@"\\") || !Path.IsPathRooted(path) || !File.Exists(path)) return null;
            var handles = new IntPtr[1];
            if (Native.PrivateExtractIconsW(path, index, Size, Size, handles, new uint[1], 1, 0) == 0 || handles[0] == IntPtr.Zero) return null;
            try { return Ready(Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())); }
            finally { Native.DestroyIcon(handles[0]); }
        }

        static ImageSource FromStoreApp(string folder) {
            var manifest = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "AppxManifest.xml");
            if (manifest == null || !File.Exists(manifest)) return null;
            var visual = XDocument.Load(manifest).Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
            var logo = visual == null ? null : (string)visual.Attribute("Square44x44Logo");
            if (logo == null) return null;
            var full = Path.Combine(folder, logo);
            var name = Path.GetFileNameWithoutExtension(full);
            // Logos come in many sizes, such as Logo.targetsize-64.png and Logo.scale-200.png
            var best = Directory.GetFiles(Path.GetDirectoryName(full), name + "*.png").Where(f => !f.Contains("contrast"))
                .OrderByDescending(f => f.Contains("targetsize-64") ? 3 : f.Contains("scale-200") ? 2 : f.Contains("targetsize-48") ? 1 : 0).FirstOrDefault();
            if (best == null) return null;
            var image = new BitmapImage();
            image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = Size; image.UriSource = new Uri(best); image.EndInit();
            return Ready(image);
        }

        /// <param name="named">Only look at programs named after the app.</param>
        static ImageSource FromFolder(AppItem a, bool named) {
            var root = OpenApps.OwnFolder(a.Folder);
            if (root == null || !Directory.Exists(root)) return null;
            var key = Letters(a.Name).Split(' ')[0];
            return Directory.GetFiles(root, "*.exe").Where(f => named ? key.Length > 2 && Letters(Path.GetFileName(f)).Contains(key) : !Regex.IsMatch(Path.GetFileName(f), "^(unins|setup|update|crash)", RegexOptions.IgnoreCase))
                .OrderBy(f => f.Length).Select(FromFile).FirstOrDefault(i => i != null);
        }

        // ---------- command-line tools ----------

        static bool IsTool(string folder) {
            var root = OpenApps.OwnFolder(folder);
            return root != null && Directory.Exists(root) && Directory.GetFiles(root, "*.exe").Concat(Directory.GetDirectories(root).SelectMany(d => Directory.GetFiles(d, "*.exe"))).Any(IsConsole);
        }

        /// <summary>Reads the program's header, which says whether it runs in a terminal (3) or a window (2).</summary>
        public static bool IsConsole(string exe) {
            using (var r = new BinaryReader(new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) {
                if (r.BaseStream.Length < 0x40 || r.ReadUInt16() != 0x5A4D) return false;
                r.BaseStream.Position = 0x3C; long subsystem = r.ReadUInt32() + 92L;
                if (subsystem + 2 > r.BaseStream.Length) return false;
                r.BaseStream.Position = subsystem;
                return r.ReadUInt16() == 3;
            }
        }

        static readonly uint[] Tiles = { 0x6B5B95, 0x4A5560, 0xB4560F, 0x1B7A6B, 0x7A4EA3, 0x1F6FC0, 0xB0412E, 0x5B5FB0 };

        /// <summary>A prompt on a coloured tile. The colour comes from the id, so an app always looks the same.</summary>
        public static ImageSource Terminal(string id) {
            uint hash = 2166136261;
            foreach (var c in id.ToLowerInvariant()) hash = unchecked((hash ^ c) * 16777619);
            uint rgb = Tiles[(hash >> 8) % Tiles.Length];
            var pen = new Pen(Brushes.White, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var picture = new DrawingGroup();
            picture.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)), null, new RectangleGeometry(new Rect(0, 0, 32, 32), 8, 8)));
            picture.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M9.5,11 L14.5,16 9.5,21 M17,21 L23,21")));
            var image = new DrawingImage(picture); image.Freeze(); return image;
        }

        static ImageSource FromStartMenu(string name) {
            var want = Letters(name);
            foreach (var place in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }) {
                var root = Environment.GetFolderPath(place);
                if (!Directory.Exists(root)) continue;
                foreach (var link in Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories)) {
                    if (Letters(Path.GetFileNameWithoutExtension(link)) != want) continue;
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic shortcut = shell.CreateShortcut(link);
                    var icon = FromFile((string)shortcut.IconLocation) ?? FromFile((string)shortcut.TargetPath);
                    if (icon != null) return icon;
                }
            }
            return null;
        }

        static string Letters(string s) { return Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}]+", " ").Trim(); }
        static ImageSource Ready(BitmapSource s) { s.Freeze(); return s; }
    }
}
