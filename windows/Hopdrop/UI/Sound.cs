using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Hopdrop.Theming;

namespace Hopdrop.UI;

/// <summary>What a sound is for.</summary>
public enum Cue
{
    /// <summary>A key click: tabs, opening a card, primary buttons.</summary>
    Tap,
    /// <summary>The pocket goes to someone: a hop up.</summary>
    Send,
    /// <summary>You accepted something coming in.</summary>
    Accept,
    /// <summary>Something you sent arrived: a rising chord that lands.</summary>
    Land,
    /// <summary>Something arrived here: the chord coming down into place.</summary>
    Received,
    /// <summary>Someone wants to send you something: a two-tone doorbell.</summary>
    Knock,
    /// <summary>A device joined your orbit.</summary>
    Paired,
    /// <summary>Declined, failed or cancelled: soft and low, never alarming.</summary>
    Fail,
    /// <summary>Files or text went into the pocket: a plop.</summary>
    Pocket,
    /// <summary>The window turns over to settings: a swish.</summary>
    Flip,
    /// <summary>Copied to the clipboard: a tiny tick.</summary>
    Copy,
    /// <summary>A new style or light/dark: an airy sweep.</summary>
    Wipe,
}

public enum SoundLevel
{
    Off,
    /// <summary>Transfers starting and ending, knocks, pairing, failures.</summary>
    KeyMoments,
    /// <summary>Key moments plus clicks, the pocket, the flip and copying.</summary>
    Everything,
}

/// <summary>
/// Hopdrop's sounds, synthesized on the fly. Every style has its own timbre,
/// as it has its own glyph: Hop plucks, Courier knocks on wood, Chamber beeps,
/// Glide chimes, Draft ticks like a pencil, Riso pops. The motifs stay the
/// same, so a landing always sounds like a landing.
/// </summary>
public static class Sound
{
    public static SoundLevel Level { get; set; } = SoundLevel.KeyMoments;
    /// <summary>0…1.</summary>
    public static double Volume { get; set; } = 0.6;
    public static ThemeStyle Style { get; set; } = ThemeStyle.Hop;

    private const int Rate = 44100;
    private static readonly ConcurrentDictionary<(ThemeStyle, Cue), short[]> Cache = new();
    private static readonly Dictionary<Cue, DateTime> Last = [];

    public static bool IsKey(Cue c) => c is Cue.Send or Cue.Accept or Cue.Land or Cue.Received or Cue.Knock or Cue.Paired or Cue.Fail;

