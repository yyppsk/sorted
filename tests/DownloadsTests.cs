using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace Sorted.Tests {
    static class DownloadsTests {
        public static void FollowsADownload() {
            Download d = null; var time = TimeSpan.Zero; var w = new DownloadWatch(() => d == null ? null : new List<Download> { d }, () => time);
            Action<string, double, string, long, long> at = (what, minutes, id, got, size) => {
                time = TimeSpan.FromMinutes(minutes); d = size < 0 ? null : new Download { Id = id, Got = got, Size = size, Busy = true }; w.Look();
                Check.Equal(what, w.State.Percent + (w.Hopeless ? " hopeless" : w.State.Stalled ? " stalled" : ""), "after " + minutes + " min");
            };
            at("-1", 0, "", 0, -1);        // nothing yet
            at("-1", 1, "a", 0, 0);       // its size isn't known
            at("-1 stalled", 2, "a", 0, 1000);  // Windows counts whole pieces, so this can mean anything
            at("72", 3, "a", 720, 1000);
            at("72", 3.4, "a", 720, 1000);
            at("72 stalled", 3.5, "a", 720, 1000);
            at("72 stalled", 12.9, "a", 720, 1000);
            at("73", 12.95, "a", 730, 1000); // some servers do go on
            at("73 hopeless", 22.95, "a", 730, 1000);
            at("73", 23, "b", 730, 1000);  // another file starts afresh
            at("-1", 40, "b", 1000, 1000); // all in: from here on it's the installer's time
            at("-1", 60, "", 0, -1);
        }

        public static void CountsOnlyWhatThisAppDownloaded() {
            var rows = new List<Download> { new Download { Id = "earlier", Got = 500, Size = 500 } }; var time = TimeSpan.Zero; var w = new DownloadWatch(() => rows, () => time);
            Action<double, long, long> after = (seconds, bytes, speed) => { time = TimeSpan.FromSeconds(seconds); w.Look(); Check.Equal(bytes + "/" + speed, w.State.Bytes + "/" + w.State.Speed, "after " + seconds + " s"); };
            after(0, 0, -1);
            var a = new Download { Id = "a", Got = 0, Size = 4000, Busy = true }; rows.Add(a);
            after(2, 0, -1); a.Got = 1000; after(4, 1000, 250); a.Got = 3000; after(12, 3000, 250);
            a.Got = 4000; a.Busy = false; after(13, 4000, -1);
            rows.Add(new Download { Id = "quick", Got = 70, Size = 70 }); after(14, 4070, -1); // too quick to be seen at work
            rows[0] = new Download { Id = "earlier", Got = 100, Size = 500, Busy = true }; after(15, 4170, 100); // tried again, from nothing
            rows.Clear(); after(400, 4170, -1); // Windows forgets them after a while
        }

        /// <summary>What a real 6 MB download over a slow line looks like: the list stays at nothing until all is in.</summary>
        public static void SmallFilesMoveToo() {
            const long kb = 1024; var rows = new List<Download>(); var time = TimeSpan.Zero; long flow = 900 * kb; var w = new DownloadWatch(() => rows.ToList(), () => time, () => flow);
            Action<double, string> after = (seconds, what) => { time = TimeSpan.FromSeconds(seconds); w.Look(); var s = w.State; Check.Equal(what, (s.Done ? "done" : s.Connecting ? "connecting" : s.Percent + "%, " + s.Speed / kb + " KB/s") + (w.Hopeless ? ", hopeless" : s.Stalled ? ", stalled" : ""), "after " + seconds + " s"); };
            after(0, "-1%, 0 KB/s");
            var d = new Download { Id = "a", Size = 6000 * kb, Busy = true }; rows.Add(d);
            after(1, "connecting"); flow += 12 * kb; after(20, "connecting"); flow += 2 * kb; after(32, "connecting, stalled");
            flow += 600 * kb; after(33, "10%, 600 KB/s"); flow += 600 * kb; after(34, "20%, 600 KB/s"); flow += 600 * kb; after(35, "30%, 600 KB/s");
            // Windows starts an update of its own: from here the traffic proves nothing, but nobody may call it stalled either
            var other = new Download { Id = "windows", Size = 90000 * kb, Busy = true, Other = true }; rows.Add(other); flow += 9000 * kb; after(36, "30%, 450 KB/s"); flow += 9000 * kb; after(70, "30%, 0 KB/s");
            rows.Remove(other); flow += 9000 * kb; after(71, "99%, 4140 KB/s"); // never "all in" before Windows says so
            d.Got = d.Size; d.Busy = false; after(72, "done"); Check.Equal(6000 * kb, w.State.Bytes);
        }

        public static void ASlowLineIsNotHopeless() {
            var time = TimeSpan.Zero; long flow = 0; var rows = new List<Download>(); var w = new DownloadWatch(() => rows, () => time, () => flow); w.Look(); rows.Add(new Download { Id = "a", Size = 50 << 20, Busy = true });
            for (int i = 0; i < 400; i++) { w.Look(); Check.True(!w.Hopeless && !w.State.Stalled, "after " + time); time += TimeSpan.FromSeconds(5); flow += 5 * 4096; } // 4 KB/s, and not one piece complete
            time += TimeSpan.FromSeconds(31); w.Look(); w.Look(); Check.True(!w.State.Stalled, "that last bit still came in"); time += TimeSpan.FromMinutes(11); w.Look(); Check.True(w.Hopeless, "now it stopped");
        }

        /// <summary>These run Windows' own ping, as a program that would take far too long.</summary>
        public static void GivesUpOnAHopelessDownload() {
            var time = Stopwatch.StartNew();
            var o = Winget.Follow(Program("ping.exe", "-n 60 127.0.0.1"), null, Hopeless(), 50);
            Check.Equal(Winget.Stalled, o.ExitCode); Check.True(time.Elapsed.TotalSeconds < 20, "it should have stopped at once");
        }

        public static void NeverStopsWhileAnInstallerRuns() {
            var o = Winget.Follow(Program("cmd.exe", "/d /c ping -n 6 127.0.0.1 & exit 7"), null, Hopeless(), 2000); // by then the inner program runs
            Check.True(o.ExitCode == 7 || o.ExitCode == Winget.Stalled, "exit code " + o.ExitCode);
            Check.True(o.Text.Split('\n').Length > 8, "the inner program should have finished: " + o.Text);
        }

        public static void LetsGoOfADownloadNobodyWantsAnyMore() {
            var time = Stopwatch.StartNew(); var row = new Download { Id = "a", Got = 1, Size = 2, Busy = true };
            // Asked before the download has even started
            Check.Equal(Winget.Skipped, Winget.Follow(Program("ping.exe", "-n 60 127.0.0.1"), null, Watch(() => time.Elapsed.TotalSeconds < 1 ? null : row), 60000, new ManualResetEvent(true)).ExitCode);
            Check.True(time.Elapsed.TotalSeconds > 1 && time.Elapsed.TotalSeconds < 20, "it should stop as soon as it can, not after " + time.Elapsed);
            Check.Equal(Outcome.Stopped, WingetText.FromExit(Winget.Skipped, "x").Outcome);
        }

        public static void SkippingGoesByWhatTheServiceSays() {
            var time = Stopwatch.StartNew(); int asked = 0; var busy = new Download { Id = "a", Got = 1, Size = 2, Busy = true };
            Check.Equal(Winget.Skipped, Winget.Follow(Program("ping.exe", "-n 60 127.0.0.1"), null, Watch(() => null), 60000, new ManualResetEvent(true), () => ++asked > 3).ExitCode, "the list is behind");
            Check.True(time.Elapsed.TotalSeconds < 15, "it took " + time.Elapsed);
            Check.Equal(0, Winget.Follow(Program("ping.exe", "-n 3 127.0.0.1"), null, Watch(() => busy), 50, new ManualResetEvent(true), () => false).ExitCode, "another app's download");
            Check.Equal(Winget.Skipped, Winget.Follow(Program("ping.exe", "-n 60 127.0.0.1"), null, Watch(() => busy), 50, new ManualResetEvent(true), () => null).ExitCode, "no answer");
            Check.Equal((bool?)false, Downloads.Underway("No.Such.App"));
        }

        public static void SkippingNeverStopsAnInstaller() {
            var done = new Download { Id = "a", Got = 2, Size = 2 };
            Check.Equal(0, Winget.Follow(Program("ping.exe", "-n 3 127.0.0.1"), null, Watch(() => done), 50, new ManualResetEvent(true)).ExitCode, "all is in");
            var time = Stopwatch.StartNew(); // by then the inner program runs
            var o = Winget.Follow(Program("cmd.exe", "/d /c ping -n 6 127.0.0.1 & exit 7"), null, Watch(() => time.Elapsed.TotalSeconds < 2 ? null : new Download { Id = "a", Got = 1, Size = 2, Busy = true }), 50, new ManualResetEvent(true));
            Check.True(o.Text.Split('\n').Length > 8, "the inner program should have finished: " + o.Text);
        }

        /// <summary>Windows needs a moment to forget a download that was dropped. The next app must not wait for it.</summary>
        public static void WhatAnotherAppLeftBehindIsIgnored() {
            var left = new Download { Id = "left", Got = 10, Size = 100, Busy = true }; var rows = new List<Download> { left }; var time = TimeSpan.Zero; var w = new DownloadWatch(() => rows.ToList(), () => time);
            Action<int, bool> after = (percent, started) => { time += TimeSpan.FromSeconds(1); w.Look(); Check.Equal(percent + " " + started, w.State.Percent + " " + w.State.Started, "after " + time); };
            after(-1, false); rows.Add(new Download { Id = "a", Got = 30, Size = 100, Busy = true }); after(30, true); left.Got = 20; after(30, true); left.Busy = false; after(30, true);
            rows.RemoveAt(1); after(-1, false); left.Busy = true; left.Got = 40; after(20, true); // tried again
        }

        /// <summary>What Windows really said when a 24 MB download was skipped and then tried again.</summary>
        public static void ASecondTryCountsFromNothing() {
            var d = new Download { Id = "a", Got = 20, Size = 24 }; var w = new DownloadWatch(() => new List<Download> { d }); w.Look(); Check.Equal(false, w.State.Started, "the first try is over");
            Action<bool, long, string> after = (busy, got, what) => { d = new Download { Id = "a", Got = got, Size = 24, Busy = busy }; w.Look(); Check.Equal(what, w.State.Percent + (w.State.Started ? " going" : "") + (w.State.Done ? " done" : ""), "at " + got); };
            after(true, 20, "-1 going"); after(true, 26, "25 going"); after(true, 38, "75 going"); after(false, 44, "-1 done"); Check.Equal(24L, w.State.Bytes);
        }

        public static void OnlyThatAppsDownloadIsDropped() {
            const string temp = @"C:\Users\me\AppData\Local\Temp\WinGet\";
            Check.True(Downloads.IsFor(temp + @"Some.App.1.2.3\abc", "Some.App"), "its own"); Check.True(Downloads.IsFor(temp + @"some.app.1.2.3\abc", "Some.App"), "in any case"); Check.True(Downloads.IsFor(@"C:\Windows\SystemTemp\WinGet\defaultState\Some.App.1.2.3\abc", "Some.App"), "the system account's");
            foreach (var other in new[] { null, "", temp + @"Some.App2.1.0\abc", temp + @"Other.Some.App.1\abc", @"C:\Windows\SoftwareDistribution\Some.App.1\x" }) Check.Equal(false, Downloads.IsFor(other, "Some.App"), other);
            Check.Equal(0, Downloads.Drop("No.Such.App"), "nothing to drop");
        }

        static DownloadWatch Watch(Func<Download> row) {
            bool first = true; // what's there at the first look belongs to someone else
            return new DownloadWatch(() => { var d = first ? null : row(); first = false; return d == null ? new List<Download>() : new List<Download> { d }; });
        }

        public static void AskingWindowsIsHarmless() { Downloads.All(); Downloads.Traffic(); }

        static DownloadWatch Hopeless() {
            int hours = 0; return new DownloadWatch(() => hours == 0 ? new List<Download>() : new List<Download> { new Download { Id = "a", Got = 1, Size = 2, Busy = true } }, () => TimeSpan.FromHours(hours++));
        }
        static ProcessStartInfo Program(string name, string arguments) {
            return new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, name), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.ASCII };
        }
    }
}
