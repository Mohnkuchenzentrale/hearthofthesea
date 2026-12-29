using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

public enum Place { Shallows, Kelp, Dusk, Wrecks, Current, Vents, Abyss }

public sealed record PlaceInfo(string Name, string Hint, Color Tint, int From);

/// <summary>Fels, Muschel oder Kiste. Muscheln enthalten Perlen, Kisten ein Teil.</summary>
public sealed class Rock { public Vector2 Pos; public float R, Hp = 1f, Flash; public int Pearls, Seed; public bool Brittle; public Kind? Inside; public bool Opens => Pearls > 0 || Inside != null; }
public sealed class Weed { public Vector2 Pos; public float R, Burn = -1f; public bool Lit => Burn > 0f; }
public sealed class Jelly { public Vector2 Pos, Vel; public float Clock; }
public sealed class Stream { public Vector2 A, B; public float Width; public Vector2 Dir => (B - A).Normalized(); }
/// <summary>Ein Blasenring trägt weiter, wer hindurchschwimmt. Eine ganze Kette davon bringt eine Perle.</summary>
public sealed class Ring { public Vector2 Pos, Dir; public float Wait; public int Chain; }
public sealed class Vent { public Vector2 Pos; public float Clock; public bool Warns => Clock > Tuning.VentPause; public bool Erupts => Clock > Tuning.VentPause + Tuning.VentWarn; }
public sealed class Stone { public Vector2 Pos; public int Beats; public bool Awake, Guarded; public float Glow; }
public sealed class Pearl { public Vector2 Pos, Vel; }

/// <summary>Was an einem Ort im Wasser steht. Alles davon wirkt auf Spieler und Gegner gleich.</summary>
public sealed class Terrain
{
    public static readonly Dictionary<Place, PlaceInfo> Info = new()
    {
        [Place.Shallows] = new("Flachwasser", "Muscheln öffnen sich, wenn du sie berührst oder beschießt", new Color(0.1f, 0.55f, 0.6f), 1),
        [Place.Kelp] = new("Seetangwald", "Seetang bremst alle. Glut setzt ihn in Brand", new Color(0.12f, 0.6f, 0.3f), 2),
        [Place.Dusk] = new("Quallenfeld", "Zapfquallen entladen sich auf alles in ihrer Nähe", new Color(0.4f, 0.35f, 0.85f), 2),
        [Place.Wrecks] = new("Schiffsfriedhof", "Trümmer fangen Geschosse ab. In den Kisten stecken Teile", new Color(0.55f, 0.45f, 0.25f), 3),
        [Place.Current] = new("Kalte Strömung", "Die Strömung trägt alles mit, auch Geschosse und Minen", new Color(0.35f, 0.7f, 0.9f), 4),
        [Place.Vents] = new("Schwarze Raucher", "Wo der Kreis sich füllt, bricht gleich Glut aus", new Color(0.74f, 0.27f, 0.19f), 5),
        [Place.Abyss] = new("Mahlstrom", "Der Strudel zieht alles zu sich", new Color(0.55f, 0.15f, 0.6f), 6),
    };

    public Place Place;
    public Cave Cave = new();
    public readonly List<Ring> Rings = new();
    public readonly HashSet<int> Paid = new();
    public readonly List<Rock> Rocks = new();
    public readonly List<Weed> Weeds = new();
    public readonly List<Jelly> Jellies = new();
    public readonly List<Stream> Streams = new();
    public readonly List<Vent> Vents = new();
    public Vector2? Whirl;
    /// <summary>Wie weit und wie stark der Strudel zieht. Unter 0 stößt er ab. Spin ist nur fürs Bild.</summary>
    public float Reach = Tuning.WhirlRadius, Force = 1f, Spin;
    public Stone Stone;

