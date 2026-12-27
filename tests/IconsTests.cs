using System;
using System.IO;
using System.Windows.Media;

namespace Sorted.Tests {
    static class IconsTests {
        static string Find(string id, string name, params string[] path) { return Installed.FolderOnPath(new AppItem { Id = id, Name = name }, path); }

        public static void ToolsAreFoundThroughPath() {
            Check.Equal(@"C:\Program Files\GitHub CLI", Find("GitHub.cli", "GitHub CLI", @"C:\Windows", @"C:\Program Files\GitHub CLI\"));
            Check.Equal(@"C:\Tools\Oracle\oci_cli", Find("Oracle.OCI-CLI", "Oracle Cloud Infrastructure CLI", @"C:\Tools\Oracle\oci_cli"));
            Check.Equal(@"C:\Apps\Python\Launcher", Find("Python.Launcher", "Python Launcher", @"C:\Apps\Python\Launcher"));
            Check.Equal(@"C:\Apps\Foo", Find("Some.Foo", "Foo", @"C:\Apps\Foo\bin"));
        }

        public static void SimilarFoldersOnPathAreNotMistakenForTheApp() {
            Check.Equal(null, Find("Python.Launcher", "Python Launcher", @"C:\Games\Launcher"), "another publisher");
            Check.Equal(null, Find("Python.Python.3.13", "Python 3.13", @"C:\Apps\Python312"), "another version");
            Check.Equal(null, Find("Some.App", "App", "", "App", @"\\server\App", @"C:\Program Files", @"C:\bin", null), "shared, network and broken entries");
        }

        public static void TerminalProgramsAreRecognised() {
            var system = Environment.SystemDirectory;
            Check.True(Icons.IsConsole(Path.Combine(system, "cmd.exe")), "cmd runs in a terminal");
            Check.True(!Icons.IsConsole(typeof(IconsTests).Assembly.Location.Replace(@"\tests\", @"\")), "Sorted has a window");
            Check.True(!Icons.IsConsole(Path.Combine(system, "drivers", "etc", "hosts")), "not a program");
        }

        public static void ATilesColourStaysTheSame() { Check.Equal(Colour("GitHub.cli"), Colour("github.CLI")); }
        static Color Colour(string id) { return ((SolidColorBrush)((GeometryDrawing)((DrawingGroup)((DrawingImage)Icons.Terminal(id)).Drawing).Children[0]).Brush).Color; }
    }
}
