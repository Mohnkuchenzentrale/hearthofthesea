using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Godot;

/// <summary>Ton: Die Klänge baut das Spiel selbst, Mischen und Effekte übernimmt der Browser.</summary>
public class AudioStream : GodotObject
{
    internal int Id;
    internal double Seconds;
    internal bool Loops;
    internal virtual void Send() { }
}

public sealed class AudioStreamWav : AudioStream
{
    public enum FormatEnum { Format8Bits, Format16Bits }
    public enum LoopModeEnum { Disabled, Forward }
    private static int _count;
    public FormatEnum Format;
    public LoopModeEnum LoopMode;
    public int MixRate, LoopBegin, LoopEnd;
    public byte[] Data;
    /// <summary>Beim ersten Abspielen wandert der Klang in den Browser, danach braucht ihn hier niemand mehr.</summary>
    internal override unsafe void Send()
    {
        if (Id > 0) return;
        (Id, Seconds, Loops) = (++_count, Data.Length / 2.0 / MixRate, LoopMode == LoopModeEnum.Forward);
        fixed (byte* p = Data) Host.Sound(Id, (IntPtr)p, Data.Length, MixRate, Loops);
        Data = null;
    }
    public void SaveToWav(string path) => Host.Tape(path);
}

public class AudioStreamPlayer : Node
{
    public AudioStream Stream;
    public string Bus = "Master";
    public float PitchScale = 1f, VolumeDb;
    private long _until;
    public bool Playing => Stopwatch.GetTimestamp() < _until;
    private protected virtual double Pan => 0;
    public void Play()
    {
        Stream.Send();
        _until = Stream.Loops ? long.MaxValue : Stopwatch.GetTimestamp() + (long)(Stream.Seconds / PitchScale * Stopwatch.Frequency);
        Host.Play(Stream.Id, AudioServer.GetBusIndex(Bus), PitchScale, VolumeDb, Pan);
    }
}

public sealed class AudioStreamPlayer2D : AudioStreamPlayer
{
    public Vector2 Position;
    public float MaxDistance, Attenuation, PanningStrength;
    // Godot verteilt von der Mitte aus und lässt dabei beide Seiten halb so laut.
    private protected override double Pan => Math.Clamp(Math.Clamp((Position.X - 640f) / 1280f, -1f, 1f) * PanningStrength * 0.5f + 0.5f, 0.001f, 0.999f);
}

public abstract class AudioEffect : GodotObject { internal int Id; internal abstract (string kind, double[] values) Tell(); }
public sealed class AudioEffectReverb : AudioEffect
{
    public float RoomSize, Damping, Wet, Dry, Hipass, PredelayMsec;
    internal override (string, double[]) Tell() => ("reverb", new double[] { RoomSize, Damping, Wet, Dry, Hipass, PredelayMsec });
}
public sealed class AudioEffectLowPassFilter : AudioEffect
{
    private float _cut;
    public float CutoffHz { get => _cut; set { _cut = value; if (Id > 0) Host.Tune(Id, value); } }
    public float Resonance;
    internal override (string, double[]) Tell() => ("lowpass", new double[] { _cut, Resonance });
}
public sealed class AudioEffectEQ6 : AudioEffect
{
    private readonly double[] _db = new double[6];
    public void SetBandGainDb(int band, float db) => _db[band] = db;
    internal override (string, double[]) Tell() => ("eq", _db);
}
public sealed class AudioEffectCompressor : AudioEffect
{
    public float Threshold, Ratio, AttackUs, ReleaseMs, Gain;
    internal override (string, double[]) Tell() => ("compressor", new double[] { Threshold, Ratio, AttackUs / 1e6, ReleaseMs / 1e3, Gain });
}
public sealed class AudioEffectHardLimiter : AudioEffect
{
    public float CeilingDb;
    internal override (string, double[]) Tell() => ("limiter", new double[] { CeilingDb });
}
public sealed class AudioEffectRecord : AudioEffect
{
    internal override (string, double[]) Tell() => ("tape", Array.Empty<double>());
    public void SetRecordingActive(bool on) { }
    public AudioStreamWav GetRecording() => new();
}

public static class AudioServer
{
    private static readonly List<(string name, float db, bool mute)> Buses = new() { ("Master", 0f, false) };
    public static int BusCount => Buses.Count;
    public static void AddBus(int at) => Buses.Add(("", 0f, false));
    public static void SetBusName(int i, string name) => Buses[i] = (name, 0f, false);
    public static void SetBusSend(int i, string to) => Host.Bus(i, GetBusIndex(to));
    public static int GetBusIndex(string name) { for (int i = 0; i < Buses.Count; i++) if (Buses[i].name == name) return i; return 0; }
    public static void AddBusEffect(int bus, AudioEffect e) { var (kind, values) = e.Tell(); e.Id = Host.Effect(bus, kind, values); }
    public static float GetBusVolumeDb(int i) => Buses[i].db;
    public static void SetBusVolumeDb(int i, float db)
    {
        if (Buses[i].db == db) return;
        Buses[i] = (Buses[i].name, db, Buses[i].mute);
        Host.Volume(i, Buses[i].mute ? -90 : db);
    }
    public static void SetBusMute(int i, bool on) { Buses[i] = (Buses[i].name, Buses[i].db, on); Host.Volume(i, on ? -90 : Buses[i].db); }
}
