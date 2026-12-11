using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Tarkyz.UI.Controls;

public enum AsciiParticles
{
    None,
    Leaves,
    Rain,
    Fireflies
}

/// <summary>
/// A living ASCII meadow, in the spirit of "living ASCII": a grid of monospace cells where
/// each cell holds a stroke glyph that follows the lean of the grass blade beneath it, so
/// the whole field sways in the wind instead of being a static picture. Generated
/// procedurally (no image or video), drawn with one GlyphRun per row and colour, at
/// ~15 frames per second, and frozen on a still frame when Windows animations are off.
///
/// Knobs: Wind (lean direction), Amplitude (sway), Calm (0 = breezy, 1 = still; eased),
/// Glow (0..1, light rising from the ground in AccentBrush), Density, Particles (falling
/// leaves, rain or fireflies above the grass). Moving the mouse over the field adds a gust.
/// </summary>
public class AsciiField : FrameworkElement
{
    // Stroke glyphs: 5 lean buckets (strong left → strong right) × 4 weights (tip → base).
    private static readonly char[][] Strokes =
    {
        new[] { '`', '\'', '\\', '\\' },
        new[] { '\'', ';', '(', '\\' },
        new[] { '.', ':', '|', '|' },
        new[] { ',', ';', ')', '/' },
        new[] { ',', ',', '/', '/' },
    };

    private const double FrameSeconds = 1.0 / 15;

    private readonly DispatcherTimer _timer;
    private readonly Random _rng;
    private readonly List<Particle> _particles = new();
    private DateTime _start = DateTime.UtcNow;
    private double _time;
    private double _gust;
    private double _calmNow;
    private double _grow = 1;
    private Point? _lastMouse;

    private GlyphTypeface? _glyphs;
    private double _cellWidth;
    private double _cellHeight;
    private Blade[] _blades = Array.Empty<Blade>();
    private int _cols;
    private int _rows;

    public AsciiField()
    {
        _rng = new Random(Seed);
        // Without GPU rendering (virtual machines, remote desktop) a lower rate stays smooth.
        var frame = RenderCapability.Tier >> 16 == 0 ? 0.1 : FrameSeconds;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(frame) };
        _timer.Tick += (_, _) => Advance();

