using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sorted {
    /// <summary>
    /// Can only administrators change an installed app? An update may start the app's own uninstaller. If any program could
    /// have replaced that one, it must not run as the system without the user knowing. Such apps ask for permission as usual.
    /// When in doubt, the answer is no. One thing it can't see: many apps never tell Windows their folder. Then only the uninstaller counts.
    /// </summary>
    static class Guarded {
        const FileSystemRights Move = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | (FileSystemRights)0x10000000; // the last one is "everything"
        const FileSystemRights Change = Move | FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteAttributes | (FileSystemRights)0x40000000; // and this one "write"

        /// <summary>For the window, which knows how Windows calls the app.</summary>
        public static bool App(AppItem app) { return All(Entries().Where(e => app.ProductCodes.Contains(e.Key, StringComparer.OrdinalIgnoreCase))); }

        /// <summary>For the helper, which only gets an id and asks winget for the names. winget cuts long ones off.</summary>
        public static bool App(IList<string> names) { return names.Count > 0 && names.All(n => All(Entries().Where(e => Same(e.Value["DisplayName"], n)))); }

        public static bool Same(string full, string listed) {
            full = Regex.Replace(full, @"\s+", " ").Trim(); listed = Regex.Replace(listed, @"\s+", " ").Trim();
            return listed.EndsWith("\u2026") ? listed.Length > 1 && full.StartsWith(listed.TrimEnd('\u2026').TrimEnd(), StringComparison.OrdinalIgnoreCase) : string.Equals(full, listed, StringComparison.OrdinalIgnoreCase);
        }

        static bool All(IEnumerable<KeyValuePair<string, Dictionary<string, string>>> entries) { var list = entries.ToList(); return list.Count > 0 && list.All(e => Entry(e.Value)); }

        static bool Entry(Dictionary<string, string> e) {
            var commands = new[] { e["UninstallString"], e["QuietUninstallString"] }.Where(c => c != "").ToList();
            return commands.Count > 0 && commands.All(Command) && (e["InstallLocation"] == "" || Path(e["InstallLocation"].Trim().Trim('"')));
        }

        static IEnumerable<KeyValuePair<string, Dictionary<string, string>>> Entries() {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var all = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
                    if (all == null) continue;
                    foreach (var name in all.GetSubKeyNames())
                        using (var key = all.OpenSubKey(name))
                            if (key != null) yield return new KeyValuePair<string, Dictionary<string, string>>(name, new[] { "DisplayName", "UninstallString", "QuietUninstallString", "InstallLocation" }.ToDictionary(v => v, v => (key.GetValue(v) as string ?? "").Trim()));
                }
        }

        public static bool Command(string command) { var program = Program(command); return program == "" || program != null && Path(program); }

        /// <summary>
        /// The program a command line starts. Empty for Windows' own msiexec, which is always found in its own folder.
        /// Null when the line could carry a second program, such as "cmd /c D:\x.bat": checking the first says nothing about that one.
        /// </summary>
        public static string Program(string command) {
            if (Regex.IsMatch(command, @"^""?msiexec(\.exe)?""?\s+/[xi]\s*\{[^}\s]*\}[^:\\]*$", RegexOptions.IgnoreCase)) return "";
            var m = Regex.Match(command, @"^(?:""(?<path>[^""]+)""|(?<path>.+?\.exe)(?=\s|$))(?<rest>.*)$", RegexOptions.IgnoreCase);
            if (!m.Success || Regex.IsMatch(m.Groups["rest"].Value, @"[A-Za-z]:[\\/]|\\\\")) return null;
            var path = m.Groups["path"].Value;
            return path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) ? null : path;
        }

        /// <summary>A file or folder that only administrators can change or replace, itself or through a folder above it.</summary>
        public static bool Path(string path) {
            try {
                if (!Regex.IsMatch(path, @"^[A-Za-z]:\\")) return false;
                var part = System.IO.Path.GetFullPath(path); if (part.Length > 3) part = part.TrimEnd('\\');
                bool file = File.Exists(part), inside = true;
                while (part != null) {
                    if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) return false; // leads somewhere else
                    if (!Closed(file ? (FileSystemSecurity)File.GetAccessControl(part) : Directory.GetAccessControl(part), inside ? Change : Move)) return false;
                    inside = file; file = false; // a program's own folder counts too, because it loads files from there
                    part = System.IO.Path.GetDirectoryName(part);
                }
                return true;
            } catch (Exception) { return false; }
        }

        static bool Closed(FileSystemSecurity s, FileSystemRights rights) {
            return Trusted((SecurityIdentifier)s.GetOwner(typeof(SecurityIdentifier))) && s.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .All(r => r.AccessControlType == AccessControlType.Deny || (r.PropagationFlags & PropagationFlags.InheritOnly) != 0 || (r.FileSystemRights & rights) == 0 || Trusted((SecurityIdentifier)r.IdentityReference));
        }

        /// <summary>The system, administrators, Windows' own services such as its installer, and "whoever made it" for things still to be made.</summary>
        static bool Trusted(SecurityIdentifier who) { return who.Value == "S-1-5-18" || who.Value == "S-1-5-32-544" || who.Value == "S-1-3-0" || who.Value.StartsWith("S-1-5-80-"); }
    }
}
