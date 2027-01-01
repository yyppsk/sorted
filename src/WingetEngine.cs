using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Management.Deployment;

namespace Sorted {
    /// <summary>The real thing: lists updates through winget's API and installs them with the winget command.</summary>
    class WingetEngine : IEngine {
        readonly Rules rules = Rules.Load();
        Helper helper;

        // ---------- checking ----------

        public CheckResult Check() {
            var result = new CheckResult();
            if (!Online()) { result.Problem = "You seem to be offline. Connect, then try again."; return result; }
            if (Native.ProtectedWinget() == null) { result.Problem = "winget is missing. Install \u201CApp Installer\u201D from the Microsoft Store, then try again."; return result; }

            // winget's list and its API don't always agree, so ask both. Pinned apps are the user's choice to hold back.
            Func<Winget.Output> ask = () => Winget.Run("upgrade --source winget --include-unknown --accept-source-agreements --disable-interactivity", null);
            var listTask = Task.Run(ask);
            var pinTask = Task.Run(() => Winget.Run("pin list --disable-interactivity", null));
            List<AppItem> items = null;
            try { items = ReadApi(); } catch (Exception e) { Trace.WriteLine("winget API: " + e); }
            Winget.Output list = Settle(listTask.Result, ask, items), pins = pinTask.Result;
            var listed = WingetText.Updates(list.Text);
            if (Contradicts(list, items) && list.ExitCode == 0 && !items.Any(a => list.Text.Contains(a.Id))) {
                result.Problem = "winget gave two different answers. Try again in a moment.";
                return result;
            }
            // 0x8A15002B means "nothing to update", which is a good answer
            bool listOk = list.ExitCode == 0 || (uint)list.ExitCode == 0x8A15002B;

            // "Nothing to update" only counts when both answers agree. Half an answer must never look like good news.
            if ((items == null || items.Count == 0) && listed.Count == 0 && (items == null || !listOk)) {
                result.Problem = listOk ? "winget gave only part of an answer. Try again in a moment." : "winget didn\u2019t answer (0x" + ((uint)list.ExitCode).ToString("X8") + "). Try again in a moment.";
                return result;
            }
            if (items == null) items = listed;
            else if (listOk) {
                var byId = listed.GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                foreach (var a in items) {
                    AppItem same;
                    a.Listed = byId.TryGetValue(a.Id, out same);
                    if (same != null && string.Equals(same.Name, a.Name, StringComparison.OrdinalIgnoreCase)) a.Name = same.Name; // better capitals
                }
                // Anything only the command line knows about still has to be shown
                items.AddRange(listed.Where(l => !items.Any(a => string.Equals(a.Id, l.Id, StringComparison.OrdinalIgnoreCase))).ToList());
            }

            // One row per app, even when several copies are installed
            items = items.GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            var pinned = new HashSet<string>(pins.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            var running = Native.RunningPrograms();
            foreach (var a in items.Where(a => !pinned.Contains(a.Id) && !WingetText.IsSorted(a.Id)).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)) {
                Installed.FillIn(a);
                rules.Sort(a, OpenApps.IsOpen(a.Folder, running));
                a.Icon = Icons.Find(a);
                result.Items.Add(a);
            }
            return result;
        }

        /// <summary>
        /// The command line lists nothing although the API knows of updates. That can be true, when winget holds them all
        /// back, but it can also be an answer that went wrong. Seen once on a real PC, and never twice in a row.
        /// </summary>
        public static bool Contradicts(Winget.Output list, List<AppItem> known) { return known != null && known.Count > 0 && WingetText.Updates(list.Text).Count == 0; }

        /// <summary>Asks a second time when the first answer contradicts what the API says.</summary>
        public static Winget.Output Settle(Winget.Output first, Func<Winget.Output> ask, List<AppItem> known) { return Contradicts(first, known) ? ask() : first; }

        /// <summary>Asks Windows about the internet itself. Virtual network adapters make a simpler check say yes too often.</summary>
        static bool Online() {
            try {
                dynamic network = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                return network.IsConnectedToInternet;
            } catch (Exception) { return true; } // can't tell, so let winget try
        }

