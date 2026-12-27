using System;
using System.IO;
using System.Linq;

namespace Sorted.Tests {
    static class StoreTests {
        static void InFolder(Action<string> test) {
            var folder = Path.Combine(Path.GetTempPath(), "Sorted.Tests." + Guid.NewGuid().ToString("N"));
            try { test(folder); } finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        public static void EverythingComesBack() {
            InFolder(folder => {
                var s = Store.Load(folder); Check.Equal(false, Directory.Exists(folder), "only looking must not write anything");
                s.Theme = "dark"; s.Animations = s.Sounds = s.CheckOnOpen = s.TickRoutine = s.TellNew = false; s.CheckDaily = true; s.HiddenVersion = "0.2.0"; s.Downloaded = 5000000000;
                s.Skips.Add(new SkippedApp { Id = "A.B", Name = "A & <B>", Version = "1.2" }); s.Skips.Add(new SkippedApp { Id = "C", Name = "C\u0001" });
                var when = new DateTime(2026, 12, 27, 14, 32, 5, DateTimeKind.Local);
                s.Runs.Add(new PastRun { When = when, Apps = { new PastApp { Id = "A.B", Name = "\u65E5\u672C", From = "1", To = "2", Ok = true }, new PastApp { Id = "C", Name = "C", Note = "Download failed" } } });
                Check.True(s.Save() && s.Save(), "saving twice should work");

                var t = Store.Load(folder);
                Check.Equal("True,dark,False,False,False,False,False,0.2.0", string.Join(",", t.CheckDaily, t.Theme, t.Animations, t.Sounds, t.CheckOnOpen, t.TickRoutine, t.TellNew, t.HiddenVersion));
                Check.Equal("A & <B>/1.2,C/", string.Join(",", t.Skips.Select(k => k.Name + "/" + k.Version)));
                Check.Equal(5000000000, t.Downloaded); Check.Equal(when, t.Runs[0].When); Check.Equal("\u65E5\u672C", t.Runs[0].Apps[0].Name); Check.True(t.Runs[0].Apps[0].Ok && !t.Runs[0].Apps[1].Ok, "what worked"); Check.Equal("Download failed", t.Runs[0].Apps[1].Note);
            });
        }

        public static void DamagedFilesAreKeptAside() {
            InFolder(folder => {
                Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "sorted.xml"), "<sorted><run when=\"nonsense\"");
                var s = Store.Load(folder); Check.Equal("auto", s.Theme); Check.True(s.Save(), "should start afresh");
                Check.True(File.ReadAllText(Path.Combine(folder, "sorted.damaged.xml")).Contains("nonsense"), "the old file should still be there");
            });
        }

        public static void HistoryDoesNotGrowForEver() {
            var s = new Store(); for (int i = 0; i < 150; i++) s.Runs.Add(new PastRun { When = DateTime.Now.AddDays(-i) });
            s.Save(); Check.Equal(100, s.Runs.Count); Check.Equal(DateTime.Today, s.Runs[0].When.Date);
        }

        public static void IconsComeBackAndStayInTheirFolder() {
            InFolder(folder => {
                var s = Store.Load(folder); s.KeepIcon("age.age", Icons.Terminal("age.age")); s.KeepIcon(@"..\outside", Icons.Terminal("x"));
                Check.Equal(1, Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories).Length); Check.Equal(false, File.Exists(Path.Combine(folder, "outside.png")));
                var t = Store.Load(folder); Check.True(((System.Windows.Media.Imaging.BitmapSource)t.Icon("age.age")).PixelWidth == 64, "the icon should be back"); Check.True(t.Icon("nobody") == null, "no icon for others");
            });
        }

        public static void ASaveThatFailsSaysSo() {
            InFolder(folder => {
                File.WriteAllText(folder, "a file where the folder should be");
                try {
                    var s = new Session(new FakeEngine(), a => a(), a => a(), Store.Load(folder)); s.Theme = "dark";
                    Check.True(s.ToastUp && s.ToastText.StartsWith("Couldn\u2019t save that"), "the user should know");
                } finally { File.Delete(folder); }
            });
        }
    }
}
