using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Sorted {
    /// <summary>
    /// Windows notifications. An app without a package has to tell Windows its name and picture first, which takes two
    /// keys for this user and one file. They are made with the first notification, and the uninstaller takes them away.
    /// </summary>
    static class Notice {
        const string Id = "Sorted.Updates", Link = "sorted-updates", Together = "sorted";
        const string Look = @"Software\Classes\AppUserModelId\" + Id, Opens = @"Software\Classes\" + Link;
        static readonly object gate = new object();

        static string Data { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.Name); } }
        static string Picture { get { return Path.Combine(Data, "notification.png"); } }

        public static void Register() {
            lock (gate) {
                Directory.CreateDirectory(Data);
                using (var icon = typeof(Notice).Assembly.GetManifestResourceStream("Sorted.ico")) {
                    var largest = BitmapDecoder.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(largest));
                    using (var file = File.Create(Picture)) png.Save(file);
                }
                using (var key = Registry.CurrentUser.CreateSubKey(Look)) { key.SetValue("DisplayName", App.Name); key.SetValue("IconUri", Picture); }
                // A click on the notification opens this address. Nothing in the address is passed on, so all it can do is open Sorted
                using (var key = Registry.CurrentUser.CreateSubKey(Opens)) { key.SetValue("", "URL:" + App.Name); key.SetValue("URL Protocol", ""); }
                using (var key = Registry.CurrentUser.CreateSubKey(Opens + @"\shell\open\command")) key.SetValue("", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
            }
        }

        /// <summary>A notification that is still in the list couldn't open Sorted any more, and Windows would offer the Store instead. So those go too.</summary>
        public static void Unregister() {
            lock (gate) {
                try { Clear(); } catch (Exception) { } // there may never have been one
                Registry.CurrentUser.DeleteSubKeyTree(Look, false); Registry.CurrentUser.DeleteSubKeyTree(Opens, false);
                File.Delete(Picture);
            }
        }

        // These three are kept apart, so that a Windows without these parts only fails here

        /// <param name="tag">A notification replaces the last one with the same tag, instead of piling up.</param>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Show(string head, string text, string tag) {
            var xml = new XmlDocument();
            xml.LoadXml("<toast activationType=\"protocol\" launch=\"" + Link + ":\"><visual><binding template=\"ToastGeneric\"><text>" + SecurityElement.Escape(head) + "</text><text>" + SecurityElement.Escape(text) + "</text></binding></visual><audio silent=\"true\"/></toast>");
            ToastNotificationManager.CreateToastNotifier(Id).Show(new ToastNotification(xml) { Tag = tag, Group = Together });
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Remove(string tag) { ToastNotificationManager.History.Remove(tag, Together, Id); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Clear() { ToastNotificationManager.History.Clear(Id); }
    }
}
