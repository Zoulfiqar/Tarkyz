using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Tarkyz.UI.Controls;

public enum SceneKind { Grass, Water, Clouds, Stars }

/// <summary>
/// The window's background: a living landscape (grass, water, clouds or stars) drawn as
/// thousands of tiny stroke characters. Inspired by the look of
/// github.com/yusen-dev/living-ascii; generated here from scratch, with no image or video.
///
/// For the grass, a still "photo" (brightness + blade direction per cell) is baked once; every
/// frame then bends it in the wind and redraws each 5×7 cell. It runs on the CPU, so it
/// also works without a graphics card. Still when Windows animations are turned off.
/// </summary>
public sealed class LivingScene : FrameworkElement
{
    private const int CellW = 5, CellH = 7;
    private const int PhotoCols = 520, PhotoRows = 220;

    private static readonly Lazy<Photo> Grass = new(Bake);
    private static readonly bool[][] Glyphs = BuildGlyphs();
    private static readonly double[] Grid = BuildGrid();

    // Night, then day.
    private static readonly Dictionary<SceneKind, (int Back, int Stroke)[][]> Palettes = new()
    {
        [SceneKind.Grass] = new[]
        {
            BuildPalette(0.5, 1.3, (0, 0x060A04), (0.35, 0x1F3610), (0.65, 0x5C8420), (1, 0xCFE86A)),
            BuildPalette(0.75, 1.15, (0, 0x2F5120), (0.35, 0x5B8731), (0.65, 0x9BC04E), (1, 0xEDF8AE))
        },
        [SceneKind.Water] = new[]
        {
            BuildPalette(0.7, 1.2, (0, 0x031A26), (0.35, 0x0B4E63), (0.65, 0x2C96A0), (1, 0xD6FBF0)),
            BuildPalette(0.8, 1.12, (0, 0x1B6E86), (0.35, 0x3FA0AE), (0.65, 0x86CFCB), (1, 0xF4FFFA))
        },
        [SceneKind.Clouds] = new[]
        {
            BuildPalette(0.8, 1.12, (0, 0x0B1426), (0.35, 0x1C2C4A), (0.6, 0x3A4A68), (0.8, 0x8490AA), (1, 0xD2D9E6)),
            BuildPalette(0.88, 1.07, (0, 0x3D7FB8), (0.35, 0x79AFD6), (0.6, 0xC3D6E2), (0.8, 0xEDEFEF), (1, 0xFFFFFF))
        },
        [SceneKind.Stars] = new[]
        {
            BuildPalette(0.8, 1.25, (0, 0x04060F), (0.3, 0x121A3A), (0.55, 0x39345F), (0.8, 0x8E7BAA), (1, 0xFFF6E0)),
            BuildPalette(0.88, 1.12, (0, 0x46548C), (0.3, 0x6E6FA8), (0.55, 0xA58BB5), (0.8, 0xE0B8B8), (1, 0xFFFBEA))
        }
    };

    private readonly DispatcherTimer _timer;
    private DateTime _lastFrame = DateTime.UtcNow;
    private double _time = 20;
    private WriteableBitmap? _bitmap;
    private int[] _pixels = Array.Empty<int>();
    private double _calmNow;
    private double _growthNow = -1;
    private double _gust;
    private double _sweep = -1; // a gust of wind crossing the window: 0 → 1, then -1 when done
    private Point _mouse;
    private Point? _lastMouse;

    // Water: height of the surface in each cell, now and one step before.
    private float[] _surface = Array.Empty<float>();
    private float[] _surfaceBefore = Array.Empty<float>();
    private readonly List<(Point From, Point To)> _strokes = new();
    private double _stepsDue;

    /// <summary>0 = normal breeze, 1 = almost still. Eased over a few seconds.</summary>
    public double Calm { get; set; }

    /// <summary>Fireflies drifting over the grass.</summary>
    public bool Fireflies { get; set; }

    /// <summary>
    /// How tall the grass is, 0..1: it grows with the series of days held. Short grass is a
    /// finer, stiffer, darker texture; tall grass has big blades that sway. Eased, so a new
    /// day is seen growing.
    /// </summary>
    public double Growth { get; set; } = 1;

    /// <summary>Flowers in the grass: a few once a week is held, more as it goes on.</summary>
    public int Flowers { get; set; }

