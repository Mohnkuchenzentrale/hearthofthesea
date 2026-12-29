using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Eine Kammer. Biegungen sind Kammern, die nicht breiter sind als ihr Gang.</summary>
public sealed record Hall(Vector2 Pos, float R, HallKind Kind);
public enum HallKind { Start, Bend, Fight, Niche, Stone }

/// <summary>Die Form eines Ortes: Kammern, Gänge dazwischen und Säulen darin. Ohne Kammern ist überall offenes Wasser.</summary>
public sealed class Cave
{
    public readonly List<Hall> Halls = new();
    public readonly List<(int a, int b, float w)> Links = new();
    public readonly List<(Vector2 pos, float r)> Pillars = new();

    public IEnumerable<Hall> Of(HallKind kind) => Halls.Where(h => h.Kind == kind);

    // ---- Wände -------------------------------------------------------------------------------

    /// <summary>Abstand zur nächsten Wand, negativ im Fels. Dazu die Richtung ins Freie.</summary>
    private float Room(Vector2 p, out Vector2 way)
    {
        way = Vector2.Zero;
        if (Halls.Count == 0) return 1e6f;
        float best = -1e6f;
        foreach (var h in Halls)
        {
            float d = h.R - h.Pos.DistanceTo(p);
            if (d > best) (best, way) = (d, h.Pos - p);
        }
        foreach (var (a, b, w) in Links)
        {
            var (from, along) = (Halls[a].Pos, Halls[b].Pos - Halls[a].Pos);
            var axis = from + along * Math.Clamp((p - from).Dot(along) / along.LengthSquared(), 0f, 1f);
            float d = w - axis.DistanceTo(p);
            if (d > best) (best, way) = (d, axis - p);
        }
        foreach (var (pos, r) in Pillars)
        {
            float d = pos.DistanceTo(p) - r;
            if (d < best) (best, way) = (d, p - pos);
        }
        way = way.Normalized();
        return best;
    }

    public float Room(Vector2 p) => Room(p, out _);

    /// <summary>Mindestens so viel Platz ist hier. Das Raster spart die genaue Rechnung, solange keine Wand nah ist.</summary>
    private float AtLeast(Vector2 p)
    {
        if (_wall == null) return -1e6f;
        int x = (int)Math.Round((p.X - _zero.X) / Step), y = (int)Math.Round((p.Y - _zero.Y) / Step);
        return x < 0 || y < 0 || x >= _w || y >= _h ? -1e6f : _wall[y * _w + x] - Spot(y * _w + x).DistanceTo(p);
    }

    /// <summary>Sicher so viel Platz? Falsch heißt nur: genau nachrechnen.</summary>
    public bool Wide(Vector2 p, float r) => AtLeast(p) >= r;

    /// <summary>Wie weit etwas mit diesem Radius verschoben werden muss, damit es nicht im Fels steckt.</summary>
    public Vector2 Push(Vector2 p, float r)
    {
        if (AtLeast(p) >= r) return Vector2.Zero;
        float room = Room(p, out var way);
        return room >= r ? Vector2.Zero : way * (r - room);
    }

    public Vector2 Inside(Vector2 p, float r)
    {
        for (int i = 0; i < 4; i++) p += Push(p, r);
        return p;
    }

    /// <summary>Freie Sicht ohne Fels dazwischen. Mit Radius: Passt ein Körper hindurch? An den Enden darf es eng sein.</summary>
    public bool Clear(Vector2 a, Vector2 b, float r = 6f)
    {
        if (Halls.Count == 0) return true;
        float far = a.DistanceTo(b), at = 0f, first = Room(a), last = Room(b);
        if (first < 0f || last < 0f) return false;
        while (at < far)
        {
            var p = a.Lerp(b, at / far);
            float room = AtLeast(p);
            if (room < r + 20f) room = Room(p);
            if (room < Math.Min(r, Math.Min(first + at, last + far - at) - 2f) || room < 0f) return false;
            // So weit ist ringsum frei, also darf der nächste Schritt so groß sein.
            at += Math.Max(14f, (room - r) * 0.6f);
        }
        return true;
    }

    // ---- Wege --------------------------------------------------------------------------------

    private const float Step = 50f;
    private float[] _free, _wall;
    private int _w, _h;
    private Vector2 _zero;
    private readonly Dictionary<int, float[]> _fields = new();

    /// <summary>Legt ein Raster über den Ort: wie viel Platz ist wo. Feste Felsen zählen als Hindernis.</summary>
    public void Chart(IReadOnlyList<(Vector2 pos, float r)> rocks)
    {
        if (Halls.Count == 0) return;
        _fields.Clear();
        _zero = new Vector2(Halls.Min(h => h.Pos.X - h.R), Halls.Min(h => h.Pos.Y - h.R)) - Vector2.One * Step;
        var end = new Vector2(Halls.Max(h => h.Pos.X + h.R), Halls.Max(h => h.Pos.Y + h.R)) + Vector2.One * Step;
        (_w, _h) = ((int)((end.X - _zero.X) / Step) + 1, (int)((end.Y - _zero.Y) / Step) + 1);
        _wall = null;
        var wall = new float[_w * _h];
        _free = new float[_w * _h];
        for (int i = 0; i < _free.Length; i++)
        {
            var p = Spot(i);
            _free[i] = wall[i] = Room(p);
            if (_free[i] > 0f) foreach (var (pos, r) in rocks) _free[i] = Math.Min(_free[i], pos.DistanceTo(p) - r);
        }
        _wall = wall;
    }

