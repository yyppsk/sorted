using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Sorted {
    /// <summary>
    /// Replaces this Sorted with a newer one: downloads the installer, checks it against the fingerprint GitHub lists for
    /// it, and starts it. Only when the user presses the button. Needs no admin rights, because Sorted is installed per user.
    /// </summary>
    public class Updater {
        const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F0C2D1B-5E0B-4B53-9C7A-3D1E8A42F7C5}_is1";
        const long MostBytes = 100 * 1024 * 1024;

        static string Folder { get { return Path.Combine(Path.GetTempPath(), "Sorted.Update"); } }

        /// <summary>False for a copy from the zip. The installer would put a second Sorted next to that one.</summary>
        public virtual bool CanInstall {
            get {
                try {
                    using (var key = Registry.CurrentUser.OpenSubKey(Entry)) {
                        var where = key == null ? null : key.GetValue("InstallLocation") as string;
                        return !string.IsNullOrEmpty(where) && string.Equals(Path.GetFullPath(where).TrimEnd('\\'), AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                    }
                } catch (Exception) { return false; }
            }
        }

        /// <summary>Made from the version, like the page's address, so an answer from GitHub can't point anywhere else.</summary>
        public static string Address(string version) { return "https://github.com/yyppsk/sorted/releases/download/v" + version + "/" + Releases.SetupName(version); }

        /// <summary>Downloads the installer and says where it is.</summary>
        public virtual string Get(string version, Action<int> percent) {
            var file = Path.Combine(Folder, Releases.SetupName(version));
            Releases.Try(4, () => { CleanUp(); Directory.CreateDirectory(Folder); Download(Address(version), file, percent); });
            return file;
        }

        /// <summary>Checks the installer and starts it. It waits for this Sorted to close. Throws when anything isn't right.</summary>
        public virtual void Start(string file, string fingerprint) {
            // Held open from the check until it runs, so that what was checked is what starts
            using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (!Matches(held, fingerprint)) throw new InvalidDataException("The download doesn\u2019t match its fingerprint.");
                using (Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE") { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory })) { }
            }
        }

        public static void Download(string address, string file, Action<int> percent) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var ask = (HttpWebRequest)WebRequest.Create(address);
            ask.UserAgent = App.Name; ask.Timeout = ask.ReadWriteTimeout = 15000;
            using (var answer = ask.GetResponse())
            using (var from = answer.GetResponseStream())
            using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                long size = answer.ContentLength, got = 0; int last = -1, n; var part = new byte[65536];
                while ((n = from.Read(part, 0, part.Length)) > 0) {
                    to.Write(part, 0, n); got += n;
                    if (got > MostBytes) throw new InvalidDataException("The download is too long.");
                    int now = size > 0 ? (int)Math.Min(100, got * 100 / size) : 0;
                    if (now != last) percent(last = now);
                }
            }
        }

        public static bool Matches(Stream file, string fingerprint) {
            using (var sha = SHA256.Create())
                return fingerprint != "" && string.Equals(BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""), fingerprint, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Removes what an earlier update left behind. The installer can't delete itself while it runs.</summary>
        public static void CleanUp() { try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