    public static Terrain Make(Place place, int fights, Random rng, bool stone, bool boss)
    {
        var cave = Cave.Make(place, fights, stone, boss, rng);
        var t = new Terrain { Place = place, Cave = cave };
        var taken = new List<(Vector2 pos, float r)> { (Vector2.Zero, 130f) };
        taken.AddRange(cave.Pillars.Select(p => (p.pos, p.r)));
        var halls = cave.Halls.Where(h => h.Kind is HallKind.Fight or HallKind.Start).ToArray();
        float all = halls.Sum(h => h.R * h.R);
        if (stone) { t.Stone = new Stone { Pos = cave.Of(HallKind.Stone).FirstOrDefault()?.Pos ?? cave.Of(HallKind.Fight).First().Pos }; taken.Add((t.Stone.Pos, 90f)); }
        Vector2 Spot(float r, bool solid = false)
        {
            for (int i = 0; ; i++)
            {
                Hall hall = null;
                // Große Kammern bekommen mehr ab.
                for (float at = (float)rng.NextDouble() * all; hall == null;) foreach (var h in halls) if ((at -= h.R * h.R) <= 0f) { hall = h; break; }
                var p = hall.Pos + Vector2.FromAngle((float)rng.NextDouble() * Mathf.Tau) * Mathf.Sqrt((float)rng.NextDouble()) * Math.Max(10f, hall.R - r - 25f);
                if (i < 60 && (taken.Any(o => o.pos.DistanceTo(p) < o.r + r + 50f) || cave.Room(p) < r || (solid && cave.OnPath(p, r + 110f)))) continue;
                taken.Add((p, r));
                return p;
            }
        }
        void Fels(int n, float min, float max) { for (int i = 0; i < n; i++) { float r = min + (float)rng.NextDouble() * (max - min); t.Rocks.Add(new Rock { Pos = Spot(r, true), R = r, Hp = 9999f, Seed = rng.Next(1000) }); } }
        int size = Math.Max(1, fights);
        switch (place)
        {
            case Place.Shallows: Fels(2 + size, 28, 50); break;
            case Place.Kelp:
                Fels(size, 26, 40);
                for (int i = 0; i < 3 + size * 3; i++) { float r = 60 + rng.Next(40); t.Weeds.Add(new Weed { Pos = Spot(r * 0.55f), R = r }); }
                break;
            case Place.Dusk:
                Fels(size, 26, 44);
                for (int i = 0; i < 3 + size * 3; i++) t.Jellies.Add(new Jelly { Pos = Spot(20f), Clock = i });
                break;
            case Place.Wrecks:
                Fels(2 + size * 2, 24, 54);
                for (int i = 0; i < 3; i++) t.Rocks.Add(new Rock { Pos = Spot(20f), R = 20f, Hp = 4f, Seed = rng.Next(1000), Inside = HeartOfTheSea.Foes.Find(rng) });
                break;
            case Place.Current: Fels(1 + size, 28, 48); break;
            case Place.Vents:
                Fels(1 + size, 28, 48);
                for (int i = 0; i < 2 + size * 3; i++) t.Vents.Add(new Vent { Pos = Spot(50f), Clock = i * 0.8f });
                break;
            case Place.Abyss:
                Fels(1 + size, 26, 42);
                t.Whirl = cave.Of(HallKind.Fight).Last().Pos;
                for (int i = 0; i < 4; i++) t.Jellies.Add(new Jelly { Pos = Spot(20f), Clock = i });
                break;
        }
        // Gänge: Blasenringe zum Hindurchschießen, in der Strömung trägt das Wasser selbst.
        for (int i = 0; i < cave.Links.Count; i++)
        {
            var (a, b, w) = cave.Links[i];
            var (from, to) = (cave.Halls[a], cave.Halls[b]);
            if (to.Kind is HallKind.Niche or HallKind.Stone) continue;
            if (place == Place.Current) t.Streams.Add(new Stream { A = from.Pos, B = to.Pos, Width = w * 0.8f });
            if (rng.Next(100) < 72) t.Hoops(from, to, i);
        }
        // Nischen liegen hinter brüchigem Fels, den ein Schub zerbricht.
        foreach (var n in cave.Of(HallKind.Niche))
        {
            var link = cave.Links.First(l => cave.Halls[l.b] == n);
            var from = cave.Halls[link.a];
            var dir = (n.Pos - from.Pos).Normalized();
            t.Rocks.Add(new Rock { Pos = from.Pos + dir * (from.R + 22f), R = link.w * 0.86f, Hp = 9999f, Seed = rng.Next(1000), Brittle = true });
            for (int i = 0; i < 2; i++) t.Rocks.Add(new Rock { Pos = n.Pos + dir.Orthogonal() * (i * 80f - 40f), R = 17f, Hp = 3f, Pearls = 1 + rng.Next(2), Seed = rng.Next(1000) });
            if (rng.Next(2) == 0) t.Rocks.Add(new Rock { Pos = n.Pos + dir * 70f, R = 20f, Hp = 4f, Seed = rng.Next(1000), Inside = HeartOfTheSea.Foes.Find(rng) });
        }
        for (int i = 0; i < 2; i++) t.Rocks.Add(new Rock { Pos = Spot(17f), R = 17f, Hp = 3f, Pearls = 1, Seed = rng.Next(1000) });
        t.Chart();
        return t;
    }

