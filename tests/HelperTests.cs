using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;

namespace Sorted.Tests {
    /// <summary>
    /// Runs the admin helper's own loop here, without admin rights. These tests only ever send requests the helper
    /// must refuse, so winget never starts.
    /// </summary>
    static class HelperTests {
        static readonly string[] Bad = { "--all", "-h", "No.Such.App --all", "No.Such.App;calc", "No.Such.App\"", "", " No.Such.App", "No\\Such" };

        public static void TheWingetCommandIsFixed() {
            var a = Winget.UpgradeArguments("No.Such+App_1-x");
            Check.True(a.StartsWith("upgrade --id No.Such+App_1-x --exact --source winget "), a);
            foreach (var never in new[] { "--force", "--ignore-security-hash", "--all", "--override", "--custom", "--uninstall-previous" }) Check.True(!a.Contains(never), "must never use " + never);
        }

        public static void TheWingetCommandRefusesUnsafeIds() {
            foreach (var id in Bad) {
                bool threw = false;
                try { Winget.UpgradeArguments(id); } catch (ArgumentException) { threw = true; }
                Check.True(threw, "should refuse '" + id + "'");
            }
        }

        public static void TheHelperRefusesEverythingButSafeIds() {
            var name = "sorted-test-" + Guid.NewGuid().ToString("N");
            using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous)) {
                var served = Task.Run(() => Helper.Serve(name));
                Connect(pipe);
                var reader = new StreamReader(pipe, new UTF8Encoding(false));
                var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                Check.Equal("sorted 1", Hear(reader, "a hello"));
                foreach (var id in Bad) {
                    Check.True(!WingetText.IsSafeId(id), "stop before sending '" + id + "'");
                    Check.Equal("exit -1", Ask(reader, writer, "upgrade " + id), id);
                }
                foreach (var request in new[] { "", "format-disk", "UPGRADE No.Such.App", "install No.Such.App", "uninstall No.Such.App", "upgrade", " upgrade No.Such.App", "remove" })
                    Check.Equal("exit -1", Ask(reader, writer, request), "'" + request + "'");
                Check.Equal("exit 1", Ask(reader, writer, "can skip"), "it can skip");
                writer.WriteLine("skip"); // comes too late, so there's nothing to answer
                Check.Equal("exit 1", Ask(reader, writer, "can skip"), "and still listens");
                pipe.Dispose();
                Check.True(served.Wait(5000), "the helper should stop when the window goes away");
                Check.Equal(0, served.Result, "exit code");
            }
        }

        /// <summary>The helper only takes orders from another copy of this program.</summary>
        public static void TheHelperRefusesOtherPrograms() {
            var name = "sorted-test-" + Guid.NewGuid().ToString("N");
            var script = "$p = New-Object System.IO.Pipes.NamedPipeServerStream('" + name + "'); $p.WaitForConnection(); Start-Sleep -Seconds 10";
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"" + script + "\"") { UseShellExecute = false, CreateNoWindow = true };
            using (var other = Process.Start(info)) {
                try { Check.Equal(3, Helper.Serve(name), "exit code"); }
                finally { other.Kill(); other.WaitForExit(); }
            }
        }

        /// <summary>The one that Windows starts without asking. Here it runs as an ordinary user, so it must not do anything at all.</summary>
        public static void TheQuietHelperOnlyWorksForWindows() {
            Check.Equal(2, Quiet.Serve("S-1-5-21-1-2-3-1001", "sorted-" + Guid.NewGuid().ToString("N")));
        }

        /// <summary>These go into a task that runs as the system. All of them are refused before anything is touched.</summary>
        public static void TheQuietHelperIsOnlySetUpForAPerson() {
            foreach (var user in new[] { "", "me", "S-1-5-21-1-2-3-1001)(A;;FA;;;WD", "S-1-5-21-1-2-3-1001 --helper", "S-1-5-21\n", "WD", "S-1", "S-1-1-0", "S-1-5-11", "S-1-5-32-545", "S-1-5-21-1-2-3-1001" }) Check.Equal(2, Quiet.Set(user), "'" + user + "'");
        }

        static string Ask(StreamReader reader, StreamWriter writer, string request) {
            writer.WriteLine(request);
            return Hear(reader, "an answer to '" + request + "'");
        }
        static string Hear(StreamReader reader, string what) {
            var answer = reader.ReadLineAsync();
            Check.True(answer.Wait(5000), "didn't hear " + what);
            return answer.Result;
        }
        static void Connect(NamedPipeServerStream pipe) {
            var wait = pipe.BeginWaitForConnection(null, null);
            Check.True(wait.AsyncWaitHandle.WaitOne(5000), "the helper didn't connect");
            pipe.EndWaitForConnection(wait);
        }
    }
}
