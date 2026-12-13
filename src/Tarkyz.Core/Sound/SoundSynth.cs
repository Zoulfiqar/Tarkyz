using System;
using System.IO;

namespace Tarkyz.Core.Sound;

/// <summary>The four soundscapes, one per scene.</summary>
public enum Ambience { Wind, Water, Rain, Night }

/// <summary>The Pomodoro bells.</summary>
public enum Chime { FocusDone, BreakDone }

/// <summary>
/// Every sound of Tarkyz is computed here, from noise and sine waves: no recording to license,
/// nothing to download. Mono, 16 bits, as WAV files. The same seed always gives the same sound.
/// </summary>
public static class SoundSynth
{
    public const int Rate = 22050;

    /// <summary>Changes when a sound changes, so the files written on the PC are made again.</summary>
    public const int Version = 9;

    /// <summary>Long enough not to hear the loop, short enough to be made in a blink.</summary>
    public const double LoopSeconds = 24;
    private const double FadeSeconds = 2;

    public static byte[] Wav(Ambience kind) => ToWav(Loop(Render(kind, LoopSeconds + FadeSeconds)));

    public static byte[] Wav(Chime kind) => ToWav(Bells(kind));

    /// <summary>The samples, between -1 and 1, for the tests.</summary>
    internal static float[] Samples(Ambience kind) => Loop(Render(kind, LoopSeconds + FadeSeconds));

    internal static float[] Samples(Chime kind) => Bells(kind);

    // ---------- soundscapes ----------

    private static float[] Render(Ambience kind, double seconds)
    {
        var n = (int)(seconds * Rate);
        var output = new float[n];
        var random = new Random(1000 + (int)kind);
        switch (kind)
        {
            case Ambience.Wind: Wind(output, random); break;
            case Ambience.Water: Water(output, random); break;
            case Ambience.Rain: Rain(output, random); break;
            case Ambience.Night: Night(output, random); break;
        }
        Normalize(output, 0.3f); // ambiences stay well below the bells
        return output;
    }

    // All four are kept far away and slow, like a window left open: a warm, low sound that
    // breathes every ten seconds or so, a soft held chord beneath, and very few events.

    /// <summary>Wind over the meadow: low, slow swells of air.</summary>
    private static void Wind(float[] output, Random random)
    {
        double brown = 0, low = 0, lower = 0;
        for (var i = 0; i < output.Length; i++)
        {
            var t = (double)i / Rate;
            var swell = 0.6 + 0.3 * Math.Sin(t * 0.45) + 0.1 * Math.Sin(t * 0.17 + 2);
            var white = random.NextDouble() * 2 - 1;
            brown = (brown + 0.02 * white) / 1.02;
            low += Pole(140 + 120 * swell) * (brown * 3.5 - low);
            lower += Pole(140 + 120 * swell) * (low - lower); // two poles: softer still
            output[i] = (float)(lower * swell);
        }
        Pad(output, new[] { 220.0, 329.63 }, 0.035);
    }

    /// <summary>Water: a small stream, made of its bubbles, over a soft murmur.</summary>
    private static void Water(float[] output, Random random)
    {
        double b0 = 0, b1 = 0, b2 = 0, low = 0, wander = 0.5;
        for (var i = 0; i < output.Length; i++)
        {
            var white = random.NextDouble() * 2 - 1;
            b0 = 0.99765 * b0 + white * 0.0990460;
            b1 = 0.96300 * b1 + white * 0.2965164;
            b2 = 0.57000 * b2 + white * 1.0526913;
            var pink = b0 + b1 + b2 + white * 0.1848;
            low += Pole(450) * (pink - low);
            if (i % 64 == 0) wander = Math.Clamp(wander + (random.NextDouble() - 0.5) * 0.02, 0.3, 0.7);
            output[i] = (float)(low * 0.08 * wander);
        }
        // Each bubble rings a little higher as it closes: that is what makes water sound like water.
        var seconds = output.Length / (double)Rate;
        for (var at = 0.0; at < seconds - 0.1; at += -Math.Log(1 - random.NextDouble()) / 16)
        {
            var freq = 380 * Math.Pow(2, random.NextDouble() * 1.6);
            var gain = 0.02 + 0.10 * Math.Pow(random.NextDouble(), 2);
            Bubble(output, at, freq, gain, 0.012 + 0.012 * random.NextDouble() * 500 / freq);
        }
    }

