using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Tarkyz.UI.Controls;

/// <summary>
/// Keeps a small, blurred picture of the scene behind the window's glass panels. The scene
/// is rendered at 1/8 size, blurred once on the CPU, and shared by every panel: far cheaper
/// than one full-size BlurEffect per panel, and it works without a GPU (virtual machines).
/// </summary>
public sealed class GlassBackdrop
{
    private const double Downscale = 8;

    private readonly FrameworkElement _scene;
    private readonly DrawingVisual _visual = new();
    private RenderTargetBitmap? _target;
    private byte[] _pixels = Array.Empty<byte>();
    private byte[] _scratch = Array.Empty<byte>();

    public static GlassBackdrop? Current { get; private set; }

    /// <summary>Raised after each refresh, and when the bitmap itself is replaced.</summary>
    public static event Action? Refreshed;

    public FrameworkElement Scene => _scene;
    public WriteableBitmap? Bitmap { get; private set; }

    private GlassBackdrop(FrameworkElement scene)
    {
        _scene = scene;

        void RefreshSoon() => scene.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Refresh));
        scene.SizeChanged += (_, _) => RefreshSoon();
        ThemeManager.ThemeChanged += RefreshSoon;

        if (AsciiFx.MotionEnabled)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(140) };
            timer.Tick += (_, _) => Refresh();
            timer.Start();
        }
        RefreshSoon();
    }

    public static void Attach(FrameworkElement scene) => Current = new GlassBackdrop(scene);

    private void Refresh()
    {
        if (!_scene.IsVisible || _scene.ActualWidth < Downscale * 2 || _scene.ActualHeight < Downscale * 2) return;

        var w = (int)Math.Ceiling(_scene.ActualWidth / Downscale);
        var h = (int)Math.Ceiling(_scene.ActualHeight / Downscale);

        if (_target == null || _target.PixelWidth != w || _target.PixelHeight != h)
        {
            _target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
            _pixels = new byte[w * h * 4];
            _scratch = new byte[w * h * 4];

            using var dc = _visual.RenderOpen();
            var brush = new VisualBrush(_scene)
            {
                Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, _scene.ActualWidth, _scene.ActualHeight)
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }

        _target.Clear();
        _target.Render(_visual);
        _target.CopyPixels(_pixels, w * 4, 0);

        // Two box passes ≈ a soft gaussian of about 25 px at full size.
        for (var pass = 0; pass < 2; pass++)
        {
            BoxBlur(_pixels, _scratch, w, h, 2, horizontal: true);
            BoxBlur(_scratch, _pixels, w, h, 2, horizontal: false);
        }

        Bitmap!.WritePixels(new Int32Rect(0, 0, w, h), _pixels, w * 4, 0);
        Refreshed?.Invoke();
    }

    private static void BoxBlur(byte[] source, byte[] dest, int w, int h, int radius, bool horizontal)
    {
        var size = radius * 2 + 1;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                int b = 0, g = 0, r = 0, a = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    var sx = horizontal ? Math.Clamp(x + k, 0, w - 1) : x;
                    var sy = horizontal ? y : Math.Clamp(y + k, 0, h - 1);
                    var i = (sy * w + sx) * 4;
                    b += source[i];
                    g += source[i + 1];
                    r += source[i + 2];
                    a += source[i + 3];
                }
                var o = (y * w + x) * 4;
                dest[o] = (byte)(b / size);
                dest[o + 1] = (byte)(g / size);
                dest[o + 2] = (byte)(r / size);
                dest[o + 3] = (byte)(a / size);
            }
        }
    }
}

/// <summary>
/// A frosted-glass panel: shows the blurred scene exactly where the panel sits, then the
/// Border's own translucent Background (the tint) and edge on top.
/// </summary>
public class Glass : Border
{
    private readonly ImageBrush _backdrop = new()
    {
        Stretch = Stretch.Fill,
        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
    };

    public Glass()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        Loaded += (_, _) =>
        {
            GlassBackdrop.Refreshed -= Sync;
            GlassBackdrop.Refreshed += Sync;
            LayoutUpdated -= OnLayoutUpdated;
            LayoutUpdated += OnLayoutUpdated;
            Sync();
        };
        Unloaded += (_, _) =>
        {
            GlassBackdrop.Refreshed -= Sync;
            LayoutUpdated -= OnLayoutUpdated;
        };
    }

    private void OnLayoutUpdated(object? sender, EventArgs e) => Sync();

    private void Sync()
    {
        if (!IsVisible || GlassBackdrop.Current is not { Bitmap: { } bitmap, Scene: var scene }) return;
        if (scene.ActualWidth <= 0 || scene.ActualHeight <= 0 || ActualWidth <= 0 || ActualHeight <= 0) return;

        var source = PresentationSource.FromVisual(this);
        if (source == null || source != PresentationSource.FromVisual(scene)) return;

        if (!ReferenceEquals(_backdrop.ImageSource, bitmap)) _backdrop.ImageSource = bitmap;

        var origin = TransformToVisual(scene).Transform(new Point(0, 0));
        var view = new Rect(origin.X / scene.ActualWidth, origin.Y / scene.ActualHeight,
            ActualWidth / scene.ActualWidth, ActualHeight / scene.ActualHeight);
        if (_backdrop.Viewbox != view) _backdrop.Viewbox = view;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var radius = CornerRadius.TopLeft;
        dc.DrawRoundedRectangle(_backdrop, null, new Rect(RenderSize), radius, radius);
        base.OnRender(dc);
    }
}
