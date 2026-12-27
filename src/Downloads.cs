using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;

namespace Sorted {
    /// <summary>A file that Windows downloads, or just did, for winget.</summary>
    public class Download { public string Id = ""; public long Got, Size; public bool Busy; }

    /// <summary>
    /// winget leaves downloads to Windows' own download service (Delivery Optimization), which tells every program on the PC
    /// how far they are. What winget prints itself arrives late, in lumps.
    /// </summary>
    static class Downloads {
        /// <summary>Finished ones stay in the list for a few minutes. Null when Windows doesn't answer.</summary>
        public static List<Download> All() {
            try {
                using (var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeliveryOptimization", "SELECT FileId, FileSize, TotalBytesDownloaded, Status, PredefinedCallerApplication FROM MSFT_DeliveryOptimizationFile"))
                using (var rows = search.Get())
                    return rows.Cast<ManagementObject>().Where(r => (r["PredefinedCallerApplication"] as string) == "Windows Package Manager")
                        .Select(r => new Download { Id = r["FileId"] as string ?? "", Got = Convert.ToInt64(r["TotalBytesDownloaded"]), Size = Convert.ToInt64(r["FileSize"]), Busy = Convert.ToInt32(r["Status"]) == 0 }).ToList();
            } catch (Exception e) { Trace.WriteLine("downloads: " + e.Message); return null; } // only means that Sorted can't show how far it is
        }
    }

    /// <summary>What there is to say about one app's download at one moment.</summary>
    public class DownloadState {
        /// <summary>How far it is, from 0 to 100, or -1 when that isn't known.</summary>
        public int Percent = -1;
        /// <summary>Nothing has come in for a while.</summary>
        public bool Stalled;
        /// <summary>Bytes a second over the last moments, or -1 when nothing is being downloaded.</summary>
        public long Speed = -1;
        /// <summary>All that came in for this app so far.</summary>
        public long Bytes;
    }

    /// <summary>
    /// Follows one app's download. winget itself waits for ever when a server stops halfway, so somebody has to notice.
    /// </summary>
    public class DownloadWatch {
        /// <summary>Some servers do go on after minutes of silence, so this is long.</summary>
        public static readonly TimeSpan Patience = TimeSpan.FromMinutes(10);
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30), Recent = TimeSpan.FromSeconds(8);
        readonly Func<List<Download>> look; readonly Func<TimeSpan> now;
        Download last; TimeSpan moved;
        Dictionary<string, long> before; readonly Dictionary<string, long> came = new Dictionary<string, long>();
        readonly Queue<KeyValuePair<TimeSpan, long>> samples = new Queue<KeyValuePair<TimeSpan, long>>();

        public DownloadWatch(Func<List<Download>> look, Func<TimeSpan> now = null) {
            var time = Stopwatch.StartNew();
            this.look = look; this.now = now ?? (() => time.Elapsed);
            State = new DownloadState();
        }

        public DownloadState State { get; private set; }
        /// <summary>Nothing has come in for so long that it's better to go on with the next app.</summary>
        public bool Hopeless { get; private set; }

        public void Look() {
            var all = look() ?? new List<Download>(); var at = now();
            // What was there at the start belongs to an earlier app, unless it starts again
            if (before == null) before = all.Where(d => !d.Busy).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.Max(d => d.Got));
            foreach (var d in all) {
                long old; if (before.TryGetValue(d.Id, out old) && d.Got < old) before.Remove(d.Id);
                before.TryGetValue(d.Id, out old);
                long had; came.TryGetValue(d.Id, out had); came[d.Id] = Math.Max(had, d.Got - old);
            }
            var state = new DownloadState { Bytes = came.Values.Sum() };

            var busy = all.Where(d => d.Busy && d.Got < d.Size).ToList();
            samples.Enqueue(new KeyValuePair<TimeSpan, long>(at, state.Bytes));
            while (samples.Count > 2 && at - samples.Peek().Key > Recent) samples.Dequeue();
            if (busy.Count > 0) { var span = (at - samples.Peek().Key).TotalSeconds; state.Speed = span > 0 ? (long)((state.Bytes - samples.Peek().Value) / span) : 0; }

            // With two at once it isn't clear which one is meant
            var one = busy.Count == 1 ? busy[0] : null; Hopeless = false;
            if (one != null) {
                if (last == null || last.Id != one.Id || last.Got != one.Got) moved = at;
                state.Percent = (int)(100 * one.Got / one.Size); state.Stalled = at - moved >= Quiet; Hopeless = at - moved >= Patience;
            }
            last = one; State = state;
        }
    }
}
