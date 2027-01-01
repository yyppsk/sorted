using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Sorted {
    /// <summary>The only window. Its layout is MainWindow.xaml; what it shows comes from <see cref="Session"/>.</summary>
    public class MainWindow : Window {
        readonly Session session;
        readonly FrameworkElement root;
        readonly string fixedTheme;
        readonly DispatcherTimer toastTime = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        Screen shown; Page? page; string said; bool asking, offered, awake; int toasts;

        public bool CloseWithoutAsking;
        /// <summary>How news reaches a user who is in another window, and how it goes away again. Left out in the tests.</summary>
        public Action<string, string> Notify;
        public Action Unnotify;
        public Func<bool> Looking;
        bool notified;

        /// <summary>Too little room for the names in the sidebar, so it only shows icons.</summary>
        public static readonly DependencyProperty NarrowProperty = DependencyProperty.Register("Narrow", typeof(bool), typeof(MainWindow), new PropertyMetadata(false));
        public bool Narrow { get { return (bool)GetValue(NarrowProperty); } }

        /// <param name="theme">"light", "dark" or "contrast". Leave it out to follow the settings.</param>
        public MainWindow(Session session, string theme = null) {
            this.session = session; fixedTheme = theme;
            Title = App.Name;
            Width = Math.Min(1200, SystemParameters.WorkArea.Width); Height = Math.Min(800, SystemParameters.WorkArea.Height); MinWidth = 760; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
            // Windows still moves, snaps and resizes the window. Only the title bar's picture is ours.
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(), UseAeroCaptionButtons = false });
            using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("Sorted.ico")) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Ink");
            SetMotion(); Sounds.On = session.Sounds;
            using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("MainWindow.xaml")) root = (FrameworkElement)XamlReader.Load(s);
            ApplyTheme();
            Content = root; DataContext = session;
            root.SizeChanged += (s, e) => SetValue(NarrowProperty, root.ActualWidth < 900);
            Find<TextBlock>("VersionLine").Text = "Version " + App.Version;
            Choice(session.Theme).IsChecked = true;

            AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Click));
            Find<ListBox>("Nav").SelectionChanged += (s, e) => { var at = ((ListBox)s).SelectedIndex; if (at < 0 || (Page)at == session.Page) return; Sounds.Play(Sound.Tap); session.Go((Page)at); };
            toastTime.Tick += (s, e) => { if (Find<UIElement>("Toast").IsMouseOver) return; toastTime.Stop(); LeaveToast(); session.HideToast(); };
            session.PropertyChanged += Follow;
            TaskbarItemInfo = new TaskbarItemInfo(); Looking = () => IsActive;
            session.News += (head, text) => { if (Looking() || Notify == null) return; notified = true; Notify(head, text); };
            Activated += (s, e) => { if (!notified) return; notified = false; Unnotify(); };
            session.CloseNow += () => { CloseWithoutAsking = true; Close(); };
            UserPreferenceChangedEventHandler themed = (s, e) => Dispatcher.BeginInvoke(new Action(() => { ApplyTheme(); SetMotion(); }));
            SystemEvents.UserPreferenceChanged += themed;
            Closed += (s, e) => { SystemEvents.UserPreferenceChanged -= themed; toastTime.Stop(); };
            StateChanged += (s, e) => FitScreen();
            Follow(null, null);
            Loaded += (s, e) => Head().Focus();
        }

        T Find<T>(string name) where T : class { return (T)root.FindName(name); }
        TextBlock Head() { return Find<TextBlock>(session.Page + "Head"); }

        public void BringForward() {
            if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
            Activate();
        }

        // ---------- buttons ----------

        void Click(object sender, RoutedEventArgs e) {
            var button = (FrameworkElement)e.OriginalSource;
            Sounds.Pressed(button);
            switch (button.Name) {
                case "HomeMain": session.HomeMain(); break;
                case "HomeSecond": session.HomeSecond(); break;
                case "UpdatesMain": session.UpdatesMain(); break;
                case "UpdatesSecond": if (session.Screen == Screen.Summary) Copy(); else session.UpdatesSecond(); break;
                case "Tile": session.Show(((Tile)button.DataContext).Group); Find<ScrollViewer>("UpdatesScroll").ScrollToTop(); break;
                case "SeeAll": session.Go(Page.History); break;
                case "All": ((Section)button.DataContext).All(); break;
                case "More": OpenMenu((Button)button); return;
                case "Skip": session.Skip((AppItem)button.DataContext); break;
                case "Retry": session.Retry((AppItem)button.DataContext); break;
                case "StopSkipping": session.StopSkipping(((Line)button.DataContext).Id); break;
                case "Undo": session.UndoToast(); break;
                case "GetNew": case "GetNewHere": if (session.InstallsNew) session.InstallNew(); else OpenPage(Releases.Page(session.NewVersion)); break;
                case "HideNew": session.HideNew(); Head().Focus(); return; // it goes away, and must not take the keyboard with it
                case "ThemeAuto": session.Theme = "auto"; break;
                case "ThemeLight": session.Theme = "light"; break;
                case "ThemeDark": session.Theme = "dark"; break;
                case "GoBack": session.GoBack(); break;
                case "StayHere": session.StayHere(); break;
                case "KeepUpdating": session.KeepUpdating(); break;
                case "CloseWhenDone": session.CloseWhenDone(); break;
                case "MinimizeWindow": SystemCommands.MinimizeWindow(this); return;
                case "MaximizeWindow": if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); return;
                case "CloseWindow": SystemCommands.CloseWindow(this); return;
                default: return;
            }
            // A button that switched itself off or went away must not swallow the keyboard
            if (!button.IsEnabled || !button.IsVisible || !button.IsHitTestVisible) Head().Focus();
        }

        RadioButton Choice(string theme) { return Find<RadioButton>(theme == "light" ? "ThemeLight" : theme == "dark" ? "ThemeDark" : "ThemeAuto"); }

        void OpenPage(string address) { if (!Browse(address)) session.CouldNotOpenPage(); }
        static bool Browse(string address) {
            try { using (Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })) return true; }
            catch (Exception) { return false; }
        }

        void Copy() {
            try { Clipboard.SetDataObject(session.SummaryText(), true); session.Copied(); }
            catch (COMException) { MessageBox.Show(this, "Another app is using the clipboard. Try again in a moment.", Title); }
        }

        void OpenMenu(Button button) {
            MenuFor(button).IsOpen = true;
        }

        /// <summary>The menu beside an app. Made when it is needed, with the colours of that moment.</summary>
        public ContextMenu MenuFor(Button button) {
            var app = button.DataContext as AppItem; var line = button.DataContext as Line;
            // The shadow needs room around the menu, which the offsets take back
            var menu = new ContextMenu { Style = (Style)root.FindResource("Menu"), PlacementTarget = button, Placement = PlacementMode.Custom, CustomPopupPlacementCallback = (size, target, offset) => new[] {
                new CustomPopupPlacement(new Point(target.Width - size.Width + 16, target.Height), PopupPrimaryAxis.Horizontal), new CustomPopupPlacement(new Point(target.Width - size.Width + 16, 16 - size.Height), PopupPrimaryAxis.Horizontal) } };
            foreach (var name in Names) menu.Resources[name] = Resources[name];
            AutomationProperties.SetName(menu, app == null ? line.MoreName : app.MoreName);
            if (app == null) { Entry(menu, "Go back to " + line.From, () => session.AskBack(line)); return menu; }
            if (app.Notes != "") Entry(menu, "What\u2019s new in " + app.To, () => { if (!Browse(app.Notes)) session.CouldNotOpenNotes(); });
            foreach (var always in new[] { false, true }) {
                bool forever = always;
                Entry(menu, always ? "Always skip this app" : "Skip this version", () => {
                    bool keys = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
                    session.Skip(app, forever);
                    // The row is on its way out, so the keyboard goes to the way back
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => (keys ? Find<UIElement>("Undo") : Head()).Focus()));
                });
            }
            return menu;
        }

        void Entry(ContextMenu menu, string text, Action act) {
            var entry = new MenuItem { Style = (Style)root.FindResource("MenuEntry"), Header = text };
            entry.Click += (s, e) => { Sounds.Play(Sound.Tap); act(); };
            menu.Items.Add(entry);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e) {
            if (e.Key == Key.Escape && session.Asking) { if (session.Closing) session.KeepUpdating(); else session.StayHere(); e.Handled = true; }
            base.OnPreviewKeyDown(e);
        }

        protected override void OnClosing(CancelEventArgs e) {
            if (!CloseWithoutAsking) e.Cancel = !session.MayClose();
            base.OnClosing(e);
        }

        // ---------- following the session ----------

        void Follow(object sender, PropertyChangedEventArgs e) {
            bool turned = session.Page != page, moved = turned || session.Screen != shown;
            if (turned) {
                page = session.Page; int at = (int)session.Page;
                foreach (Page p in Enum.GetValues(typeof(Page))) Find<UIElement>(p + "Page").Visibility = p == session.Page ? Visibility.Visible : Visibility.Collapsed;
                Motion.SetY(Find<UIElement>("NavPill"), at * 48);
                Find<ListBox>("Nav").SelectedIndex = at;
            }
            if (session.Screen != shown) {
                // A new list starts at its top
                if (session.Screen != Screen.Checking) Find<ScrollViewer>("UpdatesScroll").ScrollToTop();
                shown = session.Screen;
            }
            // The headline tells a screen reader what's new. Someone moving through the sidebar keeps their place there,
            // and history and settings have nothing to do with a check that finishes.
            if (moved && !session.Asking && !Find<UIElement>("Nav").IsKeyboardFocusWithin && (turned || session.Page == Page.Home || session.Page == Page.Updates)) Head().Focus();

            if (session.Asking != asking) {
                asking = session.Asking; // the harmless answer has the keyboard
                Dispatcher.BeginInvoke(new Action(() => (session.Closing ? Find<UIElement>("KeepUpdating") : session.GoingBack ? Find<UIElement>("StayHere") : Head()).Focus()));
            }
            if (session.Toasts != toasts) { toasts = session.Toasts; toastTime.Stop(); toastTime.Start(); }
            if (e != null && e.PropertyName == "Theme") ApplyTheme();
            if (e != null && e.PropertyName == "Animations") SetMotion();
            if (e != null && e.PropertyName == "Sounds") Sounds.On = session.Sounds;
            Motion.SetX(Find<UIElement>("ThemeThumb"), session.Theme == "light" ? 132 : session.Theme == "dark" ? 264 : 0);

            bool works = session.Busy && !session.Waiting;
            if (works != awake) Native.StayAwake(awake = works); // nobody has to stay to keep the PC on

            var state = works ? TaskbarItemProgressState.Normal : session.Busy ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.None;
            if (TaskbarItemInfo.ProgressState != state) TaskbarItemInfo.ProgressState = state;
            double part = Math.Max(0.03, session.Part); // a bar that is empty can't be seen
            if (session.Busy && TaskbarItemInfo.ProgressValue != part) TaskbarItemInfo.ProgressValue = part;

            if (session.ShowNew != offered) {
                offered = session.ShowNew;
                var peer = offered ? UIElementAutomationPeer.CreatePeerForElement(Find<TextBlock>("NewName")) : null;
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }

            if (session.Say != said) {
                said = session.Say;
                var line = Find<TextBlock>("Announcer"); line.Text = said ?? "";
                var peer = UIElementAutomationPeer.CreatePeerForElement(line);
                if (line.Text != "" && peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }

        void LeaveToast() { if (Find<UIElement>("Toast").IsKeyboardFocusWithin) Head().Focus(); }

        void SetMotion() { Motion.On = session.Animations && SystemParameters.ClientAreaAnimation; }

        // ---------- the title bar ----------

        /// <summary>A maximized window reaches a little past the screen on every side, so its content has to stay clear of that.</summary>
        void FitScreen() {
            bool full = WindowState == WindowState.Maximized;
            var past = new Thickness();
            var source = PresentationSource.FromVisual(this);
            if (full && source != null) {
                var scale = source.CompositionTarget.TransformFromDevice; int padding = Native.GetSystemMetrics(92);
                double x = (Native.GetSystemMetrics(32) + padding) * scale.M11, y = (Native.GetSystemMetrics(33) + padding) * scale.M22;
                past = new Thickness(x, y, x, y);
            }
            root.Margin = past;
            var button = Find<Button>("MaximizeWindow");
            button.Tag = Geometry.Parse(full ? "M0.5,2.5 h7 v7 h-7 z M2.5,2.5 v-2 h7 v7 h-2" : "M0.5,0.5 h9 v9 h-9 z");
            AutomationProperties.SetName(button, full ? "Restore" : "Maximize");
        }

        // ---------- colours ----------

        static readonly string[] Names = { "Bg", "Field", "Card", "Pop", "Thumb", "Pick", "Hover", "Chip", "Ink", "Soft", "Line", "Edge", "Accent", "OnAccent", "Warn", "ToastLink", "Focus", "Shade", "LogoSmall", "LogoMiddle", "LogoLarge" };
        static readonly string[] Light = { "#FAFBFA", "#F1F4F2", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#E2E9E5", "#F3F6F4", "#E8EDEA", "#151A18", "#56605C", "#E0E5E2", "#7A8580", "#1D5B4C", "#FFFFFF", "#8A5000", "#8AD0BA", "#3A8A76", "#730A100E", "#E8A21C", "#45A58B", "#1D5B4C" };
        static readonly string[] Dark = { "#131715", "#191E1C", "#1B201E", "#262D2A", "#414B46", "#29312D", "#222825", "#2A322E", "#ECF0EE", "#A3AEA9", "#2A322E", "#7A8580", "#8AD0BA", "#0E1F1A", "#E9B565", "#1D5B4C", "#3A8A76", "#8C0A100E", "#F5B93A", "#8AD0BA", "#F6F2E8" };

        void ApplyTheme() {
            var theme = fixedTheme ?? (SystemParameters.HighContrast ? "contrast" : session.Theme != "auto" ? session.Theme : WindowsIsDark() ? "dark" : "light");
            if (theme == "contrast") {
                Color text = SystemColors.WindowTextColor, back = SystemColors.WindowColor, pick = SystemColors.HighlightColor;
                foreach (var name in Names)
                    Put(name, name == "Accent" || name == "Focus" ? pick : name == "OnAccent" ? SystemColors.HighlightTextColor : new[] { "Ink", "Soft", "Line", "Edge", "Warn", "LogoSmall", "LogoMiddle", "LogoLarge" }.Contains(name) ? text : back);
            } else {
                var colours = theme == "dark" ? Dark : Light;
                for (int i = 0; i < Names.Length; i++) Put(Names[i], (Color)ColorConverter.ConvertFromString(colours[i]));
            }
            // For the parts Windows still draws: the window's edge and the menu behind Alt+Space
            var handle = new WindowInteropHelper(this).Handle;
            int dark = theme == "dark" ? 1 : 0;
            if (handle != IntPtr.Zero) Native.DwmSetWindowAttribute(handle, 20, ref dark, 4);
        }

        void Put(string name, Color colour) { var b = new SolidColorBrush(colour); b.Freeze(); Resources[name] = b; }

        static bool WindowsIsDark() {
            return Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0);
        }

        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); ApplyTheme(); FitScreen(); }
    }
}
