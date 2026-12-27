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
