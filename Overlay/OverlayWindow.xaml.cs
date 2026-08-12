// Overlay/OverlayWindow.xaml.cs
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using AutoMouse.Core;

namespace AutoMouse.Overlay;

public partial class OverlayWindow : Window
{
    private const int HandleSize = 12;
    // Fill/stroke alpha: semi-transparent per spec.
    private static readonly Brush RectFill = new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0xBF, 0xFF));
    private static readonly Brush RectStroke = new SolidColorBrush(Color.FromArgb(0xB0, 0x00, 0xBF, 0xFF));
    // Highlighted (selected) step stroke — distinct blue, used by the Play-page trajectory view.
    private static readonly Brush HighlightStroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x2F, 0x7D, 0xF6));
    // Solid node dot drawn at each anchor center (connector junction).
    private static readonly Brush NodeDotFill = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xD7, 0x00));
    private static readonly Brush HandleFill = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xD7, 0x00));
    private static readonly Brush LineStroke = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xD7, 0x00));
    // Drag end-rect (distinct orange) + dashed start->end connector, per spec §9.
    private static readonly Brush EndRectFill = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xA5, 0x00));
    private static readonly Brush EndRectStroke = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xA5, 0x00));
    private static readonly Brush DashLineStroke = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xA5, 0x00));
    private static readonly DoubleCollection DashPattern = new() { 4.0, 3.0 };
    // Live mouse-movement trajectory during recording (semi-transparent teal).
    private static readonly Brush LiveTraceStroke = new SolidColorBrush(Color.FromArgb(0xCC, 0x26, 0xC6, 0xDA));

    private ObservableCollection<ActionStep>? _steps;
    private Action<int>? _stepMutated;  // index of the step that was edited
    private Polyline? _liveTrace;       // live mouse trajectory during recording (kept across redraws)
    private int _dragStepIndex = -1;
    private double _scaleX = 1.0, _scaleY = 1.0;   // DIP-per-physical-pixel
    private int _originX = 0, _originY = 0;  // virtual-screen top-left in physical px (may be negative)

    /// <summary>Step to highlight (blue stroke) when viewing the trajectory from the Play page; null = none.</summary>
    public ActionStep? HighlightStep
    {
        get => _highlightStep;
        set { _highlightStep = value; Redraw(); }
    }
    private ActionStep? _highlightStep;

    /// <summary>Draw corner handles (for drag-editing). Disabled during recording to speed up redraw.</summary>
    public bool DrawHandles { get; set; } = true;

    public OverlayWindow()
    {
        InitializeComponent();
        Surface.MouseLeftButtonDown += OnMouseDown;
        Surface.MouseMove += OnMouseMove;
        Surface.MouseLeftButtonUp += OnMouseUp;
        Loaded += OnLoaded;
    }

    /// <summary>Bind the step list and a callback fired whenever a rect is edited so the DataGrid can nudge-refresh.</summary>
    public void Bind(ObservableCollection<ActionStep> steps, Action<int> stepMutated) // index of edited step
    {
        if (_steps is not null) _steps.CollectionChanged -= OnStepsChanged;
        _steps = steps;
        _stepMutated = stepMutated;
        _steps.CollectionChanged += OnStepsChanged;
        Redraw();
    }

    /// <summary>The trajectory currently shown as a single polyline (e.g. a playback-path preview).
    /// Kept across calls so it can be (re)rendered once DPI/origin are known; empty list hides it.</summary>
    private IReadOnlyList<IntPoint>? _trajectory;

    /// <summary>True only after OnLoaded has computed _scaleX/_originX. IsLoaded is NOT a safe proxy:
    /// WPF flips IsLoaded=true when the window joins the tree, which can happen BEFORE the Loaded
    /// handler runs — so drawing on IsLoaded alone paints with default coords (origin 0,0, scale 1)
    /// and the path lands off-screen. This was the "click sometimes shows the path, sometimes not" race.</summary>
    private bool _coordsReady;

    public void SetTrajectory(IReadOnlyList<IntPoint> pts)
    {
        _trajectory = pts;                       // remember so OnLoaded (or a later call) can render it
        if (_coordsReady) RenderTrajectory(pts); // before coords are ready we'd paint at (0,0)/scale 1 — defer
    }

    private void RenderTrajectory(IReadOnlyList<IntPoint> pts)
    {
        if (pts.Count == 0) { if (_liveTrace is not null) _liveTrace.Points.Clear(); return; }
        _liveTrace ??= NewLiveTrace();
        var pc = _liveTrace.Points;
        pc.Clear(); // replace the whole path on each call (avoid stacking on repeat clicks)
        foreach (var p in pts)
            pc.Add(new Point(DipX(p.X - _originX), DipY(p.Y - _originY)));
    }

    private Polyline NewLiveTrace()
    {
        var pl = new Polyline
        {
            Stroke = LiveTraceStroke,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        Surface.Children.Insert(0, pl); // under anchors
        return pl;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Cover the virtual screen (all monitors).
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        // DPI: physical px (storage) → DIP (layout). Hook/SetCursorPos use physical px.
        var src = PresentationSource.FromVisual(this);
        _scaleX = src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        _scaleY = src?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        _originX = (int)Math.Round(Left * _scaleX);
        _originY = (int)Math.Round(Top * _scaleY);

        // Click-through via WM_NCHITTEST.
        var helper = new WindowInteropHelper(this);
        var hwndSource = HwndSource.FromHwnd(helper.Handle);
        hwndSource?.AddHook(WndProc);

        _coordsReady = true;   // DPI/origin usable from here; drawing before this used default (0,0)/scale 1
        Redraw();
        if (_trajectory is not null) RenderTrajectory(_trajectory); // render with now-correct coordinates
    }

    // Physical px → DIP for drawing.
    private double DipX(int px) => px / _scaleX;
    private double DipY(int py) => py / _scaleY;
    // DIP → physical px for hit-testing (mouse coords come in DIP).
    private int PxX(double dip) => (int)Math.Round(dip * _scaleX);
    private int PxY(double dip) => (int)Math.Round(dip * _scaleY);

    private bool _redrawSuspended;
    private long _lastRedrawMs; // throttle: redraw at most ~every 150ms during recording
    private void OnStepsChanged(object? s, NotifyCollectionChangedEventArgs e) => TryRedraw();

    /// <summary>Batch updates: suppress Redraw until ResumeRedraw (avoids per-Add redraw storms).</summary>
    public void SuspendRedraw() => _redrawSuspended = true;
    public void ResumeRedraw() { _redrawSuspended = false; TryRedraw(); }

    private void TryRedraw()
    {
        if (_redrawSuspended) return;
        long now = Environment.TickCount64;
        if (now - _lastRedrawMs < 150) return; // throttle
        _lastRedrawMs = now;
        Redraw();
    }

    private void Redraw()
    {
        if (_steps is null || !_coordsReady) return;
        Surface.Children.Clear();
        if (_liveTrace is not null) Surface.Children.Insert(0, _liveTrace); // keep live trace across redraws
        if (_steps.Count == 0) return;

        var centers = new List<Point>();
        for (int i = 0; i < _steps.Count; i++)
        {
            var s = _steps[i];
            var rect = RectOf(s);
            // body
            var body = new Rectangle
            {
                Width = DipX(rect.Width), Height = DipY(rect.Height),
                Fill = RectFill, Stroke = RectStroke, StrokeThickness = 1.5,
                Tag = (s, HitRegion.Body),
            };
            Canvas.SetLeft(body, DipX(rect.X - _originX));
            Canvas.SetTop(body, DipY(rect.Y - _originY));
            Surface.Children.Add(body);
            // corner handles (skipped during recording for faster redraw)
            if (DrawHandles)
            {
                AddHandle(rect.X, rect.Y, (s, HitRegion.CornerTL));
                AddHandle(rect.Right, rect.Y, (s, HitRegion.CornerTR));
                AddHandle(rect.X, rect.Bottom, (s, HitRegion.CornerBL));
                AddHandle(rect.Right, rect.Bottom, (s, HitRegion.CornerBR));
            }
            centers.Add(new Point(rect.Center.X, rect.Center.Y));

            // Drag: also draw the end rect (orange, dashed border) and a dashed
            // line from start-center to end-center, per spec §9.
            if (s.Type == ActionType.Drag)
            {
                var endRect = EndRectOf(s);
                var endBody = new Rectangle
                {
                    Width = DipX(endRect.Width), Height = DipY(endRect.Height),
                    Fill = EndRectFill, Stroke = EndRectStroke, StrokeThickness = 1.5,
                    StrokeDashArray = DashPattern,
                    Tag = (s, HitRegion.Body),
                };
                Canvas.SetLeft(endBody, DipX(endRect.X - _originX));
                Canvas.SetTop(endBody, DipY(endRect.Y - _originY));
                Surface.Children.Add(endBody);

                var dash = new Line
                {
                    X1 = DipX(rect.Center.X - _originX), Y1 = DipY(rect.Center.Y - _originY),
                    X2 = DipX(endRect.Center.X - _originX), Y2 = DipY(endRect.Center.Y - _originY),
                    Stroke = DashLineStroke, StrokeThickness = 1.5,
                    StrokeDashArray = DashPattern,
                };
                Surface.Children.Insert(0, dash); // lines under rects
            }
        }
        // connector lines between consecutive centers (shortest distance)
        for (int i = 1; i < centers.Count; i++)
        {
            var line = new Line
            {
                X1 = DipX((int)centers[i - 1].X - _originX), Y1 = DipY((int)centers[i - 1].Y - _originY),
                X2 = DipX((int)centers[i].X - _originX), Y2 = DipY((int)centers[i].Y - _originY),
                Stroke = LineStroke, StrokeThickness = 1.5,
            };
            Surface.Children.Insert(0, line); // lines under rects
        }

        // Node dots at each anchor center; the selected step gets an outer ring.
        for (int i = 0; i < centers.Count; i++)
        {
            var c = centers[i];
            double x = DipX((int)c.X - _originX);
            double y = DipY((int)c.Y - _originY);
            if (ReferenceEquals(_steps[i], _highlightStep))
            {
                const double ringR = 11;
                var ring = new Ellipse
                {
                    Width = ringR * 2, Height = ringR * 2,
                    Stroke = HighlightStroke, StrokeThickness = 2.5,
                    Fill = Brushes.Transparent,
                };
                Canvas.SetLeft(ring, x - ringR);
                Canvas.SetTop(ring, y - ringR);
                Surface.Children.Add(ring);
            }
            const double dotR = 5.5;
            var dot = new Ellipse
            {
                Width = dotR * 2, Height = dotR * 2,
                Fill = NodeDotFill, Stroke = Brushes.White, StrokeThickness = 1.5,
            };
            Canvas.SetLeft(dot, x - dotR);
            Canvas.SetTop(dot, y - dotR);
            Surface.Children.Add(dot);
        }
    }

    private void AddHandle(int px, int py, object tag)
    {
        double s = DipX(HandleSize);
        var h = new Rectangle
        {
            Width = s, Height = s, Fill = HandleFill, Stroke = RectStroke, StrokeThickness = 1, Tag = tag,
        };
        Canvas.SetLeft(h, DipX(px - _originX) - s / 2);
        Canvas.SetTop(h, DipY(py - _originY) - s / 2);
        Surface.Children.Add(h);
    }

    private static IntRect RectOf(ActionStep s)
    {
        int w = s.Width ?? 0, h = s.Height ?? 0;
        // Start rect (top-left at X,Y). For drag the end rect is drawn separately by Redraw.
        return new IntRect(s.X, s.Y, Math.Max(w, 1), Math.Max(h, 1));
    }

    /// <summary>End rect for a drag step. DragEndX/Y fall back to X/Y; size falls back to
    /// the start rect size, then to 1 so the rect is always visible. Width/Height clamped ≥1.</summary>
    private static IntRect EndRectOf(ActionStep s)
    {
        int ex = s.DragEndX ?? s.X;
        int ey = s.DragEndY ?? s.Y;
        int ew = Math.Max(s.DragEndWidth ?? s.Width ?? 0, 1);
        int eh = Math.Max(s.DragEndHeight ?? s.Height ?? 0, 1);
        return new IntRect(ex, ey, ew, eh);
    }

    // ---- WM_NCHITTEST click-through ----
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084;
        const int HTTRANSPARENT = -1;
        const int HTCLIENT = 1;
        if (msg != WM_NCHITTEST) return IntPtr.Zero;
        // lParam low/high word = absolute screen coords in physical pixels.
        int px = (short)(lParam.ToInt32() & 0xFFFF);
        int py = (short)((lParam.ToInt32() >> 16) & 0xFFFF);
        if (_steps is not null)
        {
            foreach (var s in _steps)
            {
                if (OverlayHitTest.HitTest(RectOf(s), new IntPoint(px, py), HandleSize) != HitRegion.None)
                {
                    handled = true;
                    return (IntPtr)HTCLIENT;
                }
            }
        }
        handled = true;
        return (IntPtr)HTTRANSPARENT;
    }

    // ---- Drag editing ----
    private ActionStep? _dragStep;
    private HitRegion _dragRegion;
    private Point _dragOriginDip;
    private IntRect _dragStartRect;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_steps is null) return;
        var dip = e.GetPosition(Surface);
        int px = PxX(dip.X) + _originX;
        int py = PxY(dip.Y) + _originY;
        for (int i = 0; i < _steps.Count; i++)
        {
            var region = OverlayHitTest.HitTest(RectOf(_steps[i]), new IntPoint(px, py), HandleSize);
            if (region != HitRegion.None)
            {
                _dragStep = _steps[i]; _dragStepIndex = i; _dragRegion = region; _dragOriginDip = dip;
                _dragStartRect = RectOf(_dragStep);
                Surface.CaptureMouse();
                e.Handled = true;
                return;
            }
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStep is null || !Surface.IsMouseCaptured) return;
        var dip = e.GetPosition(Surface);
        double dx = PxX(dip.X - _dragOriginDip.X);
        double dy = PxY(dip.Y - _dragOriginDip.Y);
        var r = _dragStartRect;
        switch (_dragRegion)
        {
            case HitRegion.Body:
                _dragStep.X = r.X + (int)dx;
                _dragStep.Y = r.Y + (int)dy;
                break;
            case HitRegion.CornerTL:
                _dragStep.X = r.X + (int)dx; _dragStep.Width = Math.Max(1, r.Width - (int)dx);
                _dragStep.Y = r.Y + (int)dy; _dragStep.Height = Math.Max(1, r.Height - (int)dy);
                break;
            case HitRegion.CornerTR:
                _dragStep.Y = r.Y + (int)dy; _dragStep.Height = Math.Max(1, r.Height - (int)dy);
                _dragStep.Width = Math.Max(1, r.Width + (int)dx);
                break;
            case HitRegion.CornerBL:
                _dragStep.X = r.X + (int)dx; _dragStep.Width = Math.Max(1, r.Width - (int)dx);
                _dragStep.Height = Math.Max(1, r.Height + (int)dy);
                break;
            case HitRegion.CornerBR:
                _dragStep.Width = Math.Max(1, r.Width + (int)dx);
                _dragStep.Height = Math.Max(1, r.Height + (int)dy);
                break;
        }
        Redraw();
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStep is not null && _dragStepIndex >= 0)
            _stepMutated?.Invoke(_dragStepIndex);
        _dragStep = null; _dragStepIndex = -1;
        Surface.ReleaseMouseCapture();
    }
}
