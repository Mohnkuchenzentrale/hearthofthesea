using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

public enum Boss { None, Mother, Leviathan, Deep }

/// <summary>Was ein Boss gerade tut. In und Out sind der Atem des Herzens der Tiefe, Hold die Stille dazwischen.</summary>
public enum Act { Roam, Aim, Charge, Daze, In, Hold, Out }

/// <summary>
/// Die drei großen Gegner. Jeder verlangt etwas anderes: die Brutmutter gute Ziele, der Leviathan gute Wege,
/// das Herz der Tiefe den richtigen Moment.
/// </summary>
public sealed partial class Sim
{
    public static int Stages(Body b) => b.Boss switch { Boss.Deep => 3, Boss.None => 1, _ => 2 };

    /// <summary>Unter diesen Wert fällt das Herz erst im nächsten Abschnitt. So sieht man jeden.</summary>
    public static float Floor(Body b) => b.Stage >= Stages(b) - 1 ? 0f : b.Heart.MaxHp * (1f - (b.Stage + 1f) / Stages(b));

    /// <summary>Kein Abschnitt soll sich ewig ziehen: Nach einer Weile nimmt ein Boss immer mehr Schaden.</summary>
    private static float Tired(Body b) => 1f + Math.Max(0f, b.Worn - Tuning.TireAfter) * Tuning.TireGain;

    /// <summary>Was alle Teile außer dem Herzen zusammen noch aushalten.</summary>
    public static float Husk(Body b) => b.Parts.Values.Where(p => p.Kind != Kind.Heart).Sum(p => p.Hp);

    private Hall Arena => Ground.Cave.Halls.LastOrDefault(h => h.Kind == HallKind.Fight);

    private void Rule(Body f, float dt)
    {
        if (f.Shell <= 0f) (f.Shell, f.Whole, f.ActIn) = (Math.Max(0.1f, Husk(f)), f.Size, 2.2f);
        if (f.Stage < Stages(f) - 1 && (f.Heart.Hp <= Floor(f) + 0.01f || Husk(f) <= f.Shell * (1f - (f.Stage + 1f) / Stages(f)))) Rage(f);
        f.ActIn -= dt;
        f.Worn += dt;
        Lead(f);
        // Wer aus der Halle flieht, wird verfolgt.
        bool away = Arena == null || Player.Pos.DistanceTo(Arena.Pos) > Arena.R + 60f || !f.Sees && f.Act == Act.Roam && f.Boss != Boss.Mother;
        switch (f.Boss)
        {
            case Boss.Mother: Brood(f, away, dt); break;
            case Boss.Leviathan: Hunt(f, away, dt); break;
            case Boss.Deep: Breathe(f, away, dt); break;
        }
    }

    /// <summary>Der nächste Abschnitt beginnt: Er schüttelt alles von sich und ist kurz nicht zu treffen.</summary>
    private void Rage(Body f)
    {
        f.Stage++;
        (f.Act, f.ActIn, f.Chain, f.Safe) = (Act.Roam, 1.5f, 0, Tuning.RageSafe);
        f.BeatLength *= 0.88f;
        f.Worn = 0f;
        Shots.RemoveAll(s => s.Foe);
        Player.Vel += (Player.Pos - f.Pos).Normalized() * Tuning.RagePush;
        Events.Add(new Fx(FxKind.Rage, f.Pos, default, f.Radius, Kind.Heart, false, f.Stage));
        if (f.Boss == Boss.Mother) for (int i = 0; i < 3; i++) Lay(f, i * 2.1f);
        if (f.Boss == Boss.Deep && f.Stage == 2) Molt(f);
    }

    private void Chase(Body f, float pace, float dt) => Swim(f, dt, Steer(f, ((f.Sees ? Player.Pos : f.Next) - f.Pos).Normalized()), pace);

    /// <summary>Zieht Kreise durch die Halle.</summary>
    private void Circle(Body f, float r, float pace, float dt)
    {
        var goal = Arena.Pos + Vector2.FromAngle((f.Pos - Arena.Pos).Angle() + f.Turn * 0.6f) * r;
        Swim(f, dt, Steer(f, (goal - f.Pos).Normalized()), pace);
    }

    // ---- Die Brutmutter: Sie lässt andere kämpfen ----------------------------------------------

