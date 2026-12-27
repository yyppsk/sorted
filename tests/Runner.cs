using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Sorted.Tests {
    /// <summary>
    /// Runs every public static method in every class whose name ends in "Tests", in a few processes side by side.
    /// Give part of a name to run only those tests.
    /// </summary>
    static class Runner {
        [STAThread]
        static int Main(string[] args) {
            if (args.Length == 0) return Split(Math.Max(1, Math.Min(4, Environment.ProcessorCount)));
            int failed = 0, passed = 0, part = 0, parts = 1; var time = Stopwatch.StartNew();
            var split = args[0].Split('/'); if (split.Length == 2) { part = int.Parse(split[0]); parts = int.Parse(split[1]); }
            var tests = typeof(Runner).Assembly.GetTypes().Where(t => t.Name.EndsWith("Tests")).OrderBy(t => t.Name)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(m => m.GetParameters().Length == 0 && (parts > 1 || split.Length == 2 || (m.DeclaringType.Name + "." + m.Name).Contains(args[0])))
                .Where((m, i) => i % parts == part);
            foreach (var test in tests) {
                try { test.Invoke(null, null); passed++; }
                catch (TargetInvocationException e) { failed++; Console.WriteLine("FAIL " + test.DeclaringType.Name + "." + test.Name + "\n     " + e.InnerException.Message); }
            }
            Console.WriteLine(passed + " passed, " + failed + " failed, " + time.ElapsedMilliseconds + " ms");
            return failed == 0 && passed > 0 ? 0 : 1;
        }

        static int Split(int parts) {
            var all = Enumerable.Range(0, parts).Select(i => Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, i + "/" + parts) { UseShellExecute = false })).ToList();
            foreach (var p in all) p.WaitForExit();
            return all.All(p => p.ExitCode == 0) ? 0 : 1;
        }
    }

    static class Check {
        public static void Equal<T>(T expected, T actual, string what = "") {
            if (!Equals(expected, actual)) throw new Exception((what == "" ? "" : what + ": ") + "expected [" + expected + "] but got [" + actual + "]");
        }
        public static void True(bool value, string what) { if (!value) throw new Exception(what); }
    }
}
