using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Sorted {
    /// <summary>
    /// The admin half of the app. The window never runs as admin. It starts a second copy of this program, which takes
    /// "upgrade this id" requests over a private pipe until the run ends. Windows asks for permission each time, unless
    /// the user chose to be asked only once (see <see cref="Sorted.Quiet"/>).
    /// The helper that asks each time also takes "back", to return to an older version. The one that asks only once never
    /// does, because an older version can have holes that were closed since. Both take "skip", which lets go of the app
    /// that is downloading. The helper checks every id itself, and builds the winget command itself.
    /// </summary>
    sealed class Helper : IDisposable {
        public const int Declined = 1223;
        /// <summary>Said first. A helper that was set up by an older Sorted stays behind, so both sides have to speak the same way.</summary>
        const string Hello = "sorted 1";
        /// <summary>The quiet helper's answer for an app that has to ask for permission after all.</summary>
        public const int AskFirst = -3;
        /// <summary>An installer nobody can see may wait for an answer nobody can give.</summary>
        static readonly TimeSpan Longest = TimeSpan.FromMinutes(60);
        /// <summary>A quiet helper that gets nothing to do goes away. Long, because one run may have slow apps in between that don't need it.</summary>
        static readonly TimeSpan Idle = TimeSpan.FromHours(4);
        NamedPipeServerStream pipe; StreamReader reader; StreamWriter writer;

        static string Me { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        /// <summary>Starts the helper with a permission prompt. Null when the user says no to it.</summary>
        public static Helper Launch() {
            return Open(name => {
                try { using (var started = Process.Start(new ProcessStartInfo(Me, "--helper " + name) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) { int id = started.Id; return pid => pid == id; } }
                catch (Win32Exception e) { if (e.NativeErrorCode == Declined) return null; throw; }
            });
        }

        /// <summary>Starts the helper that the user allowed earlier. It runs where services do, out of reach of the user's own programs.</summary>
        /// <param name="any">Also one from another version. Every version understands "remove", and that must stay so.</param>
        public static Helper LaunchQuietly(bool any = false) {
            var helper = Open(name => { Quiet.Start(name); return pid => Native.Session(pid) == 0; }, any);
            helper.quiet = true;
            return helper;
        }
        bool quiet;

        /// <summary>False for a quiet helper that an older Sorted set up. It wouldn't listen in the middle of an update.</summary>
        public bool CanSkip { get; private set; }
        /// <summary>Lets go of the app that is downloading. Too late once its installer runs.</summary>
        public void Skip() { lock (one) if (pipe != null) writer.WriteLine("skip"); }
        readonly object one = new object();

        /// <summary><paramref name="start"/> gets the pipe's name, and returns how to recognise the helper that answers.</summary>
        static Helper Open(Func<string, Func<int, bool>> start, bool any = false) {
            var name = "sorted-" + Guid.NewGuid().ToString("N");
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            // The system account counts as one, and a standard user may approve the prompt with another person's admin account
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            var h = new Helper { pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security) };
            try {
                var expected = start(name);
                if (expected == null) { h.Dispose(); return null; }
                var wait = h.pipe.BeginWaitForConnection(null, null);
                if (!wait.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(20))) throw new TimeoutException("The update helper didn't start.");
                h.pipe.EndWaitForConnection(wait);
                uint client;
                if (!Native.GetNamedPipeClientProcessId(h.pipe.SafePipeHandle.DangerousGetHandle(), out client) || !expected((int)client)) throw new InvalidOperationException("Something else answered as the update helper.");
                h.reader = new StreamReader(h.pipe, new UTF8Encoding(false));
                h.writer = new StreamWriter(h.pipe, new UTF8Encoding(false)) { AutoFlush = true };
                var hello = h.reader.ReadLineAsync();
                if (!hello.Wait(TimeSpan.FromSeconds(20)) || hello.Result != Hello && !(any && (hello.Result ?? "").StartsWith("sorted "))) throw new InvalidOperationException("The update helper is from another version of Sorted.");
                if (hello.Result == Hello) {
                    // An older one answers this like anything it doesn't know
                    h.writer.WriteLine("can skip"); var can = h.reader.ReadLineAsync();
                    if (!can.Wait(TimeSpan.FromSeconds(20))) throw new TimeoutException("The update helper doesn't answer.");
                    h.CanSkip = can.Result == "exit 1";
                }
                return h;
            } catch { h.Dispose(); throw; }
        }

        public int Upgrade(string id, Action<string> onLine) { return Ask("upgrade " + id, onLine); }
        public int Back(string id, string version, bool anyScope, Action<string> onLine) { return Ask("back " + (anyScope ? "any " : "machine ") + id + " " + version, onLine); }

        int Ask(string request, Action<string> onLine) {
            if (pipe == null) throw new InvalidOperationException("An earlier update didn\u2019t finish.");
            lock (one) writer.WriteLine(request);
            var end = DateTime.UtcNow + Longest;
            while (true) {
                var next = reader.ReadLineAsync();
                if (quiet) {
                    var left = end - DateTime.UtcNow;
                    // Letting go of the pipe doesn't stop the installer. It only means that nobody waits for it any more.
                    if (left <= TimeSpan.Zero || !next.Wait(left)) { Dispose(); throw new TimeoutException("It took more than an hour, so Sorted stopped waiting. The installer may still be running."); }
                }
                var line = next.GetAwaiter().GetResult();
                if (line == null) throw new EndOfStreamException("The update helper closed.");
                if (line.StartsWith("exit ")) return int.Parse(line.Substring(5));
                if (line.StartsWith("line ")) onLine(line.Substring(5));
            }
        }

        /// <summary>Only the quiet helper knows this one.</summary>
        public void Remove() { writer.WriteLine("remove"); reader.ReadLine(); }

        public void Dispose() { if (pipe != null) { pipe.Dispose(); pipe = null; } } // the helper exits when the pipe closes

        // ---------- the admin side ----------

        public static int Serve(string name) { return Talk(name, Me, null); }

        /// <summary>The answer of <see cref="Talk"/> when the quiet helper was asked to take itself away.</summary>
        public const int Leave = 10;

        /// <summary>
        /// Takes requests until the window closes the pipe. With <paramref name="only"/>, just from that program.
        /// The quiet helper passes <paramref name="allowed"/>, and stops as soon as that says no.
        /// </summary>
        public static int Talk(string name, string only, Func<bool> allowed) {
            bool quiet = allowed != null;
            // Identification: the other side may see who this is, but never act as it
            using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification)) {
                pipe.Connect(10000);
                uint server;
                if (!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out server)) return 2;
                if (only != null && !string.Equals(Native.ProcessPath((int)server), only, StringComparison.OrdinalIgnoreCase)) return 3; // only take orders from this same program
                var reader = new StreamReader(pipe, new UTF8Encoding(false));
                var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                // winget has to be read to the end even when nobody listens any more, or it would get stuck halfway through an install
                bool alone = false;
                Action<string> say = line => {
                    if (alone) return;
                    var said = writer.WriteLineAsync(line);
                    alone = Task.WaitAny(new[] { said }, 10000) < 0 || said.Exception != null;
                };
                say(Hello);
                Task<string> next = null;
                while (!alone) {
                    next = next ?? reader.ReadLineAsync();
                    if (Task.WaitAny(new Task[] { next }, quiet ? (int)Idle.TotalMilliseconds : -1) < 0 || next.Exception != null || next.Result == null) break; // the window is gone
                    var request = next.Result; next = null;
                    if (request == "skip") continue; // that app was already done
                    if (request == "can skip") { say("exit 1"); continue; }
                    if (quiet && request == "remove") { say("exit 0"); return Leave; }
                    if (quiet && !allowed()) break;
                    string id = request.StartsWith("upgrade ") ? request.Substring(8) : null, version = null, scope = null;
                    if (request.StartsWith("back ") && !quiet) {
                        var words = request.Split(' ');
                        if (words.Length == 4 && (words[1] == "machine" || words[1] == "any") && WingetText.IsSafeVersion(words[3])) { scope = words[1] == "any" ? "" : "machine"; id = words[2]; version = words[3]; }
                    }
                    if (!WingetText.IsSafeId(id)) { say("exit -1"); continue; }
                    int code;
                    // Listens on during the update, for "skip". Any other request waits for its turn
                    var skip = new ManualResetEvent(false);
                    next = reader.ReadLineAsync(); next.ContinueWith(t => { if (t.Result == "skip") skip.Set(); }, TaskContinuationOptions.OnlyOnRanToCompletion);
                    try { code = version != null ? Winget.Back(id, version, scope, line => say("line " + line), skip).ExitCode : quiet && !Guarded.App(Winget.Names(id)) ? AskFirst : Winget.Upgrade(id, line => say("line " + line), quiet, skip).ExitCode; }
                    catch (Exception e) { say("line " + e.Message); code = -1; }
                    say("exit " + code);
                }
            }
            return 0;
        }
    }
}
