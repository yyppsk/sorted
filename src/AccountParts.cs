using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace Sorted {
    /// <summary>
    /// Some apps have a small part that Windows keeps for each account, such as their entry in the Share menu. The app's
    /// installer adds it, but only for the account it runs as. That's the system for the helper that asks only once, or
    /// someone else when they approved the prompt with their password. The part then lies in the app's folder, ready but unused. This adds it, with the user's own rights and no more.
    ///
    /// It only touches a part that this account already had, in the folder it already came from, and only if the update
    /// brought a newer one or took the old one away. Windows checks the publisher's signature, and nothing is closed for it.
    /// </summary>
    static class AccountParts {
        /// <summary>One part this account has, and the file in the app's folder that it can be added from.</summary>
        public sealed class Part {
            public string Name, Publisher, Architecture, Folder;
            public Version Version;
            /// <summary>Null when the folder has no file for this part.</summary>
            public string File; public Version FileVersion;
            public bool Same(Part p) { return p.Name == Name && p.Publisher == Publisher && p.Architecture == Architecture; }
        }

        /// <summary>What this account has now. Empty on a Windows too old for such parts.</summary>
        public static List<Part> Look() {
            try { var parts = Added(); foreach (var p in parts) Find(p); return parts; }
            catch (Exception e) { Trace.WriteLine("account parts: " + e.Message); return new List<Part>(); }
        }

        /// <summary>Adds what an update left out. The app itself is updated by now, so nothing that goes wrong here may spoil that.</summary>
        public static void Finish(List<Part> before) {
            if (before.Count == 0) return;
            try {
                var now = Added();
                foreach (var had in before) {
                    var offer = new Part { Name = had.Name, Publisher = had.Publisher, Architecture = had.Architecture, Folder = had.Folder }; Find(offer);
                    if (!LeftOut(had, now.FirstOrDefault(had.Same), offer)) continue;
                    try { Add(offer); } catch (Exception e) { Trace.WriteLine("account part " + had.Name + ": " + e.Message); }
                }
            } catch (Exception e) { Trace.WriteLine("account parts: " + e.Message); }
        }

        /// <param name="now">Null when this account doesn't have the part any more.</param>
        /// <param name="offer">What the app's folder has for it now.</param>
        public static bool LeftOut(Part had, Part now, Part offer) {
            if (offer.File == null || offer.FileVersion < had.Version) return false;
            if (now == null) return true;
            // An older part that was there before this update is not this update's doing
            return now.Version < offer.FileVersion && (had.FileVersion == null || had.FileVersion < offer.FileVersion);
        }

        /// <summary>Looks in the folder itself and no deeper, which is where these files have to be next to the app's own.</summary>
        static void Find(Part p) {
            p.File = null; p.FileVersion = null;
            if (!Directory.Exists(p.Folder)) return;
            foreach (var file in Directory.GetFiles(p.Folder).Where(f => f.EndsWith(".msix", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".appx", StringComparison.OrdinalIgnoreCase))) {
                var found = Read(file);
                if (found == null || !found.Same(p) || p.FileVersion != null && p.FileVersion >= found.Version) continue;
                p.File = file; p.FileVersion = found.Version;
            }
        }

        /// <summary>Reads who a package says it is. Null for anything that isn't a part of this kind.</summary>
        public static Part Read(string file) {
            try {
                using (var zip = ZipFile.OpenRead(file)) {
                    var manifest = zip.GetEntry("AppxManifest.xml");
                    if (manifest == null || manifest.Length > 1 << 20) return null;
                    using (var stream = manifest.Open()) using (var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit })) {
                        var root = XDocument.Load(xml).Root;
                        if (!root.Descendants().Any(e => e.Name.LocalName == "AllowExternalContent" && e.Value.Trim() == "true")) return null;
                        var id = root.Elements().First(e => e.Name.LocalName == "Identity");
                        return new Part { Name = (string)id.Attribute("Name"), Publisher = (string)id.Attribute("Publisher"), Architecture = ((string)id.Attribute("ProcessorArchitecture") ?? "neutral").ToLowerInvariant(), Version = Version.Parse((string)id.Attribute("Version")), File = file };
                    }
                }
            } catch (Exception) { return null; } // broken, locked or not a package
        }

        // Kept apart, so that a Windows without these parts only fails here
        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<Part> Added() {
            var parts = new List<Part>();
            foreach (var p in new PackageManager().FindPackagesForUser("")) {
                string folder; try { folder = p.EffectiveExternalPath; } catch (Exception) { continue; }
                // Only a folder on this PC, never one on the network
                if (string.IsNullOrEmpty(folder) || !(folder.Length > 3 && folder[1] == ':' && folder[2] == '\\')) continue;
                var v = p.Id.Version;
                parts.Add(new Part { Name = p.Id.Name, Publisher = p.Id.Publisher, Architecture = p.Id.Architecture.ToString().ToLowerInvariant(), Folder = folder, Version = new Version(v.Major, v.Minor, v.Build, v.Revision) });
            }
            return parts;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Add(Part part) {
            // In use means later: Windows then finishes it once nothing needs the old one
            var how = new AddPackageOptions { ExternalLocationUri = new Uri(part.Folder), DeferRegistrationWhenPackagesAreInUse = true };
            var adding = new PackageManager().AddPackageByUriAsync(new Uri(part.File), how);
            for (var time = Stopwatch.StartNew(); adding.Status == AsyncStatus.Started; Thread.Sleep(100)) if (time.Elapsed > TimeSpan.FromMinutes(1)) throw new TimeoutException("Windows took too long.");
            if (adding.Status == AsyncStatus.Error) throw adding.ErrorCode;
        }
    }
}
