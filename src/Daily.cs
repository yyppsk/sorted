using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security;
using System.Security.Principal;
using System.Threading;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Sorted {
    /// <summary>
    /// Looking for updates once a day, for people who turned that on. Nothing keeps running for it: a scheduled task starts
    /// Sorted without a window, with the user's own rights. It asks winget, shows a notification if there is something new,
    /// and stops. It never installs anything.
    /// </summary>
    static class Daily {
        const string Id = "Sorted.Updates", Link = "sorted-updates";
        const string Look = @"Software\Classes\AppUserModelId\" + Id, Opens = @"Software\Classes\" + Link;
        static readonly object gate = new object();

        static string Me { get { return Process.GetCurrentProcess().MainModule.FileName; } }
        static string User { get { using (var me = WindowsIdentity.GetCurrent()) return me.User.Value; } }
        static string Task { get { return "Sorted Daily " + User; } }
        static string Data { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.Name); } }
        static string Told { get { return Path.Combine(Data, "told.txt"); } }
        static string Picture { get { return Path.Combine(Data, "notification.png"); } }

        // ---------- on and off ----------

        public static void Set(bool on) { lock (gate) { if (on) TurnOn(); else TurnOff(); } }

        static void TurnOn() {
            Directory.CreateDirectory(Data);
            using (var icon = typeof(Daily).Assembly.GetManifestResourceStream("Sorted.ico")) {
                var largest = BitmapDecoder.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(largest));
                using (var file = File.Create(Picture)) png.Save(file);
            }
            using (var key = Registry.CurrentUser.CreateSubKey(Look)) { key.SetValue("DisplayName", App.Name); key.SetValue("IconUri", Picture); }
            // A click on the notification opens this address. Nothing in the address is passed on, so all it can do is open Sorted
            using (var key = Registry.CurrentUser.CreateSubKey(Opens)) { key.SetValue("", "URL:" + App.Name); key.SetValue("URL Protocol", ""); }
            using (var key = Registry.CurrentUser.CreateSubKey(Opens + @"\shell\open\command")) key.SetValue("", "\"" + Me + "\"");

            var tasks = Tasks();
            try { if (string.Equals(((string)tasks.GetTask(Task).Definition.Actions.Item(1).Path).Trim('"'), Me, StringComparison.OrdinalIgnoreCase)) return; } catch (FileNotFoundException) { }
            tasks.RegisterTask(Task, Xml(Me, User, DateTime.Today.AddDays(1)), 6, null, null, 3, null);
        }

        static void TurnOff() {
            try { Tasks().DeleteTask(Task, 0); } catch (FileNotFoundException) { }
            try { Forget(); } catch (Exception) { } // there may never have been one
            Registry.CurrentUser.DeleteSubKeyTree(Look, false); Registry.CurrentUser.DeleteSubKeyTree(Opens, false);
            File.Delete(Told); File.Delete(Picture);
        }

        /// <summary>A missed day is made up for once the PC is on and online. Half an hour of chance keeps it out of the rush after the hour.</summary>
        public static string Xml(string program, string user, DateTime from) {
            return "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + "<RegistrationInfo><Description>Looks for app updates once a day and tells you about new ones. Turn it off in Sorted, under Settings.</Description></RegistrationInfo>"
                + "<Triggers><CalendarTrigger><StartBoundary>" + from.ToString("yyyy-MM-dd") + "T10:00:00</StartBoundary><RandomDelay>PT30M</RandomDelay><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger></Triggers>"
                + "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
                + "<StartWhenAvailable>true</StartWhenAvailable><RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable><ExecutionTimeLimit>PT15M</ExecutionTimeLimit></Settings>"
                + "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape("\"" + program + "\"") + "</Command><Arguments>--daily</Arguments></Exec></Actions></Task>";
        }

        static dynamic Tasks() {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            service.Connect();
            return service.GetFolder("\\");
        }

        // ---------- once a day ----------

        public static int Run() {
            Mutex open;
            if (Mutex.TryOpenExisting(@"Local\Sorted.Running", out open)) { open.Dispose(); return 0; } // the user is looking at Sorted already
            // The installer waits for this one too, because it can't replace a program that runs
            using (new Mutex(true, @"Local\Sorted.Daily")) {
                var store = Store.Load(Data);
                if (!store.CheckDaily) return 0;
                var result = new WingetEngine().Check();
                if (result.Problem != null) return 1; // tomorrow is another day
                var waiting = Waiting(result.Items, store.Skips);
                var fresh = Fresh(waiting, File.Exists(Told) ? File.ReadAllLines(Told) : new string[0]);
                if (fresh.Count > 0) Notify(Head(waiting.Count), Text(waiting.Count, fresh.Select(a => a.Name).ToList()));
                File.WriteAllLines(Told, waiting.Select(Line));
                return 0;
            }
        }

        /// <summary>What Sorted could update. Apps with an unclear version are listed every day and would never go away.</summary>
        public static List<AppItem> Waiting(IEnumerable<AppItem> items, List<SkippedApp> skips) {
            return items.Where(a => a.Group != Group.Unclear && !skips.Any(s => string.Equals(s.Id, a.Id, StringComparison.OrdinalIgnoreCase) && (s.Version == "" || s.Version == a.To))).ToList();
        }

        /// <summary>Each new version is told once. Nobody wants the same news every day.</summary>
        public static List<AppItem> Fresh(List<AppItem> waiting, string[] told) { return waiting.Where(a => !told.Contains(Line(a), StringComparer.OrdinalIgnoreCase)).ToList(); }

        static string Line(AppItem a) { return a.Id + " " + a.To; }

        public static string Head(int waiting) { return waiting == 1 ? "1 update is ready" : waiting + " updates are ready"; }

        public static string Text(int waiting, List<string> fresh) {
            var names = fresh.Count == 1 ? fresh[0] : fresh.Count == 2 ? fresh[0] + " and " + fresh[1] : fresh.Count == 3 ? fresh[0] + ", " + fresh[1] + " and " + fresh[2] : fresh[0] + ", " + fresh[1] + " and " + (fresh.Count - 2) + " more";
            return fresh.Count < waiting ? "New: " + names : names;
        }

        /// <summary>A notification that is still in the list couldn't open Sorted any more, and Windows would offer the Store instead.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Forget() { ToastNotificationManager.History.Clear(Id); }

        // Kept apart, so that a Windows without these parts only fails here
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Notify(string head, string text) {
            var xml = new XmlDocument();
            xml.LoadXml("<toast activationType=\"protocol\" launch=\"" + Link + ":\"><visual><binding template=\"ToastGeneric\"><text>" + SecurityElement.Escape(head) + "</text><text>" + SecurityElement.Escape(text) + "</text></binding></visual><audio silent=\"true\"/></toast>");
            // The same tag replaces yesterday's, instead of piling up
            ToastNotificationManager.CreateToastNotifier(Id).Show(new ToastNotification(xml) { Tag = "updates" });
            Thread.Sleep(1500); // Windows takes it over a moment later, and this program is about to end
        }
    }
}