    private void Brood(Body f, bool away, float dt)
    {
        // Sie zieht ruhig ihre Bahn. Vor ihr herzujagen wäre nur lästig, gefährlich ist die Brut.
        if (away) Chase(f, 1.2f, dt); else Circle(f, 300f, 0.95f, dt);
        f.TurnTo(f.Vel.Angle() + Mathf.Pi / 2f, dt * 0.4f);
        // Ihr Nachschub ist endlich, sonst fräße sie sich ewig gesund.
        if (f.ActIn > 0f || f.Stage > 0 && f.Chain >= Tuning.LastBrood) return;
        f.Chain++;
        f.ActIn = f.Stage == 0 ? Tuning.LayPause : Tuning.LayPause * 0.8f;
        Lay(f, 0f);
    }

    private void Lay(Body f, float turn)
    {
        if (Foes.Count(o => o.Brood) >= Tuning.BroodMax) return;
        var larva = HeartOfTheSea.Foes.Larva(Depth, _rng);
        var back = (f.Pos - Player.Pos).Normalized().Rotated(turn);
        (larva.Pos, larva.Hatch, larva.BeatIn, larva.Group) = (Ground.Cave.Inside(f.Pos + back * (f.Radius + 45f), 50f), Tuning.HatchTime, 0.5f, f.Group);
        Foes.Add(larva);
        Events.Add(new Fx(FxKind.Lay, larva.Pos));
    }

    /// <summary>Ruft die Mutter, kehrt die Brut um. Wahr, solange sie unterwegs ist.</summary>
    private bool Homing(Body f, float dt)
    {
        if (!f.Brood || Foes.Find(o => o.Boss == Boss.Mother && o.Stage > 0) is not { } mother) return false;
        var to = mother.Pos - f.Pos;
        Swim(f, dt, Steer(f, to.Normalized()), 0.85f);
        if (to.Length() > mother.Radius + 24f) return true;
        // Sie frisst ihre Brut und wächst nach.
        Foes.Remove(f);
        float hp = mother.Shell / Math.Max(1, mother.Whole);
        for (int i = 0; i < 2 && mother.Size < mother.Whole; i++)
        {
            var p = mother.Put(Kind.Hull, mother.Free().MinBy(c => Body.Offset(c).Length()));
            (p.Hp, p.MaxHp, p.Snap) = (hp, hp, 1f);
        }
        mother.Flow();
        Events.Add(new Fx(FxKind.Gulp, mother.Pos, default, mother.Radius));
        return true;
    }

    // ---- Der Leviathan: Er rammt, was vor ihm liegt, auch die Wand -----------------------------

    private void Hunt(Body f, bool away, float dt)
    {
        switch (f.Act)
        {
            case Act.Roam:
                if (away) Chase(f, 1.8f, dt); else Circle(f, 400f, 1.9f, dt);
                f.TurnTo(f.Vel.Angle() + Mathf.Pi / 2f, dt * 0.6f);
                if (f.ActIn <= 0f && f.Sees) Take(f, f.Stage == 0 ? Tuning.AimTime : Tuning.AimTime * 0.8f);
                break;
            case Act.Aim: Point(f, dt, Tuning.ChargeSpeed, 1.8f); break;
            case Act.Charge:
                if (f.Vel.Dot(f.Way) < Tuning.ChargeSpeed * 0.55f) { Crash(f); break; }
                Swim(f, dt, f.Way);
                f.Vel = f.Way * Tuning.ChargeSpeed;
                Trample(f);
                if (f.ActIn <= 0f) (f.Act, f.ActIn) = (Act.Roam, 2f);
                break;
            case Act.Daze:
                Swim(f, dt, Vector2.Zero);
                if (f.ActIn <= 0f) (f.Act, f.ActIn) = (Act.Roam, f.Stage == 0 ? 3.6f : 2.6f);
                break;
        }
    }

    private void Take(Body f, float time)
    {
        (f.Act, f.ActIn, f.Mark, f.Hit) = (Act.Aim, time, Player.Pos, false);
        Events.Add(new Fx(FxKind.Alarm, f.Pos, default, f.Radius));
    }