        IsHitTestVisible = true;
        ClipToBounds = true;
        Loaded += (_, _) => OnShown();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) OnShown();
            else _timer.Stop();
        };
    }

    // ---------- dependency properties ----------

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(AsciiField),
        new FrameworkPropertyMetadata(Brushes.DarkOliveGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TipBrushProperty = DependencyProperty.Register(
        nameof(TipBrush), typeof(Brush), typeof(AsciiField),
        new FrameworkPropertyMetadata(Brushes.OliveDrab, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(AsciiField),
        new FrameworkPropertyMetadata(Brushes.Goldenrod, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ParticleBrushProperty = DependencyProperty.Register(
        nameof(ParticleBrush), typeof(Brush), typeof(AsciiField),
        new FrameworkPropertyMetadata(Brushes.Peru, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize), typeof(double), typeof(AsciiField),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((AsciiField)d).Rebuild()));

    public static readonly DependencyProperty WindProperty = DependencyProperty.Register(
        nameof(Wind), typeof(double), typeof(AsciiField), new PropertyMetadata(0.35));

    public static readonly DependencyProperty AmplitudeProperty = DependencyProperty.Register(
        nameof(Amplitude), typeof(double), typeof(AsciiField), new PropertyMetadata(0.9));

    public static readonly DependencyProperty CalmProperty = DependencyProperty.Register(
        nameof(Calm), typeof(double), typeof(AsciiField), new PropertyMetadata(0.0));

    public static readonly DependencyProperty GlowProperty = DependencyProperty.Register(
        nameof(Glow), typeof(double), typeof(AsciiField),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(double), typeof(AsciiField),
        new PropertyMetadata(0.85, (d, _) => ((AsciiField)d).Rebuild()));

    public static readonly DependencyProperty GrassHeightProperty = DependencyProperty.Register(
        nameof(GrassHeight), typeof(double), typeof(AsciiField),
        new PropertyMetadata(0.8, (d, _) => ((AsciiField)d).Rebuild()));

    public static readonly DependencyProperty ParticlesProperty = DependencyProperty.Register(
        nameof(Particles), typeof(AsciiParticles), typeof(AsciiField),
        new PropertyMetadata(AsciiParticles.None, (d, _) => ((AsciiField)d)._particles.Clear()));

    public static readonly DependencyProperty SeedProperty = DependencyProperty.Register(
        nameof(Seed), typeof(int), typeof(AsciiField), new PropertyMetadata(7, (d, _) => ((AsciiField)d).Rebuild()));

    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public Brush TipBrush { get => (Brush)GetValue(TipBrushProperty); set => SetValue(TipBrushProperty, value); }
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public Brush ParticleBrush { get => (Brush)GetValue(ParticleBrushProperty); set => SetValue(ParticleBrushProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    /// <summary>Lean of the wind, -1 (to the left) … 1 (to the right).</summary>
    public double Wind { get => (double)GetValue(WindProperty); set => SetValue(WindProperty, value); }
    public double Amplitude { get => (double)GetValue(AmplitudeProperty); set => SetValue(AmplitudeProperty, value); }
    /// <summary>0 = normal breeze, 1 = almost still. Eased over a few seconds.</summary>
    public double Calm { get => (double)GetValue(CalmProperty); set => SetValue(CalmProperty, value); }
    /// <summary>0..1: share of the field (from the ground up) lit in AccentBrush.</summary>
    public double Glow { get => (double)GetValue(GlowProperty); set => SetValue(GlowProperty, value); }
    /// <summary>0..1: share of columns that hold a blade.</summary>
    public double Density { get => (double)GetValue(DensityProperty); set => SetValue(DensityProperty, value); }
    /// <summary>0..1: tallest blades, as a share of the field's height.</summary>
    public double GrassHeight { get => (double)GetValue(GrassHeightProperty); set => SetValue(GrassHeightProperty, value); }
    public AsciiParticles Particles { get => (AsciiParticles)GetValue(ParticlesProperty); set => SetValue(ParticlesProperty, value); }
    public int Seed { get => (int)GetValue(SeedProperty); set => SetValue(SeedProperty, value); }

    // ---------- lifecycle ----------

    private void OnShown()
    {
        _start = DateTime.UtcNow;
        _calmNow = Calm;
        _grow = AsciiFx.MotionEnabled ? 0 : 1;
        Rebuild();
        if (AsciiFx.MotionEnabled) _timer.Start();
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Rebuild();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Nudge(e.GetPosition(this));
    }

    /// <summary>Mouse gust; a window can call this when the field sits behind other panels.</summary>
    public void Nudge(Point p)
    {
        if (_lastMouse is { } last)
            _gust = Math.Min(1.6, _gust + Math.Abs(p.X - last.X) / 120.0);
        _lastMouse = p;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _lastMouse = null;
    }

    private void Advance()
    {
        _time = (DateTime.UtcNow - _start).TotalSeconds;
        _gust *= 0.94;
        _calmNow += (Calm - _calmNow) * 0.03;
        if (_grow < 1) _grow = Math.Min(1, _time / 0.6);
        StepParticles();
        InvalidateVisual();
    }

    // ---------- layout of the meadow ----------

    private struct Blade
    {
        public int Height;     // in rows
        public double Phase;
        public double Stiffness;
        public bool Flower;
    }

    private struct Particle
    {
        public double X, Y, Vx, Vy, Life;
        public char Glyph;
    }

    private void Rebuild()
    {
        _glyphs ??= ResolveGlyphTypeface();
        if (_glyphs == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        var advance = _glyphs.AdvanceWidths.TryGetValue(_glyphs.CharacterToGlyphMap['|'], out var w) ? w : 0.6;
        _cellWidth = advance * FontSize;
        _cellHeight = Math.Round(FontSize * 1.15);
        _cols = Math.Max(1, (int)(ActualWidth / _cellWidth));
        _rows = Math.Max(1, (int)(ActualHeight / _cellHeight));

        var rng = new Random(Seed);
        _blades = new Blade[_cols];
        var maxRows = Math.Max(1, (int)Math.Round(_rows * Math.Clamp(GrassHeight, 0.05, 1)));
        for (var c = 0; c < _cols; c++)
        {
            // Rolling terrain so blades form clumps rather than a flat hedge.
            var terrain = 0.55 + 0.25 * Math.Sin(c * 0.21 + Seed) + 0.2 * Math.Sin(c * 0.057 + Seed * 3);
            var present = rng.NextDouble() < Density;
            _blades[c] = new Blade
            {
                Height = present ? Math.Max(1, (int)Math.Round(maxRows * Math.Clamp(terrain * (0.6 + 0.4 * rng.NextDouble()), 0.15, 1))) : 0,
                Phase = rng.NextDouble() * Math.PI * 2,
                Stiffness = 0.7 + rng.NextDouble() * 0.6,
                Flower = present && rng.NextDouble() < 0.025
            };
        }
    }

    private static GlyphTypeface? ResolveGlyphTypeface()
    {
        foreach (var family in new[] { "JetBrains Mono", "Cascadia Mono", "Consolas", "Courier New" })
        {
            var typeface = new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            if (typeface.TryGetGlyphTypeface(out var glyphs) && glyphs.CharacterToGlyphMap.ContainsKey('|'))
                return glyphs;
        }
        return null;
    }

    // ---------- particles ----------

    private void StepParticles()
    {
        if (Particles == AsciiParticles.None || _cols == 0) return;

        var target = Particles switch
        {
            AsciiParticles.Rain => Math.Max(4, _cols / 3),
            AsciiParticles.Fireflies => Math.Max(3, _cols / 10),
            _ => Math.Max(2, _cols / 14)
        };

        while (_particles.Count < target) _particles.Add(Spawn(initial: _particles.Count < target / 2));

        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            var sway = Math.Sin(_time * 1.3 + p.Life * 3) * 0.08;
            switch (Particles)
            {
                case AsciiParticles.Leaves:
                    p.X += p.Vx + sway + Wind * 0.05;
                    p.Y += p.Vy;
                    p.Glyph = ((int)(p.Y * 2) % 3) switch { 0 => ',', 1 => '\'', _ => '`' };
                    break;
                case AsciiParticles.Rain:
                    p.X += Wind * 0.25;
                    p.Y += p.Vy;
                    break;
                case AsciiParticles.Fireflies:
                    p.X += Math.Sin(_time * 0.9 + p.Life * 7) * 0.12;
                    p.Y += Math.Cos(_time * 0.7 + p.Life * 5) * 0.06;
                    p.Life -= FrameSeconds * 0.25;
                    p.Glyph = Math.Sin(_time * 4 + p.Vx * 20) > 0.2 ? '*' : (Math.Sin(_time * 4 + p.Vx * 20) > -0.4 ? '·' : ' ');
                    break;
            }

            var gone = p.Y >= _rows || p.X < -1 || p.X > _cols + 1 || p.Life <= 0;
            _particles[i] = gone ? Spawn(initial: false) : p;
        }
    }

    private Particle Spawn(bool initial)
    {
        return Particles switch
        {
            AsciiParticles.Rain => new Particle
            {
                X = _rng.NextDouble() * _cols,
                Y = initial ? _rng.NextDouble() * _rows : -1,
                Vy = 0.6 + _rng.NextDouble() * 0.4,
                Life = 1,
                Glyph = Wind > 0.15 ? '/' : Wind < -0.15 ? '\\' : '|'
            },
            AsciiParticles.Fireflies => new Particle
            {
                X = _rng.NextDouble() * _cols,
                Y = _rng.NextDouble() * _rows * 0.7,
                Vx = _rng.NextDouble(),
                Life = 0.5 + _rng.NextDouble(),
                Glyph = '*'
            },
            _ => new Particle
            {
                X = _rng.NextDouble() * _cols,
                Y = initial ? _rng.NextDouble() * _rows : -1,
                Vx = (_rng.NextDouble() - 0.5) * 0.05,
                Vy = 0.05 + _rng.NextDouble() * 0.06,
                Life = _rng.NextDouble() * 10,
                Glyph = ','
            }
        };
    }

    // ---------- drawing ----------

    protected override void OnRender(DrawingContext dc)
    {
        // Transparent fill keeps the whole area hit-testable for the mouse gust.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (_glyphs == null || _blades.Length != _cols || _cols == 0) return;

        var space = _glyphs.CharacterToGlyphMap.TryGetValue(' ', out var sp) ? sp : (ushort)0;
        var calm = Math.Clamp(_calmNow, 0, 1);
        var breeze = (1 - calm) * Amplitude;
        var glowRows = (int)Math.Round(_rows * Math.Clamp(Glow, 0, 1));
        var visibleRows = (int)Math.Ceiling(_rows * _grow);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Layers: 0 = body, 1 = tips, 2 = accent (flowers, glow), 3 = particles.
        var layers = new ushort[4][];
        for (var l = 0; l < 4; l++) layers[l] = new ushort[_cols];
        var brushes = new[] { Foreground, TipBrush, AccentBrush, ParticleBrush };

        var particleCells = new Dictionary<(int, int), char>();
        foreach (var p in _particles)
        {
            var key = ((int)Math.Round(p.X), (int)Math.Round(p.Y));
            if (p.Glyph != ' ') particleCells[key] = p.Glyph;
        }

        var advances = new double[_cols];
        Array.Fill(advances, _cellWidth);

        for (var r = 0; r < _rows; r++)
        {
            for (var l = 0; l < 4; l++) Array.Fill(layers[l], space);
            var fromGround = _rows - 1 - r; // 0 = bottom row
            var any = false;

            for (var c = 0; c < _cols; c++)
            {
                if (particleCells.TryGetValue((c, r), out var pg) && Map(pg, out var pgi))
                {
                    layers[3][c] = pgi;
                    any = true;
                    continue;
                }

                var blade = _blades[c];
                if (fromGround >= blade.Height || fromGround >= visibleRows) continue;

                var frac = (fromGround + 1.0) / blade.Height; // 1 at the tip
                // A slow wave rolling across the meadow + each blade's own sway + gusts.
                var wave = Math.Sin(_time * 0.8 - c * 0.09);
                var own = Math.Sin(_time * 1.7 * blade.Stiffness + blade.Phase + c * 0.3);
                var lean = Wind * 0.6 * (1 - calm * 0.7)
                           + breeze * (0.55 * wave + 0.45 * own) * Math.Pow(frac, 1.4)
                           + _gust * Math.Sin(_time * 3 + c * 0.5) * frac;
                var bucket = Math.Clamp((int)Math.Round(lean * 2) + 2, 0, 4);
                var weight = frac > 0.85 ? 0 : frac > 0.6 ? 1 : frac > 0.3 ? 2 : 3;
                var glyph = Strokes[bucket][weight];

                int layer;
                if (blade.Flower && fromGround == blade.Height - 1)
                {
                    glyph = '*';
                    layer = 2;
                }
                else if (fromGround < glowRows)
                {
                    layer = 2;
                }
                else
                {
                    layer = weight <= 1 ? 1 : 0;
                }

                if (Map(glyph, out var gi))
                {
                    layers[layer][c] = gi;
                    any = true;
                }
            }

            if (!any) continue;
            var baseline = new Point(0, r * _cellHeight + _glyphs.Baseline * FontSize);
            for (var l = 0; l < 4; l++)
            {
                if (Array.TrueForAll(layers[l], g => g == space)) continue;
                var run = new GlyphRun(_glyphs, 0, false, FontSize, (float)pixelsPerDip,
                    (ushort[])layers[l].Clone(), baseline, advances, null, null, null, null, null, null);
                dc.DrawGlyphRun(brushes[l], run);
            }
        }
    }

    private bool Map(char c, out ushort glyph)
    {
        if (_glyphs != null && _glyphs.CharacterToGlyphMap.TryGetValue(c, out glyph)) return true;
        glyph = 0;
        return false;
    }
}