    /// <summary>Focus periods finished this week: each leaves a tall flower in the meadow, a duck on the
    /// water, a bird in the clouds or a golden star in the night sky.</summary>
    public int Rewards { get; set; }

    /// <summary>Sends one gust of wind across the meadow, from left to right.</summary>
    public void Sweep()
    {
        if (AsciiFx.MotionEnabled && IsVisible) _sweep = 0;
    }

    public LivingScene()
    {
        // Averages the cells when the glass panels take their blurred, reduced copy.
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        IsHitTestVisible = false;

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            // Slower without GPU rendering (virtual machines), where each frame costs more.
            Interval = TimeSpan.FromMilliseconds(RenderCapability.Tier >> 16 == 0 ? 100 : 60)
        };
        _timer.Tick += (_, _) => DrawFrame();
        IsVisibleChanged += (_, _) =>
        {
            _timer.IsEnabled = IsVisible && AsciiFx.MotionEnabled;
            if (IsVisible) DrawFrame();
        };
        ThemeManager.ThemeChanged += () => DrawFrame();
    }

    /// <summary>The mouse moved over the window: it bends the grass, or leaves a wake on the water.</summary>
    public void Nudge(Point p)
    {
        if (_lastMouse is { } from && ThemeManager.Scene == SceneKind.Water && AsciiFx.MotionEnabled
            && (p - from).Length < 250 && _strokes.Count < 200)
            _strokes.Add((from, p));

        if (_lastMouse is { } last)
            _gust = Math.Clamp(_gust + (p.X - last.X) / 110.0, -1.3, 1.3);
        _lastMouse = _mouse = p;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        DrawFrame();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_bitmap != null) dc.DrawImage(_bitmap, new Rect(0, 0, _bitmap.Width, _bitmap.Height));
    }

    private void DrawFrame()
    {
        if (!IsVisible || ActualWidth < 1 || ActualHeight < 1) return;

        // One bitmap pixel per screen pixel, so the characters stay sharp.
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        if (_bitmap == null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
        {
            _bitmap = new WriteableBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Bgr32, null);
            _pixels = new int[width * height];
            InvalidateVisual();
        }

        var now = DateTime.UtcNow;
        var elapsed = Math.Min(0.25, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;
        _time += elapsed * (1 - 0.7 * _calmNow); // a focus session slows everything down
        var t = _time;
        var kind = ThemeManager.Scene;
        _calmNow += (Math.Clamp(Calm, 0, 1) - _calmNow) * 0.03;
        var growthTarget = Math.Clamp(Growth, 0, 1);
        _growthNow = _growthNow < 0 || !AsciiFx.MotionEnabled ? growthTarget : _growthNow + (growthTarget - _growthNow) * 0.02;
        var growth = _growthNow;
        var stand = 0.3 + 0.7 * growth;   // short grass stands up straight,
        var swing = 0.45 + 0.55 * growth; // stiff,
        var shade = 0.62 + 0.38 * growth; // with thinner, darker blades
        if (_sweep >= 0)
        {
            _sweep += elapsed / 2.4;
            if (_sweep > 1) _sweep = -1;
        }
        var sweepFront = (_sweep * 1.5 - 0.25) * width; // starts off the left edge, ends off the right one
        var sweepPower = _sweep < 0 ? 0 : 1.3 * Math.Sin(Math.PI * _sweep);
        _gust *= 0.93;
        var wind = 1 - 0.85 * _calmNow;
        var mouseX = _mouse.X * dpi.DpiScaleX;
        var mouseY = _mouse.Y * dpi.DpiScaleY;
        var gust = _gust;
        var pixels = _pixels;
        var photo = kind == SceneKind.Grass ? Grass.Value : null;
        var palette = Palettes[kind][ThemeManager.IsDark ? 0 : 1];
        var cols = (width + CellW - 1) / CellW;
        var rows = (height + CellH - 1) / CellH;

        if (kind == SceneKind.Water) MoveWater(cols, rows, dpi, elapsed);
        else _strokes.Clear();
        var surface = _surface;

        Parallel.For(0, rows, r =>
        {
            double y = r * CellH;
            var photoRow = Mirror(r, PhotoRows);
            for (var c = 0; c < cols; c++)
            {
                double x = c * CellW;
                if (photo == null)
                {
                    var (l, a, star) = kind switch
                    {
                        SceneKind.Water => Water(x, y, t, width, height, SlopeAt(surface, c, r, cols, rows)),
                        SceneKind.Clouds => Cloud(x, y, t, height),
                        _ => Sky(x, y, t, width, height, c, r)
                    };
                    DrawCell(c, r, l, a, star);
                    continue;
                }

                var photoCol = Mirror(c, PhotoCols);
                var cell = photoRow * PhotoCols + photoCol;

                // Big turning waves, plus a smaller one for each clump of blades.
                var phase = photo.Phase[cell] * 6;
                var wave = Math.Sin(x * 0.011 + y * 0.006 - t * 1.1 + phase);
                var ripple = Math.Sin(x * 0.031 - y * 0.02 - t * 1.9 + phase * 2);
                var sway = wind * swing * (0.4 * wave + 0.18 * ripple);
                if (sweepPower > 0)
                {
                    var d = (x - sweepFront) / 150;
                    sway += sweepPower * Math.Exp(-d * d);
                }
                if (Math.Abs(gust) > 0.02)
                {
                    var dx = x - mouseX;
                    var dy = y - mouseY;
                    sway += gust * Math.Exp(-(dx * dx + dy * dy) / 16000);
                }

                var light = photo.Sample(photoCol - sway * 3.2, photoRow - sway * 1.4)
                            * (1 + 0.28 * wind * swing * wave * (0.5 + 0.5 * ripple)) * shade;
                var lean = (photo.Angle[cell] % Math.PI + Math.PI) % Math.PI;
                DrawCell(c, r, light, Math.PI / 2 + (lean - Math.PI / 2) * stand + sway * 1.1, 0);
            }
        });

        void DrawCell(int c, int r, double light, double direction, double star)
        {
            var (back, stroke) = palette[Math.Clamp((int)(light * 63), 0, 63)];
            var angle = (int)Math.Round(direction / Math.PI * 8) & 7;
            var glyph = Glyphs[angle * 4 + Math.Clamp((int)(light * 4.5), 0, 3)];
            if (star > 0)
            {
                stroke = palette[Math.Clamp((int)((light + star) * 63), 0, 63)].Stroke;
                glyph = StarGlyphs[star > 0.6 ? 2 : star > 0.4 ? 1 : 0];
            }

            var maxY = Math.Min(CellH, height - r * CellH);
            var maxX = Math.Min(CellW, width - c * CellW);
            for (var py = 0; py < maxY; py++)
            {
                var offset = (r * CellH + py) * width + c * CellW;
                for (var px = 0; px < maxX; px++)
                    pixels[offset + px] = glyph[py * CellW + px] ? stroke : back;
            }
        }

        if (Flowers > 0 && kind == SceneKind.Grass) DrawFlowers(pixels, width, height, t, wind * swing, Flowers);
        if (Rewards > 0) DrawRewards(pixels, width, height, t, wind * swing, kind, Rewards);
        if (Fireflies && kind == SceneKind.Grass) DrawFireflies(pixels, width, height, t);
        _bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
    }

    // Petals (p), heart (o), stem (|): a 5×5 flower, drawn twice as big so that it shows.
    private static readonly string[] FlowerShape = { ".p.p.", "ppopp", ".p.p.", "..|..", "..|.." };
    private static readonly int[] PetalColors = { 0xF4B6C8, 0xFFF4D6, 0xF6DC74, 0xC9B4F0 };

    /// <summary>Flowers scattered in the grass, always at the same places, swaying with it.</summary>
    private static void DrawFlowers(int[] pixels, int width, int height, double t, double wind, int count)
    {
        var night = ThemeManager.IsDark;
        for (var i = 0; i < Math.Min(count, 80); i++)
        {
            var x0 = Hash(i, 1) * width;
            var y0 = (0.12 + 0.86 * Hash(i, 2)) * height;
            var sway = wind * 3 * Math.Sin(x0 * 0.011 + y0 * 0.006 - t * 1.1 + Hash(i, 3) * 2);
            var petal = PetalColors[(int)(Hash(i, 4) * PetalColors.Length) % PetalColors.Length];
            var heart = 0xF2B33D;
            var stem = 0x3E6B23;
            if (night)
            {
                petal = Mix(petal, 0x101808, 0.45);
                heart = Mix(heart, 0x101808, 0.45);
                stem = Mix(stem, 0x050804, 0.5);
            }

            for (var py = 0; py < 5; py++)
            {
                // The head sways, the foot of the stem stays put.
                var x = (int)(x0 + sway * (4 - py) / 4);
                for (var px = 0; px < 5; px++)
                {
                    var what = FlowerShape[py][px];
                    if (what == '.') continue;
                    var color = what == 'p' ? petal : what == 'o' ? heart : stem;
                    for (var k = 0; k < 4; k++)
                    {
                        var yy = (int)y0 + py * 2 + (k >> 1);
                        var xx = x + px * 2 + (k & 1);
                        if (yy >= 0 && yy < height && xx >= 0 && xx < width) pixels[yy * width + xx] = color;
                    }
                }
            }
        }
    }

    // Tall flowers (petals p/q, heart o, stem and leaves g), a duck (body y, eye k, beak o), a bird with its
    // wings up then flat (d), a golden star (s, heart c).
    private static readonly string[] DaisyShape =
    {
        "...ppp...", ".ppqpqpp.", ".pqpppqp.", "pppooOppp", "pqpoOoppq", "pppOooppp", ".pqpppqp.", ".ppqpqpp.", "...ppp...",
        "....g....", "....g....", ".gg.g....", "..ggg.gg.", "....ggg..", "....g....", "....g...."
    };
    private static readonly string[] PoppyShape =
    {
        "..ppppp..", ".ppqppqp.", "pppqpqppp", "ppqoooqpp", "pppoOoppp", ".ppqoqpp.", "..ppppp..",
        "....g....", "....g....", "....g....", "....g.gg.", ".gg.ggg..", "..ggg....", "....g....", "....g...."
    };
    private static readonly string[] TulipShape =
    {
        ".p..p..p.", ".pp.p.pp.", ".ppqpqpp.", ".ppqpqpp.", ".ppqpqpp.", ".ppppppp.", "..ppppp..", "...ppp...",
        "....g....", "....g....", "g...g...g", "gg..g..gg", ".gg.g.gg.", "..ggggg..", "....g...."
    };

    /// <summary>One kind of tall flower: petal, petal's shade, heart, heart's shade.</summary>
    private static readonly (string[] Shape, int Petal, int Shade, int Heart, int HeartShade)[] TallFlowers =
    {
        (DaisyShape, 0xFFFDF4, 0xDCE0D2, 0xF6C445, 0xD99A26),
        (PoppyShape, 0xE8503A, 0xBC3427, 0x2A1A1C, 0x5A3A2E),
        (TulipShape, 0xF29AB8, 0xD46C94, 0, 0),
        (DaisyShape, 0x9DB2F2, 0x7489D6, 0xFFE08A, 0xE0B04A),
        (TulipShape, 0xF8D254, 0xDDA42E, 0, 0)
    };
    private static readonly string[] DuckShape = { ".....yy.", "....ykyo", "y...yyy.", "yyyyyyy.", ".yyyyy.." };
    private static readonly string[] BirdUp = { "d.....d", ".d...d.", "..d.d..", "...d..." };
    private static readonly string[] BirdFlat = { ".......", "ddd.ddd", "...d...", "......." };
    private static readonly string[] StarShape = { "..s..", ".sss.", "sscss", ".sss.", "..s.." };

    private static void DrawRewards(int[] pixels, int width, int height, double t, double wind, SceneKind kind, int count)
    {
        var night = ThemeManager.IsDark;
        int Dim(int color) => night ? Mix(color, 0x0A0F14, 0.35) : color;
        var n = Math.Min(count, 40);

        switch (kind)
        {
            case SceneKind.Grass:
                // The nearest flowers, lower down, are drawn last.
                foreach (var i in Enumerable.Range(0, n).OrderBy(i => Hash(i + 1000, 2)))
                {
                    var flower = TallFlowers[i % TallFlowers.Length];
                    var x = Hash(i + 1000, 1) * (width - 27);
                    var y = (0.2 + 0.72 * Hash(i + 1000, 2)) * height;
                    var lean = wind * 5 * Math.Sin(x * 0.011 + y * 0.006 - t * 1.1 + Hash(i + 1000, 3) * 2);
                    Blit(pixels, width, height, flower.Shape, x, y, 3, lean, 1, c => Dim(c switch
                    {
                        'p' => flower.Petal,
                        'q' => flower.Shade,
                        'o' => flower.Heart,
                        'O' => flower.HeartShade,
                        _ => 0x2F6B24
                    }));
                }
                break;

            case SceneKind.Water:
                for (var i = 0; i < n; i++)
                {
                    var speed = 3 + 5 * Hash(i + 2000, 3);
                    var x = (Hash(i + 2000, 1) * width + t * speed) % (width + 60) - 30;
                    var y = (0.18 + 0.74 * Hash(i + 2000, 2)) * height + 2 * Math.Sin(t * 1.5 + i);
                    Blit(pixels, width, height, DuckShape, x, y, 4, 0, 1, c => Dim(c switch
                    {
                        'k' => 0x1A1A1A,
                        'o' => 0xF08C2B,
                        _ => 0xFFD43B
                    }));
                }
                break;

            case SceneKind.Clouds:
                for (var i = 0; i < n; i++)
                {
                    var speed = 14 + 16 * Hash(i + 3000, 3);
                    var x = (Hash(i + 3000, 1) * width + t * speed) % (width + 40) - 20;
                    var y = (0.06 + 0.6 * Hash(i + 3000, 2)) * height + 6 * Math.Sin(t * 0.8 + i);
                    var wings = Math.Sin(t * 6 + i * 1.3) > 0 ? BirdUp : BirdFlat;
                    Blit(pixels, width, height, wings, x, y, 3, 0, 1, _ => night ? 0xC8D2E6 : 0x2B3A55);
                }
                break;

            default:
                for (var i = 0; i < n; i++)
                {
                    var x = Hash(i + 4000, 1) * (width - 15);
                    var y = (0.04 + 0.76 * Hash(i + 4000, 2)) * height;
                    var shine = 0.65 + 0.35 * Math.Sin(t * (1.5 + Hash(i + 4000, 3)) + i * 1.7);
                    Blit(pixels, width, height, StarShape, x, y, 3, 0, shine, c => c == 'c' ? 0xFFFBE8 : 0xFFD566);
                }
                break;
        }
    }

    /// <summary>Draws a little picture, each character a square of scale × scale pixels. The top
    /// leans by <paramref name="lean"/> pixels while the foot stays put; below 1, it shows through.</summary>
    private static void Blit(int[] pixels, int width, int height, string[] shape, double x0, double y0,
        int scale, double lean, double opacity, Func<char, int> color)
    {
        var last = Math.Max(1, shape.Length - 1);
        for (var py = 0; py < shape.Length; py++)
        {
            var x = (int)(x0 + lean * (last - py) / last);
            for (var px = 0; px < shape[py].Length; px++)
            {
                var what = shape[py][px];
                if (what == '.') continue;
                var c = color(what);
                for (var k = 0; k < scale * scale; k++)
                {
                    var yy = (int)y0 + py * scale + k / scale;
                    var xx = x + px * scale + k % scale;
                    if (yy < 0 || yy >= height || xx < 0 || xx >= width) continue;
                    ref var pixel = ref pixels[yy * width + xx];
                    pixel = opacity >= 1 ? c : Mix(pixel, c, opacity);
                }
            }
        }
    }

    private static void DrawFireflies(int[] pixels, int width, int height, double t)
    {
        const int radius = 16;
        for (var i = 0; i < 16; i++)
        {
            var blink = Math.Sin(t * (0.7 + i % 4 * 0.2) + i * 2.4);
            if (blink <= 0) continue;
            var cx = (int)(width * (0.5 + 0.48 * Math.Sin(t * 0.05 * (1 + i % 3) + i * 1.9)));
            var cy = (int)(height * (0.5 + 0.46 * Math.Sin(t * 0.07 * (1 + i % 2) + i * 3.3)));

            for (var y = Math.Max(0, cy - radius); y < Math.Min(height, cy + radius); y++)
            {
                for (var x = Math.Max(0, cx - radius); x < Math.Min(width, cx + radius); x++)
                {
                    var d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d >= radius) continue;
                    var fall = 1 - d / radius;
                    var amount = blink * (d < 2 ? 0.95 : 0.55 * fall * fall);
                    ref var pixel = ref pixels[y * width + x];
                    pixel = Mix(pixel, 0xFFE18A, amount);
                }
            }
        }
    }

    // ---------- water, clouds, stars: light (0..1), stroke direction, star brightness ----------

    /// <summary>Drops the mouse's wake on the surface, then lets the waves spread and fade.</summary>
    private void MoveWater(int cols, int rows, DpiScale dpi, double elapsed)
    {
        if (_surface.Length != cols * rows)
        {
            _surface = new float[cols * rows];
            _surfaceBefore = new float[cols * rows];
        }

        foreach (var (from, to) in _strokes)
        {
            double x0 = from.X * dpi.DpiScaleX / CellW, y0 = from.Y * dpi.DpiScaleY / CellH;
            double dx = to.X * dpi.DpiScaleX / CellW - x0, dy = to.Y * dpi.DpiScaleY / CellH - y0;
            var length = Math.Sqrt(dx * dx + dy * dy);
            for (var d = 0.0; d < length; d += 1.5)
                Press((int)Math.Round(x0 + dx * d / length), (int)Math.Round(y0 + dy * d / length));
        }
        _strokes.Clear();

        // A fixed number of steps per second, so waves travel as fast at any frame rate.
        _stepsDue = Math.Min(5, _stepsDue + elapsed * 32);
        for (; _stepsDue >= 1; _stepsDue--)
        {
            for (var r = 1; r < rows - 1; r++)
            {
                for (var c = 1; c < cols - 1; c++)
                {
                    var i = r * cols + c;
                    var next = (_surface[i - 1] + _surface[i + 1] + _surface[i - cols] + _surface[i + cols]) * 0.5f
                               - _surfaceBefore[i];
                    _surfaceBefore[i] = next * 0.972f;
                }
            }
            (_surface, _surfaceBefore) = (_surfaceBefore, _surface);
        }

        void Press(int col, int row)
        {
            for (var r = Math.Max(1, row - 3); r <= Math.Min(rows - 2, row + 3); r++)
                for (var c = Math.Max(1, col - 3); c <= Math.Min(cols - 2, col + 3); c++)
                    _surface[r * cols + c] -= (float)(0.28 * Math.Exp(-((c - col) * (c - col) + (r - row) * (r - row)) / 3.0));
        }
    }

    private static double SlopeAt(float[] surface, int c, int r, int cols, int rows)
    {
        if (c < 1 || r < 1 || c >= cols - 1 || r >= rows - 1) return 0;
        var i = r * cols + c;
        return 0.5 * Math.Tanh(1.6 * (surface[i - 1] - surface[i + 1] + surface[i - cols] - surface[i + cols]));
    }

    private static (double, double, double) Water(double x, double y, double t, int width, int height, double slope)
    {
        // A wave bends what is seen through it, like real water.
        x += slope * 30;
        y += slope * 18;
        var near = 0.45 + 0.75 * y / height; // waves look larger toward the viewer
        double wx = x / near, wy = y / near;
        var bendX = Noise(wx / 70 + t * 0.12, wy / 45) * 38;
        var bendY = Noise(wx / 80 + 9, wy / 50 - t * 0.1) * 26;
        var a = Ridge(Noise((wx + bendX) / 64 + t * 0.10, (wy + bendY) / 24 + t * 0.05));
        var b = Ridge(Noise((wx - bendX) / 46 - t * 0.13 + 30, (wy + bendY) / 19 + t * 0.07 + 11));
        var crest = Math.Pow(a * b, 3.2);
        var swell = Fbm(wx / 260 + t * 0.03, wy / 90);
        var fromSun = x - width * 0.68;
        var glint = Math.Exp(-fromSun * fromSun / 30000) * (0.35 + 0.65 * Noise(wx / 16 - t * 0.9, wy / 6 + t * 0.6));
        var light = 0.1 + 0.42 * swell + 0.75 * crest + 0.32 * glint * a;

        // The wave's lit side shines, the other darkens.
        light += (slope > 0 ? 0.85 : 0.4) * slope;
        return (Math.Clamp(light, 0, 1), (a - b) * 1.1 + (Noise(wx / 60 + t * 0.1, wy / 40) - 0.5) * 1.2 + slope * 1.6, 0);
    }

    private static (double, double, double) Cloud(double x, double y, double t, int height)
    {
        var bendX = Fbm(x / 240 + t * 0.01, y / 170) * 110;
        var bendY = Fbm(x / 240 + 50, y / 170 + t * 0.008) * 70;
        double cx = x + bendX - t * 13, cy = y + bendY;
        var thick = Fbm(cx / 260, cy / 150 + 4);
        var thickTowardSun = Fbm((cx - 14) / 260, (cy - 16) / 150 + 4);
        var cover = SmoothStep(0.42, 0.6, thick + 0.07 * (y / height - 0.4));
        var shade = Math.Clamp(0.7 + (thick - thickTowardSun) * 6 - 0.5 * (thick - 0.55), 0, 1);
        var sky = 0.04 + 0.24 * y / height;
        return (Math.Clamp(sky * (1 - cover) + cover * (0.36 + 0.62 * shade), 0, 1),
            (Noise(x / 150 + 20, y / 110) - 0.5) * 3.2, 0);
    }

    private static (double, double, double) Sky(double x, double y, double t, int width, int height, int c, int r)
    {
        // The Milky Way: a ragged diagonal band with dark dust in the middle.
        var across = (x - width * 0.5) * 0.5 + (y - height * 0.5) * 0.87 + (Fbm(x / 150, y / 150) - 0.5) * 190;
        var way = Math.Exp(-across * across / 16000) * (0.3 + 1.0 * Fbm(x / 110 + 7, y / 90));
        var dust = SmoothStep(0.5, 0.68, Fbm(x / 85 + 40, y / 70 + 3)) * Math.Exp(-across * across / 3800);
        var light = 0.06 + 0.1 * y / height + 0.75 * way * (1 - 0.75 * dust);

        var star = 0.0;
        var chance = Hash(c, r);
        if (chance > 0.968 - 0.03 * way)
        {
            var size = Hash(c + 911, r + 377);
            star = (0.3 + 0.65 * size * size) * (0.72 + 0.28 * Math.Sin(t * (1 + 3 * size) + chance * 900));
        }

        // Every twelve seconds or so, a shooting star.
        var pass = t / 12 % 1;
        if (pass < 0.12)
        {
            var dx = x - width * (0.1 + 0.8 * pass / 0.12);
            var dy = y - height * (0.05 + 0.5 * pass / 0.12);
            var along = -(dx * 0.885 + dy * 0.465);
            if (along is > 0 and < 150 && Math.Abs(dy * 0.885 - dx * 0.465) < 4.5)
                return (Math.Max(light, 1 - along / 150), 0.48, 0);
        }
        return (Math.Clamp(light, 0, 1), (Noise(x / 170, y / 150) - 0.5) * 3, star);
    }

    // ---------- noise ----------

    private static double[] BuildGrid()
    {
        // A fixed random grid: the same landscape at every launch.
        var grid = new double[256 * 256];
        var seed = 7u;
        for (var i = 0; i < grid.Length; i++)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            grid[i] = seed / 4294967296.0;
        }
        return grid;
    }

    private static double Noise(double x, double y)
    {
        var xi = (int)Math.Floor(x);
        var yi = (int)Math.Floor(y);
        var fx = x - xi;
        var fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        int a = xi & 255, b = (xi + 1) & 255, c = (yi & 255) * 256, d = ((yi + 1) & 255) * 256;
        var top = Grid[c + a] + (Grid[c + b] - Grid[c + a]) * fx;
        var bottom = Grid[d + a] + (Grid[d + b] - Grid[d + a]) * fx;
        return top + (bottom - top) * fy;
    }

    private static double Fbm(double x, double y) =>
        0.5 * Noise(x, y) + 0.25 * Noise(x * 2 + 17, y * 2 + 5) + 0.13 * Noise(x * 4.1 + 3, y * 4.1 + 9)
        + 0.07 * Noise(x * 8.3, y * 8.3 + 31) + 0.05 * Noise(x * 16, y * 16);

    private static double Ridge(double n) => 1 - Math.Abs(2 * n - 1);

    private static double SmoothStep(double from, double to, double x)
    {
        x = Math.Clamp((x - from) / (to - from), 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static double Hash(int c, int r)
    {
        unchecked
        {
            var h = (uint)c * 374761393u + (uint)r * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / 4294967296.0;
        }
    }

    // ---------- the baked "photo" ----------

    private sealed class Photo
    {
        public readonly float[] Light = new float[PhotoCols * PhotoRows];
        public readonly float[] Angle = new float[PhotoCols * PhotoRows];
        public readonly float[] Phase = new float[PhotoCols * PhotoRows];

        public double Sample(double col, double row)
        {
            col = Math.Clamp(col, 0, PhotoCols - 1.001);
            row = Math.Clamp(row, 0, PhotoRows - 1.001);
            var c = (int)col;
            var r = (int)row;
            var fx = col - c;
            var fy = row - r;
            var i = r * PhotoCols + c;
            var top = Light[i] * (1 - fx) + Light[i + 1] * fx;
            var bottom = Light[i + PhotoCols] * (1 - fx) + Light[i + PhotoCols + 1] * fx;
            return top * (1 - fy) + bottom * fy;
        }
    }

    private static Photo Bake()
    {
        var photo = new Photo();
        Parallel.For(0, PhotoRows, r =>
        {
            for (var c = 0; c < PhotoCols; c++)
            {
                double x = c * CellW, y = r * CellH;
                var i = r * PhotoCols + c;

                // Sunlit slopes and shade.
                var hill = SmoothStep(0.15, 0.72,
                    0.62 * Noise(x / 330 + 3, y / 260 + 8) + 0.38 * Noise(x / 130 + 20, y / 110));
                // Which way the blades lie.
                var angle = -Math.PI * 0.3
                            + (Noise(x / 420 + 9, y / 340 + 5) - 0.5) * 1.7
                            + (Noise(x / 110 + 40, y / 95) - 0.5) * 0.7;

                // Fine noise smeared along that direction: this is what makes blades.
                double dx = Math.Cos(angle), dy = Math.Sin(angle), sum = 0, total = 0;
                for (var k = -9; k <= 9; k++)
                {
                    var w = 1 - Math.Abs(k) / 10.0;
                    sum += w * Noise((x + dx * k * 5) / 5, (y + dy * k * 5) / 5 + 70);
                    total += w;
                }
                var blade = SmoothStep(0.33, 0.67, sum / total);

                photo.Light[i] = (float)Math.Min(1, (0.12 + 0.68 * hill) * (0.35 + 0.9 * blade));
                photo.Angle[i] = (float)angle;
                photo.Phase[i] = (float)Noise(x / 90 + 60, y / 80 + 60);
            }
        });
        return photo;
    }

    // ---------- characters and colours ----------

    /// <summary>Three sizes of star: a dot, a small cross, a larger one.</summary>
    private static readonly bool[][] StarGlyphs = Enumerable.Range(0, 3)
        .Select(size => Enumerable.Range(0, CellW * CellH)
            .Select(i => Math.Abs(i % CellW - 2) + Math.Abs(i / CellW - 3) <= size)
            .ToArray())
        .ToArray();

    /// <summary>32 strokes: 8 angles × 4 weights, the same number of lit pixels at every angle.</summary>
    private static bool[][] BuildGlyphs()
    {
        var glyphs = new List<bool[]>();
        foreach (var angle in Enumerable.Range(0, 8).Select(a => a * Math.PI / 8))
        {
            var nearest = Enumerable.Range(0, CellW * CellH)
                .OrderBy(i =>
                {
                    double x = i % CellW - 2, y = i / CellW - 3;
                    return Math.Abs(-x * Math.Sin(angle) + y * Math.Cos(angle)) + 0.04 * Math.Sqrt(x * x + y * y);
                })
                .ToArray();
            foreach (var lit in new[] { 5, 7, 9, 12 })
            {
                var glyph = new bool[CellW * CellH];
                foreach (var i in nearest.Take(lit)) glyph[i] = true;
                glyphs.Add(glyph);
            }
        }
        return glyphs.ToArray();
    }

    private static (int Back, int Stroke)[] BuildPalette(double back, double stroke, params (double At, int Color)[] stops)
    {
        return Enumerable.Range(0, 64).Select(i =>
        {
            var v = i / 63.0;
            var k = 0;
            while (k < stops.Length - 2 && v > stops[k + 1].At) k++;
            var color = Mix(stops[k].Color, stops[k + 1].Color, (v - stops[k].At) / (stops[k + 1].At - stops[k].At));
            return (Scale(color, back), Scale(color, stroke));
        }).ToArray();
    }

    private static int Mix(int a, int b, double f)
    {
        int Channel(int shift)
        {
            var x = (a >> shift) & 255;
            var y = (b >> shift) & 255;
            return (int)(x + (y - x) * f) << shift;
        }
        return Channel(16) | Channel(8) | Channel(0);
    }

    private static int Scale(int color, double f)
    {
        int Channel(int shift) => Math.Min(255, (int)(((color >> shift) & 255) * f)) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>Beyond the baked area (very large screens), the photo continues mirrored.</summary>
    private static int Mirror(int i, int length)
    {
        i %= length * 2;
        return i < length ? i : length * 2 - 1 - i;
    }
}
