using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Tarkyz.Core.Sound;
using Tarkyz.UI.Controls;
using Tarkyz.UI.Views;

namespace Tarkyz.UI;

public enum AmbienceMode { Never, Focus, OnScreen }

/// <summary>
/// The soundscape that follows the scene (wind, water, rain, a pond at night) and the Pomodoro bells.
/// The sounds are computed by <see cref="SoundSynth"/> and written once to %LocalAppData%\Tarkyz\sons.
/// Nothing plays unless the user asks for it in the settings, except the bells, which the
/// Pomodoro already offered.
/// </summary>
public static class Sounds
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "sons");

    private static readonly MediaPlayer Player = new();
    private static readonly List<MediaPlayer> Ringing = new();
    private static readonly DispatcherTimer Fader = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private static readonly DispatcherTimer Watch = new() { Interval = TimeSpan.FromSeconds(2) };

    private static Ambience? _playing;
    private static Ambience? _wanted;
    private static double _level; // 0 to 1, follows the fades

    private static double Volume => Math.Clamp(Profile.Current.SoundVolume, 0, 100) / 100.0;

    public static void Start()
    {
        Player.MediaEnded += (_, _) =>
        {
            Player.Position = TimeSpan.Zero; // the sound is made to loop without a seam
            Player.Play();
        };
        Player.MediaFailed += (_, _) => _playing = null; // no Windows media components: silence
        Fader.Tick += (_, _) => Fade();
        Watch.Tick += (_, _) => Update();
        Pomodoro.Changed += Update;
        ThemeManager.ThemeChanged += Update;
        Profile.Changed += Update;
        Watch.Start();
        Update();
    }

    /// <summary>Which soundscape should play now, if any.</summary>
    public static void Update()
    {
        var on = Profile.Current.Ambience switch
        {
            AmbienceMode.Focus => Pomodoro.Phase == PomodoroPhase.Focus && Pomodoro.Running,
            AmbienceMode.OnScreen => TarkyzOnScreen(),
            _ => false
        };
        _wanted = on && Volume > 0 ? AmbienceOf(ThemeManager.Scene) : null;
        if (_wanted != _playing || (_wanted != null && Math.Abs(_level - 1) > 0.001)) Fader.Start();
        else if (_playing != null) Player.Volume = Volume;
    }

    /// <summary>A small bell, at the end of a focus period or a break.</summary>
    public static async void Ring(Chime chime)
    {
        try
        {
            var file = await FileFor($"{chime}", () => SoundSynth.Wav(chime));
            var player = new MediaPlayer { Volume = Math.Max(0.15, Volume) };
            player.MediaEnded += (_, _) => { player.Close(); Ringing.Remove(player); };
            player.MediaFailed += (_, _) => Ringing.Remove(player);
            Ringing.Add(player); // kept, or it could be collected while ringing
            player.Open(new Uri(file));
            player.Play();
        }
        catch
        {
            // No sound: never worth an error.
        }
    }

    public static Ambience? AmbienceOf(SceneKind scene) => scene switch
    {
        SceneKind.Water => Ambience.Water,
        SceneKind.Clouds => Ambience.Rain,
        SceneKind.Stars => Ambience.Night,
        _ => Ambience.Wind
    };

    /// <summary>The main window, or the full screen, is open and not in the taskbar.</summary>
    private static bool TarkyzOnScreen() =>
        Application.Current?.Windows.OfType<Window>()
            .Any(w => w is not ClockWidget && w.IsVisible && w.WindowState != WindowState.Minimized) == true;

    /// <summary>Fades out what plays, switches if needed, then fades in: never a sudden sound.</summary>
    private static async void Fade()
    {
        const double step = 0.05; // a second for a full fade
        if (_playing != _wanted)
        {
            _level = Math.Max(0, _level - step);
            Player.Volume = _level * Volume;
            if (_level > 0) return;
            Player.Stop();
            _playing = null;
            if (_wanted is not { } next)
            {
                Fader.Stop();
                return;
            }
            Fader.Stop();
            try
            {
                var file = await FileFor($"{next}", () => SoundSynth.Wav(next));
                if (_wanted != next) { Fader.Start(); return; }
                Player.Open(new Uri(file));
                Player.Volume = 0;
                Player.Play();
                _playing = next;
            }
            catch
            {
                return; // nothing to play
            }
            Fader.Start();
            return;
        }

        _level = Math.Min(1, _level + step);
        Player.Volume = _level * Volume;
        if (_level >= 1) Fader.Stop();
    }

    /// <summary>The file of a sound, made the first time (a few tenths of a second, away from the window).</summary>
    private static async Task<string> FileFor(string name, Func<byte[]> make)
    {
        var file = Path.Combine(Folder, $"{name}-{SoundSynth.Version}.wav");
        if (!File.Exists(file))
        {
            var bytes = await Task.Run(make);
            Directory.CreateDirectory(Folder);
            var temporary = file + ".tmp";
            await File.WriteAllBytesAsync(temporary, bytes);
            File.Move(temporary, file, overwrite: true);
        }
        return file;
    }
}
