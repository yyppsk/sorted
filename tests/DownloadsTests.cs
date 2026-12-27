using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace Sorted.Tests {
    static class DownloadsTests {
        public static void FollowsADownload() {
            Download d = null; var time = TimeSpan.Zero; var w = new DownloadWatch(() => d == null ? null : new List<Download> { d }, () => time);
            Action<string, double, string, long, long> at = (what, minutes, id, got, size) => {
                time = TimeSpan.FromMinutes(minutes); d = size < 0 ? null : new Download { Id = id, Got = got, Size = size, Busy = true }; w.Look();
                Check.Equal(what, w.State.Percent + (w.Hopeless ? " hopeless" : w.State.Stalled ? " stalled" : ""), "after " + minutes + " min");
            };
            at("-1", 0, "", 0, -1);        // nothing yet
            at("-1", 1, "a", 0, 0);        // its size isn't known
            at("0", 2, "a", 0, 1000);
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
            after(2, 0, 0); a.Got = 1000; after(4, 1000, 250); a.Got = 3000; after(12, 3000, 250);
            a.Got = 4000; a.Busy = false; after(13, 4000, -1);
            rows.Add(new Download { Id = "quick", Got = 70, Size = 70 }); after(14, 4070, -1); // too quick to be seen at work
            rows[0] = new Download { Id = "earlier", Got = 100, Size = 500, Busy = true }; after(15, 4170, (4170 - 3000) / 3); // tried again, from nothing
            rows.Clear(); after(400, 4170, -1); // Windows forgets them after a while
        }

        /// <summary>These run Windows' own ping, as a program that would take far too long.</summary>
        public static void GivesUpOnAHopelessDownload() {
            var time = Stopwatch.StartNew();
            var o = Winget.Follow(Program("ping.exe", "-n 60 127.0.0.1"), null, Hopeless(), 50);
            Check.Equal(Winget.Stalled, o.ExitCode); Check.True(time.Elapsed.TotalSeconds < 20, "it should have stopped at once");
        }

        public static void NeverStopsWhileAnInstallerRuns() {
            var o = Winget.Follow(Program("cmd.exe", "/d /c ping -n 4 127.0.0.1 & exit 7"), null, Hopeless(), 50);
            Check.True(o.ExitCode == 7 || o.ExitCode == Winget.Stalled, "exit code " + o.ExitCode);
            Check.True(o.Text.Split('\n').Length > 6, "the inner program should have finished: " + o.Text);
        }

        public static void AskingWindowsIsHarmless() { Downloads.All(); }

        static DownloadWatch Hopeless() {
            int hours = 0; return new DownloadWatch(() => new List<Download> { new Download { Id = "a", Got = 1, Size = 2, Busy = true } }, () => TimeSpan.FromHours(hours++));
        }
        static ProcessStartInfo Program(string name, string arguments) {
            return new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, name), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.ASCII };
        }
    }
}