    public static void Play(Cue cue, bool preview = false)
    {
        if (!preview && (Level == SoundLevel.Off || (Level == SoundLevel.KeyMoments && !IsKey(cue)))) return;
        // The same cue twice within 60 ms is one sound (two landings in one tick).
        var now = DateTime.UtcNow;
        lock (Last)
        {
            if (Last.TryGetValue(cue, out var t) && (now - t).TotalMilliseconds < 60) return;
            Last[cue] = now;
        }
        var style = Style;
        var volume = Volume;
        Task.Run(() =>
        {
            try
            {
                var pcm = Cache.GetOrAdd((style, cue), k => Render(k.Item1, k.Item2));
                Output.Play(pcm, volume);
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"hopdrop: sound: {e.Message}");
            }
        });
    }

    // ---- the design ----

    /// <summary>How a style sounds.</summary>
    private sealed record Voice(
        Func<double, double> Wave, double Decay, double Attack, double Octave, double Glide, double GlideTime,
        double Noise, double Detune);

    private static double Sine(double p) => Math.Sin(2 * Math.PI * p);
    private static double Triangle(double p) => 1 - 4 * Math.Abs(p - Math.Floor(p + 0.5));
    private static double SoftSquare(double p) => (Sine(p) + Sine(3 * p) / 3 + Sine(5 * p) / 5) * 0.8;
    private static double Marimba(double p) => Sine(p) * 0.8 + Sine(4 * p) * 0.2;

    private static Voice VoiceOf(ThemeStyle s) => s switch
    {
        // Stickers and a bouncing ball: a plucked note that bounces into pitch.
        ThemeStyle.Hop => new(Triangle, 0.11, 0.003, 0, 1.35, 0.025, 0.05, 0),
        // Stamps and envelopes: soft wood with a paper tap on each note.
        ThemeStyle.Courier => new(Marimba, 0.09, 0.002, -1, 1, 0, 0.35, 0),
        // The test lab: clean electronic beeps.
        ThemeStyle.Chamber => new(SoftSquare, 0.16, 0.004, 0, 1, 0, 0, 0),
        // Sky and glass: soft chimes with a long tail and a little shimmer.
        ThemeStyle.Glide => new(Sine, 0.42, 0.012, 0, 1, 0, 0, 0.004),
        // Blueprint and red pencil: short, high and a bit scratchy.
        ThemeStyle.Draft => new(Triangle, 0.05, 0.001, 1, 1, 0, 0.45, 0),
        // Riso blobs: bubbly pops that drop into pitch.
        _ => new(Sine, 0.1, 0.002, 0, 1.9, 0.04, 0.03, 0),
    };

    /// <summary>One note of a motif: semitones above the style's root, when, how loud, how long it rings.</summary>
    private readonly record struct Note(double Semi, double At, double Amp = 0.55, double Ring = 1);

    private static Note[] Motif(Cue cue) => cue switch
    {
        Cue.Tap => [new(7, 0, 0.22, 0.35)],
        Cue.Send => [new(0, 0, 0.45, 0.7), new(7, 0.07, 0.5, 1)],
        Cue.Accept => [new(-5, 0, 0.45, 0.7), new(0, 0.08, 0.5, 1)],
        Cue.Land => [new(0, 0, 0.4), new(4, 0.08, 0.42), new(7, 0.16, 0.45), new(12, 0.24, 0.5, 2.6)],
        Cue.Received => [new(12, 0, 0.4), new(7, 0.08, 0.42), new(4, 0.16, 0.45), new(0, 0.24, 0.5, 2.6), new(12, 0.24, 0.2, 2.6)],
        Cue.Knock => [new(7, 0, 0.55, 2.2), new(3, 0.24, 0.55, 3)],
        Cue.Paired => [new(0, 0, 0.4, 1.5), new(7, 0.09, 0.42, 1.5), new(12, 0.18, 0.45, 2.2), new(19, 0.27, 0.3, 2.4)],
        Cue.Fail => [new(-12, 0, 0.42, 1.2), new(-15, 0.13, 0.4, 1.8)],
        Cue.Pocket => [new(-12, 0, 0.45, 0.8)],
        Cue.Copy => [new(12, 0, 0.2, 0.3)],
        _ => [],
    };

    private static short[] Render(ThemeStyle style, Cue cue)
    {
        var v = VoiceOf(style);
        var root = 1046.5 * Math.Pow(2, v.Octave) / 2; // C5, shifted by the style's octave
        double[] buf;
        if (cue == Cue.Flip) buf = Swish(0.2, 1200, 3800, 0.35);
        else if (cue == Cue.Wipe) buf = Sweep(root, 0.5, v);
        else
        {
            var notes = Motif(cue);
            // Pocket and Riso pops drop more steeply: the plop.
            var glide = cue == Cue.Pocket ? Math.Max(v.Glide, 2.2) : v.Glide;
            var glideTime = cue == Cue.Pocket ? Math.Max(v.GlideTime, 0.05) : v.GlideTime;
            var length = notes.Max(n => n.At + v.Decay * n.Ring * 6) + 0.02;
            buf = new double[(int)(length * Rate)];
            foreach (var n in notes)
            {
                var f = root * Math.Pow(2, n.Semi / 12.0);
                var start = (int)(n.At * Rate);
                var tau = v.Decay * n.Ring;
                var phase = 0.0;
                var phase2 = 0.0;
                var noiseSeed = 1234 + (int)(n.Semi * 31);
                var rng = new Random(noiseSeed);
                for (int i = 0; start + i < buf.Length; i++)
                {
                    var t = i / (double)Rate;
                    var env = (t < v.Attack ? t / v.Attack : 1) * Math.Exp(-(t - v.Attack) / tau);
                    if (env < 0.0005 && t > v.Attack) break;
                    var g = glideTime > 0 && t < glideTime ? 1 + (glide - 1) * (1 - t / glideTime) * (1 - t / glideTime) : 1;
                    phase += f * g / Rate;
                    var s = v.Wave(phase);
                    if (v.Detune > 0)
                    {
                        phase2 += f * g * (1 + v.Detune) / Rate;
                        s = (s + v.Wave(phase2)) * 0.5;
                    }
                    // A short burst of noise on the attack: paper, pencil, a pluck.
                    if (v.Noise > 0 && t < 0.006) s += (rng.NextDouble() * 2 - 1) * v.Noise * (1 - t / 0.006);
                    buf[start + i] += s * env * n.Amp;
                }
            }
        }
        // Soft clip, fade the very end, and scale to 16 bits.
        var pcm = new short[buf.Length];
        for (int i = 0; i < buf.Length; i++)
        {
            var x = Math.Tanh(buf[i] * 1.1);
            var tail = buf.Length - i < 200 ? (buf.Length - i) / 200.0 : 1;
            pcm[i] = (short)(x * tail * 30000);
        }
        return pcm;
    }

    /// <summary>Filtered noise that rises and falls: the window turning over.</summary>
    private static double[] Swish(double seconds, double fromHz, double toHz, double amp)
    {
        var n = (int)(seconds * Rate);
        var buf = new double[n];
        var rng = new Random(7);
        double lp = 0, bp = 0;
        for (int i = 0; i < n; i++)
        {
            var t = i / (double)n;
            var fc = fromHz + (toHz - fromHz) * t;
            var k = 2 * Math.Sin(Math.PI * fc / Rate);
            var x = rng.NextDouble() * 2 - 1;
            // State-variable band-pass.
            lp += k * bp;
            var hp = x - lp - 0.6 * bp;
            bp += k * hp;
            var env = Math.Sin(Math.PI * t);
            buf[i] = bp * env * env * amp * 1.6;
        }
        return buf;
    }

    /// <summary>An airy upward glide over an octave: a new look washing in.</summary>
    private static double[] Sweep(double root, double seconds, Voice v)
    {
        var n = (int)(seconds * Rate);
        var buf = new double[n];
        double phase = 0, phase5 = 0;
        for (int i = 0; i < n; i++)
        {
            var t = i / (double)n;
            var f = root * Math.Pow(2, t);
            phase += f / Rate;
            phase5 += f * 1.5 / Rate;
            var env = Math.Sin(Math.PI * Math.Pow(t, 0.7)) * 0.3;
            buf[i] = (v.Wave(phase) * 0.7 + Sine(phase5) * 0.3) * env;
        }
        return buf;
    }

    /// <summary>Plays 16-bit mono PCM through waveOut. Each sound gets its own handle, so sounds overlap.</summary>
    private static class Output
    {
        public static void Play(short[] pcm, double volume)
        {
            var scaled = new short[pcm.Length];
            for (int i = 0; i < pcm.Length; i++) scaled[i] = (short)(pcm[i] * Math.Clamp(volume, 0, 1));
            var format = new WaveFormat { wFormatTag = 1, nChannels = 1, nSamplesPerSec = Rate, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = Rate * 2 };
            if (waveOutOpen(out var h, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;
            var data = GCHandle.Alloc(scaled, GCHandleType.Pinned);
            var header = new WaveHeader { lpData = data.AddrOfPinnedObject(), dwBufferLength = (uint)(scaled.Length * 2) };
            var hdr = GCHandle.Alloc(header, GCHandleType.Pinned);
            var size = Marshal.SizeOf<WaveHeader>();
            try
            {
                waveOutPrepareHeader(h, hdr.AddrOfPinnedObject(), size);
                waveOutWrite(h, hdr.AddrOfPinnedObject(), size);
                Thread.Sleep((int)(scaled.Length * 1000.0 / Rate) + 80);
                waveOutReset(h);
                waveOutUnprepareHeader(h, hdr.AddrOfPinnedObject(), size);
            }
            finally
            {
                waveOutClose(h);
                hdr.Free();
                data.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormat
        {
            public ushort wFormatTag, nChannels;
            public uint nSamplesPerSec, nAvgBytesPerSec;
            public ushort nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr lpData;
            public uint dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr h, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr h);
    }
}
