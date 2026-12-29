using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HeartOfTheSea;

/// <summary>
/// Alle Geräusche entstehen im Code. Der eigene Körper spielt beim Puls seinen Lauf, jede Teileart mit eigenem Instrument.
/// Die Musik hängt am Herzschlag: Er ist das Schlagzeug, Bass und Flächen folgen ihm.
/// </summary>
public partial class Sounds : Node
{
    private const int Rate = 44100;
    private const string World = "Welt", Music = "Musik", Mix = "Mischung";
    private static readonly int[] Scale = { 0, 3, 5, 7, 10 };
    /// <summary>Grundtöne der Akkorde in Halbtönen über A, dazu die Terz (3 Moll, 4 Dur). Je Ort eine eigene Folge.</summary>
    private static readonly (int root, int third)[][] Chords =
    {
        new[] { (0, 3), (8, 4), (3, 4), (10, 4) },
        new[] { (0, 3), (3, 4), (10, 4), (5, 3) },
        new[] { (0, 3), (5, 3), (8, 4), (7, 3) },
        new[] { (0, 3), (10, 4), (8, 4), (10, 4) },
    };

    private sealed class Voice { public AudioStreamWav[] Takes; public float Volume; public int Gap = 45; public ulong Last; }
    private enum Tone { Pluck, Wood, Glass, Reed, Choir, Soft, Bell }

    private readonly Dictionary<FxKind, Voice> _voices = new();
    private readonly Dictionary<Tone, AudioStreamWav> _tones = new();
    private readonly List<AudioStreamPlayer2D> _players = new();
    private readonly List<AudioStreamPlayer> _band = new();
    private readonly Random _rng = new(1);
    private AudioStreamWav _pad, _bass, _drum, _tick;
    private AudioEffectLowPassFilter _muffle;
    private ulong _lastNote, _lastPearl;
    private int _pearls;
    private float _off = -1f, _cut = 9000f, _want = 9000f;

    public override void _Ready()
    {
        AddBus(Mix, "Master");
        AddBus(World, Mix);
        AddBus(Music, Mix);
        Effect(World, new AudioEffectReverb { RoomSize = 0.55f, Damping = 0.65f, Wet = 0.16f, Dry = 0.9f, Hipass = 0.15f, PredelayMsec = 25 });
        Effect(Music, _muffle = new AudioEffectLowPassFilter { CutoffHz = _cut, Resonance = 0.4f });
        Effect(Music, new AudioEffectReverb { RoomSize = 0.85f, Damping = 0.5f, Wet = 0.35f, Dry = 0.75f, Hipass = 0.2f });
        // Bässe zurück, Mitten und Höhen nach vorn, sonst klingt es auf kleinen Boxen dumpf.
        var eq = new AudioEffectEQ6();
        foreach (var (band, db) in new[] { (0, -7f), (1, -5f), (2, 0f), (3, 3.5f), (4, 5f), (5, 3f) }) eq.SetBandGainDb(band, db);
        Effect(Mix, eq);
        Effect(Mix, new AudioEffectCompressor { Threshold = -16f, Ratio = 3f, AttackUs = 4000, ReleaseMs = 160, Gain = 5f });
        Effect(Mix, new AudioEffectHardLimiter { CeilingDb = -1f });
        for (int i = 0; i < 36; i++)
        {
            var p = new AudioStreamPlayer2D { Bus = World, MaxDistance = 100000f, Attenuation = 0.0001f, PanningStrength = 0.7f };
            AddChild(p);
            _players.Add(p);
        }
        for (int i = 0; i < 18; i++)
        {
            var p = new AudioStreamPlayer { Bus = Music };
            AddChild(p);
            _band.Add(p);
        }
        Compose();
        var deep = new AudioStreamPlayer { Stream = Rumble(7f), VolumeDb = -34f, Bus = Music };
        AddChild(deep);
        deep.Play();
    }