    /// <summary>Das Riff am Anfang: Ringe zum Ausprobieren und eine Perle hinter Fels.</summary>
    public static Terrain Reef()
    {
        var t = new Terrain { Cave = Cave.Reef() };
        t.Hoops(t.Cave.Halls[0], t.Cave.Halls[1], 0);
        var (from, niche) = (t.Cave.Halls[1], t.Cave.Halls[2]);
        t.Rocks.Add(new Rock { Pos = from.Pos.Lerp(niche.Pos, 0.5f), R = 128f, Hp = 9999f, Seed = 5, Brittle = true });
        t.Rocks.Add(new Rock { Pos = niche.Pos + new Vector2(60, 20), R = 17f, Hp = 3f, Pearls = 2, Seed = 3 });
        t.Chart();
        return t;
    }

    private void Chart() => Cave.Chart(Rocks.Where(r => !r.Opens && !r.Brittle).Select(r => (r.Pos, r.R)).ToArray());

    private void Hoops(Hall from, Hall to, int chain)
    {
        var dir = (to.Pos - from.Pos).Normalized();
        // Der Gang zwischen den Kammern, die Ringe schlängeln sich leicht hindurch.
        float start = Math.Max(150f, from.R - 60f), end = from.Pos.DistanceTo(to.Pos) - (to.Kind == HallKind.Bend ? 60f : to.R - 40f);
        int n = Math.Clamp((int)((end - start) / Tuning.RingGap) + 1, 2, 4);
        for (int i = 0; i < n; i++)
            Rings.Add(new Ring { Pos = from.Pos + dir * Mathf.Lerp(start, end, i / (n - 1f)) + dir.Orthogonal() * 38f * Mathf.Sin(i * 1.9f + chain), Dir = dir, Chain = chain });
    }

    /// <summary>Wohin das Wasser an dieser Stelle zieht.</summary>
    public Vector2 Pull(Vector2 at)
    {
        var pull = Vector2.Zero;
        foreach (var s in Streams)
        {
            float off = Math.Abs((at - s.A).Dot(s.Dir.Orthogonal())), along = (at - s.A).Dot(s.Dir);
            if (off < s.Width && along > 0f && along < s.A.DistanceTo(s.B)) pull += s.Dir * Tuning.StreamPull * Math.Min(1f, (s.Width - off) / 30f);
        }
        if (Whirl is { } w)
        {
            var to = w - at;
            float d = to.Length();
            if (d < Reach && d > 12f) pull += (to / d * Force + to.Orthogonal() / d * 0.8f * Math.Abs(Force)) * Tuning.WhirlPull * (1f - d / Reach * 0.6f);
        }
        return pull;
    }
}