    /// <summary>Holt aus. Kurz vor dem Stoß steht die Richtung fest, dann kann man ausweichen.</summary>
    private void Point(Body f, float dt, float speed, float time)
    {
        Swim(f, dt, Vector2.Zero);
        if (f.ActIn > Tuning.AimLock) f.Mark = Player.Pos;
        f.TurnTo((f.Mark - f.Pos).Angle() + Mathf.Pi / 2f, dt * 2f);
        if (f.ActIn > 0f) return;
        (f.Way, f.Act, f.ActIn) = ((f.Mark - f.Pos).Normalized(), Act.Charge, time);
        f.Vel = f.Way * speed;
        Events.Add(new Fx(FxKind.Dash, f.Pos, -f.Way, f.Radius));
    }

    /// <summary>Wer im Weg ist, wird überrollt. Der Schub hilft auch hier.</summary>
    private void Trample(Body f)
    {
        if (f.Hit || Player.Safe > 0f || f.Pos.DistanceTo(Player.Pos) > f.Radius + Player.Radius + 14f) return;
        var hits = Player.Parts.Values.Where(p => p.Kind != Kind.Heart || Player.Size < 3).Select(p => (p, d: f.Parts.Values.Min(q => f.At(q).DistanceTo(Player.At(p))))).Where(h => h.d < Tuning.PartRadius * 2f + 8f).OrderBy(h => h.d).Take(Tuning.TrampleParts).ToArray();
        if (hits.Length == 0) return;
        f.Hit = true;
        var aside = f.Way.Orthogonal() * ((Player.Pos - f.Pos).Dot(f.Way.Orthogonal()) >= 0f ? 1f : -1f);
        Player.Vel += aside * 520f + f.Way * 420f;
        Events.Add(new Fx(FxKind.Ram, Player.At(hits[0].p), f.Way, 10f, Kind.Narwhal));
        foreach (var (p, _) in hits) { if (Phase == Phase.Dead) return; Strike(Player, p, Tuning.TrampleDamage * f.Force, false, false); }
    }

    /// <summary>Gegen den Fels gerannt: Seine Hülle bricht auf, und er ist benommen.</summary>
    private void Crash(Body f)
    {
        f.Chain++;
        var at = f.Pos + f.Way * f.Radius;
        Events.Add(new Fx(FxKind.Crash, at, f.Way, f.Radius));
        // Später reißt der Aufprall einen Schlot in den Boden.
        if (f.Stage > 0 && Ground.Vents.Count < Tuning.VentMost) Ground.Vents.Add(new Vent { Pos = Ground.Cave.Inside(f.Pos + f.Way * (f.Radius + 20f), 45f), Clock = Tuning.VentPause });
        // Später folgt auf den ersten Stoß gleich ein zweiter.
        bool again = f.Stage > 0 && f.Chain % 2 == 1;
        f.Vel = f.Way * -170f;
        foreach (var p in f.Parts.Values) p.Shield = 0f;
        foreach (var p in f.Parts.Values.Where(p => p.Kind != Kind.Heart).OrderByDescending(p => (f.At(p) - f.Pos).Dot(f.Way)).Take(5).ToArray()) Hurt(f, p, p.MaxHp * 0.4f);
        if (!f.Alive) return;
        if (again) Take(f, Tuning.AimTime * 0.7f);
        else (f.Act, f.ActIn) = (Act.Daze, Tuning.DazeTime);
    }

    // ---- Das Herz der Tiefe: Der Strudel ist sein Atem -----------------------------------------

