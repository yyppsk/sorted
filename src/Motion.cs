using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Sorted {
    /// <summary>
    /// Movement for MainWindow.xaml. The layout says where something should be, such as s:Motion.Angle="180", and this
    /// takes it there from wherever it is right now, so anything can turn around halfway without a jump.
    /// </summary>
    public static class Motion {
        /// <summary>False when animations are off in Sorted or in Windows. Then everything goes straight to its place.</summary>
        public static bool On = true;

        static readonly KeySpline Glide = Curve(.32, .72, 0, 1), Settle = Curve(.22, 1, .36, 1);
        static KeySpline Curve(double a, double b, double c, double d) { var k = new KeySpline(a, b, c, d); k.Freeze(); return k; }

        /// <param name="from">Leave it out to start from the current place.</param>
        static void Run(IAnimatable what, DependencyProperty property, double to, bool move, int ms, KeySpline curve, double? from = null, Action done = null) {
            if (!move) {
                what.BeginAnimation(property, null); ((DependencyObject)what).SetValue(property, to);
                if (done != null) done();
                return;
            }
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms) };
            if (from.HasValue) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from.Value, KeyTime.FromPercent(0)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), curve));
            if (done != null) a.Completed += (s, e) => done();
            what.BeginAnimation(property, a);
        }

        /// <summary>Nothing moves before it can be seen.</summary>
        static bool Moves(UIElement e) { return On && e.IsVisible; }

        static T Part<T>(UIElement e) where T : Transform {
            var all = e.RenderTransform as TransformGroup;
            if (all == null || all.IsFrozen || all.Children.Count != 3) e.RenderTransform = all = new TransformGroup { Children = { new ScaleTransform(), new RotateTransform(), new TranslateTransform() } };
            foreach (var t in all.Children) if (t is T) return (T)t;
            return null;
        }

        static DependencyProperty Number(string name, double start, Action<UIElement, double> go) {
            return DependencyProperty.RegisterAttached(name, typeof(double), typeof(Motion), new PropertyMetadata(start, (d, e) => go((UIElement)d, (double)e.NewValue)));
        }

        // ---------- where things go ----------

        public static readonly DependencyProperty AngleProperty = Number("Angle", 0, (e, v) => Run(Part<RotateTransform>(e), RotateTransform.AngleProperty, v, Moves(e), 400, Glide));
        public static double GetAngle(UIElement e) { return (double)e.GetValue(AngleProperty); }
        public static void SetAngle(UIElement e, double v) { e.SetValue(AngleProperty, v); }

        public static readonly DependencyProperty XProperty = Number("X", 0, (e, v) => Run(Part<TranslateTransform>(e), TranslateTransform.XProperty, v, Moves(e), 320, Glide));
        public static double GetX(UIElement e) { return (double)e.GetValue(XProperty); }
        public static void SetX(UIElement e, double v) { e.SetValue(XProperty, v); }

        public static readonly DependencyProperty YProperty = Number("Y", 0, (e, v) => Run(Part<TranslateTransform>(e), TranslateTransform.YProperty, v, Moves(e), 320, Glide));
        public static double GetY(UIElement e) { return (double)e.GetValue(YProperty); }
        public static void SetY(UIElement e, double v) { e.SetValue(YProperty, v); }

        /// <summary>Quick, for buttons that give a little when pressed.</summary>
        public static readonly DependencyProperty ScaleProperty = Number("Scale", 1, (e, v) => {
            Run(Part<ScaleTransform>(e), ScaleTransform.ScaleXProperty, v, Moves(e), 160, Settle); Run(Part<ScaleTransform>(e), ScaleTransform.ScaleYProperty, v, Moves(e), 160, Settle);
        });
        public static double GetScale(UIElement e) { return (double)e.GetValue(ScaleProperty); }
        public static void SetScale(UIElement e, double v) { e.SetValue(ScaleProperty, v); }

        /// <summary>How full a bar is, from 0 to 1.</summary>
        public static readonly DependencyProperty FullProperty = Number("Full", 1, (e, v) => Run(Part<ScaleTransform>(e), ScaleTransform.ScaleXProperty, v, Moves(e), 500, Settle));
        public static double GetFull(UIElement e) { return (double)e.GetValue(FullProperty); }
        public static void SetFull(UIElement e, double v) { e.SetValue(FullProperty, v); }

        public static readonly DependencyProperty SeenProperty = Number("Seen", 1, (e, v) => Run(e, UIElement.OpacityProperty, v, Moves(e), 200, Settle));
        public static double GetSeen(UIElement e) { return (double)e.GetValue(SeenProperty); }
        public static void SetSeen(UIElement e, double v) { e.SetValue(SeenProperty, v); }

        /// <summary>How much of a tick has been drawn, from 0 to 1.</summary>
        public static readonly DependencyProperty DrawnProperty = Number("Drawn", 1, (e, v) => {
            const double length = 8.2; // of the ticks in MainWindow.xaml, counted in stroke widths
            var line = (Shape)e; line.StrokeDashArray = new DoubleCollection { length, length + 2 };
            Run(line, Shape.StrokeDashOffsetProperty, length * (1 - v), Moves(e), 220, Settle);
            Run(line, UIElement.OpacityProperty, v, Moves(e), v == 0 ? 160 : 40, Settle);
        });
        public static double GetDrawn(UIElement e) { return (double)e.GetValue(DrawnProperty); }
        public static void SetDrawn(UIElement e, double v) { e.SetValue(DrawnProperty, v); }

        // ---------- coming and going ----------

        /// <summary>Fades in and out. Once it has gone it can't be clicked, focused or read aloud.</summary>
        public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached("Shown", typeof(bool), typeof(Motion), new PropertyMetadata(true, (d, a) => {
            var e = (UIElement)d; bool on = (bool)a.NewValue;
            if (on) { if (e.Visibility != Visibility.Visible) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 0; e.Visibility = Visibility.Visible; } }
            e.IsHitTestVisible = on;
            Run(e, UIElement.OpacityProperty, on ? 1 : 0, Moves(e), 200, Settle, null, () => { if (!GetShown(e)) e.Visibility = Visibility.Collapsed; });
        }));
        public static bool GetShown(UIElement e) { return (bool)e.GetValue(ShownProperty); }
        public static void SetShown(UIElement e, bool v) { e.SetValue(ShownProperty, v); }

        /// <summary>How something appears: "page" rises a little, "pop" and "menu" grow, "fade" only fades.</summary>
        public static readonly DependencyProperty ArrivesProperty = DependencyProperty.RegisterAttached("Arrives", typeof(string), typeof(Motion), new PropertyMetadata(null, (d, a) => {
            var e = (UIElement)d; var how = (string)a.NewValue;
            e.IsVisibleChanged += (s, c) => {
                if (!(bool)c.NewValue || !On) return;
                Run(e, UIElement.OpacityProperty, 1, true, how == "menu" ? 160 : 260, Settle, 0);
                if (how == "page") Run(Part<TranslateTransform>(e), TranslateTransform.YProperty, 0, true, 320, Settle, 8);
                if (how != "pop" && how != "menu") return;
                double small = how == "pop" ? .8 : .94;
                Run(Part<ScaleTransform>(e), ScaleTransform.ScaleXProperty, 1, true, 320, Settle, small); Run(Part<ScaleTransform>(e), ScaleTransform.ScaleYProperty, 1, true, 320, Settle, small);
            };
        }));
        public static string GetArrives(UIElement e) { return (string)e.GetValue(ArrivesProperty); }
        public static void SetArrives(UIElement e, string v) { e.SetValue(ArrivesProperty, v); }

        /// <summary>Keeps turning for as long as it can be seen.</summary>
        public static readonly DependencyProperty SpinsProperty = DependencyProperty.RegisterAttached("Spins", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, a) => {
            var e = (UIElement)d;
            e.IsVisibleChanged += (s, c) => Part<RotateTransform>(e).BeginAnimation(RotateTransform.AngleProperty, (bool)c.NewValue && On ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever } : null);
        }));
        public static bool GetSpins(UIElement e) { return (bool)e.GetValue(SpinsProperty); }
        public static void SetSpins(UIElement e, bool v) { e.SetValue(SpinsProperty, v); }

        // ---------- scrolling ----------

        static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(Motion), new PropertyMetadata(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));

        /// <summary>A mouse wheel glides instead of jumping. Touchpads already send small steps, so those pass straight through.</summary>
        public static readonly DependencyProperty GlidesProperty = DependencyProperty.RegisterAttached("Glides", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, a) => {
            var view = (ScrollViewer)d; double goal = 0; int turn = 0; bool gliding = false;
            view.PreviewMouseWheel += (s, e) => {
                if (!On || e.Delta % Mouse.MouseWheelDeltaForOneLine != 0 || view.ScrollableHeight == 0 || SystemParameters.WheelScrollLines < 1) { gliding = false; return; }
                goal = (gliding ? goal : view.VerticalOffset) - e.Delta / (double)Mouse.MouseWheelDeltaForOneLine * SystemParameters.WheelScrollLines * 32;
                goal = Math.Max(0, Math.Min(view.ScrollableHeight, goal));
                int mine = ++turn; gliding = true; e.Handled = true;
                Run(view, OffsetProperty, goal, true, 260, Settle, view.VerticalOffset, () => { if (mine == turn) { gliding = false; view.SetValue(OffsetProperty, goal); view.BeginAnimation(OffsetProperty, null); } });
            };
        }));
        public static bool GetGlides(UIElement e) { return (bool)e.GetValue(GlidesProperty); }
        public static void SetGlides(UIElement e, bool v) { e.SetValue(GlidesProperty, v); }

        /// <summary>Used by <see cref="Fold"/>.</summary>
        internal static void Unfold(Fold fold, bool open, Action done) {
            bool move = Moves(fold);
            Run(fold, Fold.AmountProperty, open ? 1 : 0, move, 400, Glide, null, done);
            if (fold.Child != null) Run(fold.Child, UIElement.OpacityProperty, open ? 1 : 0, move, 300, Settle);
        }
    }

    /// <summary>Shows its content by growing to its height, and hides it by shrinking. Closed content can't be focused or read aloud.</summary>
    public class Fold : Decorator {
        public static readonly DependencyProperty OpenProperty = DependencyProperty.Register("Open", typeof(bool), typeof(Fold), new PropertyMetadata(false, (d, e) => ((Fold)d).Turn()));
        public static readonly DependencyProperty AmountProperty = DependencyProperty.Register("Amount", typeof(double), typeof(Fold), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public Fold() { ClipToBounds = true; }

        public bool Open { get { return (bool)GetValue(OpenProperty); } set { SetValue(OpenProperty, value); } }
        public double Amount { get { return (double)GetValue(AmountProperty); } }

        public override UIElement Child { get { return base.Child; } set { base.Child = value; Rest(); } }

        void Rest() { if (Child != null) Child.Visibility = Open || Amount > 0 ? Visibility.Visible : Visibility.Collapsed; }

        void Turn() {
            if (Open && Child != null && IsVisible) {
                Rest();
                // The rows are built here, on their first showing, so that the movement itself starts with nothing left to do
                InvalidateMeasure(); UpdateLayout();
            }
            Motion.Unfold(this, Open, Rest);
            Rest();
        }

        protected override Size MeasureOverride(Size space) {
            if (Child == null || Child.Visibility == Visibility.Collapsed) return new Size();
            Child.Measure(new Size(space.Width, double.PositiveInfinity));
            return new Size(Child.DesiredSize.Width, Child.DesiredSize.Height * Amount);
        }

        protected override Size ArrangeOverride(Size size) {
            if (Child != null) Child.Arrange(new Rect(0, 0, size.Width, Child.DesiredSize.Height));
            return size;
        }
    }

    /// <summary>Lays out a name, a note and versions: side by side when there is room, with the note underneath when there isn't.</summary>
    public class RowPanel : Panel {
        const double Gap = 16, SideBySide = 600, Versions = 176;

        protected override Size MeasureOverride(Size space) { return Lay(space, false); }
        protected override Size ArrangeOverride(Size size) { Lay(size, true); return size; }

        Size Lay(Size space, bool place) {
            UIElement name = InternalChildren[0], note = InternalChildren[1], versions = InternalChildren[2];
            double width = double.IsInfinity(space.Width) ? 800 : space.Width;
            bool wide = width >= SideBySide, alone = note.Visibility == Visibility.Collapsed; // without a note, a long name gets its room
            if (!place) versions.Measure(new Size(width, double.PositiveInfinity));
            double last = wide ? Math.Max(Versions, versions.DesiredSize.Width) : versions.DesiredSize.Width;
            double left = Math.Max(0, width - last - Gap), first = wide && !alone ? Math.Max(0, (left - Gap) * 2 / 5) : left, second = wide ? Math.Max(0, left - Gap - first) : width;
            if (!place) { name.Measure(new Size(first, double.PositiveInfinity)); note.Measure(new Size(second, double.PositiveInfinity)); }
            double a = name.DesiredSize.Height, b = note.DesiredSize.Height, c = versions.DesiredSize.Height;
            double top = wide ? Math.Max(a, Math.Max(b, c)) : Math.Max(a, c), all = wide ? top : top + b;
            if (!place) return new Size(width, all);

            double y = Math.Max(0, (space.Height - all) / 2);
            name.Arrange(new Rect(0, y + (top - a) / 2, first, a));
            versions.Arrange(new Rect(width - versions.DesiredSize.Width, y + (top - c) / 2, versions.DesiredSize.Width, c));
            note.Arrange(wide ? new Rect(first + Gap, y + (top - b) / 2, second, b) : new Rect(0, y + top, second, b));
            return space;
        }
    }
}