        // Kept apart so that a missing or older API only fails here, and the command line takes over
        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<AppItem> ReadApi() {
            var items = new List<AppItem>();
            foreach (var p in Packages()) {
                var installed = p.InstalledVersion; var package = p;
                if (installed == null || !p.IsUpdateAvailable || p.DefaultInstallVersion == null || !WingetText.IsSafeId(p.Id)) continue;
                items.Add(new AppItem {
                    Id = p.Id, Name = p.Name.Trim(), From = installed.Version, To = p.DefaultInstallVersion.Version,
                    AllUsers = ForAll(installed), Folder = installed.GetMetadata(PackageVersionMetadataField.InstalledLocation) ?? "",
                    ProductCodes = installed.ProductCodes.ToArray(), FindNotes = () => NotesOf(package)
                });
            }
            return items;
        }

        static bool ForAll(PackageVersionInfo installed) { return installed.GetMetadata(PackageVersionMetadataField.InstalledScope) == "System"; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string NotesOf(CatalogPackage p) { return p.DefaultInstallVersion.GetCatalogPackageMetadata().ReleaseNotesUrl; }

        /// <summary>Every installed app that winget knows.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static IEnumerable<CatalogPackage> Packages() {
            var manager = Create<PackageManager>("C53A4F16-787E-42A4-B304-29EFFB4BF597");
            var options = Create<CreateCompositePackageCatalogOptions>("526534B8-7E46-47C8-8416-B1685C327D37");
            options.Catalogs.Add(manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.OpenWindowsCatalog));
            options.CompositeSearchBehavior = CompositeSearchBehavior.LocalCatalogs;
            var connection = manager.CreateCompositePackageCatalog(options).Connect();
            if (connection.Status != ConnectResultStatus.Ok) throw new InvalidOperationException("connect: " + connection.Status);
            var found = connection.PackageCatalog.FindPackages(Create<FindPackagesOptions>("572DED96-9C60-4526-8F92-EE7D91D38C1A"));
            if (found.Status != FindPackagesResultStatus.Ok) throw new InvalidOperationException("find: " + found.Status);

            var all = new List<CatalogPackage>();
            for (int i = 0; i < found.Matches.Count; i++) all.Add(found.Matches[i].CatalogPackage);
            return all;
        }

        // ---------- going back a version ----------

