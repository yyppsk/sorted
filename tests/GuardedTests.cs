using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Sorted.Tests {
    static class GuardedTests {
        static readonly string Mine = Path.Combine(Path.GetTempPath(), "sorted guarded " + Guid.NewGuid().ToString("N") + ".exe");

        public static void WindowsItselfIsGuarded() {
            var system = Environment.SystemDirectory;
            Check.True(Guarded.Path(Path.Combine(system, "notepad.exe")), "a program"); Check.True(Guarded.Path(system + "\\"), "a folder");
        }

        public static void MyOwnFilesAreNot() {
            File.WriteAllText(Mine, "");
            try { Check.Equal(false, Guarded.Path(Mine), "file"); Check.Equal(false, Guarded.Path(Path.GetTempPath()), "folder"); Check.Equal(false, Guarded.Command("\"" + Mine + "\" /S"), "command"); }
            finally { File.Delete(Mine); }
        }

        public static void WhenInDoubtItSaysNo() {
            foreach (var path in new[] { "", "notepad.exe", @"\\server\share\x.exe", @"\\?\C:\Windows\notepad.exe", @"C:relative.exe", @"C:\no such folder\x.exe" }) Check.Equal(false, Guarded.Path(path), path);
            foreach (var command in new[] { "", "uninstall.exe /S", "msiexec-not.exe /X", @"C:\Tools\msiexec.exe /X{1}", "cmd /c x", "rundll32 x.dll,Run" }) Check.Equal(false, Guarded.Command(command), command);
            Check.Equal(false, Guarded.App(new List<string>()), "no names"); Check.Equal(false, Guarded.App(new List<string> { "No such app " + Guid.NewGuid() }), "unknown name");
            Check.Equal(false, Guarded.App(new AppItem()), "no entry");
        }

        public static void CommandsAreReadTheWayWindowsDoes() {
            const string app = @"C:\Program Files\Some App\uninstall.exe";
            foreach (var command in new[] { "\"" + app + "\" /S", app + " /S", app, "\"" + app + "\"" }) Check.Equal(app, Guarded.Program(command), command);
            foreach (var command in new[] { "MsiExec.exe /X{0}", "msiexec /I{0}", "MsiExec.exe /X {0} /qn" }) { Check.Equal("", Guarded.Program(command), command); Check.Equal(true, Guarded.Command(command), command); }
        }

        /// <summary>Windows' own programs can't be changed, but some of them only start another one.</summary>
        public static void ASecondProgramIsNeverMissed() {
            var system = Environment.SystemDirectory;
            foreach (var command in new[] { "\"" + system + "\\rundll32.exe\" D:\\Tool\\un.dll,Uninstall", system + "\\cmd.exe /c D:\\Tool\\un.bat", system + "\\cmd.exe /c un.bat", "msiexec /x D:\\Tool\\x.msi", "msiexec /X{0} TRANSFORMS=\\\\server\\x.mst",
                "\"C:\\Program Files\\App\\run.exe\" \"D:\\Tool\\un.exe\"", "\"C:\\Program Files\\App\\run.exe\" \\\\server\\un.exe" }) { Check.Equal(null, Guarded.Program(command), command); Check.Equal(false, Guarded.Command(command), command); }
        }

        public static void NamesThatWingetCutOffStillMatch() {
            Check.True(Guarded.Same("GitHub CLI", "github cli"), "case"); Check.True(Guarded.Same("Microsoft Visual  C++ 2015-2022", "Microsoft Visual C++ 20\u2026"), "cut off");
            Check.True(!Guarded.Same("PuTTY release 0.81", "PuTTY"), "part of a name"); Check.True(!Guarded.Same("Anything", "\u2026"), "nothing left");
        }

        /// <summary>Other programs can add words when they start the quiet helper. None of them may open the window or start a download.</summary>
        public static void WrongWordsNeverOpenTheWindow() {
            var program = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(GuardedTests).Assembly.Location)), "Sorted.exe");
            foreach (var words in new[] { "--quiet-helper S-1-5-21-1-2-3-1001", "--quiet-helper S-1-5-21-1-2-3-1001 x --updated", "--quiet-helper S-1-5-21-1-2-3-1001 x", "--helper", "--helper a b", "--allow-helper", "--allow-helper S-1-1-0", "--revoke-helper", "--revoke-helper me" })
                using (var p = Process.Start(new ProcessStartInfo(program, words) { UseShellExecute = false })) {
                    if (!p.WaitForExit(15000)) { p.Kill(); throw new Exception("still running: " + words); }
                    Check.Equal(2, p.ExitCode, words);
                }
        }
    }
}
