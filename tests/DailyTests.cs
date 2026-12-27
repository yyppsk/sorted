using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Sorted.Tests {
    static class DailyTests {
        static AppItem App(string id, string to, Group group = Group.Routine) { return new AppItem { Id = id, Name = id, To = to, Group = group }; }

        public static void OnlyWhatSortedWouldUpdateCounts() {
            var items = new[] { App("a", "2"), App("b", "2", Group.Check), App("c", "2", Group.Unclear), App("d", "2"), App("e", "2"), App("f", "2") };
            var skips = new List<SkippedApp> { new SkippedApp { Id = "D" }, new SkippedApp { Id = "e", Version = "2" }, new SkippedApp { Id = "f", Version = "1" } };
            Check.Equal("a,b,f", string.Join(",", Daily.Waiting(items, skips).Select(a => a.Id)));
        }

        public static void EachVersionIsNewsOnce() {
            var waiting = new List<AppItem> { App("a", "2"), App("b", "3") };
            Check.Equal(2, Daily.Fresh(waiting, new string[0]).Count); Check.Equal(0, Daily.Fresh(waiting, new[] { "A 2", "b 3" }).Count);
            Check.Equal("b", Daily.Fresh(waiting, new[] { "a 2", "b 2" }).Single().Id, "a newer version is news again");
        }

        public static void TheWordsFitTheNumbers() {
            Check.Equal("1 update is ready", Daily.Head(1)); Check.Equal("5 updates are ready", Daily.Head(5));
            Func<int, int, string> text = (waiting, n) => Daily.Text(waiting, "Blender,Godot,Docker,age,WinRAR".Split(',').Take(n).ToList());
            Check.Equal("Blender", text(1, 1)); Check.Equal("Blender and Godot", text(2, 2)); Check.Equal("Blender, Godot and Docker", text(3, 3)); Check.Equal("Blender, Godot and 3 more", text(5, 5)); Check.Equal("New: Blender", text(5, 1));
        }

        public static void TheTaskIsModest() {
            var x = XDocument.Parse(Daily.Xml(@"C:\A & B\Sorted.exe", "S-1-5-21-1-2-3-1001", new DateTime(2027, 1, 2)));
            Func<string, string> get = name => x.Descendants().Single(e => e.Name.LocalName == name).Value;
            Check.Equal("\"C:\\A & B\\Sorted.exe\"", get("Command")); Check.Equal("--daily", get("Arguments")); Check.Equal("LeastPrivilege", get("RunLevel")); Check.Equal("InteractiveToken", get("LogonType"));
            Check.Equal("2027-01-02T10:00:00", get("StartBoundary")); Check.Equal("true", get("StartWhenAvailable")); Check.Equal("true", get("RunOnlyIfNetworkAvailable"));
        }

        public static void TheSwitchTellsWindows() {
            var asked = new List<bool>(); var s = new Session(new FakeEngine(), a => a(), a => a()) { SetDaily = asked.Add };
            Check.Equal(false, s.CheckDaily, "off unless asked for"); s.Open(); Check.Equal(0, asked.Count);
            s.CheckDaily = true; s.CheckDaily = true; s.Open(); s.CheckDaily = false; Check.Equal("True,True,False", string.Join(",", asked));
        }

        public static void WhenWindowsRefusesTheSwitchGoesBack() {
            var s = new Session(new FakeEngine(), a => a(), a => a()) { SetDaily = on => { throw new UnauthorizedAccessException(); } };
            s.CheckDaily = true; Check.Equal(false, s.CheckDaily); Check.True(s.ToastUp && s.ToastText.StartsWith("Couldn\u2019t set that up"), s.ToastText);
        }
    }
}
