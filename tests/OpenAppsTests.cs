using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;

namespace Sorted.Tests {
    static class OpenAppsTests {
        static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

        public static void AnAppsOwnFolderCounts() {
            Check.Equal(@"C:\Apps\Foo\", OpenApps.OwnFolder(@"C:\Apps\Foo"));
            Check.Equal(@"C:\Apps\Foo\", OpenApps.OwnFolder(@"C:\Apps\Foo\"));
            Check.Equal(@"C:\Apps\Foo\", OpenApps.OwnFolder(" \"C:\\Apps\\Foo\\\" "));
            Check.Equal(@"C:\Apps\Foo\", OpenApps.OwnFolder("C:/Apps/Bar/../Foo"));
            var inside = Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), "WinRAR");
            Check.Equal(inside + "\\", OpenApps.OwnFolder(inside));
        }

        public static void SharedFoldersDoNot() {
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
                Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }) {
                No(Folder(f));
                No(Folder(f).ToUpperInvariant() + "\\");
            }
            No(Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        }

        public static void DriveRootsDoNot() { foreach (var f in new[] { @"C:\", "C:", "C:/", @"D:\", @"\" }) No(f); }

        public static void NetworkPathsDoNot() { foreach (var f in new[] { @"\\server\share\App", "//server/share/App", @"\\?\C:\Apps\Foo" }) No(f); }

        public static void EmptyAndBrokenValuesDoNot() { foreach (var f in new[] { null, "", "  ", "\"\"", "C:\\Apps\\Fo|o", "C:\\Apps\\<Foo>" }) No(f); }

        /// <summary>Otherwise they would point into whatever folder Sorted was started from.</summary>
        public static void RelativePathsDoNot() { foreach (var f in new[] { "Foo", @"Foo\Bar", @".\Foo", @"..\Foo", "C:Foo", @"\Foo" }) No(f); }

        public static void WaitsUntilOneStaysClosed() {
            var a = new AppItem { Name = "a", Folder = @"C:\Apps\A" }; var c = new AppItem { Name = "c", Folder = @"C:\Apps\C" }; var apps = new List<AppItem> { a, c };
            var looks = new Queue<string>(new[] { "ac", "a", "ac", "c", "c", "" }); int n = 0; // c goes away once and comes right back, as some apps do
            Func<List<string>> running = () => { n++; return looks.Dequeue().Select(x => @"C:\Apps\" + char.ToUpper(x) + @"\x.exe").ToList(); };
            using (var enough = new System.Threading.ManualResetEvent(false)) {
                Check.Equal(a, OpenApps.WaitForClose(apps, enough, running, 1, TimeSpan.FromMinutes(1))); Check.Equal(5, n, "looks");
                Check.Equal(null, OpenApps.WaitForClose(apps, enough, () => new List<string> { @"C:\Apps\A\x.exe", @"C:\Apps\C\x.exe" }, 1, TimeSpan.FromMilliseconds(40)), "not for ever");
                enough.Set(); Check.Equal(null, OpenApps.WaitForClose(apps, enough, () => { throw new Exception("nobody should look any more"); }, 60000, TimeSpan.FromHours(1)));
            }
        }

        static void No(string folder) { Check.Equal(null, OpenApps.OwnFolder(folder), "'" + folder + "'"); }

        public static void OnlyProgramsInsideTheFolderCount() {
            var running = new List<string> { @"C:\Apps\FooBar\foobar.exe", @"C:\Apps\Foo.exe" };
            Check.True(!OpenApps.IsOpen(@"C:\Apps\Foo", running), "a sibling folder with a longer name is a different app");
            running.Add(@"c:\apps\foo\bin\foo.exe");
            Check.True(OpenApps.IsOpen(@"C:\Apps\Foo", running), "a program deeper inside counts, in any case");
            Check.True(!OpenApps.IsOpen("", running), "no folder means we can't tell");
        }
    }
}
