using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace Sorted {
    /// <summary>A file that Windows downloads, or just did. <see cref="Other"/> means for another program than winget.</summary>
    public class Download { public string Id = ""; public long Got, Size; public bool Busy, Other; }

    /// <summary>
    /// winget leaves downloads to Windows' own download service (Delivery Optimization), which tells every program on the PC
    /// what it is working on. What winget prints itself arrives late, in lumps.
    /// </summary>
    static class Downloads {
        /// <summary>
        /// Finished ones stay in the list for a few minutes. Null when Windows doesn't answer. Asked again within about a
        /// second, Windows repeats its last answer, and goes on repeating it for as long as it's asked that often.
        /// </summary>
        public static List<Download> All() {
            try {
                return Ask(@"root\Microsoft\Windows\DeliveryOptimization", "SELECT FileId, FileSize, TotalBytesDownloaded, Status, PredefinedCallerApplication FROM MSFT_DeliveryOptimizationFile", r => new Download {
                    Id = r["FileId"] as string ?? "", Got = Convert.ToInt64(r["TotalBytesDownloaded"]), Size = Convert.ToInt64(r["FileSize"]),
                    Busy = Convert.ToInt32(r["Status"]) == 0, Other = (r["PredefinedCallerApplication"] as string) != "Windows Package Manager" });
            } catch (Exception e) { Trace.WriteLine("downloads: " + e.Message); return null; } // only means that Sorted can't show how far it is
        }

        /// <summary>
        /// All that went through the download service since it started, or -1 when Windows doesn't say. The list counts a piece
        /// of a file once it's complete, and a file under 10 MB comes in all pieces at once, so there it goes from nothing to
        /// everything. This moves with every byte.
        /// </summary>
        public static long Traffic() {
            try {
                for (int tries = 0; tries < 2; tries++) {
                    if (service == 0) service = Ask(@"root\cimv2", "SELECT ProcessId FROM Win32_Service WHERE Name='DoSvc'", r => Convert.ToInt32(r["ProcessId"])).FirstOrDefault();
                    if (service == 0) return -1; // it only runs when there's something to do
                    var found = Ask(@"root\cimv2", "SELECT IOOtherBytesPersec FROM Win32_PerfRawData_PerfProc_Process WHERE IDProcess=" + service, r => Convert.ToInt64(r["IOOtherBytesPersec"]));
                    if (found.Count == 1) return found[0];
                    service = 0;
                }
            } catch (Exception e) { Trace.WriteLine("traffic: " + e.Message); }
            return -1;
        }
        static volatile int service;

        // ---------- stopping one ----------

        /// <summary>
        /// Drops what winget was downloading for this app, and says how many files that were. Ending winget isn't enough:
        /// Windows goes on without it. Only the account that started a download may stop it.
        /// </summary>
        public static int Drop(string id) { int dropped = 0; Each(id, d => { d.Abort(); dropped++; }); return dropped; }

        /// <summary>Whether something for this app is on its way right now, or null when Windows doesn't say. This one may be asked as often as needed.</summary>
        public static bool? Underway(string id) { bool any = false; return Each(id, d => { Status s; d.GetStatus(out s); any |= s.State == 1; }) ? any : (bool?)null; }

        static bool Each(string id, Action<IDownload> what) {
            try {
                Guid c = new Guid("5b99fa76-721c-423c-adac-56d03c8a8007"), i = typeof(IManager).GUID; IManager manager; IEnumUnknown list;
                Marshal.ThrowExceptionForHR(CoCreateInstance(ref c, IntPtr.Zero, 4, ref i, out manager));
                Trust(manager, typeof(IManager)); manager.EnumDownloads(IntPtr.Zero, out list); Trust(list, typeof(IEnumUnknown));
                object one; uint n;
                while (list.Next(1, out one, out n) == 0 && n == 1) {
                    try {
                        var download = (IDownload)one; Trust(download, typeof(IDownload));
                        object path; download.GetProperty(4, out path);
                        if (!IsFor(path as string, id)) continue;
                        what(download);
                    } catch (Exception e) { Trace.WriteLine("drop: " + e.Message); } // finished in the meantime, or someone else's
                }
                return true;
            } catch (COMException e) {
                if (e.ErrorCode == unchecked((int)0x80D02005)) return true; // there are no downloads at all
                Trace.WriteLine("drop: " + e.Message); return false;
            } catch (Exception e) { Trace.WriteLine("drop: " + e.Message); return false; } // then it finishes in the background, which is only a waste
        }

        /// <summary>winget saves an app's installer in its temporary folder, under WinGet\id.version, or WinGet\defaultState\id.version for the system account.</summary>
        public static bool IsFor(string path, string id) {
            int at = path == null ? -1 : path.IndexOf(@"\WinGet\", StringComparison.OrdinalIgnoreCase);
            return at >= 0 && path.IndexOf(@"\" + id + ".", at + 7, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IManager manager);
        [DllImport("ole32.dll")] static extern int CoSetProxyBlanket(IntPtr proxy, uint authentication, uint authorization, IntPtr name, uint level, uint impersonation, IntPtr identity, uint capabilities);

        /// <summary>The service only acts for a caller it may impersonate.</summary>
        static void Trust(object o, Type type) {
            var p = Marshal.GetComInterfaceForObject(o, type);
            try { Marshal.ThrowExceptionForHR(CoSetProxyBlanket(p, 0xFFFFFFFF, 0xFFFFFFFF, IntPtr.Zero, 0, 3, IntPtr.Zero, 0x20)); } finally { Marshal.Release(p); }
        }

        // From Windows' deliveryoptimization.h. The order matters
        [ComImport, Guid("400E2D4A-1431-4C1A-A748-39CA472CFDB1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { void CreateDownload([MarshalAs(UnmanagedType.IUnknown)] out object download); void EnumDownloads(IntPtr category, out IEnumUnknown list); }
        [ComImport, Guid("00000100-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumUnknown { [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.IUnknown)] out object one, out uint fetched); }
        [ComImport, Guid("FBBD7FC0-C147-4727-A38D-827EF071EE77"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDownload { void Start(IntPtr ranges); void Pause(); void Abort(); void Complete(); void GetStatus(out Status status); void GetProperty(int id, [MarshalAs(UnmanagedType.Struct)] out object value); }

        /// <summary>State 1 is transferring. 0 comes before that; 2 and higher after it.</summary>
        [StructLayout(LayoutKind.Sequential)] struct Status { public ulong Size, Got; public int State, Error, MoreError; }

        static List<T> Ask<T>(string where, string what, Func<ManagementObject, T> read) {
            using (var search = new ManagementObjectSearcher(where, what))
            using (var rows = search.Get()) return rows.Cast<ManagementObject>().Select(read).ToList();
        }
    }

    /// <summary>What there is to say about one app's download at one moment.</summary>
    public class DownloadState {
        /// <summary>Windows has the download in hand. Before that, winget is still finding out what to get.</summary>
        public bool Started;
        /// <summary>The server hasn't sent anything yet.</summary>
        public bool Connecting;
        /// <summary>How far it is, from 0 to 100, or -1 when that isn't known.</summary>
        public int Percent = -1;
        /// <summary>Nothing has come in for a while.</summary>
        public bool Stalled;
        /// <summary>Everything is in, so what follows is the installer.</summary>
        public bool Done;
        /// <summary>Bytes a second over the last moments, or -1 when there is nothing to measure.</summary>
        public long Speed = -1;
        /// <summary>All that came in for this app so far, in complete pieces.</summary>
        public long Bytes;
        /// <summary>Whether this download can still be let go. The engine fills it in.</summary>
        public bool CanSkip;
    }

    /// <summary>
    /// Follows one app's download. winget itself waits for ever when a server stops halfway, so somebody has to notice.
    /// </summary>
    public class DownloadWatch {
        /// <summary>Some servers do go on after minutes of silence, so this is long.</summary>
        public static readonly TimeSpan Patience = TimeSpan.FromMinutes(10);
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30), Recent = TimeSpan.FromSeconds(4);
        /// <summary>Less than this in all, or a second, is only the two sides trying to connect.</summary>
        const long Talk = 64 * 1024, Trickle = 2 * 1024;
        const long Sign = 16 * 1024;

        readonly Func<List<Download>> look; readonly Func<TimeSpan> now; readonly Func<long> traffic;
        Dictionary<string, long> before; readonly Dictionary<string, long> came = new Dictionary<string, long>(); readonly HashSet<string> mine = new HashSet<string>(), others = new HashSet<string>();
        readonly Queue<KeyValuePair<TimeSpan, long>> samples = new Queue<KeyValuePair<TimeSpan, long>>();
        Download last; long flowed, got, flow = -1, quietFlow; TimeSpan at, moved;

        /// <param name="traffic">Everything the download service has moved, or -1.</param>
        public DownloadWatch(Func<List<Download>> look, Func<TimeSpan> now = null, Func<long> traffic = null) {
            var time = Stopwatch.StartNew();
            this.look = look; this.now = now ?? (() => time.Elapsed); this.traffic = traffic ?? (() => -1);
            State = new DownloadState();
        }

        public DownloadState State { get; private set; }
        /// <summary>Nothing has come in for so long that it's better to go on with the next app.</summary>
        public bool Hopeless { get; private set; }

        public void Look() {
            var all = look() ?? new List<Download>(); long wasFlow = flow, more; var was = at; flow = traffic(); at = now();
            more = flow >= 0 && wasFlow >= 0 ? Math.Max(0, flow - wasFlow) : 0;
            bool shared = all.Any(d => d.Other && d.Busy); all.RemoveAll(d => d.Other);
            // What was there at the start belongs to an earlier app, unless it stops and starts again
            if (before == null) others.UnionWith(all.Where(d => d.Busy).Select(d => d.Id));
            foreach (var d in all.Where(d => !d.Busy && others.Remove(d.Id))) before[d.Id] = d.Got;
            all.RemoveAll(d => others.Contains(d.Id));
            if (before == null) before = all.Where(d => !d.Busy).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.Max(d => d.Got));
            foreach (var d in all) {
                if (d.Busy) mine.Add(d.Id);
                long old; if (before.TryGetValue(d.Id, out old) && d.Got < old) before.Remove(d.Id);
                before.TryGetValue(d.Id, out old);
                long had; came.TryGetValue(d.Id, out had); came[d.Id] = Math.Max(had, d.Got - old);
            }
            // A file that is fetched again starts from nothing, but Windows adds that to its old count, even beyond the file's size
            Func<Download, long> anew = d => { long old; return before.TryGetValue(d.Id, out old) ? d.Got - old : d.Got; };
            var going = all.Where(d => mine.Contains(d.Id) && (d.Size == 0 || anew(d) < d.Size) && (d.Busy || d.Got < d.Size))
                .Select(d => new Download { Id = d.Id, Got = anew(d), Size = d.Size, Busy = d.Busy }).ToList();
            var state = new DownloadState { Bytes = came.Values.Sum(), Started = going.Count > 0 }; Hopeless = false;
            state.Done = going.Count == 0 && state.Bytes > 0;

            var one = going.Count == 1 ? going[0] : null; // with two at once it isn't clear which one is meant
            if (one != null) {
                if (last == null || last.Id != one.Id) { flowed = got = 0; moved = at; quietFlow = flow; samples.Clear(); samples.Enqueue(new KeyValuePair<TimeSpan, long>(was, 0)); }
                // While Windows also downloads for others, the traffic says nothing about this file
                if (!shared && (flowed >= Talk || more >= Trickle * (at - was).TotalSeconds)) flowed += more;
                got = Math.Max(got, Math.Max(one.Got, one.Size > 0 ? Math.Min(flowed, one.Size / 100 * 99) : 0));
                if (last != null && last.Id == one.Id && last.Got != one.Got || flow >= 0 && Math.Abs(flow - quietFlow) >= Sign) { moved = at; quietFlow = flow; }

                state.Connecting = flow >= 0 && !shared && one.Got == 0 && flowed < Talk;
                if (got > 0 && !state.Connecting && one.Size > 0) state.Percent = (int)Math.Min(100, 100 * got / one.Size);
                state.Stalled = at - moved >= Quiet; Hopeless = at - moved >= Patience;

                samples.Enqueue(new KeyValuePair<TimeSpan, long>(at, got));
                while (samples.Count > 2 && at - samples.Peek().Key > Recent) samples.Dequeue();
                var span = (at - samples.Peek().Key).TotalSeconds;
                if (state.Percent >= 0) state.Speed = span > 0 ? (long)((got - samples.Peek().Value) / span) : 0;
            }
            last = one; State = state;
        }
    }
}