    private static void AddBus(string name, string to)
    {
        int i = AudioServer.BusCount;
        AudioServer.AddBus(i);
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, to);
    }

    /// <summary>Nur für Prüfläufe: schneidet mit, was zu hören wäre.</summary>
    public static AudioEffectRecord Record()
    {
        var tape = new AudioEffectRecord();
        Effect(Mix, tape);
        tape.SetRecordingActive(true);
        return tape;
    }

    private static void Effect(string bus, AudioEffect e) => AudioServer.AddBusEffect(AudioServer.GetBusIndex(bus), e);

    // ---- Klangbau ----------------------------------------------------------------------------

    /// <summary>Ein Klang aus Schichten. Jede Schicht legt sich auf dieselbe Spur.</summary>
    // Im Browser rechnet JavaScript die innersten Schleifen (Host.Sine, Host.Noise und Host.Wave in web/), das ist dort zehnmal schneller.
    private sealed class Track
    {
        public readonly double[] Data;
        private readonly Random _rng;
        public Track(float seconds, int seed) { Data = new double[(int)(seconds * Rate)]; _rng = new Random(seed); }

        /// <summary>Nach dem Vierzehnfachen der Abklingzeit ist nichts mehr zu hören, dort hört auch das Rechnen auf. Das spart beim Start das meiste.</summary>
        private int Until(double at, double fall) => Math.Min(Data.Length, (int)((at + fall * 14) * Rate));

        /// <summary>Gleitender Sinus. Obertöne machen ihn heller.</summary>
        public Track Sine(double at, double from, double to, double fall, double volume, double shine = 0, double attack = 0.002, double wobble = 0)
        {
#if WEB
            Host.Sine(Data, Rate, (int)(at * Rate), Until(at, fall), at, from, to, fall, volume, shine, attack, wobble);
            return this;
#else
            double phase = 0;
            int end = Until(at, fall);
            for (int i = (int)(at * Rate); i < end; i++)
            {
                double t = i / (double)Rate - at, f = to + (from - to) * Math.Exp(-t / (fall * 0.4));
                phase += Math.Tau * f * (wobble == 0 ? 1 : 1 + wobble * Math.Sin(t * 33)) / Rate;
                double v = Math.Sin(phase);
                if (shine != 0) v += shine * (0.5 * Math.Sin(2 * phase) + 0.3 * Math.Sin(3 * phase));
                Data[i] += v * volume * Math.Min(1, t / attack) * Math.Exp(-t / fall);
            }
            return this;
#endif
        }

        /// <summary>Rauschen durch ein wanderndes Bandfilter: Wasser, Krachen, Zischen.</summary>
        public Track Noise(double at, double from, double to, double width, double fall, double volume, double attack = 0.001, double buzz = 0)
        {
#if WEB
            Host.Noise(Data, Rate, (int)(at * Rate), Until(at, fall), at, from, to, width, fall, volume, attack, buzz, _rng.Next());
            return this;
#else
            double low = 0, band = 0;
            int i = (int)(at * Rate), end = Until(at, fall);
            for (; i < end; i++)
            {
                double t = i / (double)Rate - at, f = to + (from - to) * Math.Exp(-t / (fall * 0.6));
                double g = 2 * Math.Sin(Math.PI * Math.Min(f, 7000) / Rate), x = _rng.NextDouble() * 2 - 1;
                low += g * band;
                band += g * (x - low - width * band);
                double v = band * Math.Sqrt(width) * 1.6;
                if (buzz > 0) v *= 0.35 + 0.65 * (Math.Sin(Math.Tau * buzz * t) > 0 ? 1 : 0);
                Data[i] += v * volume * Math.Min(1, t / attack) * Math.Exp(-t / fall);
            }
            // Der Würfel läuft weiter, damit alles danach genauso klingt wie immer.
            for (; i < Data.Length; i++) _rng.NextDouble();
            return this;
#endif
        }

        /// <summary>Glockiger Klang aus Trägerton und Modulation.</summary>
        public Track Metal(double at, double pitch, double ratio, double index, double fall, double volume)
        {
            int end = Until(at, fall);
            for (int i = (int)(at * Rate); i < end; i++)
            {
                double t = i / (double)Rate - at;
                Data[i] += volume * Math.Min(1, t / 0.002) * Math.Exp(-t / fall) * Math.Sin(Math.Tau * pitch * t + index * Math.Exp(-t / (fall * 0.35)) * Math.Sin(Math.Tau * pitch * ratio * t));
            }
            return this;
        }

        /// <summary>Aufsteigende Blasen.</summary>
        public Track Bubbles(double at, double spread, int count, double volume, double low = 350, double high = 1100)
        {
            for (int i = 0; i < count; i++)
            {
                double f = low + _rng.NextDouble() * (high - low), when = at + spread * i / count + _rng.NextDouble() * 0.03;
                Sine(when, f, f * 1.7, 0.03 + _rng.NextDouble() * 0.025, volume * (0.4 + 0.6 * _rng.NextDouble()));
            }
            return this;
        }

        /// <summary>Viele kleine Risse kurz hintereinander: Schale bricht.</summary>
        public Track Cracks(double at, double spread, int count, double volume)
        {
            for (int i = 0; i < count; i++) Noise(at + spread * Math.Pow(_rng.NextDouble(), 1.6), 1500 + _rng.NextDouble() * 2600, 700, 0.5, 0.012 + _rng.NextDouble() * 0.014, volume * (0.4 + 0.6 * _rng.NextDouble()));
            return this;
        }

        public AudioStreamWav Wav(double peak = 0.85, bool tail = true)
        {
            var bytes = new byte[Data.Length * 2];
#if WEB
            Host.Wave(Data, bytes, peak, tail ? Rate / 50 : 0);
#else
            double top = 0;
            foreach (double v in Data) top = Math.Max(top, Math.Abs(v));
            double scale = top > 0 ? peak / top : 0;
            int fade = Math.Min(Data.Length, Rate / 50);
            for (int i = 0; i < Data.Length; i++)
            {
                double level = Data[i] * scale * (tail ? Math.Min(1.0, (Data.Length - i) / (double)fade) : 1);
                short s = (short)(level * 32000);
                bytes[i * 2] = (byte)s;
                bytes[i * 2 + 1] = (byte)(s >> 8);
            }
#endif
            return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes };
        }
    }

    private void Compose()
    {
        // Je Geräusch: Lautstärke, Länge und Schichten. Drei leicht verschiedene Fassungen, damit nichts nach Maschine klingt.
        var plan = new (FxKind kind, float volume, float length, Action<Track> build)[]
        {
            (FxKind.Bolt, -17, 0.16f, t => t.Noise(0, 2400, 500, 0.6, 0.035, 0.8).Sine(0, 430, 150, 0.04, 0.6)),
            (FxKind.Hit, -13, 0.16f, t => t.Sine(0, 230, 85, 0.045, 0.9).Noise(0, 1500, 600, 0.7, 0.018, 0.7)),
            (FxKind.Break, -8, 0.45f, t => t.Cracks(0, 0.09, 9, 0.9).Sine(0, 170, 55, 0.09, 0.9).Bubbles(0.08, 0.2, 5, 0.18)),
            (FxKind.Cut, -5, 0.8f, t => t.Cracks(0, 0.06, 8, 0.8).Sine(0, 150, 38, 0.2, 1.1).Noise(0.02, 900, 200, 0.6, 0.14, 0.5).Metal(0, 330, 1.41, 3, 0.16, 0.25).Bubbles(0.15, 0.4, 9, 0.16)),
            (FxKind.Heart, -4, 1.5f, t => t.Sine(0, 120, 30, 0.42, 1.2).Noise(0, 700, 120, 0.5, 0.28, 0.8).Cracks(0, 0.12, 10, 0.5).Bubbles(0.2, 1.0, 22, 0.2, 260, 1300)),
            (FxKind.Hurt, -5, 0.6f, t => t.Sine(0, 210, 60, 0.16, 1, 0.5).Noise(0, 1100, 250, 0.6, 0.07, 0.7).Sine(0.02, 311, 294, 0.14, 0.3, 0.6)),
            (FxKind.Block, -16, 0.35f, t => t.Metal(0, 880, 2.4, 1.5, 0.09, 0.6).Sine(0, 500, 900, 0.05, 0.4)),
            (FxKind.Heal, -22, 0.3f, t => t.Bubbles(0, 0.12, 3, 0.6, 700, 1200)),
            (FxKind.Attach, -8, 0.3f, t => t.Cracks(0, 0.01, 2, 0.8).Sine(0.012, 150, 95, 0.07, 1, 0.3).Sine(0.03, 300, 420, 0.05, 0.4)),
            (FxKind.Drop, -12, 0.35f, t => t.Sine(0, 320, 130, 0.08, 0.8).Bubbles(0.05, 0.15, 3, 0.3)),
            (FxKind.Dash, -11, 0.6f, t => t.Noise(0, 350, 1500, 0.5, 0.13, 1, 0.03).Sine(0, 110, 60, 0.1, 0.5).Bubbles(0.1, 0.35, 7, 0.14)),
            (FxKind.Mine, -14, 0.25f, t => t.Sine(0, 170, 320, 0.05, 0.9).Sine(0.06, 240, 400, 0.04, 0.5)),
            (FxKind.Saw, -15, 0.26f, t => t.Noise(0, 2600, 1300, 0.35, 0.07, 1, 0.004, 62).Sine(0, 190, 150, 0.05, 0.4, 0.8)),
            (FxKind.Arc, -16, 0.24f, t => t.Noise(0, 4200, 1800, 0.4, 0.05, 1, 0.001, 118).Sine(0, 1250, 380, 0.03, 0.3)),
            (FxKind.Boom, -8, 1.0f, t => t.Sine(0, 140, 32, 0.26, 1.2).Noise(0, 1000, 140, 0.6, 0.16, 0.9).Bubbles(0.15, 0.5, 10, 0.18)),
            (FxKind.Smash, -5, 0.9f, t => t.Cracks(0, 0.18, 18, 0.9).Sine(0, 130, 40, 0.18, 1.1).Noise(0, 800, 200, 0.6, 0.16, 0.7).Bubbles(0.15, 0.5, 8, 0.15)),
            (FxKind.Steam, -17, 0.6f, t => t.Noise(0, 1200, 3600, 0.7, 0.15, 1, 0.01).Bubbles(0, 0.3, 6, 0.15)),
            (FxKind.Krill, -18, 0.3f, t => t.Bubbles(0, 0.13, 5, 0.6, 900, 2000)),
            (FxKind.Song, -11, 1.5f, t => t.Sine(0, 165, 262, 0.55, 0.8, 0.45, 0.12, 0.012).Sine(0.1, 330, 196, 0.6, 0.4, 0.3, 0.2, 0.015)),
            (FxKind.Leech, -16, 0.4f, t => t.Noise(0, 300, 1300, 0.25, 0.1, 1, 0.03).Sine(0, 120, 260, 0.1, 0.5, 0.5, 0.03)),
            (FxKind.Claw, -11, 0.4f, t => t.Cracks(0, 0.012, 3, 1).Metal(0, 210, 1.73, 2.5, 0.09, 0.6).Noise(0.03, 500, 1400, 0.4, 0.08, 0.4)),
            (FxKind.Spine, -14, 0.35f, t => { for (int i = 0; i < 5; i++) t.Noise(i * 0.013, 3400, 1200, 0.3, 0.02, 0.7); t.Metal(0, 620, 1.5, 1.2, 0.07, 0.35); }),
            (FxKind.Shell, -9, 0.6f, t => t.Cracks(0, 0.05, 4, 0.7).Sine(0, 240, 120, 0.06, 0.7).Metal(0.05, 1318, 2, 0.6, 0.2, 0.3).Bubbles(0.08, 0.3, 6, 0.2)),
            (FxKind.Refine, -7, 1.7f, t => { int[] steps = { 0, 7, 12, 19, 24 }; for (int i = 0; i < 5; i++) t.Metal(i * 0.075, 440 * Math.Pow(2, steps[i] / 12.0), 2, 0.8, 0.4, 0.45); t.Sine(0, 110, 110, 0.4, 0.6, 0.3); }),
            (FxKind.Fuse, -4, 2.4f, t => { t.Noise(0, 300, 3200, 0.5, 0.16, 0.5, 0.1).Sine(0, 110, 220, 0.12, 0.7, 0.4, 0.08).Cracks(0.16, 0.05, 6, 0.8).Sine(0.17, 160, 55, 0.22, 1.1); int[] steps = { 0, 4, 7, 12, 16 }; for (int i = 0; i < 5; i++) t.Metal(0.18 + i * 0.03, 220 * Math.Pow(2, steps[i] / 12.0), 2, 1.1, 0.75, 0.45); }),
            (FxKind.Reflect, -15, 0.4f, t => t.Metal(0, 988, 1.5, 1, 0.1, 0.6).Sine(0, 400, 1300, 0.06, 0.4)),
            (FxKind.Jelly, -9, 0.8f, t => t.Noise(0, 5000, 1300, 0.4, 0.14, 0.9, 0.001, 92).Sine(0, 180, 50, 0.16, 0.9).Metal(0, 740, 1.41, 4, 0.12, 0.3)),
            (FxKind.Vent, -11, 1.3f, t => t.Noise(0, 260, 900, 0.6, 0.45, 1, 0.05).Sine(0, 70, 48, 0.4, 0.8).Bubbles(0.1, 0.9, 16, 0.2, 200, 800)),
            (FxKind.Ignite, -12, 0.9f, t => t.Noise(0, 500, 2200, 0.8, 0.28, 1, 0.06).Cracks(0.1, 0.6, 8, 0.4)),
            (FxKind.StoneBeat, -8, 2.2f, t => t.Metal(0, 146.8, 1.5, 1.2, 0.8, 0.8).Sine(0, 73.4, 73.4, 0.6, 0.7)),
            (FxKind.StoneWake, -3, 4.5f, t => { foreach (var (f, w) in new[] { (110.0, 0.0), (164.8, 0.05), (220.0, 0.12), (277.2, 0.2), (329.6, 0.28), (440.0, 0.4), (554.4, 0.55) }) t.Sine(w, f, f, 1.5, 0.35, 0.35, 0.12, 0.004).Metal(w, f * 2, 2, 0.7, 0.9, 0.12); t.Sine(0, 80, 40, 0.5, 0.8); }),
            (FxKind.Guard, -6, 1.8f, t => t.Sine(0, 98, 73, 0.7, 1, 0.9, 0.05, 0.01).Sine(0.04, 104, 69, 0.7, 0.7, 0.9, 0.08).Noise(0, 200, 500, 0.6, 0.4, 0.4, 0.1)),
            (FxKind.Rage, -2, 2.2f, t => t.Sine(0, 150, 52, 0.9, 1.1, 0.9, 0.04, 0.02).Sine(0.03, 158, 49, 0.9, 0.8, 0.9, 0.06, 0.015).Noise(0, 900, 160, 0.6, 0.6, 0.8, 0.05).Bubbles(0.3, 1.4, 24, 0.16, 180, 700)),
            (FxKind.Lay, -11, 0.6f, t => t.Sine(0, 260, 120, 0.12, 0.9).Bubbles(0.04, 0.4, 8, 0.3, 300, 900)),
            (FxKind.Gulp, -6, 0.8f, t => t.Sine(0, 220, 60, 0.2, 1.1, 0.5, 0.02).Noise(0, 500, 150, 0.5, 0.12, 0.6).Bubbles(0.15, 0.5, 12, 0.25, 160, 520)),
            (FxKind.Crash, -2, 2.0f, t => t.Sine(0, 110, 26, 0.5, 1.3).Cracks(0, 0.35, 34, 1).Noise(0, 1100, 110, 0.7, 0.4, 1).Metal(0, 98, 1.41, 3, 0.5, 0.25).Bubbles(0.3, 1.3, 22, 0.16)),
            (FxKind.Inhale, -8, 2.6f, t => t.Noise(0, 180, 900, 0.5, 1.4, 1, 0.9).Sine(0, 52, 98, 1.3, 0.8, 0.5, 0.8)),
            (FxKind.Exhale, -4, 1.4f, t => t.Noise(0, 1500, 160, 0.6, 0.4, 1, 0.01).Sine(0, 130, 40, 0.4, 1.1).Bubbles(0.1, 0.8, 18, 0.16, 200, 900)),
            (FxKind.Dive, -6, 2.0f, t => t.Noise(0, 1400, 180, 0.6, 0.55, 1, 0.08).Sine(0, 150, 45, 0.6, 0.8).Bubbles(0.2, 1.4, 26, 0.18, 220, 900)),
            (FxKind.Ring, -9, 0.9f, t => t.Metal(0, 440, 2, 0.6, 0.28, 0.7).Noise(0, 500, 2400, 0.5, 0.14, 0.45, 0.02).Bubbles(0.03, 0.35, 9, 0.22, 600, 1500)),
            (FxKind.Bounce, -10, 0.45f, t => t.Sine(0, 130, 240, 0.09, 1, 0.3).Noise(0, 900, 300, 0.6, 0.03, 0.6).Bubbles(0.05, 0.2, 5, 0.2)),
            (FxKind.Ink, -13, 0.7f, t => t.Noise(0, 700, 160, 0.7, 0.2, 1, 0.02).Sine(0, 120, 60, 0.14, 0.7).Bubbles(0.05, 0.4, 9, 0.2, 180, 500)),
            (FxKind.Ram, -8, 0.5f, t => t.Sine(0, 190, 48, 0.12, 1.1).Cracks(0, 0.03, 5, 0.8).Metal(0, 392, 1.41, 2, 0.08, 0.35)),
            (FxKind.Graze, -17, 0.25f, t => t.Noise(0, 1800, 4200, 0.4, 0.05, 0.7, 0.012).Metal(0, 1318, 2, 0.5, 0.07, 0.4)),
            (FxKind.Alarm, -10, 0.7f, t => t.Sine(0, 196, 185, 0.12, 0.8, 0.8, 0.01).Sine(0.13, 262, 247, 0.16, 0.8, 0.8, 0.01)),
            (FxKind.Jet, -14, 0.5f, t => t.Noise(0, 400, 1900, 0.4, 0.12, 1, 0.01).Sine(0, 85, 150, 0.09, 0.7, 0.4)),
            (FxKind.Deny, -11, 0.3f, t => t.Sine(0, 150, 120, 0.07, 1, 0.5).Sine(0.09, 125, 105, 0.07, 0.8, 0.5)),
            (FxKind.Dead, -3, 3.0f, t => t.Sine(0, 165, 32, 1.1, 1, 0.3).Noise(0, 600, 100, 0.6, 0.7, 0.6).Bubbles(0.4, 2.2, 30, 0.16, 200, 900)),
        };
        var takes = new AudioStreamWav[plan.Length * 3];
#if WEB
        // Der Browser rechnet auf einem Kern.
        for (int i = 0; i < takes.Length; i++)
#else
        Parallel.For(0, takes.Length, i =>
#endif
        {
            var track = new Track(plan[i / 3].length, i * 7 + 1);
            plan[i / 3].build(track);
            takes[i] = track.Wav();
        }
#if !WEB
        );
#endif
        for (int i = 0; i < plan.Length; i++) _voices[plan[i].kind] = new Voice { Takes = takes[(i * 3)..(i * 3 + 3)], Volume = plan[i].volume };
        _voices[FxKind.Heal].Gap = 160;
        _voices[FxKind.Song].Gap = 250;

        // Instrumente, alle auf A (220 Hz) gestimmt
        _tones[Tone.Pluck] = String(0.9f, 220, 0.994).Wav();
        _tones[Tone.Wood] = new Track(0.5f, 1).Sine(0, 220, 220, 0.12, 1).Sine(0, 880, 880, 0.035, 0.35).Noise(0, 1600, 900, 0.5, 0.008, 0.3).Wav();
        _tones[Tone.Glass] = new Track(1.0f, 1).Metal(0, 220, 3.5, 0.7, 0.28, 0.7).Sine(0, 880, 880, 0.12, 0.2).Wav();
        _tones[Tone.Reed] = new Track(0.5f, 1).Sine(0, 220, 220, 0.14, 0.8, 0.9, 0.012).Wav();
        _tones[Tone.Choir] = new Track(1.2f, 1).Sine(0, 220, 220, 0.4, 0.7, 0.35, 0.05, 0.006).Sine(0, 221.5, 221.5, 0.4, 0.5, 0.2, 0.06).Wav();
        _tones[Tone.Soft] = new Track(0.4f, 1).Sine(0, 220, 220, 0.09, 1, 0.06, 0.006).Wav();
        _tones[Tone.Bell] = new Track(1.6f, 1).Metal(0, 440, 2, 0.9, 0.5, 0.7).Sine(0, 220, 220, 0.35, 0.35).Wav();

        // Musik
        var pad = new Track(6.5f, 1);
        for (int i = 0; i < pad.Data.Length; i++)
        {
            double t = i / (double)Rate, v = 0;
            for (int k = 1; k <= 5; k++) foreach (double cents in new[] { 0.997, 1.0, 1.0035 }) v += Math.Sin(Math.Tau * 220 * k * cents * t + k) / Math.Pow(k, 1.6);
            pad.Data[i] = v * Math.Min(1, t / 1.6) * Math.Min(1, (6.5 - t) / 2.6);
        }
        _pad = pad.Wav();
        _bass = new Track(0.8f, 1).Sine(0, 111, 110, 0.2, 0.7, 0.8, 0.008).Sine(0, 56, 55, 0.22, 0.6).Wav();
        _drum = new Track(0.5f, 1).Sine(0, 105, 44, 0.12, 1.1).Sine(0.17, 80, 40, 0.09, 0.55).Noise(0, 500, 150, 0.6, 0.02, 0.4).Wav();
        _tick = new Track(0.12f, 1).Noise(0, 5200, 3800, 0.5, 0.018, 0.9).Sine(0, 1400, 900, 0.01, 0.3).Wav();
    }

    /// <summary>Gezupfte Saite: Rauschen kreist in einer Schleife und wird dabei weicher.</summary>
    private static Track String(float seconds, double pitch, double hold)
    {
        var t = new Track(seconds, 1);
        var rng = new Random(5);
        var loop = new double[(int)(Rate / pitch)];
        double soft = 0;
        for (int i = 0; i < loop.Length; i++) loop[i] = soft += (rng.NextDouble() * 2 - 1 - soft) * 0.35;
        for (int i = 0; i < t.Data.Length; i++)
        {
            int at = i % loop.Length;
            t.Data[i] = loop[at];
            loop[at] = (loop[at] + loop[(at + 1) % loop.Length]) * 0.5 * hold;
        }
        return t;
    }

    /// <summary>Dunkles Rauschen der Tiefe, ohne hörbare Naht.</summary>
    private AudioStreamWav Rumble(float seconds)
    {
        int n = (int)(seconds * Rate), over = Rate;
        var raw = new double[n + over];
        double a = 0, b = 0;
        for (int i = 0; i < raw.Length; i++) { a += (_rng.NextDouble() * 2 - 1 - a) * 0.012; b += (a - b) * 0.03; raw[i] = b; }
        var t = new Track(seconds, 1);
        for (int i = 0; i < n; i++) t.Data[i] = i < over ? raw[i] * Math.Sqrt(i / (double)over) + raw[n + i] * Math.Sqrt(1 - i / (double)over) : raw[i];
        var wav = t.Wav(tail: false);
        (wav.LoopMode, wav.LoopBegin, wav.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, 0, n);
        return wav;
    }

    // ---- Abspielen ---------------------------------------------------------------------------

    private static float Pitch(int step)
    {
        step = Math.Clamp(step, 0, 14);
        return Semi(Scale[step % 5] + 12 * (step / 5));
    }

    private static float Semi(float n) => Mathf.Pow(2f, n / 12f);

    private static Tone Instrument(Kind k) => k switch
    {
        >= Kind.Whaler => Instrument(Recipes.For(k).A),
        Kind.Harpoon or Kind.Spines or Kind.Spur => Tone.Pluck,
        Kind.Scatter or Kind.Claw or Kind.Mine => Tone.Wood,
        Kind.Eel or Kind.Krill or Kind.Frost or Kind.Prism or Kind.Line => Tone.Glass,
        Kind.Wake or Kind.Saw or Kind.Leech or Kind.Ember or Kind.Acid => Tone.Reed,
        Kind.Song or Kind.Repair or Kind.Shield => Tone.Choir,
        Kind.Amp or Kind.Echo or Kind.Split or Kind.Surge => Tone.Bell,
        _ => Tone.Soft,
    };

    /// <summary>Ein Ton des eigenen Körpers. Weiter außen und stärker klingt höher.</summary>
    public void Note(Kind part, int step, float louder, float x)
    {
        ulong now = Time.GetTicksMsec();
        if (now - _lastNote < 22) return;
        _lastNote = now;
        var tone = Instrument(part);
        Start(_tones[tone], Pitch(step), (tone switch { Tone.Soft => -20f, Tone.Bell or Tone.Reed => -21f, _ => -17f }) + louder, x);
    }

    public void Chord(int size)
    {
        for (int i = 0; i < Math.Min(5, 2 + size / 3); i++) Start(_tones[Tone.Bell], Pitch(i * 2), -15f, 440f + i * 100f);
    }

    /// <summary>Perlen kurz hintereinander klingen immer höher.</summary>
    public void Pearl(float x)
    {
        ulong now = Time.GetTicksMsec();
        _pearls = now - _lastPearl < 1500 ? _pearls + 1 : 0;
        _lastPearl = now;
        Start(_tones[Tone.Bell], Pitch(5 + _pearls), -10f, x);
    }

    /// <summary>Jeder weitere Blasenring klingt eine Stufe höher.</summary>
    public void Ring(int combo, float x)
    {
        var v = _voices[FxKind.Ring];
        Start(v.Takes[combo % 3], Pitch(combo - 1), v.Volume, x);
    }

    /// <summary>Der Klangstein steigt mit jedem Herzschlag.</summary>
    public void Stone(int beat, float x)
    {
        var v = _voices[FxKind.StoneBeat];
        Start(v.Takes[0], Pitch(beat - 1), v.Volume, x);
    }

    public void Play(FxKind kind, float x = 640f, float louder = 0f, float pitch = 1f)
    {
        if (!_voices.TryGetValue(kind, out var v)) return;
        ulong now = Time.GetTicksMsec();
        if (now - v.Last < (ulong)v.Gap) return;
        if (Start(v.Takes[_rng.Next(3)], pitch * (0.95f + (float)_rng.NextDouble() * 0.1f), v.Volume + louder, x)) v.Last = now;
    }

    private bool Start(AudioStream stream, float pitch, float volume, float x)
    {
        var free = _players.Find(p => !p.Playing);
        if (free == null) return false;
        (free.Stream, free.PitchScale, free.VolumeDb, free.Position) = (stream, pitch, volume, new Vector2(Mathf.Clamp(x, 0f, 1280f), 360f));
        free.Play();
        return true;
    }

    // ---- Musik -------------------------------------------------------------------------------

    /// <summary>Ein Herzschlag. Im Kampf treibt er mit Bass und Trommel, in der Ruhe bleiben Flächen und einzelne Töne.</summary>
    public void Beat(int beat, float length, bool fight, float threat, Place place)
    {
        var song = Chords[(int)place % Chords.Length];
        int bar = beat / 8 % song.Length, at = beat % 8;
        var (root, third) = song[bar];
        int low = root > 5 ? root - 12 : root;
        _want = fight ? 3000f + threat * 6000f : 2200f;
        Band(_drum, 1f, (fight ? -13f : -20f) + Tuning.PulseVolume);
        if (at == 0)
            foreach (int n in new[] { low, low + third, low + 7, low + 12 + third })
                Band(_pad, Semi(n), (fight ? -25f : -22f) - (n > 10 ? 3f : 0f));
        if (fight)
        {
            Band(_bass, Semi(at is 3 or 7 ? low + 7 : at == 6 ? low + 12 : low), -19f + threat * 3f + Tuning.PulseVolume);
            _off = length * 0.5f;
        }
        else if (at % 2 == 0 && _rng.Next(3) == 0) Band(_tones[Tone.Bell], Semi(low + new[] { 0, 7, 12, 12 + third, 19 }[_rng.Next(5)]) * (low < -3 ? 2f : 1f), -25f);
    }

    public void Advance(float dt)
    {
        _cut = Mathf.Lerp(_cut, _want, Math.Min(1f, dt * 1.2f));
        _muffle.CutoffHz = _cut;
        if (_off <= 0f) return;
        _off -= dt;
        if (_off <= 0f) Band(_tick, 1f, -21f + Tuning.PulseVolume);
    }

    /// <summary>In der Pause klingt alles wie durch eine Wand.</summary>
    public void Paused(bool on)
    {
        float goal = on ? -16f : 0f;
        int bus = AudioServer.GetBusIndex(Mix);
        AudioServer.SetBusVolumeDb(bus, Mathf.MoveToward(AudioServer.GetBusVolumeDb(bus), goal, 1.2f));
    }

    private void Band(AudioStream stream, float pitch, float volume)
    {
        var free = _band.Find(p => !p.Playing);
        if (free == null) return;
        (free.Stream, free.PitchScale, free.VolumeDb) = (stream, pitch, volume);
        free.Play();
    }
}
