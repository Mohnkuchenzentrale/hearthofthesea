using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

public sealed class Part
{
    public Kind Kind;
    public Vector2I At;
    public int Level = 1, Acid;
    public float Hp, MaxHp, Shield, Burn, Wait;
    /// <summary>Nur fürs Bild: Aufleuchten beim Puls, Weiß beim Treffer, Federn beim Andocken.</summary>
    public float Glow, Flash, Snap;
    /// <summary>Nur fürs Bild: Von hier rutscht das Teil an seinen neuen Platz. Unter 0 wartet es noch, bei 1 ist es da.</summary>
    public Vector2 Slide;
    public float Slid;
    /// <summary>Nur fürs Bild: die Zutaten, die gerade zu diesem Teil zusammenfließen, und wie weit sie sind.</summary>
    public (Kind kind, Vector2 off)[] Mix;
    public float Mixed;
    public Vector2 Shift => Slide * (1f - Math.Max(0f, Slid) * Math.Max(0f, Slid));
    /// <summary>Schritte vom Herzen, -1 ohne Verbindung.</summary>
    public int Step = -1, Count;
    public Pulse In;
    public readonly List<Part> From = new();
}

public enum Style { Orbit, Ram, Creep, Flee }

/// <summary>Ein Körper aus sechseckigen Teilen um ein Herz. Spieler und Gegner folgen denselben Regeln.</summary>
public sealed class Body
{
    public static readonly Vector2I[] Sides = { new(1, 0), new(0, 1), new(-1, 1), new(-1, 0), new(0, -1), new(1, -1) };

    public readonly Dictionary<Vector2I, Part> Parts = new();
    public string Name = "";
    public Style Style;
    public bool Foe;
    /// <summary>Gehört zu einem Klangstein.</summary>
    public bool Guard;
    /// <summary>Nur für Bosse: Abschnitt, was er gerade tut und wie lange noch, wohin er stößt, und wie viel Hülle und Teile er am Anfang hatte.</summary>
    public Boss Boss;
    public int Stage, Chain, Whole;
    public Act Act;
    public float ActIn, Shell;
    /// <summary>Wie lange der Abschnitt schon dauert. Zieht er sich, ermüdet der Boss.</summary>
    public float Worn;
    public Vector2 Way;
    public bool Hit;
    /// <summary>Nachwuchs der Brutmutter. Solange Hatch läuft, steckt er noch in der Eihülle.</summary>
    public bool Brood;
    public float Hatch;
    public Vector2 Pos, Vel, Aim;
    /// <summary>Faktor auf allen Schaden dieses Körpers.</summary>
    public float Force = 1f;
    public float BeatIn = 0.5f, BeatLength = Tuning.Beat, Slow, Safe, ContactIn, Turn = 1f, Clock, Swift = 1f, Tough = 1f;
    public int Beats;
    /// <summary>Steckt gerade im Seetang.</summary>
    public bool Stuck;
    public float Radius { get; private set; } = Tuning.PartRadius;
    public float Mass { get; private set; }
    public int Fins { get; private set; }

    /// <summary>Zu welcher Kammer ein Gegner gehört. Seine Gruppe wacht gemeinsam auf.</summary>
    public int Group;
    public bool Asleep;
    /// <summary>Rest des Schubs, Zeit bis zum nächsten eines Gegners, und wohin er dann geht.</summary>
    public float Rush, ThrustIn = 2f, WakeIn;
    public Vector2 Mark;
    /// <summary>Nächster Punkt auf dem Weg zum Ziel, ab und zu neu gesucht.</summary>
    public Vector2 Next;
    public bool Sees = true;
    public float LookIn;

    public Part Heart => Parts[Vector2I.Zero];
    public bool Alive => Parts.ContainsKey(Vector2I.Zero);
    /// <summary>Angebaute Teile ohne das Herz.</summary>
    public int Size => Parts.Count - 1;

    public Body(float heartHp)
    {
        Put(Kind.Heart, Vector2I.Zero);
        (Heart.Hp, Heart.MaxHp) = (heartHp, heartHp);
        Flow();
    }

    public static Vector2 Offset(Vector2I c) => new(Tuning.Cell * Mathf.Sqrt(3f) * (c.X + c.Y / 2f), Tuning.Cell * 1.5f * c.Y);

    public static Vector2I CellAt(Vector2 p)
    {
        float r = p.Y / (1.5f * Tuning.Cell), q = p.X / (Mathf.Sqrt(3f) * Tuning.Cell) - r / 2f, s = -q - r;
        int rq = Mathf.RoundToInt(q), rr = Mathf.RoundToInt(r), rs = Mathf.RoundToInt(s);
        float dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
        if (dq > dr && dq > ds) rq = -rr - rs; else if (dr > ds) rr = -rq - rs;
        return new Vector2I(rq, rr);
    }