    /// <summary>Gentle rain: many tiny drops, a few on the window, and a quiet bed beneath that wanders.</summary>
    private static void Rain(float[] output, Random random)
    {
        double low = 0, under = 0, wander = 0.5;
        for (var i = 0; i < output.Length; i++)
        {
            var white = random.NextDouble() * 2 - 1;
            low += Pole(800) * (white - low);
            under += Pole(150) * (low - under);
            if (i % 64 == 0) wander = Math.Clamp(wander + (random.NextDouble() - 0.5) * 0.03, 0.25, 0.75);
            output[i] = (float)((low - under) * 0.10 * wander);
        }

        // The drops, kept on their own track and softened, so they patter without hissing.
        var drops = new float[output.Length];
        var seconds = output.Length / (double)Rate;
        for (var at = 0.0; at < seconds - 0.01; at += -Math.Log(1 - random.NextDouble()) / 110)
        {
            var start = (int)(at * Rate);
            var gain = 0.25 * Math.Pow(random.NextDouble(), 3); // most are tiny, a few are close
            for (var k = 0; k < Rate / 250 && start + k < drops.Length; k++)
                drops[start + k] += (float)((random.NextDouble() * 2 - 1) * gain * Math.Exp(-k / (Rate * 0.0009)));
        }
        double d1 = 0, d2 = 0;
        for (var i = 0; i < drops.Length; i++)
        {
            d1 += Pole(3000) * (drops[i] - d1);
            d2 += Pole(3000) * (d1 - d2);
            output[i] += (float)d2;
        }
        for (var at = 0.5; at < seconds - 0.2; at += 0.4 + random.NextDouble() * 1.2)
            Drop(output, at, 900 + random.NextDouble() * 600, 0.015);
    }

    /// <summary>A warm summer night by a pond: a slow breeze, frogs answering each other far off,
    /// and one faint cricket. Everything is low and distant: nothing shrill.</summary>
    private static void Night(float[] output, Random random)
    {
        double brown = 0, low = 0, lower = 0;
        for (var i = 0; i < output.Length; i++)
        {
            var t = (double)i / Rate;
            var swell = 0.55 + 0.3 * Math.Sin(t * 0.26) + 0.15 * Math.Sin(t * 0.11 + 1);
            var white = random.NextDouble() * 2 - 1;
            brown = (brown + 0.02 * white) / 1.02;
            low += Pole(110 + 70 * swell) * (brown * 3.5 - low);
            lower += Pole(110 + 70 * swell) * (low - lower);
            output[i] = (float)(lower * swell * 0.8);
        }

        var seconds = output.Length / (double)Rate;
        // Two frogs, one a little lower, each with its own pace: a soft « rrrup » every few seconds.
        foreach (var (pitch, every, gain) in new[] { (420.0, 5.0, 0.05), (560.0, 7.0, 0.03) })
            for (var at = random.NextDouble() * every; at < seconds - 1; at += every * (0.8 + 0.4 * random.NextDouble()))
                Croak(output, at, pitch * (0.97 + 0.06 * random.NextDouble()), gain);

        // One cricket, far away: low for a cricket, very quiet, slow and regular.
        for (var at = 0.3; at < seconds - 0.3; at += 1.4 + 0.2 * random.NextDouble())
            for (var pulse = 0; pulse < 3; pulse++)
                Tone(output, at + pulse * 0.07, 1750, 0.045, 0.006);
    }

    /// <summary>A frog's call: a short trill of rounded pulses, warm with a few harmonics.</summary>
    private static void Croak(float[] output, double at, double freq, double gain)
    {
        var pulses = 5 + (int)(freq % 3);
        for (var p = 0; p < pulses; p++)
        {
            var start = (int)((at + p * 0.055) * Rate);
            var length = (int)(0.04 * Rate);
            var fade = 1 - 0.5 * p / pulses;
            for (var k = 0; k < length && start + k < output.Length; k++)
            {
                var t = (double)k / Rate;
                var envelope = Math.Pow(Math.Sin(Math.PI * k / length), 2) * fade;
                var wave = Math.Sin(2 * Math.PI * freq * t) + 0.4 * Math.Sin(2 * Math.PI * freq * 2 * t)
                           + 0.15 * Math.Sin(2 * Math.PI * freq * 3 * t);
                output[start + k] += (float)(wave * envelope * gain);
            }
        }
    }

    /// <summary>A short, rounded tone that never clicks.</summary>
    private static void Tone(float[] output, double at, double freq, double length, double gain)
    {
        var start = (int)(at * Rate);
        var count = (int)(length * Rate);
        for (var k = 0; k < count && start + k < output.Length; k++)
        {
            var envelope = Math.Pow(Math.Sin(Math.PI * k / count), 2);
            output[start + k] += (float)(Math.Sin(2 * Math.PI * freq * k / Rate) * envelope * gain);
        }
    }
    private static void Bubble(float[] output, double at, double freq, double gain, double decay)
    {
        var start = (int)(at * Rate);
        var length = (int)(decay * 6 * Rate);
        var phase = 0.0;
        for (var k = 0; k < length && start + k < output.Length; k++)
        {
            var t = (double)k / Rate;
            phase += 2 * Math.PI * freq * (1 + 1.2 * t / (decay * 6)) / Rate;
            var envelope = Math.Min(1, t / 0.0015) * Math.Exp(-t / decay);
            output[start + k] += (float)(Math.Sin(phase) * envelope * gain);
        }
    }