        public BackPlan PlanBack(string id, string name, string version) {
            if (!WingetText.IsSafeId(id) || !WingetText.IsSafeVersion(version)) return No("winget can\u2019t find " + name + " " + version + ".");
            if (rules.Precious(id) != null) return No(name + " holds data that an older version may not be able to read, so Sorted won\u2019t take it back.");
            if (!Online()) return No("You seem to be offline. Connect, then try again.");
            var plan = Plan(id, name, version);
            if (plan.App != null) { Installed.FillIn(plan.App); plan.App.Icon = Icons.Find(plan.App); }
            return plan;
        }
        static BackPlan No(string problem) { return new BackPlan { Problem = problem }; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static BackPlan Plan(string id, string name, string version) {
            var p = Find(id);
            if (p == null || p.InstalledVersion == null) return No(name + " isn\u2019t installed any more.");
            var now = p.InstalledVersion;
            if (now.CompareToVersion(version) != CompareResult.Greater) return No(name + " isn\u2019t newer than " + version + ".");
            var key = p.AvailableVersions.ToArray().FirstOrDefault(v => v.Version == version);
            if (key == null) return No("winget no longer has " + name + " " + version + ".");
            var older = p.GetPackageVersionInfo(key);

            // winget doesn't look at the installed copy when it goes back, so the installer has to be of the same kind.
            // Otherwise the older version would land beside the newer one
            bool all = ForAll(now), unsaid;
            var any = older.GetApplicableInstaller(Options(PackageInstallScope.Any));
            if (any == null) return No("winget has no installer of " + version + " for this PC.");
            if (any.InstallerType == PackageInstallerType.Msix || any.InstallerType == PackageInstallerType.MSStore) return No("Windows doesn\u2019t let " + name + " go back a version.");
            unsaid = !older.HasApplicableInstaller(Options(all ? PackageInstallScope.System : PackageInstallScope.User));
            if (unsaid && any.Scope != PackageInstallerScope.Unknown) return No("winget can\u2019t put " + version + " in the same place as the " + name + " you have.");
            return new BackPlan { App = new AppItem {
                Id = p.Id, Name = name, From = now.Version, To = version, Newest = p.DefaultInstallVersion == null ? now.Version : p.DefaultInstallVersion.Version, Back = true, AllUsers = all, AnyScope = unsaid,
                Folder = now.GetMetadata(PackageVersionMetadataField.InstalledLocation) ?? "", ProductCodes = now.ProductCodes.ToArray() } };
        }

        static CatalogPackage Find(string id) { return Packages().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase) && p.InstalledVersion != null); }

        static InstallOptions Options(PackageInstallScope scope) { var o = Create<InstallOptions>("1095F097-EB96-453B-B4E6-1613637F3B14"); o.PackageInstallScope = scope; return o; }

        /// <summary>An installer can say that all went well and still keep the newer version.</summary>
        static UpgradeResult Confirm(AppItem app, UpgradeResult result) {
            if (result.Outcome != Outcome.Updated && result.Outcome != Outcome.NeedsRestart) return result;
            string now;
            try { now = VersionNow(app.Id); } catch (Exception e) { Trace.WriteLine("after going back: " + e); return result; } // can't tell, so the installer's word counts
            if (now == app.To || result.Outcome == Outcome.NeedsRestart) return result;
            return new UpgradeResult { Outcome = Outcome.Failed, Problem = now == null ? "It isn\u2019t installed any more" : "It\u2019s still on " + now, Detail = "Its installer reported success." };
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string VersionNow(string id) { var p = Find(id); return p == null ? null : p.InstalledVersion.Version; }

        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr obj);

        static T Create<T>(string clsid) where T : class {
            Guid c = new Guid(clsid), unknown = new Guid("00000000-0000-0000-C000-000000000046");
            IntPtr p;
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref c, IntPtr.Zero, 4, ref unknown, out p)); // out of process
            try { return (T)Marshal.GetObjectForIUnknown(p); } finally { Marshal.Release(p); }
        }

        // ---------- updating ----------

        /// <summary>Apps that can't be updated without a user. Trying again asks for permission, and runs their installer the ordinary way.</summary>
        readonly HashSet<string> needsUser = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool quietly;

        public bool Elevate(List<AppItem> apps) {
            EndRun(); quietly = false;
            // One app that needs the prompt is enough to ask for all, now that the user is still here
            // Going back always asks. An older version can bring back a hole that was closed, so it never happens unseen
            if (Quiet.Ready && !apps.Any(a => a.Back) && apps.All(a => !needsUser.Contains(a.Id) && Guarded.App(a))) {
                try { helper = Helper.LaunchQuietly(); quietly = true; return true; }
                catch (Exception e) { Trace.WriteLine("quiet helper: " + e); } // the prompt still works
            }
            helper = Helper.Launch();
            return helper != null;
        }

        public bool AsksOnce { get { return Quiet.Ready; } }
        public bool AskOnce(bool on) { if (on) return Quiet.TurnOn(); Quiet.TurnOff(); return true; }

        public bool IsOpen(AppItem app) { return OpenApps.IsOpen(app.Folder, Native.RunningPrograms()); }

        /// <summary>Long enough for a break, but not for ever: the update helper may be waiting with admin rights.</summary>
        static readonly TimeSpan Patience = TimeSpan.FromHours(1);

        public AppItem WaitForClose(List<AppItem> apps, WaitHandle enough) { return OpenApps.WaitForClose(apps, enough, Native.RunningPrograms, 1500, Patience); }

        public UpgradeResult Upgrade(AppItem app, Action<Outcome> phase, Action<DownloadState> download) {
            var current = Outcome.Waiting; var shown = Outcome.Waiting; string last = ""; var one = new object();
            Action<Outcome> show = o => { lock (one) { if (shown == o) return; shown = o; phase(o); } };
            Action<string> onLine = line => {
                if (WingetText.IsNoise(line)) return;
                last = line.Trim();
                var next = WingetText.Phase(line, current);
                if (next.HasValue && next.Value != current) { current = next.Value; show(current); }
            };
            skip.Reset(); throughHelper = app.AllUsers;
            show(Outcome.Downloading);
            var over = new ManualResetEvent(false); var watch = new DownloadWatch(Downloads.All, null, Downloads.Traffic);
            var watching = Task.Run(() => {
                bool wasDone = false;
                for (bool ended = false; ; ended = over.WaitOne(700)) {
                    watch.Look(); var state = watch.State;
                    // An app can bring a second download, such as something it needs
                    if (state.Done != wasDone && !ended) show(state.Done ? Outcome.Installing : Outcome.Downloading);
                    var by = helper;
                    state.CanSkip = state.Started && !state.Done && !ended && (!app.AllUsers || by != null && by.CanSkip);
                    wasDone = state.Done; state.Started |= current == Outcome.Downloading; download(state);
                    if (ended) return;
                }
            });
            try {
                var parts = app.AllUsers ? AccountParts.Look() : null;
                int code = app.Back ? app.AllUsers ? helper.Back(app.Id, app.To, app.AnyScope, onLine) : Winget.Back(app.Id, app.To, app.AnyScope ? "" : "user", onLine, skip).ExitCode
                    : app.AllUsers ? helper.Upgrade(app.Id, onLine) : Winget.Upgrade(app.Id, onLine, false, skip).ExitCode;
                if (app.AllUsers && quietly && code == Helper.AskFirst) { needsUser.Add(app.Id); return new UpgradeResult { Outcome = Outcome.Failed, Problem = "It needs your permission", Detail = "Try again, and Windows will ask." }; }
                var result = WingetText.FromExit(code, last, app.Back);
                if (app.AllUsers && quietly && result.Outcome == Outcome.Failed && current == Outcome.Installing) needsUser.Add(app.Id);
                if (app.Back) return Confirm(app, result);
                if (parts != null && (result.Outcome == Outcome.Updated || result.Outcome == Outcome.NeedsRestart)) AccountParts.Finish(parts);
                return result;
            } catch (Exception e) {
                return new UpgradeResult { Outcome = Outcome.Failed, Problem = "The update stopped unexpectedly", Detail = e.Message };
            } finally { over.Set(); watching.Wait(); over.Dispose(); }
        }

        readonly ManualResetEvent skip = new ManualResetEvent(false); volatile bool throughHelper;

        public void Skip() {
            if (!throughHelper) { skip.Set(); return; }
            var by = helper;
            try { if (by != null && by.CanSkip) by.Skip(); } catch (Exception e) { Trace.WriteLine("skip: " + e.Message); } // it just finished
        }

        public void EndRun() { if (helper != null) { helper.Dispose(); helper = null; } }
    }

    static class Winget {
        public class Output { public int ExitCode; public string Text; }

        public static string UpgradeArguments(string id) {
            if (!WingetText.IsSafeId(id)) throw new ArgumentException("Unexpected app id");
            return "upgrade --id " + id + " --exact --source winget --silent --include-unknown --accept-package-agreements --accept-source-agreements --disable-interactivity";
        }

        /// <summary>
        /// Without --force, winget refuses anything older than what is installed. With it, winget doesn't look at the
        /// installed copy at all, so the scope has to be said here or a second copy could appear.
        /// </summary>
        /// <param name="scope">"machine", "user", or empty when the installer doesn't say which one it is.</param>
        public static string BackArguments(string id, string version, string scope) {
            if (!WingetText.IsSafeId(id)) throw new ArgumentException("Unexpected app id");
            if (!WingetText.IsSafeVersion(version)) throw new ArgumentException("Unexpected version");
            if (scope != "machine" && scope != "user" && scope != "") throw new ArgumentException("Unexpected scope");
            return "install --id " + id + " --version " + version + " --exact --source winget --silent --force" + (scope == "" ? "" : " --scope " + scope) + " --accept-package-agreements --accept-source-agreements --disable-interactivity";
        }

        /// <summary>For the helper that asks only once: what Windows calls the installed app with this id.</summary>
        public static List<string> Names(string id) {
            if (!WingetText.IsSafeId(id)) throw new ArgumentException("Unexpected app id");
            return WingetText.Updates(Run("list --id " + id + " --exact --source winget --accept-source-agreements --disable-interactivity", null, true).Text).Select(a => a.Name).ToList();
        }

        /// <summary>The answer for a download that was given up. winget itself would have waited for ever.</summary>
        public const int Stalled = -4;
        /// <summary>The answer for a download that the user let go.</summary>
        public const int Skipped = -5;

        /// <param name="skip">Set when the user wants to go on without this app.</param>
        public static Output Upgrade(string id, Action<string> onLine, bool system = false, WaitHandle skip = null) {
            return Install(UpgradeArguments(id), id, onLine, system, skip);
        }
        public static Output Back(string id, string version, string scope, Action<string> onLine, WaitHandle skip = null) { return Install(BackArguments(id, version, scope), id, onLine, false, skip); }

        static Output Install(string arguments, string id, Action<string> onLine, bool system, WaitHandle skip) {
            var done = Run(arguments, onLine, system, new DownloadWatch(Downloads.All, null, Downloads.Traffic), skip, () => Downloads.Underway(id));
            if (done.ExitCode == Stalled || done.ExitCode == Skipped) Downloads.Drop(id);
            return done;
        }

        /// <param name="system">Running as the system account, for the helper that asks only once.</param>
        public static Output Run(string arguments, Action<string> onLine, bool system = false, DownloadWatch watch = null, WaitHandle skip = null, Func<bool?> underway = null) {
            var exe = system ? Quiet.Winget() : Native.ProtectedWinget();
            if (exe == null) throw new FileNotFoundException("winget is missing");
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Environment.SystemDirectory };
            if (system) Quiet.Prepare(info);
            return Follow(info, onLine, watch, 5000, skip, underway);
        }

        /// <summary>Reads a program to its end, or until its download is hopeless or not wanted any more.</summary>
        /// <param name="underway">Whether there is a download to let go of, or null when that isn't known. Then the watch has to tell.</param>
        public static Output Follow(ProcessStartInfo info, Action<string> onLine, DownloadWatch watch, int every, WaitHandle skip = null, Func<bool?> underway = null) {
            var text = new StringBuilder(); int? gaveUp = null;
            if (watch != null) watch.Look(); // whatever is there by now belongs to something else
            using (var over = new ManualResetEvent(false))
            using (var p = Process.Start(info)) {
                var guard = watch == null ? null : Task.Run(() => {
                    bool unwanted = false; bool? going = null;
                    while (true) {
                        // Asked too early, it waits for the download to start. Asked too late, nothing comes of it
                        int woke = unwanted || skip == null ? (over.WaitOne(unwanted ? Math.Min(every, going == null ? 1500 : 300) : every) ? 0 : WaitHandle.WaitTimeout) : WaitHandle.WaitAny(new[] { over, skip }, every);
                        if (woke == 0) return;
                        if (woke == 1) unwanted = true;
                        going = unwanted && underway != null ? underway() : null;
                        if (going == null) watch.Look();
                        bool letGo = unwanted && (going ?? watch.State.Started && !watch.State.Done);
                        // Never while an installer runs: that has to finish
                        if (!letGo && !watch.Hopeless || Native.Starts(p.Id)) continue;
                        try { gaveUp = letGo ? Skipped : Stalled; p.Kill(); } catch (Exception) { gaveUp = null; } // it just ended by itself
                        return;
                    }
                });
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null) { text.AppendLine(line); if (onLine != null) onLine(line); }
                p.WaitForExit(); over.Set();
                if (guard != null) guard.Wait();
                return new Output { ExitCode = gaveUp ?? p.ExitCode, Text = text.ToString() };
            }
        }
    }

    static class OpenApps {
        /// <summary>Is a program from this app's own folder running? Shared folders are ignored, or everything would count.</summary>
        public static bool IsOpen(string folder, List<string> running) {
            var root = OwnFolder(folder);
            return root != null && running.Any(p => p.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The first of these apps that is closed, and stays closed for a moment: some start again by themselves. Null when nobody closes one.</summary>
        public static AppItem WaitForClose(List<AppItem> apps, WaitHandle enough, Func<List<string>> running, int every, TimeSpan patience) {
            var end = DateTime.UtcNow + patience; var seen = new HashSet<AppItem>();
            while (!enough.WaitOne(every) && DateTime.UtcNow < end) {
                var now = running();
                foreach (var a in apps) if (IsOpen(a.Folder, now)) seen.Remove(a); else if (!seen.Add(a)) return a;
            }
            return null;
        }

        public static string OwnFolder(string folder) {
            if (string.IsNullOrWhiteSpace(folder)) return null;
            // Only full local paths. A relative one would mean a different folder each time Sorted starts
            folder = folder.Trim().Trim('"');
            if (!Regex.IsMatch(folder, @"^[A-Za-z]:[\\/]")) return null;
            string full;
            try { full = Path.GetFullPath(folder).TrimEnd('\\'); } catch (Exception) { return null; }
            if (full.Length < 4) return null;
            var shared = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }
                .Select(Environment.GetFolderPath).Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") });
            return shared.Any(s => string.Equals(s, full, StringComparison.OrdinalIgnoreCase)) ? null : full + "\\";
        }
    }
}