    /// <summary>Wie weit der Körper gedreht ist. Bei 0 zeigt sein Vorne nach oben, so wie man ihn baut.</summary>
    public float Angle { get; private set; }
    private float _cos = 1f, _sin;

    public void Face(float angle)
    {
        // Nur umrechnen, wenn nötig: Sonst bliebe aus 0 ein winziger Rest.
        Angle = Math.Abs(angle) > Mathf.Pi ? Mathf.Wrap(angle, -Mathf.Pi, Mathf.Pi) : angle;
        (_cos, _sin) = (Mathf.Cos(Angle), Mathf.Sin(Angle));
    }

    /// <summary>Dreht sich ein Stück auf eine Richtung zu. Schwere Körper brauchen länger.</summary>
    public void TurnTo(float angle, float dt)
    {
        float left = Mathf.AngleDifference(Angle, angle), top = Tuning.TurnSpeed / (1f + Mass * Tuning.TurnDrag);
        if (Math.Abs(left) < 0.002f) { if (Angle != angle) Face(angle); return; }
        Face(Angle + Math.Clamp(left * Math.Min(1f, Tuning.TurnEase * dt), -top * dt, top * dt));
    }

    public Vector2 Front => new(_sin, -_cos);

    /// <summary>Abstand einer Zelle vom Herzen, gedreht wie der Körper.</summary>
    public Vector2 Off(Vector2I c)
    {
        var o = Offset(c);
        return Angle == 0f ? o : new Vector2(o.X * _cos - o.Y * _sin, o.X * _sin + o.Y * _cos);
    }

    public Vector2 Spot(Vector2I c) => Pos + Off(c);
    public Vector2 At(Part p) => Pos + Off(p.At);
    /// <summary>Wo man das Teil gerade sieht, auch während es noch rutscht.</summary>
    public Vector2 Shown(Part p) => p.Slide == Vector2.Zero ? Off(p.At) : Off(p.At) + p.Shift.Rotated(Angle);
    /// <summary>Ein Punkt der Welt, vom geraden Körper aus gesehen.</summary>
    public Vector2 Inward(Vector2 world) => (world - Pos).Rotated(-Angle);

    public Part Put(Kind kind, Vector2I at, int level = 1)
    {
        float hp = HeartOfTheSea.Parts.Of(kind).Hp * (1f + (level - 1) * Tuning.LevelHp) * Tough;
        return Parts[at] = new Part { Kind = kind, At = at, Hp = hp, MaxHp = hp, Level = level };
    }

    public bool Touches(Vector2I c) => Sides.Any(s => Parts.ContainsKey(c + s));

    /// <summary>Freie Plätze am Rand.</summary>
    public HashSet<Vector2I> Free()
    {
        var free = new HashSet<Vector2I>();
        foreach (var c in Parts.Keys)
            foreach (var s in Sides)
                if (!Parts.ContainsKey(c + s)) free.Add(c + s);
        return free;
    }

    /// <summary>Berechnet den Weg des Pulses neu. Liefert alles, was keine Verbindung zum Herzen mehr hat.</summary>
    public List<Part> Flow()
    {
        foreach (var p in Parts.Values) { p.Step = -1; p.From.Clear(); }
        var ring = new List<Part>();
        if (Alive)
        {
            Heart.Step = 0;
            Heart.In = new Pulse(1f);
            ring.Add(Heart);
        }
        for (int step = 1; ring.Count > 0; step++)
        {
            var next = new List<Part>();
            foreach (var p in ring)
                foreach (var side in Sides)
                {
                    if (!Parts.TryGetValue(p.At + side, out var n) || (n.Step >= 0 && n.Step != step)) continue;
                    var pulse = p.In.After(p.Kind, p.Level);
                    if (n.Step < 0) { n.Step = step; n.In = pulse; next.Add(n); } else n.In = n.In.Join(pulse);
                    n.From.Add(p);
                }
            ring = next;
        }
        (Mass, Fins, Radius) = (0f, 0, Tuning.PartRadius);
        var loose = new List<Part>();
        foreach (var p in Parts.Values)
        {
            if (p.Step < 0) { loose.Add(p); continue; }
            Mass += HeartOfTheSea.Parts.Of(p.Kind).Mass;
            if (p.Kind == Kind.Fin) Fins += p.Level;
            Radius = Math.Max(Radius, Offset(p.At).Length() + Tuning.PartRadius);
        }
        return loose;
    }