    /// <summary>A soft held chord, slightly detuned, that swells and fades slowly.</summary>
    private static void Pad(float[] output, double[] notes, double gain)
    {
        var peak = 0f;
        foreach (var s in output) peak = Math.Max(peak, Math.Abs(s));
        var scale = gain / 0.04 * peak; // relative to the sound it lies under
        for (var i = 0; i < output.Length; i++)
        {
            var t = (double)i / Rate;
            var value = 0.0;
            for (var n = 0; n < notes.Length; n++)
            {
                var f = notes[n];
                var breath = 0.6 + 0.4 * Math.Sin(t * 0.25 + n * 1.7);
                value += (Math.Sin(2 * Math.PI * f * t) + Math.Sin(2 * Math.PI * f * 1.003 * t)
                          + 0.25 * Math.Sin(2 * Math.PI * f * 2 * t)) * breath;
            }
            output[i] += (float)(value / notes.Length * 0.1 * scale);
        }
    }
    private static void Chirp(float[] output, double at, double freq, double gain, Random random)
    {
        var notes = 2 + random.Next(3);
        for (var note = 0; note < notes; note++)
        {
            var start = (int)((at + note * 0.13) * Rate);
            var length = (int)(0.08 * Rate);
            var phase = 0.0;
            for (var k = 0; k < length && start + k < output.Length; k++)
            {
                var x = (double)k / length;
                phase += 2 * Math.PI * freq * (1 + 0.35 * x) / Rate;
                output[start + k] += (float)(Math.Sin(phase) * Math.Sin(Math.PI * x) * gain);
            }
        }
    }

    private static void Drop(float[] output, double at, double freq, double gain)
    {
        var start = (int)(at * Rate);
        var length = (int)(0.09 * Rate);
        var phase = 0.0;
        for (var k = 0; k < length && start + k < output.Length; k++)
        {
            var t = (double)k / Rate;
            phase += 2 * Math.PI * freq * (1 + 0.8 * Math.Min(1, t / 0.04)) / Rate; // the « bloop » rises
            var envelope = Math.Min(1, t / 0.002) * Math.Exp(-t / 0.025);
            output[start + k] += (float)(Math.Sin(phase) * envelope * gain);
        }
    }


    // ---------- bells ----------

    /// <summary>Two notes of a small bell: down for the end of a focus (well done), up for the end of a break.</summary>
    private static float[] Bells(Chime kind)
    {
        var (first, second) = kind == Chime.FocusDone ? (783.99, 659.25) : (659.25, 987.77);
        var output = new float[(int)(3.0 * Rate)];
        Bell(output, 0, first, 1.0);
        Bell(output, 0.38, second, 0.85);
        Normalize(output, 0.7f);
        return output;
    }

    private static readonly (double Ratio, double Gain, double Decay)[] Partials =
    {
        (1.0, 1.0, 1.1), (2.0, 0.45, 1.7), (2.76, 0.22, 2.6), (5.4, 0.10, 4.0), (8.93, 0.04, 6.0)
    };

    private static void Bell(float[] output, double at, double freq, double gain)
    {
        var start = (int)(at * Rate);
        for (var k = 0; start + k < output.Length; k++)
        {
            var t = (double)k / Rate;
            var attack = Math.Min(1, t / 0.004);
            var value = 0.0;
            foreach (var (ratio, partGain, decay) in Partials)
                value += Math.Sin(2 * Math.PI * freq * ratio * t) * partGain * Math.Exp(-t * decay);
            output[start + k] += (float)(value * attack * gain);
        }
    }

    // ---------- helpers ----------

    /// <summary>One-pole low-pass coefficient for this cut-off frequency.</summary>
    private static double Pole(double cutoff) => 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);

    /// <summary>The end is blended into the start, so the sound loops without a seam.</summary>
    private static float[] Loop(float[] rendered)
    {
        var n = (int)(LoopSeconds * Rate);
        var fade = rendered.Length - n;
        var output = new float[n];
        Array.Copy(rendered, output, n);
        for (var i = 0; i < fade; i++)
        {
            var x = (double)i / fade;
            output[i] = (float)(rendered[i] * Math.Sin(x * Math.PI / 2) + rendered[n + i] * Math.Cos(x * Math.PI / 2));
        }
        return output;
    }

    private static void Normalize(float[] samples, float peak)
    {
        var max = 0f;
        foreach (var s in samples) max = Math.Max(max, Math.Abs(s));
        if (max <= 0) return;
        var scale = peak / max;
        for (var i = 0; i < samples.Length; i++) samples[i] *= scale;
    }

    private static byte[] ToWav(float[] samples)
    {
        using var stream = new MemoryStream(44 + samples.Length * 2);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + samples.Length * 2);
        writer.Write("WAVEfmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(samples.Length * 2);
        foreach (var s in samples) writer.Write((short)Math.Round(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        writer.Flush();
        return stream.ToArray();
    }
}
