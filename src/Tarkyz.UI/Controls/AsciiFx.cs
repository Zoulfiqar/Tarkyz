using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Tarkyz.UI.Controls;

/// <summary>
/// Small text animations in the Tarkyz ASCII style, as attached properties so XAML can
/// opt in per element:
///   - DecodeText:  the text "decodes" from random glyphs, left to right (titles).
///   - TypeText:    typewriter effect followed by a blinking ▌ cursor (messages).
///   - Frames:      loops through frames separated by § (breathing (●), swaying grass).
///   - HoverArrow:  a button whose label starts with "> " grows to ">> " then ">>> " on hover.
/// When Windows animations are turned off (reduced motion), every effect shows its final
/// state immediately.
/// </summary>
public static class AsciiFx
{
    private const string NoiseGlyphs = "#%&/\\~*+=<>";
    private static readonly Random Rng = new();

    public static bool MotionEnabled => SystemParameters.ClientAreaAnimation;

    // ---------- shared timer plumbing ----------

    private static readonly DependencyProperty TimerProperty =
        DependencyProperty.RegisterAttached("Timer", typeof(DispatcherTimer), typeof(AsciiFx));

    private static void StopTimer(DependencyObject d)
    {
        if (d.GetValue(TimerProperty) is DispatcherTimer timer)
        {
            timer.Stop();
            d.ClearValue(TimerProperty);
        }
    }