    /// <summary>Verschmilzt drei Teile an der ersten Zelle des Funds. Der Rest wird frei.</summary>
    public Part Fuse(Fusion f)
    {
        int level = f.Cells.Max(c => Parts[c].Level), step = Parts[f.Cells[0]].Step;
        var mix = f.Cells.Select(c => (Parts[c].Kind, Offset(c) - Offset(f.Cells[0]))).ToArray();
        foreach (var c in f.Cells) Parts.Remove(c);
        var made = Put(f.Recipe.Result, f.Cells[0], level);
        made.Mix = mix;
        made.Step = step;
        return made;
    }

    private static int Far(Vector2I c) => (Math.Abs(c.X) + Math.Abs(c.Y) + Math.Abs(c.X + c.Y)) / 2;

    /// <summary>
    /// Holt alles heran, was keinen Halt mehr hat. Jeder lose Ast rutscht als Ganzes und auf dem kürzesten Weg nach,
    /// damit seine Teile dieselben Nachbarn behalten. Liefert, was sich bewegt hat und woher, das Nächste am Herzen zuerst.
    /// </summary>
    public List<(Part part, Vector2I from)> Gather()
    {
        var moved = new List<(Part part, Vector2I from)>();
        var before = Parts.Values.ToDictionary(p => p, p => p.Step);
        for (var loose = Flow(); loose.Count > 0; loose = Flow())
        {
            // Findet kein ganzer Ast Platz, rückt ein einzelnes Teil nach. Dafür ist immer einer frei.
            var (branch, by) = Closest(Branches(loose), before) ?? Closest(loose.Select(p => new List<Part> { p }), before).Value;
            foreach (var p in branch) Parts.Remove(p.At);
            foreach (var p in branch) { moved.Add((p, p.At)); p.At += by; Parts[p.At] = p; }
        }
        return moved.OrderBy(m => m.part.Step).ToList();
    }

    private List<List<Part>> Branches(List<Part> loose)
    {
        var left = loose.ToHashSet();
        var found = new List<List<Part>>();
        while (left.Count > 0)
        {
            var branch = new List<Part> { left.First() };
            left.Remove(branch[0]);
            for (int i = 0; i < branch.Count; i++)
                foreach (var side in Sides)
                    if (Parts.TryGetValue(branch[i].At + side, out var n) && left.Remove(n)) branch.Add(n);
            found.Add(branch);
        }
        return found;
    }

    /// <summary>Der kürzeste Ruck, mit dem ein Ast wieder Halt findet. Weiter vom Puls weg als vorher zählt als Umweg.</summary>
    private (List<Part> branch, Vector2I by)? Closest(IEnumerable<List<Part>> branches, Dictionary<Part, int> before)
    {
        (List<Part>, Vector2I)? best = null;
        float least = float.MaxValue;
        int reach = Parts.Keys.Max(Far) * 2 + 2;
        foreach (var branch in branches)
        {
            var own = branch.ToHashSet();
            int root = branch.Min(p => before[p]);
            for (int d = 1; d <= reach && d < least; d++)
                for (int q = -d; q <= d; q++)
                    for (int r = Math.Max(-d, -q - d); r <= Math.Min(d, -q + d); r++)
                    {
                        var by = new Vector2I(q, r);
                        if (Far(by) != d || branch.Any(p => Parts.TryGetValue(p.At + by, out var there) && !own.Contains(there))) continue;
                        int step = int.MaxValue;
                        foreach (var p in branch)
                            foreach (var side in Sides)
                                if (Parts.TryGetValue(p.At + by + side, out var n) && n.Step >= 0) step = Math.Min(step, n.Step + 1);
                        if (step == int.MaxValue) continue;
                        float cost = d + 0.5f * Math.Max(0, step - root) + 0.001f * branch.Average(p => Offset(p.At + by).Length());
                        if (cost < least) (least, best) = (cost, (branch, by));
                    }
        }
        return best;
    }

    public float TopSpeed => (Foe ? Tuning.Speed : Tuning.OwnSpeed) * (1f + Fins * Tuning.ThrustGain) / (1f + Mass * (Foe ? Tuning.MassDrag : Tuning.OwnMassDrag)) * Swift * (Slow > 0f ? Tuning.SlowFactor : 1f) * (Stuck ? Tuning.WeedSlow : 1f);

    public Body Copy()
    {
        var b = new Body(Heart.MaxHp) { Name = Name, Style = Style, Foe = Foe, BeatLength = BeatLength, Force = Force, Group = Group, Boss = Boss, Brood = Brood };
        foreach (var p in Parts.Values)
            if (p.Kind != Kind.Heart) { var q = b.Put(p.Kind, p.At, p.Level); (q.Hp, q.MaxHp) = (p.MaxHp, p.MaxHp); }
        b.Flow();
        return b;
    }
}
