using System;
using System.IO;
using System.IO.Compression;
using Part = Sorted.AccountParts.Part;

namespace Sorted.Tests {
    static class AccountPartsTests {
        static Part Had(string version, string file) { return new Part { Name = "App", Publisher = "CN=Me", Architecture = "x64", Version = Version.Parse(version), File = file == null ? null : "a.msix", FileVersion = file == null ? null : Version.Parse(file) }; }
        static Part Offer(string file) { return Had("0.0.0.0", file); }

        public static void APartTheUpdateLeftOutIsAdded() {
            Check.True(AccountParts.LeftOut(Had("1.18.2.0", "1.18.2.0"), Had("1.18.2.0", null), Offer("1.19.1.0")), "still the old one");
            Check.True(AccountParts.LeftOut(Had("1.18.2.0", "1.18.2.0"), null, Offer("1.19.1.0")), "taken away, and not put back");
            Check.True(AccountParts.LeftOut(Had("1.18.2.0", null), Had("1.18.2.0", null), Offer("1.19.1.0")), "the folder had no file before");
        }

        public static void NothingElseIsTouched() {
            Check.Equal(false, AccountParts.LeftOut(Had("1.0.0.0", "1.0.0.0"), Had("2.0.0.0", null), Offer("2.0.0.0")), "the installer did it itself");
            Check.Equal(false, AccountParts.LeftOut(Had("1.0.0.0", "1.0.0.0"), Had("1.0.0.0", null), Offer("1.0.0.0")), "another app was updated");
            Check.Equal(false, AccountParts.LeftOut(Had("1.0.0.0", "2.0.0.0"), Had("1.0.0.0", null), Offer("2.0.0.0")), "it was behind before this update");
            Check.Equal(false, AccountParts.LeftOut(Had("1.0.0.0", "1.0.0.0"), null, Offer(null)), "the app has no such part any more");
            Check.Equal(false, AccountParts.LeftOut(Had("2.0.0.0", "2.0.0.0"), null, Offer("1.0.0.0")), "never an older one");
        }

        public static void OnlyTheSamePartFromTheSamePublisherCounts() {
            foreach (var other in new[] { new Part { Name = "Other", Publisher = "CN=Me", Architecture = "x64" }, new Part { Name = "App", Publisher = "CN=You", Architecture = "x64" }, new Part { Name = "App", Publisher = "CN=Me", Architecture = "arm64" } })
                Check.Equal(false, Had("1.0.0.0", null).Same(other), other.Name + " " + other.Publisher + " " + other.Architecture);
        }

        public static void PackagesSayWhoTheyAre() {
            const string id = "<Identity Name=\"App\" Publisher=\"CN=Me\" Version=\"1.2.3.0\" ProcessorArchitecture=\"x64\"/>", outside = "<Properties><u:AllowExternalContent>true</u:AllowExternalContent></Properties>";
            var part = Read("<Package xmlns=\"p\" xmlns:u=\"u\">" + id + outside + "</Package>");
            Check.True(part != null && part.Same(Had("1.0.0.0", null)), "is read"); Check.Equal(new Version(1, 2, 3, 0), part.Version, "version");
            Check.Equal(null, Read("<Package xmlns=\"p\">" + id + "</Package>"), "a whole app, not a part");
            Check.Equal(null, Read("<Package xmlns=\"p\" xmlns:u=\"u\">" + outside + "</Package>"), "without a name");
            Check.Equal(null, Read("<!DOCTYPE x [<!ENTITY a \"b\">]><Package xmlns=\"p\" xmlns:u=\"u\">" + id + outside + "</Package>"), "with its own definitions");
            Check.Equal(null, Read(null), "without a manifest");
            Check.Equal(null, AccountParts.Read(typeof(AccountPartsTests).Assembly.Location), "not a package");
        }

        static Part Read(string manifest) {
            var file = Path.Combine(Path.GetTempPath(), "sorted part " + Guid.NewGuid().ToString("N") + ".msix");
            try {
                using (var zip = ZipFile.Open(file, ZipArchiveMode.Create)) using (var w = new StreamWriter(zip.CreateEntry(manifest == null ? "other.txt" : "AppxManifest.xml").Open())) w.Write(manifest);
                return AccountParts.Read(file);
            } finally { File.Delete(file); }
        }

        /// <summary>Only looks. What it finds depends on the PC, but it has to be readable without admin rights.</summary>
        public static void LookingNeverFails() {
            foreach (var p in AccountParts.Look()) Check.True(p.Name != "" && p.Publisher != "" && p.Version != null && Path.IsPathRooted(p.Folder), p.Name);
            AccountParts.Finish(AccountParts.Look()); // nothing was updated in between, so nothing may happen
        }
    }
}