    private static void StartTimer(FrameworkElement element, TimeSpan interval, Func<bool> tick)
    {
        StopTimer(element);
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = interval };
        timer.Tick += (_, _) =>
        {
            if (!tick()) StopTimer(element);
        };
        element.SetValue(TimerProperty, timer);
        element.Unloaded -= OnElementUnloaded;
        element.Unloaded += OnElementUnloaded;
        timer.Start();
    }

    private static void OnElementUnloaded(object sender, RoutedEventArgs e) => StopTimer((DependencyObject)sender);

    // ---------- DecodeText ----------

    public static readonly DependencyProperty DecodeTextProperty = DependencyProperty.RegisterAttached(
        "DecodeText", typeof(string), typeof(AsciiFx), new PropertyMetadata(null, OnDecodeTextChanged));

    public static string? GetDecodeText(DependencyObject d) => (string?)d.GetValue(DecodeTextProperty);
    public static void SetDecodeText(DependencyObject d, string? value) => d.SetValue(DecodeTextProperty, value == null ? null : Lang.T(value));

    private static void OnDecodeTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;
        var target = e.NewValue as string ?? string.Empty;

        if (!MotionEnabled || target.Length == 0)
        {
            StopTimer(block);
            block.Text = target;
            return;
        }

        var totalTicks = Math.Max(8, Math.Min(18, target.Length + 4)); // ~400 ms at 25 ms per tick
        var tickCount = 0;
        StartTimer(block, TimeSpan.FromMilliseconds(25), () =>
        {
            tickCount++;
            var resolved = (int)Math.Round(target.Length * (double)tickCount / totalTicks);
            var sb = new StringBuilder(target.Length);
            for (var i = 0; i < target.Length; i++)
            {
                var c = target[i];
                sb.Append(i < resolved || char.IsWhiteSpace(c) ? c : NoiseGlyphs[Rng.Next(NoiseGlyphs.Length)]);
            }
            block.Text = sb.ToString();
            if (tickCount < totalTicks) return true;
            block.Text = target;
            return false;
        });
    }

    // ---------- TypeText ----------

    public static readonly DependencyProperty TypeTextProperty = DependencyProperty.RegisterAttached(
        "TypeText", typeof(string), typeof(AsciiFx), new PropertyMetadata(null, OnTypeTextChanged));

    public static string? GetTypeText(DependencyObject d) => (string?)d.GetValue(TypeTextProperty);
    public static void SetTypeText(DependencyObject d, string? value) => d.SetValue(TypeTextProperty, value == null ? null : Lang.T(value));

    private static void OnTypeTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;
        var target = e.NewValue as string ?? string.Empty;

        if (!MotionEnabled || target.Length == 0)
        {
            StopTimer(block);
            block.Text = target;
            return;
        }

        var shown = 0;
        var blinks = 0;
        StartTimer(block, TimeSpan.FromMilliseconds(22), () =>
        {
            if (shown < target.Length)
            {
                shown = Math.Min(target.Length, shown + 1);
                block.Text = target[..shown] + "▌";
                return true;
            }

            // Cursor blinks three times (one tick ≈ 22 ms, so count in groups of 12).
            blinks++;
            var phase = blinks / 12;
            if (phase >= 6)
            {
                block.Text = target;
                return false;
            }
            block.Text = phase % 2 == 0 ? target + "▌" : target + " ";
            return true;
        });
    }

    // ---------- Frames ----------

    public static readonly DependencyProperty FramesProperty = DependencyProperty.RegisterAttached(
        "Frames", typeof(string), typeof(AsciiFx), new PropertyMetadata(null, OnFramesChanged));

    public static string? GetFrames(DependencyObject d) => (string?)d.GetValue(FramesProperty);
    public static void SetFrames(DependencyObject d, string? value) => d.SetValue(FramesProperty, value);

    public static readonly DependencyProperty FrameMillisecondsProperty = DependencyProperty.RegisterAttached(
        "FrameMilliseconds", typeof(int), typeof(AsciiFx), new PropertyMetadata(500));

    public static int GetFrameMilliseconds(DependencyObject d) => (int)d.GetValue(FrameMillisecondsProperty);
    public static void SetFrameMilliseconds(DependencyObject d, int value) => d.SetValue(FrameMillisecondsProperty, value);

    private static void OnFramesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;
        var frames = (e.NewValue as string ?? string.Empty).Split('§');
        block.Text = frames[0];

        if (!MotionEnabled || frames.Length < 2)
        {
            StopTimer(block);
            return;
        }

        void Start()
        {
            var index = 0;
            StartTimer(block, TimeSpan.FromMilliseconds(GetFrameMilliseconds(block)), () =>
            {
                index = (index + 1) % frames.Length;
                block.Text = frames[index];
                return true;
            });
        }

        // Frames loop forever, so restart them if the element is re-shown after Unloaded.
        block.Loaded += (_, _) =>
        {
            if (ReferenceEquals(GetFrames(block), e.NewValue) && block.GetValue(TimerProperty) == null) Start();
        };
        Start();
    }

    // ---------- HoverArrow ----------

    public static readonly DependencyProperty HoverArrowProperty = DependencyProperty.RegisterAttached(
        "HoverArrow", typeof(bool), typeof(AsciiFx), new PropertyMetadata(false, OnHoverArrowChanged));

    public static bool GetHoverArrow(DependencyObject d) => (bool)d.GetValue(HoverArrowProperty);
    public static void SetHoverArrow(DependencyObject d, bool value) => d.SetValue(HoverArrowProperty, value);

    private static void OnHoverArrowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button button) return;
        button.MouseEnter -= OnArrowEnter;
        button.MouseLeave -= OnArrowLeave;
        if ((bool)e.NewValue)
        {
            button.MouseEnter += OnArrowEnter;
            button.MouseLeave += OnArrowLeave;
        }
    }

    private static readonly DependencyProperty RestingLabelProperty =
        DependencyProperty.RegisterAttached("RestingLabel", typeof(string), typeof(AsciiFx));

    private static readonly DependencyProperty RestingBindingProperty =
        DependencyProperty.RegisterAttached("RestingBinding", typeof(System.Windows.Data.BindingBase), typeof(AsciiFx));

    private static void OnArrowEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var button = (Button)sender;
        if (button.Content is not string label || !label.StartsWith("> ", StringComparison.Ordinal)) return;
        button.SetValue(RestingLabelProperty, label);
        // A bound label (e.g. « > modifier » / « > renforcer ») gets its binding back on leave.
        button.SetValue(RestingBindingProperty,
            System.Windows.Data.BindingOperations.GetBindingBase(button, ContentControl.ContentProperty));
        var rest = label[2..];

        if (!MotionEnabled)
        {
            button.Content = ">>> " + rest;
            return;
        }

        var step = 1;
        StartTimer(button, TimeSpan.FromMilliseconds(60), () =>
        {
            step++;
            button.Content = new string('>', step) + " " + rest;
            return step < 3;
        });
    }

    private static void OnArrowLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var button = (Button)sender;
        StopTimer(button);
        if (button.GetValue(RestingBindingProperty) is System.Windows.Data.BindingBase binding)
        {
            button.SetBinding(ContentControl.ContentProperty, binding);
        }
        else if (button.GetValue(RestingLabelProperty) is string resting)
        {
            button.Content = resting;
        }
        button.ClearValue(RestingLabelProperty);
        button.ClearValue(RestingBindingProperty);
    }

    // ---------- helpers used from code-behind ----------

    /// <summary>ASCII progress bar such as [#######·········].</summary>
    public static string ProgressBar(double fraction, int width = 18)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        var filled = (int)Math.Round(fraction * width);
        return "[" + new string('#', filled) + new string('·', width - filled) + "]";
    }
}
