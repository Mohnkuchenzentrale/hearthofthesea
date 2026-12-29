using System;
using System.Diagnostics;

namespace HeartOfTheSea;

/// <summary>Stoppuhr für die Abschnitte eines Bildes. Kostet ausgeschaltet nichts.</summary>
public static class Meter
{
    public enum Of { Rules, React, Aim, Teach, Show, World, Glow, Threat, Hud, Bot }
    public static bool On;
    public static readonly long[] Spent = new long[Enum.GetValues<Of>().Length];

    public readonly struct Lap : IDisposable
    {
        private readonly int _what;
        private readonly long _start;
        public Lap(Of what) => (_what, _start) = ((int)what, On ? Stopwatch.GetTimestamp() : 0);
        public void Dispose() { if (On) Spent[_what] += Stopwatch.GetTimestamp() - _start; }
    }

    public static Lap Time(Of what) => new(what);
}

/// <summary>Merkt sich, wie lange die Bilder beim echten Spielen dauern, damit das Protokoll Ruckler nennt.</summary>
public sealed class Pace
{
    // Klassen zu 0,5 ms bis 100 ms, damit beim Spielen nichts wächst.
    private readonly int[] _frames = new int[201];
    private int _count, _bumps;
    private double _worst;

    public void Add(double seconds)
    {
        double ms = seconds * 1000;
        _frames[(int)Math.Min(200, ms * 2)]++;
        _count++;
        // Ein Ruckler: Dieses Bild stand sichtbar länger als ein Bild bei 40 je Sekunde.
        if (ms > 25) _bumps++;
        _worst = Math.Max(_worst, ms);
    }

    private double At(double share)
    {
        int left = (int)(_count * share);
        for (int i = 0; i < _frames.Length; i++) if ((left -= _frames[i]) < 0) return (i + 1) / 2.0;
        return 100;
    }

    /// <summary>Eine Zeile fürs Protokoll, danach beginnt die Zählung neu.</summary>
    public string Tell()
    {
        string s = _count == 0 ? "keine Bilder" : $"Bilder: üblich {At(0.5):0.0} ms, jedes hundertste über {At(0.99):0.0} ms, schlimmstes {_worst:0} ms, Ruckler über 25 ms: {_bumps} von {_count}";
        Array.Clear(_frames);
        (_count, _bumps, _worst) = (0, 0, 0);
        return s;
    }
}
