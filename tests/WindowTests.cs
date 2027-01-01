using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Sorted.Tests {
    /// <summary>
    /// Opens the real window off screen in every state. Set SORTED_SHOTS to a folder to also save a picture of each:
    ///   $env:SORTED_SHOTS = 'C:\shots'; .\build.ps1 -Test
    /// </summary>
    static class WindowTests {
        static readonly string[] States = {
            "home", "home-idle", "home-checking", "home-offline", "home-picked", "home-updating", "home-downloading", "home-refused", "home-summary", "home-clear", "home-new", "home-waiting", "home-unclear",
            "updates", "updates-checking", "updates-offline", "updates-picked", "updates-open", "updates-updating", "updates-downloading", "updates-connecting", "updates-stalled", "updates-refused", "updates-summary", "updates-restart", "updates-clear", "updates-skipped", "updates-closing", "updates-waiting", "updates-unclear",
            "history", "history-empty", "history-back", "settings", "settings-skips", "settings-new" };

        public static void LightScreens() { foreach (var s in States) Shoot(s, "light"); }
        public static void DarkScreens() { foreach (var s in States) Shoot(s, "dark"); }
        public static void HighContrastScreens() { foreach (var s in new[] { "home", "home-new", "updates-downloading", "updates-picked", "updates-summary", "updates-closing", "updates-waiting", "history-back", "settings" }) Shoot(s, "contrast"); }
        public static void NarrowAndScaled() {
            foreach (var s in States) Shoot(s, "light", 760, 600);
            Shoot("home", "light", scale: 1.5); Shoot("settings-new", "light", scale: 1.25); Shoot("updates-picked", "light", scale: 1.5); Shoot("updates-summary", "dark", scale: 1.25);
        }
        public static void WideScreens() { foreach (var s in new[] { "home", "updates-open", "updates-summary", "settings" }) { Shoot(s, "light", 1920, 1040); Shoot(s, "dark", 3440, 1400); } }

        public static void ResizingKeepsTicksFocusAndPlace() {
            var s = At("updates-open"); var w = Show(s, "light", 1000, 600);
            try {
                var boxes = Parts<CheckBox>(w).ToList(); var row = boxes[8]; var scroll = Named<ScrollViewer>(w, "UpdatesScroll");
                row.IsChecked = false; row.Focus(); Flush();
                scroll.ScrollToVerticalOffset(200); Flush();
                foreach (var width in new[] { 1600, 1000, 3000, 760 }) {
                    Page(w).Width = width; Flush();
                    Check.Equal(200.0, scroll.VerticalOffset, "scroll position at " + width);
                    Check.True(FocusManagerHas(w, row), "focus was lost at " + width);
                    Check.True(!s.Groups[0].Items[8].Selected && Parts<CheckBox>(w).SequenceEqual(boxes), "rows changed at " + width);
                    Check.Equal(width < 900, w.Narrow, "narrow at " + width);
                    double y = Named<Button>(w, "UpdatesMain").TranslatePoint(new Point(), Page(w)).Y; Check.True(y > 0 && y < 120, "the button stays in view at " + width);
                }
            } finally { Shut(w); }
        }

        public static void FocusFollowsTheScreen() {
            var s = At("home"); var w = Show(s, "light", 1200, 800);
            try {
                Check.Equal("HomeHead", Focused(w));
                Press(w, "HomeMain"); Flush(); Check.Equal(Screen.Summary, s.Screen); Check.Equal("UpdatesHead", Focused(w));
                var nav = Named<ListBox>(w, "Nav"); ((ListBoxItem)nav.Items[3]).Focus(); nav.SelectedIndex = 3; Flush();
                Check.Equal(Sorted.Page.Settings, s.Page); Check.True(FocusManagerHas(w, nav.Items[3]), "the sidebar should keep the keyboard");
                Named<TextBlock>(w, "SettingsHead").Focus(); s.Check(); Flush(); Check.Equal("SettingsHead", Focused(w));
            } finally { Shut(w); }
        }

        public static void HidingTheNoteKeepsTheKeyboardOnThePage() {
            var s = At("home-new"); var w = Show(s, "light", 1200, 800);
            try {
                Check.Equal("Update now to Sorted 99.0.0. Opens the download page", AutomationProperties.GetName(Named<Button>(w, "GetNew")));
                Named<Button>(w, "HideNew").Focus(); Press(w, "HideNew"); Flush();
                Check.Equal("HomeHead", Focused(w)); Check.Equal(false, Named<Button>(w, "GetNew").IsVisible);
            } finally { Shut(w); }
        }

        public static void ClosingMovesFocusToTheQuestionAndBack() {
            var s = At("updates-updating"); var w = Show(s, "light", 1200, 800);
            try {
                w.Close(); Flush();
                Check.True(w.IsVisible, "the window should stay open and ask"); Check.Equal("KeepUpdating", Focused(w));
                s.KeepUpdating(); Flush();
                Check.Equal("UpdatesHead", Focused(w));
            } finally { Shut(w); }
        }

        public static void ButtonsInsideListsWork() {
            var s = At("updates-summary"); var w = Show(s, "light", 1200, 800);
            try {
                Press(w, "Retry"); Flush();
                Check.True(s.Screen == Screen.Summary && s.Say == "Finished" && s.Updates.Sub.StartsWith("Discord was open"), "the retry should have run");
                Press(w, "UpdatesMain"); Flush(); Check.Equal(Screen.Updates, s.Screen); Check.Equal(Sorted.Page.Home, s.Page);
                Press(w, "Tile"); Flush(); Check.True(s.Page == Sorted.Page.Updates && s.Groups[0].Open, "the first tile opens Routine");
                Press(w, "All"); Check.Equal("1", s.Groups[0].Count);
            } finally { Shut(w); }
        }

        public static void SkippingFromTheMenuAndBack() {
            var s = At("updates"); var w = Show(s, "light", 1200, 800);
            try {
                var first = s.Groups[1].Items[0]; var more = Parts<Button>(w).First(b => b.Name == "More" && b.IsVisible); Check.True(more.DataContext == first, "the menu belongs to its row");
                var menu = w.MenuFor(more); Check.Equal("Skip this version,Always skip this app", string.Join(",", menu.Items.Cast<MenuItem>().Select(m => m.Header)));
                ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Flush();
                Check.True(first.Skipped && !more.IsVisible, "the row should be gone"); Check.True(Named<Border>(w, "Toast").IsVisible, "there should be a message");
                Press(w, "Undo"); Flush(); Check.True(first.Live && more.IsVisible, "the row should be back"); Check.Equal(false, Named<Border>(w, "Toast").IsVisible);
                s.Skip(first, true); s.Go(Sorted.Page.Settings); Flush(); Press(w, "StopSkipping"); Flush(); Check.True(first.Live, "settings should bring it back"); Check.Equal("SettingsHead", Focused(w));
            } finally { Shut(w); }
        }

        public static void NotesComeFirstInTheMenu() {
            var s = At("updates"); var w = Show(s, "light", 1200, 800);
            try {
                s.Groups[1].Items[0].Notes = "https://example.com/"; var more = Parts<Button>(w).First(b => b.Name == "More" && b.IsVisible);
                Check.Equal("What\u2019s new in 17.2-3,Skip this version,Always skip this app", string.Join(",", w.MenuFor(more).Items.Cast<MenuItem>().Select(m => m.Header)));
            } finally { Shut(w); }
        }

        public static void GoingBackStartsInTheHistoryAndAsks() {
            var s = At("history"); var w = Show(s, "light", 1200, 800);
            try {
                var more = Parts<Button>(w).Where(b => b.Name == "More" && b.IsVisible).ToList(); Check.Equal("Krita,ShareX", string.Join(",", more.Select(b => ((Line)b.DataContext).Name)), "not the one that was skipped");
                var menu = w.MenuFor(more[0]); Check.Equal("Go back to 5.2.3", string.Join(",", menu.Items.Cast<MenuItem>().Select(m => m.Header)));
                ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Flush(); Check.True(s.GoingBack, "asks"); Check.Equal("StayHere", Focused(w), "the harmless answer first");
                Press(w, "StayHere"); Flush(); Check.Equal(false, s.GoingBack); Check.Equal("HistoryHead", Focused(w)); Check.Equal(Screen.Updates, s.Screen);
                s.AskBack((Line)more[0].DataContext); Flush(); Press(w, "GoBack"); Flush(); Check.Equal("Back on krita 5.2.3", s.Updates.Head); Check.Equal(Sorted.Page.Updates, s.Page);
            } finally { Shut(w); }
        }

        public static void TheTaskbarFollowsTheRun() {
            foreach (var want in new[] { "updates None", "updates-downloading Normal", "updates-waiting Paused", "updates-summary None" }) {
                var parts = want.Split(' '); var s = At(parts[0]); var w = Show(s, "light", 1200, 800);
                try { Check.Equal(parts[1], w.TaskbarItemInfo.ProgressState.ToString(), parts[0]); if (s.Busy) Check.Equal(s.Part, w.TaskbarItemInfo.ProgressValue); } finally { Shut(w); }
            }
        }

        /// <summary>Someone in another window hears about it. Someone who looks at Sorted doesn't need to.</summary>
        public static void NewsGoesOutWhenNobodyIsLooking() {
            var s = At("updates"); var w = Show(s, "light", 1200, 800); var told = "";
            try { w.Notify = (head, text) => told += head + ";"; w.Unnotify = () => { }; w.Looking = () => true; s.UpdatesMain(); Flush(); Check.Equal("", told); } finally { Shut(w); }
            s = At("updates"); w = Show(s, "light", 1200, 800);
            try { w.Notify = (head, text) => told += head + ";"; w.Unnotify = () => { }; w.Looking = () => false; s.UpdatesMain(); Flush(); Check.Equal("Close Discord to update it;11 of 12 apps updated;", told); } finally { Shut(w); }
        }

        public static void SwitchesAndThemeWork() {
            var s = At("settings"); var w = Show(s, null, 1200, 800);
            try {
                foreach (var box in Parts<CheckBox>(w).ToList()) { bool was = box.IsChecked == true; box.IsChecked = !was; }
                Check.Equal("True,True,False,False", string.Join(",", s.Animations, s.Sounds, s.CheckOnOpen, s.TickRoutine)); Check.Equal(SystemParameters.ClientAreaAnimation, Motion.On);
                var dark = Named<RadioButton>(w, "ThemeDark"); dark.IsChecked = true; dark.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, dark)); Flush();
                Check.Equal("dark", s.Theme); if (!SystemParameters.HighContrast) Check.Equal(Color.FromRgb(0x13, 0x17, 0x15), ((SolidColorBrush)w.Background).Color);
            } finally { Shut(w); }
        }

        public static void PressingMakesTheRightSound() {
            var s = At("updates"); s.Sounds = true; var heard = new System.Collections.Generic.List<Sound>(); var before = Sounds.Out; Sounds.Out = heard.Add;
            var w = Show(s, "light", 1200, 800);
            try {
                Action<System.Windows.Controls.Primitives.ButtonBase> press = b => { typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(b, null); Flush(); };
                Action<string> expect = what => { Check.Equal(what, string.Join(",", heard)); heard.Clear(); };
                expect(""); var box = Parts<CheckBox>(w).First(); press(box); press(box); expect("On,Off");
                var header = Parts<System.Windows.Controls.Primitives.ToggleButton>(w).First(b => b.Name == "HeaderSite"); press(header); press(header); expect("Open,Close");
                Named<ListBox>(w, "Nav").SelectedIndex = 3; Flush(); expect("Tap");
                s.Go(Sorted.Page.Home); s.Check(); s.Groups[0].Open = true; Flush(); expect(""); // nothing sounds by itself
                press(Named<Button>(w, "HomeSecond")); expect("Tap");
                s.Sounds = false; press(Named<Button>(w, "HomeSecond")); expect("");
            } finally { Sounds.Out = before; Shut(w); }
        }

        public static void SoundsAreShortAndQuiet() {
            foreach (Sound sound in Enum.GetValues(typeof(Sound))) {
                var wave = Sounds.Wave(sound); Check.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4), "size in the header");
                var level = Enumerable.Range(0, (wave.Length - 44) / 2).Select(i => Math.Abs((int)BitConverter.ToInt16(wave, 44 + i * 2))).ToList();
                Check.True(level.Max() > 1000 && level.Max() < 5000, sound + " peaks at " + level.Max()); Check.True(level[0] == 0 && level.Skip(level.Count / 2).Max() < 30, sound + " should start and end in silence");
            }
        }

        // ---------- motion ----------

        public static void DropdownsGlideAndTurnAroundHalfway() {
            var s = At("updates"); s.Animations = true; var w = Show(s, "light", 1200, 800);
            try {
                if (!Motion.On) return; // Windows animations are off here
                var fold = Parts<Fold>(w).First(); Check.Equal(0.0, fold.Amount); Wait(400);
                s.Groups[0].Open = true; Until(() => fold.Amount > .3); double up = fold.Amount; Check.True(up < 1, "it should take its time, but was already at " + up);
                double tall = fold.ActualHeight;
                s.Groups[0].Open = false; Check.True(Math.Abs(fold.Amount - up) < .1, "it should turn around from where it is: " + up + " to " + fold.Amount);
                Until(() => fold.Amount == 0); Check.Equal(false, fold.Child.IsVisible, "closed rows can't be reached");
                s.Groups[0].Open = true; Until(() => fold.Amount == 1); Flush(); Check.True(fold.ActualHeight > tall && fold.ActualHeight > 600, "open rows show in full: " + fold.ActualHeight);
            } finally { Shut(w); }
        }

        public static void WithoutAnimationsNothingWaits() {
            var s = At("updates"); var w = Show(s, "light", 1200, 800);
            try { var fold = Parts<Fold>(w).First(); s.Groups[0].Open = true; Check.Equal(1.0, fold.Amount); s.Groups[0].Open = false; Check.Equal(0.0, fold.Amount); }
            finally { Shut(w); }
        }

        /// <summary>What looks ticked must be exactly what gets updated, and ticking a row must not replace the others.</summary>
        public static void EveryTickCounts() { TickAll(1000); }
        public static void EveryTickCountsWhenWide() { TickAll(1920); }
        static void TickAll(double width) {
            var s = At("updates-open"); var w = Show(s, "light", width, 1700);
            try {
                Press(w, "All"); Flush();
                var boxes = Parts<CheckBox>(w).ToList(); Check.Equal(19, boxes.Count);
                foreach (var round in new[] { true, false })
                    for (int i = 0; i < boxes.Count; i++) {
                        var row = (AppItem)boxes[i].DataContext; boxes[i].Focus();
                        ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(boxes[i])).Toggle(); Flush();
                        Check.Equal(round, row.Selected, row.Name);
                        int ticked = Parts<CheckBox>(w).Count(b => b.IsChecked == true), n = round ? i + 1 : boxes.Count - i - 1;
                        Check.Equal(n, ticked, "ticks on screen after " + row.Name);
                        Check.Equal(n == 0 ? "Nothing selected" : "Update " + n + (n == 1 ? " app" : " apps"), s.Updates.Main);
                        Check.True(boxes[i].IsKeyboardFocused || FocusManagerHas(w, boxes[i]), row.Name + " lost the keyboard focus");
                    }
                Check.True(Parts<CheckBox>(w).SequenceEqual(boxes), "the rows were rebuilt");
            } finally { Shut(w); }
        }

        // ---------- helpers ----------

        static bool FocusManagerHas(Window w, object part) { return ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(w), part); }
        static System.Collections.Generic.IEnumerable<T> Parts<T>(DependencyObject part) where T : DependencyObject {
            if (part is T) yield return (T)part;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) foreach (var b in Parts<T>(VisualTreeHelper.GetChild(part, i))) yield return b;
        }

        static T Named<T>(DependencyObject inside, string name) where T : FrameworkElement { return Parts<T>(inside).First(x => x.Name == name); }
        static void Wait(int ms) { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { Flush(); System.Threading.Thread.Sleep(5); } }
        static void Until(Func<bool> done) { var t = System.Diagnostics.Stopwatch.StartNew(); while (!done()) { Check.True(t.ElapsedMilliseconds < 5000, "waited too long"); Flush(); System.Threading.Thread.Sleep(1); } }

        static void Press(DependencyObject inside, string name) {
            var b = Parts<Button>(inside).First(x => x.Name == name && x.IsVisible);
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, b));
        }

        static string Focused(Window w) { var f = System.Windows.Input.FocusManager.GetFocusedElement(w) as FrameworkElement; return f == null ? "nothing" : f.Name; }

        /// <summary>A session driven to the given screen, with the updates from the approved design.</summary>
        static Session At(string state) {
            var e = new FakeEngine()
                .Add(Group.Routine, "7-Zip", "24.08", "24.09").Add(Group.Routine, "Audacity", "3.6.1", "3.7.0").Add(Group.Routine, "Bitwarden", "2026.9.0", "2026.10.1")
                .Add(Group.Routine, "Discord", "1.0.9", "1.0.10").Add(Group.Routine, "Firefox", "140.0.2", "141.0").Add(Group.Routine, "Git", "2.46.0", "2.47.1")
                .Add(Group.Routine, "Notepad++", "8.6.9", "8.7.1").Add(Group.Routine, "OBS Studio", "31.0.1", "31.1.0").Add(Group.Routine, "ripgrep", "14.1.0", "14.1.1").Add(Group.Routine, "VLC media player", "3.0.20", "3.0.21")
                .Add(Group.Routine, "Microsoft Visual C++ 2015-2022 Redistributable (x64)", "14.40.33810.0", "14.42.34433.0").Add(Group.Routine, "Microsoft Visual C++ 2015-2022 Redistributable (x86)", "14.40.33810.0", "14.42.34433.0")
                .Add(Group.Check, "PostgreSQL 17", "17.0-1", "17.2-3", why: "Holds your databases. Back them up first.").Add(Group.Check, "Docker Desktop", "4.36.0", "4.37.1", why: "Open right now. Quitting it stops your containers.")
                .Add(Group.Check, "HandBrake", "1.8.2", "4.0.0", why: "Big jump, 1 to 4. Check what changed first.").Add(Group.Check, "Blender", "4.2.1", "4.3.0", why: "Projects saved in 4.3 may not open in 4.2.")
                .Add(Group.Check, "Inkscape", "1.3.2", "1.4", why: "Projects saved in 1.4 may not open in 1.3.")
                .Add(Group.Unclear, "HWiNFO", "Unknown", "8.16", why: "Windows doesn\u2019t say which version you have. It may be 8.16 already.").Add(Group.Unclear, "Paint.NET", "< 5.1.0", "5.1.2", why: "Only a rough version is known. You may already have 5.1.2.");
            for (int i = 0; i < e.Updates.Count; i += 2) e.Updates[i].Icon = Tile(i); // half with an icon, half with a letter
            var parts = state.Split('-'); string page = parts[0], what = parts.Length > 1 ? parts[1] : "";
            if (what == "clear") e.Updates.Clear();
            if (what == "unclear") e.Updates.RemoveAll(a => a.Group != Group.Unclear);
            if (what == "offline") e.Problem = "You seem to be offline. Connect, then try again.";
            if (what == "refused") { e.Updates.ForEach(a => a.AllUsers = true); e.OnElevate = () => false; }

            var store = new Store { Animations = false, Sounds = false, Downloaded = what == "empty" || what == "idle" ? 0 : 1524713390 }; // pictures are of screens at rest
            if (what != "empty" && what != "idle")
                store.Runs.Add(new PastRun { When = DateTime.Today.AddDays(-1).AddHours(14.5), Apps = { new PastApp { Id = "krita", Name = "Krita", From = "5.2.3", To = "5.2.6", Ok = true }, new PastApp { Id = "sharex", Name = "ShareX", From = "16.1.0", To = "17.0.0", Ok = true }, new PastApp { Id = "zoom", Name = "Zoom", From = "1", To = "2", Note = "Skipped because it was open" } } });
            // Freezing drops every later step, which holds the window at that moment
            bool frozen = false;
            var s = new Session(e, a => a(), a => { if (!frozen) a(); }, store);
            e.Open.Add("Discord");
            if (what == "restart") { e.Open.Clear(); foreach (var a in e.Updates.Where(a => a.Name.Contains("Visual C++"))) e.Results[a.Id] = new UpgradeResult { Outcome = Outcome.NeedsRestart }; }
            if (what == "updating" || what == "closing") e.OnUpgrade = a => frozen = a.Id == "Firefox";
            if (what == "downloading") e.OnDownload = d => { if (e.Times("upgrade Firefox") > 0) { d(new DownloadState { Percent = 72, Speed = 4509715, CanSkip = true }); frozen = true; } };
            if (what == "connecting") e.OnDownload = d => { if (e.Times("upgrade Firefox") > 0) { d(new DownloadState { Started = true, Connecting = true, CanSkip = true }); frozen = true; } };
            if (what == "stalled") e.OnDownload = d => { if (e.Times("upgrade Firefox") > 0) { d(new DownloadState { Percent = 72, Stalled = true, Speed = 0, CanSkip = true }); frozen = true; } };
            if (what == "waiting") e.OnWait = apps => { frozen = true; return null; };
            if (what == "checking" && page == "home") frozen = true;
            if (what == "new") s.AskReleases = () => "[{\"tag_name\":\"v99.0.0\",\"draft\":false,\"prerelease\":false,\"assets\":[{\"name\":\"Sorted-99.0.0-setup.exe\"}]}]";
            if (what != "idle") s.Check();
            if (what == "checking" && page == "updates") { frozen = true; s.Check(); }
            if (what == "picked") s.Groups[1].Items[0].Selected = true;
            if (what == "unclear" && page == "updates") s.Groups[0].Items[0].Selected = true;
            if (what == "back") { e.OnPlan = (id, v) => new BackPlan { App = new AppItem { Id = id, Name = "Krita", From = "5.2.6", To = v, Newest = "5.2.6" } }; s.AskBack(s.History[0].Lines[0]); }
            if (what == "open") foreach (var g in s.Groups) g.Open = true;
            if (what == "skipped") s.Skip(s.Groups[1].Items[1], false);
            if (what == "skips") { s.Skip(s.Groups[1].Items[1], false); s.Skip(s.Groups[2].Items[0], true); s.HideToast(); }
            if (new[] { "updating", "downloading", "connecting", "stalled", "closing", "refused", "summary", "restart", "waiting" }.Contains(what)) s.UpdatesMain();
            if (what == "closing") s.MayClose();
            s.Go((Page)Enum.Parse(typeof(Page), page, true));
            return s;
        }

        /// <summary>Buttons side by side share one size, and none of them moves when its own text changes.</summary>
        public static void ButtonsKeepTheirSize() {
            foreach (var state in new[] { "home", "updates", "home-summary", "updates-summary", "updates-refused" })
                foreach (var width in new[] { 760.0, 1200.0 }) {
                    var w = Show(At(state), "light", width, 800);
                    try {
                        var pair = Parts<Button>(Page(w)).Where(b => b.IsVisible && (b.Name == "HomeSecond" || b.Name == "HomeMain" || b.Name == "UpdatesSecond" || b.Name == "UpdatesMain")).ToList();
                        Check.Equal(2, pair.Count, state); Check.Equal(pair[0].ActualWidth, pair[1].ActualWidth, state + " at " + width);
                        foreach (var b in pair) Check.Equal(40.0, b.ActualHeight, state + ": " + b.Name);
                    } finally { Shut(w); }
                }
            SameSize("updates-summary", s => s.Copied()); SameSize("updates-updating", s => s.UpdatesSecond());
        }
        static void SameSize(string state, Action<Session> press) {
            var s = At(state); var w = Show(s, "light", 1200, 800);
            try {
                var b = Parts<Button>(Page(w)).First(x => x.Name == "UpdatesSecond"); var text = (string)b.Content; double width = b.ActualWidth;
                press(s); Flush();
                Check.True((string)b.Content != text, state + ": the text should have changed"); Check.Equal(width, b.ActualWidth, state + ": " + text + " to " + b.Content);
            } finally { Shut(w); }
        }

        public static void ThemeMarkSitsOnTheChoice() {
            foreach (var pick in new[] { "ThemeAuto", "ThemeLight", "ThemeDark" }) {
                var s = At("settings"); s.Theme = pick == "ThemeAuto" ? "auto" : pick == "ThemeLight" ? "light" : "dark"; var w = Show(s, "light", 1200, 800);
                try {
                    var page = Page(w); var choice = Parts<RadioButton>(page).First(b => b.Name == pick); var mark = Parts<Border>(page).First(b => b.Name == "ThemeThumb");
                    Check.Equal(choice.TranslatePoint(new Point(), page), mark.TranslatePoint(new Point(), page), pick); Check.Equal(choice.RenderSize, mark.RenderSize, pick);
                } finally { Shut(w); }
            }
        }

        /// <summary>Text that forgot its theme colour falls back to black, which can't be read on dark.</summary>
        static void CheckColours(DependencyObject part, bool dark, string state) {
            var text = part as TextBlock;
            if (part is Border && ((Border)part).Name == "Toast") return; // the other way round on purpose
            if (text != null && text.IsVisible && text.Text != "" && text.Name != "Announcer") {
                var c = ((SolidColorBrush)text.Foreground).Color;
                bool onAccent = c == Color.FromRgb(0x0E, 0x1F, 0x1A) || c == Colors.White;
                Check.True(onAccent || (c.G > 120) == dark, state + ": \"" + text.Text + "\" has the wrong colour, " + c);
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) CheckColours(VisualTreeHelper.GetChild(part, i), dark, state);
        }

        static ImageSource Tile(int i) {
            var colour = Color.FromRgb((byte)(60 + i * 31 % 150), (byte)(80 + i * 53 % 110), (byte)(90 + i * 17 % 130));
            var d = new DrawingImage(new GeometryDrawing(new SolidColorBrush(colour), null, new EllipseGeometry(new Point(16, 16), 16, 16))); d.Freeze(); return d;
        }

        static MainWindow Show(Session s, string theme, double width, double height) {
            var w = new MainWindow(s, theme) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Width = 1000, Height = 700 };
            var page = (FrameworkElement)w.Content; w.Content = null;
            page.Width = width; page.Height = height; w.Content = new Canvas { Children = { page } };
            w.Show(); Flush();
            return w;
        }
        /// <summary>Windows won't make a window larger than the screen, so tests size the page inside it instead.</summary>
        static FrameworkElement Page(Window w) { return (FrameworkElement)((Canvas)w.Content).Children[0]; }

        static void Flush() { Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.ContextIdle); }
        /// <summary>Lays the window out for a picture's scale instead of this PC's, so that thin lines land on whole pixels.</summary>
        static void SetScale(Window w, double scale) {
            VisualTreeHelper.SetRootDpi(w, new DpiScale(scale, scale));
            foreach (var part in Parts<UIElement>(w)) { part.InvalidateMeasure(); part.InvalidateArrange(); part.InvalidateVisual(); }
            Flush();
        }
        static void Shut(MainWindow w) { w.CloseWithoutAsking = true; w.Close(); }

        static void Shoot(string state, string theme, double width = 1200, double height = 800, double scale = 1) {
            var w = Show(At(state), theme, width, (state == "updates-open" || state == "settings-new") && width == 1200 ? 1600 : height);
            try {
                SetScale(w, scale);
                var page = Page(w);
                var headline = Parts<TextBlock>(page).First(t => t.IsVisible && t.Name.EndsWith("Head"));
                Check.True(headline.Text != "" && headline.ActualHeight > 0, state + ": the headline is missing");
                foreach (var b in Parts<Button>(page).Where(b => b.IsVisible && b.Name != "More")) {
                    double left = b.TranslatePoint(new Point(), page).X; Check.True(left >= 0 && left + b.ActualWidth <= page.ActualWidth + 1, state + " at " + width + ": " + b.Name + " doesn't fit");
                }
                if (theme != "contrast") CheckColours(page, theme == "dark", state);

                var picture = new RenderTargetBitmap((int)(page.ActualWidth * scale), (int)(page.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                var back = new DrawingVisual();
                using (var d = back.RenderOpen()) d.DrawRectangle(w.Background, null, new Rect(0, 0, page.ActualWidth, page.ActualHeight));
                picture.Render(back); picture.Render(page);
                var folder = Environment.GetEnvironmentVariable("SORTED_SHOTS");
                if (string.IsNullOrEmpty(folder)) return;
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture));
                using (var f = File.Create(Path.Combine(folder, state + "-" + theme + (width < 1200 ? "-narrow" : width > 1200 ? "-" + width : "") + (scale > 1 ? "-" + scale * 100 : "") + ".png"))) png.Save(f);
            } finally { Shut(w); }
        }
    }
}