    private void Breathe(Body f, bool away, float dt)
    {
        Ground.Whirl = f.Pos;
        Ground.Reach = Mathf.MoveToward(Ground.Reach, Tuning.BreathReach, dt * 500f);
        float force = f.Act switch { Act.In => Tuning.BreathIn, Act.Hold => 0f, Act.Out => -Tuning.BreathOut, _ => 0.8f };
        Ground.Force = Mathf.MoveToward(Ground.Force, force, dt * 9f);
        if (f.Act is not Act.Aim) f.Face(f.Angle + dt * (0.12f + Ground.Force * 0.3f));
        switch (f.Act)
        {
            case Act.Roam:
                if (f.Stage == 0 && !away) Circle(f, 260f, 1.35f, dt);
                else if (f.Stage < 2 || away) Chase(f, 1.5f, dt);
                else
                {
                    // Nackt ist es schnell und bleibt auf Abstand, bis es zustößt.
                    var to = Player.Pos - f.Pos;
                    float gap = to.Length() - f.Radius - Player.Radius;
                    Swim(f, dt, Steer(f, (to.Normalized().Orthogonal() * f.Turn + to.Normalized() * Math.Clamp((gap - 200f) / 120f, -1f, 1f)).Normalized()), 1.7f);
                }
                if (f.ActIn > 0f) break;
                if (f.Stage == 2 && f.Sees) Take(f, 0.6f); else (f.Act, f.ActIn) = (Act.In, f.Stage == 2 ? 1.5f : Tuning.BreathTime);
                if (f.Act == Act.In) Events.Add(new Fx(FxKind.Inhale, f.Pos));
                break;
            case Act.Aim: Point(f, dt, Tuning.LungeSpeed, 0.6f); break;
            case Act.Charge:
                Swim(f, dt, f.Way);
                if (f.Vel.Dot(f.Way) > Tuning.LungeSpeed * 0.4f) f.Vel = f.Way * Tuning.LungeSpeed;
                Trample(f);
                if (f.ActIn > 0f) break;
                f.Vel *= 0.2f;
                // Drei Stöße, dann muss es Luft holen.
                if (++f.Chain % 3 != 0) (f.Act, f.ActIn) = (Act.Roam, 0.7f);
                else { (f.Act, f.ActIn) = (Act.In, 2f); Events.Add(new Fx(FxKind.Inhale, f.Pos)); }
                break;
            case Act.In:
                Swim(f, dt, Vector2.Zero);
                if (f.ActIn > 0f) break;
                (f.Act, f.ActIn, f.Way) = (Act.Hold, Tuning.HoldTime, (Player.Pos - f.Pos).Normalized().Rotated((_rng.Next(2) * 2 - 1) * (0.9f + (float)_rng.NextDouble() * 0.5f)));
                break;
            case Act.Hold:
                Swim(f, dt, Vector2.Zero);
                if (f.ActIn > 0f) break;
                Blow(f);
                (f.Act, f.ActIn) = (Act.Out, 0.7f);
                break;
            case Act.Out:
                Swim(f, dt, Vector2.Zero);
                if (f.ActIn > 0f) break;
                // Losgerissen atmet es zweimal aus, die zweite Lücke liegt woanders.
                if (f.Stage == 1 && ++f.Chain % 2 == 1) (f.Act, f.ActIn, f.Way) = (Act.Hold, Tuning.HoldTime * 0.8f, f.Way.Rotated(f.Turn * 1.5f));
                else (f.Act, f.ActIn) = (Act.Roam, f.Stage == 2 ? 1f : Tuning.BreathPause);
                break;
        }
    }

    /// <summary>Stößt einen Ring aus Geschossen aus. In Richtung <see cref="Body.Way"/> klafft eine Lücke.</summary>
    private void Blow(Body f)
    {
        for (int i = 0; i < Tuning.BlowShots; i++)
        {
            var dir = Vector2.FromAngle(i * Mathf.Tau / Tuning.BlowShots);
            if (Math.Abs(dir.AngleTo(f.Way)) < Tuning.BlowGap) continue;
            Shots.Add(new Shot { Pos = f.Pos + dir * (f.Radius + 12f), Vel = dir * 250f, Life = 3f, Damage = Tuning.BlowDamage * f.Force, Foe = true, Cold = f.Stage == 1 });
        }
        Events.Add(new Fx(FxKind.Exhale, f.Pos, default, f.Radius));
    }

    /// <summary>Wirft seine Hülle ab. Übrig bleibt ein kleiner, schneller Kern.</summary>
    private void Molt(Body f)
    {
        var shed = f.Parts.Values.Where(p => p.Step > 2).OrderBy(_ => _rng.Next()).ToArray();
        for (int i = 0; i < shed.Length; i++)
        {
            f.Parts.Remove(shed[i].At);
            if (i < 12) Drift(shed[i].Kind, f.At(shed[i]), f.Pos, shed[i].Level, true);
            else Events.Add(new Fx(FxKind.Break, f.At(shed[i]), default, 1f, shed[i].Kind));
        }
        // Innen saß nur, was den Puls verstärkt. Jetzt liegen darunter die Waffen frei.
        Kind[] arms = { Kind.Harpoon, Kind.Krill, Kind.Eel };
        foreach (var p in f.Parts.Values.Where(p => p.Step == 2).ToArray()) p.Kind = arms[Math.Abs(p.At.X * 2 + p.At.Y) % arms.Length];
        f.Flow();
        foreach (var p in f.Parts.Values) if (p.Kind != Kind.Heart) p.Hp = p.MaxHp;
        f.Swift = 1.35f;
    }
}
