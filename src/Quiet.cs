using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace Sorted {
    /// <summary>
    /// Asking for permission only once. When the user turns this on, Windows asks, and Sorted then keeps a copy of itself
    /// in Program Files with a scheduled task that starts it. The task has no schedule: it only runs when asked.
    ///
    /// Any program this user runs can start the task, so it must be useless for anything but updates:
    /// - it runs as the system account, whose settings, environment and temporary files no user can touch
    /// - its program and temporary files are in a folder that only administrators can change
    /// - it takes a pipe name and app ids, checks both, and builds the winget command itself
    /// - winget only updates what is installed, only from its own source, and checks every file
    /// - an app that other programs could have changed is refused, because its own uninstaller may run (see <see cref="Guarded"/>)
    /// </summary>
    static class Quiet {
        const string SystemAccount = "S-1-5-18", Prefix = "Sorted Helper ";
        static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sorted Helper"); } }
        static string Exe { get { return Path.Combine(Folder, "Sorted.exe"); } }
        public static string Temp { get { return Path.Combine(Folder, "Temp"); } }
        static string Me { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        // ---------- the window's side, with the user's own rights ----------

        /// <summary>Did this user turn it on, and is it still there?</summary>
        public static bool Ready {
            get { try { return File.Exists(Exe) && Tasks().GetTask(Prefix + User) != null; } catch (Exception) { return false; } }
        }

        static string User { get { using (var me = WindowsIdentity.GetCurrent()) return me.User.Value; } }

        public static void Start(string pipe) { Tasks().GetTask(Prefix + User).Run(pipe); }

        /// <summary>Asks Windows once. False when the user says no.</summary>
        public static bool TurnOn() {
            try {
                if (AsAdmin("--allow-helper") != 0 || !Ready) throw new InvalidOperationException("The update helper couldn\u2019t be set up.");
                return true;
            } catch (Win32Exception e) { if (e.NativeErrorCode == Helper.Declined) return false; throw; }
        }

        static int AsAdmin(string what) {
            using (var p = Process.Start(new ProcessStartInfo(Me, what + " " + User) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) { p.WaitForExit(); return p.ExitCode; }
        }

        /// <summary>The helper takes itself away, so this needs no permission. If it can't, Windows asks after all.</summary>
        public static void TurnOff() {
            if (!Ready) return;
            try {
                using (var helper = Helper.LaunchQuietly(true)) helper.Remove();
                for (int i = 0; i < 100 && Ready; i++) System.Threading.Thread.Sleep(100);
            } catch (Exception e) { Trace.WriteLine("quiet helper: " + e); }
            if (Ready) AsAdmin("--revoke-helper");
            if (Ready) throw new InvalidOperationException("The update helper is still there.");
        }

        // ---------- the admin side ----------

        /// <summary>Runs as admin, once. <paramref name="user"/> is the only one who may start the task afterwards.</summary>
        public static int Set(string user) {
            if (!IsUser(user) || !HasSignedIn(user)) return 2;
            // Someone else's helper may be in the middle of an update. This fails while it is, before anything is touched
            if (File.Exists(Exe)) using (new FileStream(Exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            var tasks = Tasks();
            Forget(tasks, user);

            // Made from nothing, so that no file or right from an earlier folder survives
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder, Locked("(A;OICI;0x1200a9;;;BU)"));
            Directory.CreateDirectory(Temp, Locked(""));
            File.Copy(Me, Exe);

            var xml = "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + "<RegistrationInfo><Description>Lets Sorted update apps without asking for permission each time. Turn it off in Sorted, under Settings.</Description></RegistrationInfo>"
                + "<Principals><Principal id=\"Author\"><UserId>" + SystemAccount + "</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
                + "<AllowStartOnDemand>true</AllowStartOnDemand><ExecutionTimeLimit>PT12H</ExecutionTimeLimit><Priority>5</Priority></Settings>"
                + "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape("\"" + Exe + "\"") + "</Command><Arguments>--quiet-helper " + user + " $(Arg0)</Arguments></Exec></Actions></Task>";
            // Administrators and the system own it. The user may look at it and run it, and nothing else.
            tasks.RegisterTask(Prefix + user, xml, 2, null, null, 5, "O:BAG:BAD:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;" + user + ")");
            return 0;
        }

        /// <summary>Started by the task. The first two arguments are fixed there; the pipe's name comes from whoever ran it.</summary>
        public static int Serve(string user, string pipe) {
            using (var me = WindowsIdentity.GetCurrent()) if (!me.IsSystem) return 2;
            if (!IsUser(user) || !Regex.IsMatch(pipe, @"^sorted-[0-9a-f]{32}\z")) return 2;
            Tidy();
            int end = Helper.Talk(pipe, null, () => Allowed(user));
            if (end == Helper.Leave) Remove(user);
            else if (!Allowed(user)) Sweep(); // turned off while this one was still busy
            return end == Helper.Leave ? 0 : end;
        }

        /// <summary>Deleting a task doesn't stop a helper that already runs, so it looks again before each update.</summary>
        static bool Allowed(string user) { try { return Tasks().GetTask(Prefix + user) != null; } catch (Exception) { return false; } }

        /// <summary>Runs as admin, when the helper couldn't take itself away.</summary>
        public static int Revoke(string user) {
            if (!IsUser(user)) return 2;
            Remove(user);
            return 0;
        }

        /// <summary>Installers leave things behind. Anything recent may belong to one that is still busy.</summary>
        static void Tidy() {
            if (!Directory.Exists(Temp)) Directory.CreateDirectory(Temp, Locked(""));
            foreach (var old in new DirectoryInfo(Temp).GetFileSystemInfos().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)))
                try { var folder = old as DirectoryInfo; if (folder != null) folder.Delete(true); else old.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        static void Remove(string user) {
            var tasks = Tasks();
            Forget(tasks, user);
            if (!Others(tasks)) Sweep(); // else someone on this PC still uses the folder
        }

        /// <summary>
        /// Deletes the folder. A program can't delete itself while it runs, so this keeps trying for some minutes. It stops as
        /// soon as anyone turns the setting on again. The program goes first: while that is busy, so are the temporary files.
        /// </summary>
        static void Sweep() {
            var system = Environment.SystemDirectory;
            var each = "ping -n 4 127.0.0.1 >nul & (if exist \"" + Path.Combine(system, "Tasks", Prefix) + "S-1-*\" exit) & (if not exist \"" + Folder + "\" exit) & del /f /q \"" + Exe + "\" & (if not exist \"" + Exe + "\" rd /s /q \"" + Folder + "\")";
            Process.Start(new ProcessStartInfo(Path.Combine(system, "cmd.exe"), "/d /c \"for /l %i in (1,1,100) do @(" + each + ")\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = system });
        }

        static void Forget(dynamic tasks, string user) { try { tasks.DeleteTask(Prefix + user, 0); } catch (FileNotFoundException) { } }

        static bool Others(dynamic tasks) {
            foreach (dynamic t in tasks.GetTasks(1)) if (((string)t.Name).StartsWith(Prefix)) return true;
            return false;
        }

        /// <summary>One account of this PC, a domain or Microsoft Entra. Not "everyone", nor any other group that Windows has built in.</summary>
        public static bool IsUser(string sid) { return Regex.IsMatch(sid, @"^S-1-(5-21|12-1)(-[0-9]{1,10}){4}\z"); }

        /// <summary>Only people have a profile, so this rules out the groups that look like an account.</summary>
        static bool HasSignedIn(string user) { using (var p = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + user)) return p != null; }

        static DirectorySecurity Locked(string more) {
            var s = new DirectorySecurity();
            s.SetSecurityDescriptorSddlForm("O:BAG:BAD:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" + more);
            return s;
        }

        static dynamic Tasks() {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            service.Connect();
            return service.GetFolder("\\");
        }

        // ---------- winget without a user ----------

        /// <summary>winget belongs to each user, and the system account has none. This is the same protected copy.</summary>
        public static string Winget() { var folder = Newest("Microsoft.DesktopAppInstaller", "winget.exe"); return folder == null ? null : Path.Combine(folder, "winget.exe"); }

        /// <summary>What winget and the installers it starts are given: the protected temporary folder, and the C++ files winget needs.</summary>
        public static void Prepare(ProcessStartInfo winget) {
            foreach (var name in new[] { "TEMP", "TMP" }) winget.EnvironmentVariables[name] = Temp;
            var runtime = Newest("Microsoft.VCLibs.140.00.UWPDesktop", "msvcp140.dll");
            if (runtime != null) winget.EnvironmentVariables["PATH"] = runtime + ";" + winget.EnvironmentVariables["PATH"];
        }

        /// <summary>Only Windows can put anything in WindowsApps, and only under the name its publisher signed.</summary>
        static string Newest(string package, string file) {
            var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            return Directory.GetDirectories(apps, package + "_*_x64__8wekyb3d8bbwe").Where(d => File.Exists(Path.Combine(d, file)))
                .OrderByDescending(d => { Version v; return Version.TryParse(Path.GetFileName(d).Split('_')[1], out v) ? v : new Version(); }).FirstOrDefault();
        }
    }
}