    private Vector2 Spot(int i) => _zero + new Vector2(i % _w, i / _w) * Step;

    /// <summary>Das nächste freie Feld.</summary>
    private int Cell(Vector2 p)
    {
        int x = Math.Clamp((int)Math.Round((p.X - _zero.X) / Step), 0, _w - 1), y = Math.Clamp((int)Math.Round((p.Y - _zero.Y) / Step), 0, _h - 1);
        int best = y * _w + x;
        if (_free[best] >= Narrow) return best;
        float near = 1e9f;
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                if (x + dx < 0 || y + dy < 0 || x + dx >= _w || y + dy >= _h) continue;
                int i = (y + dy) * _w + x + dx;
                float d = Spot(i).DistanceTo(p);
                if (_free[i] >= Narrow && d < near) (near, best) = (d, i);
            }
        return best;
    }

    private const float Narrow = 30f, Roomy = 130f;

    /// <summary>Wie weit es von überall bis zu diesem Feld ist. Enge Stellen zählen länger.</summary>
    private float[] Field(int goal)
    {
        if (_fields.TryGetValue(goal, out var far)) return far;
        if (_fields.Count > 12) _fields.Clear();
        far = new float[_free.Length];
        Array.Fill(far, 1e6f);
        var open = new PriorityQueue<int, float>();
        far[goal] = 0f;
        open.Enqueue(goal, 0f);
        while (open.TryDequeue(out int i, out float at))
        {
            if (at > far[i]) continue;
            int x = i % _w, y = i / _w;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && dy == 0) || x + dx < 0 || y + dy < 0 || x + dx >= _w || y + dy >= _h) continue;
                    int k = i + dy * _w + dx;
                    if (_free[k] < Narrow) continue;
                    float d = at + (dx != 0 && dy != 0 ? 1.414f : 1f) * Step * (1f + Math.Max(0f, Roomy - _free[k]) / Roomy * 3f);
                    if (d >= far[k]) continue;
                    far[k] = d;
                    open.Enqueue(k, d);
                }
        }
        _fields[goal] = far;
        return far;
    }

    /// <summary>Nächster Punkt auf dem Weg zum Ziel und wie weit es noch ist.</summary>
    public (Vector2 next, float far) Way(Vector2 from, Vector2 to)
    {
        if (_free == null) return (to, from.DistanceTo(to));
        var field = Field(Cell(to));
        int i = Cell(from), goal = Cell(to);
        float far = field[i];
        // Drei Felder voraus, damit der Weg rund wird.
        for (int n = 0; n < 3 && i != goal; n++)
        {
            int best = i;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = i % _w + dx, y = i / _w + dy;
                    if (x >= 0 && y >= 0 && x < _w && y < _h && field[y * _w + x] < field[best]) best = y * _w + x;
                }
            if (best == i) break;
            i = best;
        }
        return (i == goal ? to : Spot(i), far);
    }

    /// <summary>Liegt dieser Punkt auf dem direkten Weg von Kammer zu Kammer?</summary>
    public bool OnPath(Vector2 p, float r)
    {
        foreach (var (a, b, _) in Links)
        {
            var (from, along) = (Halls[a].Pos, Halls[b].Pos - Halls[a].Pos);
            if ((from + along * Math.Clamp((p - from).Dot(along) / along.LengthSquared(), 0f, 1f)).DistanceTo(p) < r) return true;
        }
        return false;
    }

    // ---- Bauen -------------------------------------------------------------------------------

    private bool Fits(Vector2 pos, float r, int parent, float gap = 95f)
    {
        for (int i = 0; i < Halls.Count; i++)
            if (i != parent && Halls[i].Pos.DistanceTo(pos) < Halls[i].R + r + gap) return false;
        // Auch der neue Gang darf nichts Fremdes streifen.
        foreach (var (a, b, w) in Links)
        {
            if (a == parent || b == parent) continue;
            for (float t = 0f; t <= 1f; t += 0.1f)
            {
                var p = Halls[parent].Pos.Lerp(pos, t);
                var (from, along) = (Halls[a].Pos, Halls[b].Pos - Halls[a].Pos);
                if ((from + along * Math.Clamp((p - from).Dot(along) / along.LengthSquared(), 0f, 1f)).DistanceTo(p) < w + r * t + gap) return false;
            }
        }
        for (int i = 0; i < Halls.Count; i++)
            if (i != parent)
                for (float t = 0.2f; t <= 1f; t += 0.2f)
                    if (Halls[i].Pos.DistanceTo(Halls[parent].Pos.Lerp(pos, t)) < Halls[i].R + 160f) return false;
        return true;
    }

    private int Add(Vector2 pos, float r, HallKind kind, int parent, float w)
    {
        Halls.Add(new Hall(pos, r, kind));
        if (parent >= 0) Links.Add((parent, Halls.Count - 1, w));
        return Halls.Count - 1;
    }

    /// <summary>Das Riff am Anfang: eine Kammer und eine Nische zum Üben.</summary>
    public static Cave Reef()
    {
        var c = new Cave();
        c.Add(Vector2.Zero, 430f, HallKind.Start, -1, 0f);
        c.Add(new Vector2(760, -160), 190f, HallKind.Bend, 0, 170f);
        c.Add(new Vector2(1080, 60), 190f, HallKind.Niche, 1, 150f);
        return c;
    }

    /// <summary>Ein Weg durch mehrere Kammern, dazu Nischen und die Kammer des Klangsteins.</summary>
    public static Cave Make(Place place, int fights, bool stone, bool boss, Random rng)
    {
        float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        // Lange Gänge, wo Strömung trägt, weite Hallen, wo Platz gebraucht wird.
        var (wide, reach, bends, pillars) = place switch
        {
            Place.Kelp => (1.08f, 1f, 1, 1), Place.Dusk => (1.12f, 0.95f, 1, 1), Place.Wrecks => (1f, 0.9f, 1, 3),
            Place.Current => (0.92f, 1.2f, 2, 1), Place.Vents => (1f, 1f, 1, 2), Place.Abyss => (1.15f, 1.05f, 1, 2), _ => (1f, 1f, 1, 1),
        };
        if (boss) (bends, pillars) = (1, 4);
        Cave c = null;
        for (int trial = 0; trial < 80; trial++)
        {
            c = new Cave();
            // Gelingt es lange nicht, wird der Weg immer gerader.
            float bow = 1.25f * (1f - trial / 90f), head = Rnd(0f, Mathf.Tau), side = rng.Next(2) == 0 ? 1f : -1f;
            int last = c.Add(Vector2.Zero, 250f, HallKind.Start, -1, 0f);
            bool ok = true;
            for (int i = 0; i < fights && ok; i++)
            {
                for (int k = 0; k <= bends && ok; k++)
                {
                    bool hall = k == bends;
                    float w = Rnd(185f, 220f), r = hall ? boss ? 690f : Rnd(370f, 450f) * wide : w;
                    head += Rnd(0.25f, 1f) * bow * side;
                    if (rng.Next(3) > 0) side = -side;
                    var from = c.Halls[last];
                    var pos = from.Pos + Vector2.FromAngle(head) * (from.R + r + Rnd(120f, 260f) * reach);
                    ok = c.Fits(pos, r, last);
                    last = c.Add(pos, r, hall ? HallKind.Fight : HallKind.Bend, last, w);
                }
            }
            if (ok) break;
        }
        // Seitenkammern: erst der Klangstein, dann Nischen hinter brüchigem Fels.
        int Side(float r, float w, HallKind kind, float gap)
        {
            for (int i = 0; i < 90; i++)
            {
                int parent = rng.Next(c.Halls.Count);
                var from = c.Halls[parent];
                if (from.Kind is HallKind.Niche or HallKind.Stone || (kind == HallKind.Stone && from.Kind != HallKind.Fight)) continue;
                var pos = from.Pos + Vector2.FromAngle(Rnd(0f, Mathf.Tau)) * (from.R + r + gap);
                if (!c.Fits(pos, r, parent, 60f)) continue;
                // Nicht in einen Gang hinein, der schon dort abgeht.
                if (c.Links.Any(l => (l.a == parent || l.b == parent) && Math.Abs((c.Halls[l.a == parent ? l.b : l.a].Pos - from.Pos).AngleTo(pos - from.Pos)) < 0.75f)) continue;
                return c.Add(pos, r, kind, parent, w);
            }
            return -1;
        }
        if (stone) Side(255f, 180f, HallKind.Stone, 110f);
        for (int i = 0; i < (boss ? 1 : 2); i++) Side(165f, 125f, HallKind.Niche, 100f);
        // Säulen stehen nie auf dem direkten Weg.
        foreach (var h in c.Of(HallKind.Fight).ToArray())
            for (int i = 0, made = 0; i < 40 && made < pillars; i++)
            {
                float r = Rnd(48f, boss ? 100f : 78f);
                var p = h.Pos + Vector2.FromAngle(Rnd(0f, Mathf.Tau)) * Rnd(r + 130f, Math.Max(r + 131f, h.R - r - 120f));
                if (p.DistanceTo(h.Pos) > h.R - r - 105f || c.Pillars.Any(o => o.pos.DistanceTo(p) < o.r + r + 190f)) continue;
                if (c.OnPath(p, r + 110f)) continue;
                c.Pillars.Add((p, r));
                made++;
            }
        return c;
    }
}
