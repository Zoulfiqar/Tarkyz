using System;
using System.IO;
using System.Linq;
using Tarkyz.Core.Sound;
using Xunit;

namespace Tarkyz.Tests;

public class SoundTests
{
    public static TheoryData<Ambience> Ambiences => new(Enum.GetValues<Ambience>());

    [Theory]
    [MemberData(nameof(Ambiences))]
    public void AnAmbienceIsAQuietSeamlessLoop(Ambience kind)
    {
        var samples = SoundSynth.Samples(kind);
        Assert.Equal((int)(SoundSynth.LoopSeconds * SoundSynth.Rate), samples.Length);
        Assert.All(samples, s => Assert.InRange(s, -0.31f, 0.31f)); // softer than the bells
        Assert.True(samples.Max(Math.Abs) > 0.2f, "not silent");

        // Played again from the start, the last sample leads to the first without a click.
        var steps = samples.Zip(samples.Skip(1), (a, b) => Math.Abs(a - b)).OrderBy(d => d).ToArray();
        var usual = steps[(int)(steps.Length * 0.999)];
        Assert.True(Math.Abs(samples[^1] - samples[0]) <= usual + 0.01f, "the loop clicks");
    }

    [Fact]
    public void TheSameSoundIsMadeEveryTime() =>
        Assert.Equal(SoundSynth.Wav(Ambience.Water), SoundSynth.Wav(Ambience.Water));

    [Theory]
    [InlineData(Chime.FocusDone)]
    [InlineData(Chime.BreakDone)]
    public void ABellRingsAndFades(Chime kind)
    {
        var samples = SoundSynth.Samples(kind);
        Assert.True(samples.Take(SoundSynth.Rate).Max(Math.Abs) > 0.5f);
        Assert.True(samples.Skip(samples.Length - SoundSynth.Rate / 10).Max(Math.Abs) < 0.1f, "it should die away");
    }

    [Fact]
    public void TheWavHeaderIsRight()
    {
        var wav = SoundSynth.Wav(Chime.FocusDone);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(SoundSynth.Rate, BitConverter.ToInt32(wav, 24));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
    }

    /// <summary>With TARKYZ_SONS set to a folder, writes every sound there, to listen to them.</summary>
    [Fact]
    public void WritesTheSoundsWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("TARKYZ_SONS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var kind in Enum.GetValues<Ambience>()) File.WriteAllBytes(Path.Combine(folder, $"{kind}.wav"), SoundSynth.Wav(kind));
        foreach (var kind in Enum.GetValues<Chime>()) File.WriteAllBytes(Path.Combine(folder, $"{kind}.wav"), SoundSynth.Wav(kind));
    }
}
