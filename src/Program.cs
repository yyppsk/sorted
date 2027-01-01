using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Sorted {
    static class Program {
        [STAThread]
        static int Main(string[] args) {
            // Never hold on to, or load anything from, the folder the app happened to be started in
            Environment.CurrentDirectory = Environment.SystemDirectory;
            // The first word decides. What follows may come from another program, so a wrong number of words must never open the window
            try {
                switch (args.FirstOrDefault()) {
                    case "--helper": return args.Length == 2 ? Helper.Serve(args[1]) : 2;
                    // Ask only once: set up as admin, started by Windows, and taken away by Settings or the uninstaller
                    case "--allow-helper": return args.Length == 2 ? Quiet.Set(args[1]) : 2;
                    case "--quiet-helper": return args.Length == 3 ? Quiet.Serve(args[1], args[2]) : 2;
                    case "--revoke-helper": return args.Length == 2 ? Quiet.Revoke(args[1]) : 2;
                    case "--forget-helper": Quiet.TurnOff(); return 0;
                    case "--daily": return Daily.Run();
                    case "--forget-daily": Daily.Set(false); return 0;
                }
                using (var me = WindowsIdentity.GetCurrent()) if (me.IsSystem) return 2; // a window is for people
            } catch (Exception) { return 1; }

            bool first;
            using (new Mutex(true, @"Local\Sorted.Running", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Sorted.Show")) {
                if (!first) { BringForward(show); return 0; }
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Apologise(e.ExceptionObject as Exception);
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Apologise(e.Exception); app.Shutdown(1); };

                Action<Action> ui = work => app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, work);
                var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.Name);
                var session = new Session(new WingetEngine(), work => Task.Run(work), ui, Store.Load(data));
                session.AskReleases = Releases.Fetch; session.Updater = new Updater(); session.SetDaily = Daily.Set;
                if (args.Contains("--updated")) { session.AfterUpdate(true); Updater.CleanUp(); }
                else if (args.Contains("--not-updated")) session.AfterUpdate(false);
                var window = new MainWindow(session) {
                    Notify = (head, text) => Task.Run(() => { try { Notice.Register(); Notice.Show(head, text, "run"); } catch (Exception) { } }),
                    Unnotify = () => Task.Run(() => { try { Notice.Remove("run"); } catch (Exception) { } })
                };
                app.SessionEnding += (s, e) => window.CloseWithoutAsking = true; // never hold up a shutdown
                ThreadPool.RegisterWaitForSingleObject(show, (s, timedOut) => ui(window.BringForward), null, Timeout.Infinite, false);
                session.Open();
                return app.Run(window);
            }
        }

        /// <summary>Shows the window that is already open. Only this newly started copy may hand over the foreground.</summary>
        static void BringForward(EventWaitHandle show) {
            show.Set();
            int me = Process.GetCurrentProcess().Id;
            var other = Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).FirstOrDefault(p => p.Id != me && p.MainWindowHandle != IntPtr.Zero);
            if (other != null) Native.SetForegroundWindow(other.MainWindowHandle);
        }

        static void Apologise(Exception e) {
            MessageBox.Show(App.Name + " ran into a problem and has to close. If an update was running, it may still finish on its own.\n\n" + (e == null ? "" : e.Message), App.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
