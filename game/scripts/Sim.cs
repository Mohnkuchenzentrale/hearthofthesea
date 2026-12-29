using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

public enum Phase { Calm, Fight, Dead }
public enum FxKind { Beat, Pulse, Bolt, Arc, Boom, Steam, Hit, Break, Cut, Heart, Hurt, Block, Heal, Attach, Drop, Dash, Mine, Saw, Clear, Dive, Dead, Deny, Krill, Song, Leech, Claw, Spine, Shell, Pearl, Refine, Jelly, Vent, Ignite, StoneBeat, StoneWake, Guard, Smash, Fuse, Reflect, Ring, Bounce, Ink, Ram, Graze, Alarm, Jet, Latch, Rage, Lay, Gulp, Crash, Inhale, Exhale }

public readonly record struct Fx(FxKind Kind, Vector2 Pos, Vector2 To = default, float Size = 1f, Kind Part = HeartOfTheSea.Kind.Heart, bool Mine = false, int Step = 0);

public struct Input
{
    public Vector2 Move, Aim;
    public bool Dash;
    /// <summary>Dreht das Vorne des Körpers zum Ziel.</summary>
    public bool Turn;
}

public sealed class Shot { public Vector2 Pos, Vel; public float Life, Damage; public bool Foe, Hot, Cold, Acid, Seek, Heal, Trail, Grazed; public int Pierce; public HashSet<Part> Done; }
public sealed class Egg { public Vector2 Pos, Flow; public float Life = Tuning.MineLife, Arm = Tuning.MineArm, Damage; public bool Foe, Hot, Cold, Acid, Hunt; }
/// <summary>Treibendes Teil. Red ist nur fürs Bild: Einem Gegner abgetrennt, verliert es erst nach und nach die Feindfarbe.</summary>
public sealed class Loot
{
    public Kind Kind; public int Level = 1; public Vector2 Pos, Vel; public float Life = Tuning.LootLife, Turn, Red, Mixed;
    /// <summary>Nur fürs Bild: die Zutaten, die gerade zu diesem Teil zusammenfließen, wie bei <see cref="Part"/>.</summary>
    public (Kind kind, Vector2 off)[] Mix;
}

/// <summary>Tintenwolke. Verschluckt die Geschosse der anderen Seite.</summary>
public sealed class Cloud { public Vector2 Pos; public float R, Life; public bool Foe; }

/// <summary>Das ganze Spiel ohne Darstellung. Sichtbares und Hörbares wird über <see cref="Events"/> gemeldet.</summary>
public sealed partial class Sim
{
    private readonly record struct Due(float At, Body Body, Part Part, int Beat);

    private readonly Random _rng;
    private readonly List<Due> _due = new();
    private Route _route;
    private readonly List<(Kind kind, int level)> _broken = new();
    private float _dashIn, _clear, _ringAt = -9f;
    private int _combo;
    private bool _paid;

    public readonly int Seed;
    public Phase Phase = Phase.Calm;
    public float Time;
    /// <summary>Zuletzt erreichte Tiefe, 0 ist der Anfang.</summary>
    public int Depth, Cap = Tuning.StartCap, Kills, Lost;
    public string Killer = "";
    public int Pearls, Stones;
    /// <summary>Der zuletzt besiegte Gegner.</summary>
    public string Killed = "";
    public readonly HashSet<Song> Songs = new();
    /// <summary>Drei Lieder zur Wahl, nachdem ein Klangstein geweckt wurde.</summary>
    public readonly List<Song> Offer = new();
    public Terrain Ground = new();
    public readonly List<Pearl> Loose = new();
    public Body Player = new(Tuning.HeartHp);
    public readonly List<Body> Foes = new();
    public readonly List<Shot> Shots = new();
    public readonly List<Egg> Eggs = new();
    public readonly List<Loot> Loot = new();
    public List<Route> Routes = new();
    public readonly List<Fx> Events = new();
    public float DashReady => 1f - Math.Clamp(_dashIn / DashWait, 0f, 1f);
    private float DashWait => Tuning.DashWait * (Songs.Contains(Song.Swift) ? 0.65f : 1f);
    public string PlaceName => Depth == 0 ? "Riff" : Terrain.Info[Ground.Place].Name;
    /// <summary>Gerade ist kein Gegner wach: Zeit zum Reisen, Sammeln und Bauen.</summary>
    public bool Quiet => Phase == Phase.Calm || Phase == Phase.Fight && Foes.All(f => f.Asleep);
    /// <summary>Das Herz der Tiefe ist besiegt.</summary>
    public bool Won => Depth >= Tuning.Final && Phase == Phase.Calm && Killed == "Herz der Tiefe";
    public readonly List<Cloud> Clouds = new();

    public Sim(int seed, bool start = true)
    {
        Seed = seed;
        _rng = new Random(seed);
        if (!start) return;
        Ground = Terrain.Reef();
        Player.Put(Kind.Harpoon, new Vector2I(1, 0));
        Player.Flow();
        foreach (var (k, i) in new[] { Kind.Amp, Kind.Harpoon, Kind.Hull, Kind.Fin }.Select((k, i) => (k, i)))
            Loot.Add(new Loot { Kind = k, Pos = Vector2.FromAngle(-0.25f + i * 0.75f) * 170f, Turn = i });
        Routes = HeartOfTheSea.Foes.Routes(1, Seed);
    }

    // ---- Ablauf ------------------------------------------------------------------------------

    private bool _posed;

    public void Step(float dt, Input input)
    {
        if (Phase == Phase.Dead) return;
        Time += dt;
        var was = Player.Pos;
        Swim(Player, dt, input.Move, Quiet ? Tuning.Travel : 1f);
        Slip(dt);
        Player.Aim = input.Aim;
        // Nach dem Kampf steht man wieder gerade, damit das Bauen übersichtlich bleibt. Wer sich in der Ruhe selbst dreht, bleibt so.
        if (input.Turn && input.Aim != Player.Pos)
        {
            Player.TurnTo((input.Aim - Player.Pos).Angle() + Mathf.Pi / 2f, dt);
            _posed = Phase == Phase.Calm;
        }
        else if (Phase == Phase.Calm && !_posed) Player.TurnTo(0f, dt);
        _dashIn -= dt;
        if (input.Dash && _dashIn <= 0f)
        {
            // Ohne Richtung geht der Schub zum Mauszeiger.
            var dir = input.Move != Vector2.Zero ? input.Move.Normalized() : (input.Aim - Player.Pos).Normalized();
            _dashIn = DashWait;
            Player.Safe = Tuning.DashSafe;
            Thrust(Player, dir == Vector2.Zero ? Vector2.Right : dir);
        }
        Hoops(was, dt);
        foreach (var f in Foes.ToArray()) if (f.Alive) Think(f, dt);
        Separate(dt);
        if (Phase == Phase.Fight) Gore();
        Nature(dt);
        if (Phase == Phase.Dead) return;
        foreach (var b in Everyone()) Trail(b, dt);
        foreach (var c in Clouds) c.Life -= dt;
        Clouds.RemoveAll(c => c.Life <= 0f);
        foreach (var b in Everyone()) Heartbeat(b, dt);
        Fire();
        MoveShots(dt);
        MoveEggs(dt);
        MoveLoot(dt);
        MovePearls(dt);
        if (Phase == Phase.Fight) CheckEnd(dt);
    }

    private IEnumerable<Body> Everyone() => Foes.Append(Player).Where(b => b.Alive).ToArray();

    public void Dive(int choice)
    {
        if (Phase != Phase.Calm || choice < 0 || choice >= Routes.Count || Offer.Count > 0) return;
        _route = Routes[choice];
        Depth++;
        Phase = Phase.Fight;
        (_clear, _paid, _posed) = (0f, false, false);
        _broken.Clear();
        Loose.Clear();
        Ground = Terrain.Make(_route.Place, _route.Halls, new Random(Seed * 17 + Depth * 31 + choice), _route.Stone, _route.Boss);
        if (_route.Finds.Count > 0) Pearls += 3;
        Loot.Clear();
        Eggs.Clear();
        Shots.Clear();
        Clouds.Clear();
        _due.Clear();
        Killed = "";
        Player.Pos = Vector2.Zero;
        Player.Vel = Vector2.Zero;
        Events.Add(new Fx(FxKind.Dive, Player.Pos));
        for (int i = 0; i < _route.Finds.Count; i++)
            Loot.Add(new Loot { Kind = _route.Finds[i], Pos = Vector2.FromAngle(i * 1.256f) * 180f, Life = 999f, Turn = i });
        var halls = Ground.Cave.Of(HallKind.Fight).ToArray();
        foreach (var plan in _route.Foes)
        {
            var foe = plan.Copy();
            (foe.Turn, foe.Asleep) = (Foes.Count % 2 == 0 ? 1f : -1f, true);
            Enter(foe, halls[Math.Min(foe.Group, halls.Length - 1)]);
        }
    }

    private void Enter(Body foe, Hall hall)
    {
        int there = Foes.Count(f => f.Group == foe.Group);
        float angle = Seed + foe.Group * 1.7f + there * 2.1f + (float)_rng.NextDouble() * 0.5f;
        foe.Pos = Ground.Cave.Inside(hall.Pos + Vector2.FromAngle(angle) * Math.Max(0f, hall.R * (foe.Size > 20 ? 0.3f : 0.55f)), Math.Min(foe.Radius, 130f));
        // Nicht im Felsen schlafen.
        for (int i = 0; i < 6; i++)
            foreach (var r in Ground.Rocks.Where(r => !r.Opens && r.Pos.DistanceTo(foe.Pos) < r.R + foe.Radius + 20f))
                foe.Pos = Ground.Cave.Inside(r.Pos + (foe.Pos - r.Pos).Normalized() * (r.R + foe.Radius + 25f), Math.Min(foe.Radius, 130f));
        (foe.BeatIn, foe.Next, foe.Mark) = (0.9f + (float)_rng.NextDouble(), foe.Pos, foe.Pos);
        Foes.Add(foe);
    }

    /// <summary>Weckt einen Gegner und alle aus seiner Kammer.</summary>
    private void Rouse(Body foe)
    {
        if (!foe.Asleep) return;
        foreach (var f in Foes.Where(f => f.Asleep && f.Group == foe.Group)) (f.Asleep, f.BeatIn, f.ThrustIn) = (false, 0.9f + (float)_rng.NextDouble(), 1.5f + (float)_rng.NextDouble() * 2f);
        Events.Add(new Fx(FxKind.Alarm, foe.Pos, default, foe.Radius));
    }

    private void CheckEnd(float dt)
    {
        if (Foes.Count > 0 || _route == null) return;
        if (_clear <= 0f) { _clear = _route.Foes.Count == 0 ? 0.1f : Tuning.CalmDelay; Shots.Clear(); Eggs.Clear(); }
        _clear -= dt;
        if (_clear > 0f) return;
        Phase = Phase.Calm;
        foreach (var p in Player.Parts.Values) (p.Hp, p.Burn, p.Shield, p.Acid) = (p.MaxHp, 0f, 0f, 0);
        Player.Slow = 0f;
        if (Songs.Contains(Song.Return))
            foreach (var (kind, level) in _broken) if (_rng.NextDouble() < 0.7) Drift(kind, Player.Pos + Vector2.FromAngle((float)_rng.NextDouble() * Mathf.Tau) * 200f, Player.Pos, level);
        _broken.Clear();
        if (!_paid)
        {
            // Nach einem Wächterkampf gibt es das nicht noch einmal.
            _paid = true;
            Cap += _route.Cap;
            Pearls += Player.Parts.Values.Where(p => p.Kind == Kind.Oyster).Sum(p => p.Level);
            Routes = HeartOfTheSea.Foes.Routes(Depth + 1, Seed, Stones);
        }
        Events.Add(new Fx(FxKind.Clear, Player.Pos));
    }

    // ---- Bewegung ----------------------------------------------------------------------------

    private static void Swim(Body b, float dt, Vector2 wish, float travel = 1f)
    {
        wish = wish.LimitLength(1f);
        float top = b.TopSpeed * travel, now = b.Vel.Length();
        if (!b.Foe && now > top && wish != Vector2.Zero && b.Vel.Dot(wish) > 0f)
        {
            // Mit Schwung schneller als sonst: Man legt sich in die Kurve, statt abzubremsen.
            var way = (b.Vel / now).Lerp(wish.Normalized(), Math.Min(1f, Tuning.Bank * dt)).Normalized();
            b.Vel = way * Mathf.Lerp(now, top, Math.Min(1f, Tuning.Glide * dt));
        }
        else b.Vel = b.Vel.Lerp(wish * top, Math.Min(1f, Tuning.Accel * dt));
        b.Pos += b.Vel * dt;
        b.Rush -= dt;
        b.Safe -= dt;
        b.ContactIn -= dt;
        b.Clock += dt;
        b.Slow = Math.Max(0f, b.Slow - dt);
        foreach (var p in b.Parts.Values)
        {
            p.Glow = Math.Max(0f, p.Glow - dt * 3.2f);
            p.Flash = Math.Max(0f, p.Flash - dt * 9f);
            p.Snap = Math.Max(0f, p.Snap - dt * 3.5f);
            p.Wait -= dt;
        }
    }

    /// <summary>Der Schub, für Spieler und Gegner gleich. Bewegungsteile antworten darauf.</summary>
    private void Thrust(Body b, Vector2 dir)
    {
        float jets = b.Parts.Values.Where(p => p.Kind == Kind.Jet).Sum(p => p.In.Power * Craft(b, p));
        b.Vel += dir * (b.Foe ? Tuning.FoeDashPower : Tuning.DashPower) * (1f + Tuning.JetPower * Math.Min(6f, jets));
        b.Rush = Tuning.RushTime * (b.Parts.Values.Any(p => p.Kind == Kind.Narwhal) ? 1.7f : 1f);
        if (!b.Foe) _dashIn = DashWait / (1f + Tuning.JetWait * Math.Min(8f, jets));
        Events.Add(new Fx(FxKind.Dash, b.Pos, -dir, b.Radius, Mine: !b.Foe));
        foreach (var p in b.Parts.Values)
        {
            var at = b.At(p);
            if (p.Kind == Kind.Jet && Phase == Phase.Fight)
            {
                int n = 3 + p.In.Split * 2;
                for (int i = 0; i < n && Shots.Count < 600; i++)
                {
                    var way = (-dir).Rotated((i - (n - 1) / 2f) * 0.24f);
                    Shots.Add(new Shot { Pos = at + way * 10f, Vel = way * 430f, Life = 0.4f, Damage = p.In.Power * b.Force * Craft(b, p) * Tuning.JetDamage, Foe = b.Foe, Hot = p.In.Hot, Cold = p.In.Cold, Acid = p.In.Acid });
                }
                p.Glow = 1f;
                Events.Add(new Fx(FxKind.Jet, at, -dir, p.In.Power, p.Kind, !b.Foe));
            }
            else if (p.Kind == Kind.Ink && Phase == Phase.Fight)
            {
                float r = Tuning.InkRadius + Tuning.InkGrow * p.In.Power * Craft(b, p);
                Clouds.Add(new Cloud { Pos = at, R = Math.Min(190f, r), Life = Tuning.InkLife, Foe = b.Foe });
                p.Glow = 1f;
                Events.Add(new Fx(FxKind.Ink, at, default, r, p.Kind, !b.Foe));
            }
        }
    }

    private static float Craft(Body b, Part p) => (1f + (p.Level - 1) * Tuning.LevelPower) * (b.Foe ? 1f : Tuning.Craft(p.Kind));

    /// <summary>Blasenringe: hindurchschwimmen gibt Schwung und lädt den Schub.</summary>
    private void Hoops(Vector2 was, float dt)
    {
        foreach (var r in Ground.Rings)
        {
            r.Wait -= dt;
            float a = (was - r.Pos).Dot(r.Dir), b = (Player.Pos - r.Pos).Dot(r.Dir);
            if (r.Wait > 0f || a * b > 0f || a == b || Math.Abs((Player.Pos - r.Pos).Dot(r.Dir.Orthogonal())) > Tuning.RingSize) continue;
            var way = r.Dir * Math.Sign(b - a);
            Player.Vel = Player.Vel.Lerp(way * Player.Vel.Length(), 0.5f) + way * Tuning.RingPush;
            (r.Wait, _dashIn) = (Tuning.RingWait, 0f);
            _combo = Time - _ringAt < Tuning.RingChain ? _combo + 1 : 1;
            _ringAt = Time;
            Events.Add(new Fx(FxKind.Ring, r.Pos, way, _combo));
            if (_combo == Ground.Rings.Count(o => o.Chain == r.Chain) && Ground.Paid.Add(r.Chain)) Spill(r.Pos, 1);
        }
    }

    /// <summary>Stoßzähne bohren sich in alles, was sie mit Schwung erreichen.</summary>
    private void Gore()
    {
        foreach (var b in Everyone())
        {
            float speed = b.Vel.Length();
            if (b.Asleep || b.Rush <= 0f && speed < Tuning.SpurSpeed) continue;
            foreach (var p in b.Parts.Values.Where(p => p.Kind is Kind.Spur or Kind.Narwhal && p.Wait <= 0f).ToArray())
            {
                bool whale = p.Kind == Kind.Narwhal;
                float reach = whale ? Tuning.NarwhalReach : Tuning.SpurReach;
                var at = b.At(p);
                foreach (var foe in Enemies(b).Where(f => f.Alive && f.Pos.DistanceTo(at) < f.Radius + reach))
                {
                    var hits = foe.Parts.Values.Where(q => foe.At(q).DistanceTo(at) < reach).OrderBy(q => foe.At(q).DistanceTo(at)).Take((whale ? 3 : 1) + p.In.Split).ToArray();
                    if (hits.Length == 0) continue;
                    p.Wait = Tuning.SpurWait;
                    // Wer mitten im Stoß ist, den hält nichts auf.
                    if (!b.Foe) b.Safe = Math.Max(b.Safe, Tuning.SpurSafe);
                    p.Glow = 1f;
                    float damage = p.In.Power * b.Force * Craft(b, p) * (whale ? Tuning.NarwhalDamage : Tuning.SpurDamage) * Math.Clamp(speed / 300f, 0.8f, 2.4f) * (p.In.Echo ? 1.5f : 1f) * (p.In.Every > 1 ? 0.6f : 1f);
                    Events.Add(new Fx(FxKind.Ram, foe.At(hits[0]), b.Vel.Normalized(), damage, p.Kind, !b.Foe));
                    foreach (var q in hits) { if (!foe.Alive) break; Strike(foe, q, damage, p.In.Hot, p.In.Cold, p.In.Acid); }
                    if (Phase == Phase.Dead) return;
                    break;
                }
            }
        }
    }

    /// <summary>Nesselschweife hinterlassen eine Spur, solange der Körper schnell ist.</summary>
    private void Trail(Body b, float dt)
    {
        if (Quiet || b.Asleep || (b.WakeIn -= dt) > 0f || b.Vel.Length() < (b.Foe ? Tuning.FoeWakeSpeed : Tuning.WakeSpeed)) return;
        b.WakeIn = Tuning.WakeStep;
        foreach (var p in b.Parts.Values.Where(p => p.Kind is Kind.Wake or Kind.Comet))
        {
            bool comet = p.Kind == Kind.Comet;
            int n = 1 + p.In.Split;
            for (int i = 0; i < n && Shots.Count < 600; i++)
                Shots.Add(new Shot
                {
                    Pos = b.At(p) + b.Vel.Normalized().Orthogonal() * (i - (n - 1) / 2f) * 20f, Life = (b.Foe ? Tuning.FoeWakeLife : Tuning.WakeLife), Trail = true, Pierce = comet ? Tuning.CometPierce : 0, Foe = b.Foe,
                    Damage = p.In.Power * b.Force * Craft(b, p) * (comet ? Tuning.CometDamage : Tuning.WakeDamage) * (n > 1 ? Tuning.SplitShare : 1f) * (p.In.Echo ? 1.5f : 1f) * (p.In.Every > 1 ? 0.6f : 1f),
                    Hot = p.In.Hot || comet, Cold = p.In.Cold, Acid = p.In.Acid,
                });
            p.Glow = Math.Max(p.Glow, 0.5f);
        }
        int over = Shots.Count(x => x.Trail && x.Foe == b.Foe) - Tuning.WakeMax;
        for (int i = 0; i < Shots.Count && over > 0; i++) if (Shots[i].Trail && Shots[i].Foe == b.Foe) { Shots[i].Life = 0f; over--; }
    }

    private void Think(Body f, float dt)
    {
        if (f.Hatch > 0f)
        {
            Swim(f, dt, Vector2.Zero);
            if ((f.Hatch -= dt) <= 0f) Events.Add(new Fx(FxKind.Shell, f.Pos));
            return;
        }
        var to = Player.Pos - f.Pos;
        float d = to.Length(), near = f.Radius + Player.Radius;
        if ((f.LookIn -= dt) <= 0f)
        {
            f.LookIn = 0.2f + (float)_rng.NextDouble() * 0.1f;
            f.Sees = Ground.Cave.Clear(f.Pos, Player.Pos, 12f);
            // Ganz nah hört man den anderen auch durch den Fels.
            if (f.Asleep && (d < Tuning.WakeUp + near * 0.5f && f.Sees || d < near + 170f)) Rouse(f);
            if (!f.Asleep && !f.Sees) f.Next = Ground.Cave.Way(f.Pos, Player.Pos).next;
        }
        if (f.Asleep)
        {
            // Im Schlaf treibt jeder um seinen Platz.
            Swim(f, dt, ((f.Mark - f.Pos) * 0.01f + Vector2.FromAngle(f.Clock * 0.5f * f.Turn) * 0.2f).LimitLength(0.25f));
            f.Aim = f.Pos + Vector2.FromAngle(f.Clock * 0.5f) * 100f;
            return;
        }
        if (f.Boss != Boss.None) { Rule(f, dt); return; }
        if (Homing(f, dt)) return;
        var dir = d > 1f ? to / d : Vector2.Right;
        var side = dir.Orthogonal() * f.Turn;
        var wish = f.Style switch
        {
            Style.Ram => (dir + side * 0.35f * Mathf.Sin(f.Clock * 1.3f)) * (Mathf.PosMod(f.Clock, 3.4f) < 2.4f ? 0.95f : -0.5f),
            Style.Orbit => d > near + 230f ? dir * 0.7f + side * 0.3f : d < near + 120f ? -dir * 0.6f + side * 0.4f : side * 0.6f,
            Style.Creep => d > near + 90f ? dir * 0.5f + side * 0.15f : side * 0.35f,
            _ => d < near + 200f ? -dir * 0.6f + side * 0.5f : side * 0.6f + dir * 0.2f,
        };
        // Wer den Spieler nicht sieht, schwimmt ihm durch die Gänge nach.
        if (!f.Sees) wish = (f.Next - f.Pos).Normalized() * 0.85f;
        Swim(f, dt, Steer(f, wish));
        Lead(f);
        if (f.Style == Style.Creep || !f.Parts.Values.Any(p => p.Kind is Kind.Jet or Kind.Spur or Kind.Ink or Kind.Narwhal)) return;
        // Vor dem Schub holt der Gegner sichtbar aus. Das Ziel steht dann schon fest, man kann also ausweichen.
        float then = f.ThrustIn;
        f.ThrustIn -= dt;
        if (then > Tuning.Windup && f.ThrustIn <= Tuning.Windup) f.Mark = f.Style == Style.Flee ? f.Pos - to : Player.Pos;
        if (f.ThrustIn <= Tuning.Windup) f.Vel *= 1f - Math.Min(1f, dt * 5f);
        if (f.ThrustIn > 0f) return;
        f.ThrustIn = 2.6f + (float)_rng.NextDouble() * 1.4f;
        if (f.Sees && d < 620f) Thrust(f, (f.Mark - f.Pos).Normalized());
    }

    /// <summary>Weicht Wänden und Felsen aus.</summary>
    private Vector2 Steer(Body f, Vector2 wish)
    {
        float room = Ground.Cave.Room(f.Pos) - Math.Min(f.Radius, 130f);
        if (room < 50f)
        {
            var off = Ground.Cave.Push(f.Pos, Math.Min(f.Radius, 130f) + 50f).Normalized();
            if (f.Sees) wish += (off + off.Orthogonal() * f.Turn * 0.5f) * (1f - Math.Max(0f, room) / 50f) * 0.7f;
        }
        foreach (var r in Ground.Rocks)
        {
            var gap = f.Pos - r.Pos;
            float free = gap.Length() - r.R - f.Radius;
            if (free < 50f) wish += (gap.Normalized() + gap.Normalized().Orthogonal() * f.Turn * 0.6f) * (1f - Math.Max(0f, free) / 50f) * 0.7f;
        }
        return wish;
    }

    /// <summary>Gegner halten vor, aber ungenau: Wer Haken schlägt, entkommt.</summary>
    private void Lead(Body f)
    {
        f.Aim = Player.Pos + Player.Vel.LimitLength(330f) * (f.Pos.DistanceTo(Player.Pos) / Tuning.FoeBoltSpeed) * (0.55f + 0.45f * Mathf.Sin(f.Clock * 1.7f));
        if (Clouds.Any(c => !c.Foe && c.Pos.DistanceTo(Player.Pos) < c.R)) f.Aim += Vector2.FromAngle(f.Clock * 3f) * 160f;
    }

    /// <summary>Wohin ein Gegner gleich schießt, solange er sichtbar ausholt.</summary>
    public Vector2? Charging(Body f) => !f.Asleep && f.Sees && f.Style != Style.Creep && f.ThrustIn > 0f && f.ThrustIn <= Tuning.Windup && f.Pos.DistanceTo(Player.Pos) < 620f
        && f.Boss == Boss.None && f.Hatch <= 0f && f.Parts.Values.Any(p => p.Kind is Kind.Jet or Kind.Spur or Kind.Ink or Kind.Narwhal) ? f.Mark : null;

    private void Separate(float dt)
    {
        var all = Everyone().ToList();
        for (int i = 0; i < all.Count; i++)
            for (int k = i + 1; k < all.Count; k++)
            {
                var (a, b) = (all[i], all[k]);
                if (a.Pos.DistanceTo(b.Pos) > a.Radius + b.Radius) continue;
                // Der Narwal schießt mitten hindurch.
                if (a.Foe != b.Foe && (Slips(a) || Slips(b))) continue;
                float best = Tuning.PartRadius * 2f;
                Part pa = null, pb = null;
                foreach (var x in a.Parts.Values)
                    foreach (var y in b.Parts.Values)
                    {
                        float d = a.At(x).DistanceTo(b.At(y));
                        if (d < best) (best, pa, pb) = (d, x, y);
                    }
                if (pa == null) continue;
                var push = (a.Pos - b.Pos).Normalized() * (Tuning.PartRadius * 2f - best + 1f);
                float share = b.Mass / (a.Mass + b.Mass);
                a.Pos += push * share;
                b.Pos -= push * (1f - share);
                a.Vel += push * share * 60f * dt;
                b.Vel -= push * (1f - share) * 60f * dt;
                if (a.Foe == b.Foe || a.ContactIn > 0f || b.ContactIn > 0f) continue;
                a.ContactIn = b.ContactIn = Tuning.ContactWait;
                // Sägen und Stacheln sind zum Rammen da.
                if (!Hard(pa)) Hurt(a, pa, Tuning.ContactDamage);
                if (b.Alive && !Hard(pb)) Hurt(b, pb, Tuning.ContactDamage);
            }
    }

    private static bool Slips(Body b) => b.Rush > 0f && b.Parts.Values.Any(p => p.Kind == Kind.Narwhal);

    private static bool Hard(Part p) => p.Kind is Kind.Spur or Kind.Narwhal or Kind.Saw or Kind.Blades or Kind.Spines or Kind.Crown;

    // ---- Herzschlag --------------------------------------------------------------------------

    private void Heartbeat(Body b, float dt)
    {
        if (b.Asleep || b.Hatch > 0f) return;
        foreach (var p in b.Parts.Values.Where(p => p.Burn > 0f).ToArray())
        {
            p.Burn -= dt;
            Hurt(b, p, Tuning.BurnDamage * (b.Foe && Songs.Contains(Song.Embers) ? 1.8f : 1f) * dt, true);
            if (!b.Alive) return;
        }
        // Benommen steht auch der Puls still.
        if (b.Act == Act.Daze) return;
        b.BeatIn -= dt * (b.Slow > 0f ? Tuning.SlowFactor : 1f);
        if (b.BeatIn > 0f) return;
        b.BeatIn += b.BeatLength;
        b.Beats++;
        if (!b.Foe)
        {
            ListenStone();
            if (Songs.Contains(Song.Blood) && Phase == Phase.Fight) b.Heart.Hp = Math.Min(b.Heart.MaxHp, b.Heart.Hp + 0.25f);
        }
        Events.Add(new Fx(FxKind.Beat, b.Pos, Mine: !b.Foe));
        foreach (var p in b.Parts.Values)
        {
            float at = Time + p.Step * Tuning.StepTime;
            _due.Add(new Due(at, b, p, b.Beats));
            if (p.In.Echo) _due.Add(new Due(at + Tuning.EchoDelay, b, p, b.Beats));
        }
    }

    private void Fire()
    {
        if (_due.Count == 0) return;
        var now = _due.Where(d => d.At <= Time).OrderBy(d => d.At).ToArray();
        _due.RemoveAll(d => d.At <= Time);
        foreach (var d in now)
            if (d.Body.Alive && d.Body.Parts.TryGetValue(d.Part.At, out var p) && p == d.Part) Trigger(d.Body, p, d.Beat);
    }

    private void Trigger(Body b, Part p, int beat)
    {
        var pulse = p.In;
        // Ein Brecher lässt nur jeden dritten Schlag durch.
        if (pulse.Every > 1 && beat % pulse.Every != 0) { p.Glow = Math.Max(p.Glow, 0.15f + 0.25f * (beat % pulse.Every)); return; }
        if (!b.Foe && beat % 4 == 0 && Songs.Contains(Song.Deep)) pulse = pulse with { Power = pulse.Power + 2f };
        var pos = b.At(p);
        float skill = 1f + (p.Level - 1) * Tuning.LevelPower, power = pulse.Power * b.Force * skill * (b.Foe ? 1f : Tuning.Craft(p.Kind));
        p.Glow = 1f;
        p.Count++;
        Events.Add(new Fx(FxKind.Pulse, pos, default, pulse.Power, p.Kind, !b.Foe, p.Step));
        switch (p.Kind)
        {
            case Kind.Shield when p.Count % Tuning.ShieldBeats == 0:
                foreach (var n in Around(b, p).Append(p)) n.Shield = Math.Max(n.Shield, Tuning.ShieldAmount * pulse.Power * skill);
                break;
            case Kind.Bulwark when p.Count % 2 == 0:
                foreach (var n in b.Parts.Values.Where(n => b.At(n).DistanceTo(pos) < Tuning.BulwarkReach)) n.Shield = Math.Max(n.Shield, Tuning.BulwarkShield * pulse.Power * skill);
                break;
            case Kind.Coral:
                foreach (var n in b.Parts.Values.Where(n => n.Hp < n.MaxHp))
                {
                    n.Hp = Math.Min(n.MaxHp, n.Hp + Tuning.CoralHeal * pulse.Power * skill);
                    Events.Add(new Fx(FxKind.Heal, b.At(n)));
                }
                break;
            case Kind.Repair:
                foreach (var n in Around(b, p))
                {
                    if (n.Hp >= n.MaxHp) continue;
                    n.Hp = Math.Min(n.MaxHp, n.Hp + Tuning.RepairAmount * pulse.Power * skill);
                    Events.Add(new Fx(FxKind.Heal, b.At(n)));
                }
                break;
        }
        // Gefeuert wird nur, wenn jemand wach ist.
        if (Phase != Phase.Fight || Quiet && !b.Foe) return;
        int shots = 1 + pulse.Split;
        float each = power * (pulse.Split > 0 ? Tuning.SplitShare : 1f);
        switch (p.Kind)
        {
            case Kind.Heart when !b.Foe:
            case Kind.Harpoon:
                for (int i = 0; i < shots; i++)
                    Shoot(b, pos, (i - (shots - 1) / 2f) * 0.13f, b.Foe ? Tuning.FoeBoltSpeed : Tuning.BoltSpeed, b.Foe ? Tuning.FoeBoltLife : Tuning.BoltLife, each, pulse);
                Events.Add(new Fx(FxKind.Bolt, pos, b.Aim, pulse.Power, p.Kind, !b.Foe));
                break;
            case Kind.Whaler:
                for (int i = 0; i < shots; i++)
                {
                    Shoot(b, pos, (i - (shots - 1) / 2f) * 0.13f, b.Foe ? Tuning.FoeBoltSpeed * 1.2f : Tuning.WhalerSpeed, b.Foe ? Tuning.FoeBoltLife : Tuning.BoltLife, each * Tuning.WhalerDamage, pulse);
                    Shots[^1].Pierce = Tuning.WhalerPierce;
                }
                Events.Add(new Fx(FxKind.Bolt, pos, b.Aim, pulse.Power + 3f, p.Kind, !b.Foe));
                break;
            case Kind.Flame:
                int tongues = 5 + pulse.Split * 3;
                for (int i = 0; i < tongues; i++)
                {
                    Shoot(b, pos, (i - (tongues - 1) / 2f) * 0.11f, Tuning.FlameSpeed * (b.Foe ? 0.55f : 1f) * (0.85f + i % 3 * 0.15f), Tuning.FlameLife * (b.Foe ? 1.5f : 1f), power * Tuning.FlameDamage, pulse with { Hot = true });
                    Shots[^1].Pierce = Tuning.FlamePierce;
                }
                Events.Add(new Fx(FxKind.Ignite, pos, default, 20f, p.Kind, !b.Foe));
                break;
            case Kind.Storm:
                foreach (var foe in Enemies(b).Where(f => f.Pos.DistanceTo(pos) < f.Radius + Tuning.EelRange * Tuning.StormRange).OrderBy(f => f.Pos.DistanceTo(pos)).Take(Tuning.StormFoes).ToArray())
                    Zap(b, pos, each * Tuning.StormDamage, 2 + pulse.Split * 2, pulse, Tuning.StormRange, foe);
                break;
            case Kind.Blades:
                bool hacked = false;
                foreach (var foe in Enemies(b))
                    foreach (var q in foe.Parts.Values.Where(q => foe.At(q).DistanceTo(pos) < Tuning.BladesRange).OrderBy(q => foe.At(q).DistanceTo(pos)).Take(3 + pulse.Split).ToArray())
                    {
                        hacked = true;
                        Strike(foe, q, power * Tuning.BladesDamage, pulse.Hot, pulse.Cold, pulse.Acid);
                        if (!foe.Alive) break;
                    }
                Events.Add(new Fx(FxKind.Saw, pos, default, hacked ? pulse.Power : 0f, p.Kind, !b.Foe));
                break;
            case Kind.Scatter:
                int n = 5 + pulse.Split * 3;
                for (int i = 0; i < n; i++)
                    Shoot(b, pos, (i - (n - 1) / 2f) * 0.14f, Tuning.ScatterSpeed * (b.Foe ? 0.6f : 1f), Tuning.ScatterLife * (b.Foe ? 1.9f : 1f), power * Tuning.ScatterDamage, pulse);
                Events.Add(new Fx(FxKind.Bolt, pos, b.Aim, pulse.Power + 1f, p.Kind, !b.Foe));
                break;
            case Kind.Eel: Zap(b, pos, each * Tuning.EelDamage, 1 + pulse.Split * 2, pulse); break;
            case Kind.Saw:
                bool cut = false;
                foreach (var foe in Enemies(b))
                    foreach (var q in foe.Parts.Values.Where(q => foe.At(q).DistanceTo(pos) < Tuning.SawRange * (b.Foe ? 1f : Tuning.SawReach)).OrderBy(q => foe.At(q).DistanceTo(pos)).Take(2 + pulse.Split).ToArray())
                    {
                        cut = true;
                        Strike(foe, q, power * Tuning.SawDamage, pulse.Hot, pulse.Cold, pulse.Acid);
                        if (!foe.Alive) break;
                    }
                if (cut) Events.Add(new Fx(FxKind.Saw, pos, default, pulse.Power, p.Kind, !b.Foe));
                break;
            case Kind.Mine:
                for (int i = 0; i < shots; i++)
                    Eggs.Add(new Egg { Pos = pos + (i == 0 ? Vector2.Zero : Vector2.FromAngle(i * 2.4f + Time) * 34f), Damage = each * Tuning.MineDamage, Foe = b.Foe, Hot = pulse.Hot, Cold = pulse.Cold, Acid = pulse.Acid });
                while (Eggs.Count(e => e.Foe == b.Foe) > (b.Foe ? Tuning.FoeMineMax : Tuning.MineMax)) Eggs.RemoveAt(Eggs.FindIndex(e => e.Foe == b.Foe));
                Events.Add(new Fx(FxKind.Mine, pos, default, 1f, p.Kind, !b.Foe));
                break;
            case Kind.Krill:
                for (int i = 0; i < shots && Shots.Count(k => k.Seek && k.Foe == b.Foe) < Tuning.KrillMax; i++)
                {
                    Shoot(b, pos, (i - (shots - 1) / 2f) * 0.8f, Tuning.KrillSpeed * (b.Foe ? 0.7f : 1f), Tuning.KrillLife, each * Tuning.KrillDamage, pulse);
                    Shots[^1].Seek = true;
                }
                Events.Add(new Fx(FxKind.Krill, pos, default, 1f, p.Kind, !b.Foe));
                break;
            case Kind.Hunters:
                for (int i = 0; i < shots; i++)
                    Eggs.Add(new Egg { Pos = pos + Vector2.FromAngle(i * 2.4f + Time) * 24f, Damage = each * Tuning.HuntersDamage, Foe = b.Foe, Hunt = true, Hot = pulse.Hot, Cold = pulse.Cold, Acid = pulse.Acid });
                while (Eggs.Count(e => e.Foe == b.Foe) > (b.Foe ? Tuning.FoeMineMax : Tuning.MineMax)) Eggs.RemoveAt(Eggs.FindIndex(e => e.Foe == b.Foe));
                Events.Add(new Fx(FxKind.Mine, pos, default, 2f, p.Kind, !b.Foe));
                break;
            case Kind.Queen:
                for (int i = 0; i < shots + 1 && Shots.Count(k => k.Seek && k.Foe == b.Foe) < Tuning.KrillMax; i++)
                {
                    Shoot(b, pos, (i - shots / 2f) * 0.8f, Tuning.KrillSpeed * (b.Foe ? 0.7f : 1.15f), Tuning.KrillLife, each * Tuning.QueenDamage, pulse);
                    (Shots[^1].Seek, Shots[^1].Heal) = (true, true);
                }
                Events.Add(new Fx(FxKind.Krill, pos, default, 2f, p.Kind, !b.Foe));
                break;
            case Kind.Siren: Sing(b, pos, power, pulse, true); break;
            case Kind.Vampire: Suck(b, pos, each, 2 + pulse.Split, pulse, true); break;
            case Kind.Kraken when p.Count % 2 == 0: for (int i = 0; i < 3 + pulse.Split; i++) Grab(b, pos, power, pulse, true); break;
            case Kind.Crown when p.Count % 2 == 0: Prick(b, p); break;
            case Kind.Song: Sing(b, pos, power, pulse); break;
            case Kind.Leech: Suck(b, pos, each, shots, pulse); break;
            case Kind.Claw when p.Count % 2 == 0: Grab(b, pos, power, pulse); break;
        }
    }

    private void Sing(Body b, Vector2 pos, float power, Pulse pulse, bool siren = false)
    {
        float reach = (siren ? Tuning.SirenReach : 0f) + Tuning.SongRadius + Tuning.SongGrow * pulse.Power + pulse.Split * 20f;
        Events.Add(new Fx(FxKind.Song, pos, default, reach, Kind.Song, !b.Foe));
        foreach (var foe in Enemies(b))
        {
            if (foe.Pos.DistanceTo(pos) > reach + foe.Radius || !Ground.Cave.Clear(pos, foe.Pos)) continue;
            var near = foe.Parts.Values.MinBy(q => foe.At(q).DistanceTo(pos));
            if (near == null || foe.At(near).DistanceTo(pos) > reach) continue;
            foe.Vel += (foe.Pos - pos).Normalized() * Tuning.SongPush / Math.Max(1f, foe.Mass * 0.12f);
            Strike(foe, near, power * (siren ? Tuning.SirenDamage : Tuning.SongDamage), pulse.Hot, pulse.Cold, pulse.Acid);
        }
        foreach (var s in Shots)
        {
            if (s.Foe == b.Foe || s.Pos.DistanceTo(pos) >= reach) continue;
            if (!siren) { s.Life = 0f; continue; }
            // Die Sirene schickt Geschosse zurück, mit der Kraft des eigenen Pulses.
            var goal = Enemies(b).Where(f => f.Alive).MinBy(f => f.Pos.DistanceTo(s.Pos));
            (s.Foe, s.Life, s.Done, s.Trail, s.Damage) = (b.Foe, 1.6f, null, false, Math.Max(s.Damage, power * Tuning.SirenDamage));
            s.Vel = goal == null ? -s.Vel : (goal.Pos - s.Pos).Normalized() * Math.Max(420f, s.Vel.Length());
            Events.Add(new Fx(FxKind.Reflect, s.Pos, default, 1f, Kind.Siren, !b.Foe));
        }
    }

    private (Body body, Part part)? Closest(Body b, Vector2 pos, float reach, bool heart = true, Body only = null)
    {
        (Body, Part)? best = null;
        foreach (var foe in Enemies(b).Where(f => (only == null || f == only) && f.Pos.DistanceTo(pos) < f.Radius + reach && Ground.Cave.Clear(pos, f.Pos)))
            foreach (var q in foe.Parts.Values)
            {
                float d = foe.At(q).DistanceTo(pos);
                if (d < reach && (heart || q.Kind != Kind.Heart)) (reach, best) = (d, (foe, q));
            }
        return best;
    }

    private void Suck(Body b, Vector2 pos, float power, int bites, Pulse pulse, bool vampire = false)
    {
        float reach = Tuning.LeechRange * (vampire ? Tuning.VampireRange : 1f);
        var others = vampire ? Enemies(b).ToArray() : null;
        for (int i = 0; i < bites; i++)
        {
            // Der Blutsauger verteilt seine Bisse auf mehrere Gegner.
            if (((vampire && others.Length > 0 ? Closest(b, pos, reach, true, others[i % others.Length]) : null) ?? Closest(b, pos, reach)) is not { } t) return;
            Events.Add(new Fx(FxKind.Leech, t.body.At(t.part), pos, power, Kind.Leech, !b.Foe));
            Strike(t.body, t.part, power * (vampire ? Tuning.VampireDamage : Tuning.LeechDamage), pulse.Hot, pulse.Cold, pulse.Acid);
            var weak = b.Parts.Values.Where(q => q.Hp < q.MaxHp).MinBy(q => q.Hp / q.MaxHp - (q.Kind == Kind.Heart ? 0.3f : 0f));
            if (weak != null) weak.Hp = Math.Min(weak.MaxHp, weak.Hp + power * Tuning.LeechHeal);
            else if (vampire) foreach (var q in b.Parts.Values) q.Shield = Math.Max(q.Shield, power * Tuning.VampireShield);
        }
    }

    /// <summary>Angeschlagene Teile kommen am Stück ab und treiben zum Greifer.</summary>
    private void Grab(Body b, Vector2 pos, float power, Pulse pulse, bool kraken = false)
    {
        if (kraken) power *= Tuning.KrakenDamage;
        if (Closest(b, pos, Tuning.ClawRange * (kraken ? Tuning.KrakenRange : 1f), false) is not { } t || t.body.Safe > 0f) return;
        var at = t.body.At(t.part);
        Events.Add(new Fx(FxKind.Claw, pos, at, power, Kind.Claw, !b.Foe));
        if (t.part.Hp > power * Tuning.ClawDamage * Tuning.ClawRip) { Strike(t.body, t.part, power * Tuning.ClawDamage, pulse.Hot, pulse.Cold, pulse.Acid); return; }
        t.body.Parts.Remove(t.part.At);
        Drift(t.part.Kind, at, at + (at - pos), t.part.Level, t.body.Foe);
        Loot[^1].Vel = (pos - at) * 1.3f;
        if (!t.body.Foe) Lost++;
        Events.Add(new Fx(FxKind.Cut, at, t.body.Pos, 1f, t.part.Kind, !t.body.Foe));
        Release(t.body);
    }

    private static IEnumerable<Part> Around(Body b, Part p)
    {
        foreach (var s in Body.Sides)
            if (b.Parts.TryGetValue(p.At + s, out var n)) yield return n;
    }

    private Body[] Enemies(Body b) => b.Foe ? new[] { Player } : Foes.ToArray();

    private void Shoot(Body b, Vector2 pos, float turn, float speed, float life, float damage, Pulse pulse)
    {
        var dir = (b.Aim - pos).Normalized().Rotated(turn);
        if (dir == Vector2.Zero) dir = Vector2.Right;
        if (Shots.Count < 600)
            Shots.Add(new Shot { Pos = pos + dir * 8f, Vel = dir * speed, Life = life, Damage = damage, Foe = b.Foe, Hot = pulse.Hot, Cold = pulse.Cold, Acid = pulse.Acid });
    }

    private void Zap(Body b, Vector2 from, float damage, int hits, Pulse pulse, float wide = 1f, Body only = null)
    {
        var done = new HashSet<Part>();
        float reach = Tuning.EelRange * wide * (b.Foe ? 0.85f : 1f);
        for (int i = 0; i < hits; i++)
        {
            Body best = null;
            Part target = null;
            float d = reach;
            foreach (var foe in Enemies(b).Where(f => (only == null || f == only) && f.Pos.DistanceTo(from) < f.Radius + reach && Ground.Cave.Clear(from, f.Pos)))
                foreach (var q in foe.Parts.Values)
                {
                    float x = foe.At(q).DistanceTo(from);
                    if (x < d && !done.Contains(q)) (d, best, target) = (x, foe, q);
                }
            if (target == null) return;
            done.Add(target);
            var at = best.At(target);
            Events.Add(new Fx(FxKind.Arc, from, at, damage, Kind.Eel, !b.Foe));
            Strike(best, target, damage, pulse.Hot, pulse.Cold, pulse.Acid);
            from = at;
            reach = Tuning.EelJump;
        }
    }

    // ---- Schaden -----------------------------------------------------------------------------

    /// <summary>Ein Treffer mit allem, was der Puls dabeihatte. Glut und Frost zusammen verdampfen.</summary>
    private void Strike(Body b, Part p, float damage, bool hot, bool cold, bool acid = false)
    {
        if (b.Safe > 0f) return;
        Rouse(b);
        var at = b.At(p);
        if (b.Foe && b.Slow > 0f && Songs.Contains(Song.Brittle)) damage *= 1.33f;
        if (hot) p.Burn = Tuning.BurnTime * (b.Foe && Songs.Contains(Song.Embers) ? 2f : 1f);
        if (cold) b.Slow = Tuning.SlowTime;
        Hurt(b, p, damage);
        if (acid && p.Acid < Tuning.AcidMax) p.Acid++;
        if (!hot || !cold) return;
        Events.Add(new Fx(FxKind.Steam, at, default, Tuning.SteamRadius));
        foreach (var other in b.Foe ? Foes.ToArray() : new[] { Player })
            foreach (var q in other.Parts.Values.Where(q => q != p && other.At(q).DistanceTo(at) < Tuning.SteamRadius).ToArray())
                Hurt(other, q, damage * Tuning.SteamDamage);
    }

    private void Hurt(Body b, Part p, float damage, bool quiet = false)
    {
        if (!b.Alive || !b.Parts.TryGetValue(p.At, out var there) || there != p) return;
        if (p.Shield > 0f && !quiet)
        {
            float held = Math.Min(p.Shield, damage);
            p.Shield -= held;
            damage -= held;
            Events.Add(new Fx(FxKind.Block, b.At(p), Mine: !b.Foe));
            if (damage <= 0f) return;
        }
        damage *= (1f + p.Acid * Tuning.AcidGain) * (b.Act == Act.Daze ? Tuning.DazeGain : 1f) * (p.Kind == Kind.Heart && b.Boss != Boss.None && b.Size * 4 < b.Whole ? Tuning.BareGain : 1f) * Tired(b);
        p.Hp -= damage;
        if (p.Kind == Kind.Heart && b.Boss != Boss.None) p.Hp = Math.Max(p.Hp, Floor(b));
        if (!quiet)
        {
            foreach (var s in Around(b, p).Append(p)) if (s.Kind == Kind.Spines && s.Wait <= 0f) Prick(b, s);
            foreach (var s in b.Parts.Values) if (s.Kind == Kind.Crown && s.Wait <= 0f) Prick(b, s);
            p.Flash = 1f;
            Events.Add(new Fx(p.Kind == Kind.Heart && !b.Foe ? FxKind.Hurt : FxKind.Hit, b.At(p), default, damage, p.Kind, !b.Foe));
        }
        if (p.Hp > 0f) return;
        var pos = b.At(p);
        b.Parts.Remove(p.At);
        if (p.Kind == Kind.Heart) { Die(b, pos); return; }
        if (!b.Foe) { Lost++; _broken.Add((p.Kind, p.Level)); }
        Events.Add(new Fx(FxKind.Break, pos, default, 1f, p.Kind, !b.Foe));
        Release(b);
    }

    private void Prick(Body b, Part s)
    {
        s.Wait = Tuning.SpineWait;
        s.Glow = 1f;
        bool crown = s.Kind == Kind.Crown;
        int n = (crown ? 10 : 7) + s.In.Split * 3;
        var pos = b.At(s);
        float damage = s.In.Power * b.Force * (1f + (s.Level - 1) * Tuning.LevelPower) * (crown ? Tuning.CrownDamage : Tuning.SpineDamage) * (b.Foe ? 1f : Tuning.Craft(s.Kind));
        for (int i = 0; i < n && Shots.Count < 600; i++)
        {
            var dir = Vector2.FromAngle(i * Mathf.Tau / n + Time);
            Shots.Add(new Shot { Pos = pos + dir * 10f, Vel = dir * (b.Foe ? 260f : 420f), Life = (b.Foe ? 0.7f : 0.55f) * (crown ? 1.3f : 1f), Damage = damage, Foe = b.Foe, Hot = s.In.Hot, Cold = s.In.Cold, Acid = s.In.Acid });
        }
        Events.Add(new Fx(FxKind.Spine, pos, default, 1f, Kind.Spines, !b.Foe));
    }

    /// <summary>Was die Verbindung zum Herzen verloren hat, treibt davon.</summary>
    private void Release(Body b)
    {
        // In der Ruhe verliert man nichts: Der Körper zieht sich zusammen.
        if (!b.Foe && Phase == Phase.Calm) { Pull(b.Gather()); return; }
        var loose = b.Flow();
        foreach (var p in loose)
        {
            b.Parts.Remove(p.At);
            Drift(p.Kind, b.At(p), b.Pos, p.Level, b.Foe);
        }
        if (loose.Count > 0) Events.Add(new Fx(FxKind.Cut, b.At(loose[0]), b.Pos, loose.Count, loose[0].Kind, !b.Foe));
    }

    /// <summary>Lässt nachrückende Teile eins nach dem anderen an ihren Platz rutschen.</summary>
    private static void Pull(List<(Part part, Vector2I from)> moved)
    {
        float gap = Math.Min(Tuning.PullGap, Tuning.PullMost / Math.Max(1, moved.Count));
        for (int i = 0; i < moved.Count; i++)
        {
            var (p, from) = moved[i];
            p.Slide = (p.Slide == Vector2.Zero ? default : p.Shift) + Body.Offset(from) - Body.Offset(p.At);
            p.Slid = -(Tuning.PullWait + i * gap) / Tuning.PullTime;
        }
    }

    private void Slip(float dt)
    {
        foreach (var p in Player.Parts.Values)
        {
            if (p.Mix != null && (p.Mixed += dt / Tuning.MixTime) >= 1f) p.Mix = null;
            if (p.Slide == Vector2.Zero || (p.Slid += dt / Tuning.PullTime) < 1f) continue;
            p.Slide = default;
            p.Snap = 0.6f;
            p.Glow = 1f;
            Events.Add(new Fx(FxKind.Latch, Player.At(p), default, p.In.Power, p.Kind, true, p.Step));
        }
    }

    private void Drift(Kind kind, Vector2 pos, Vector2 from, int level = 1, bool foe = false)
    {
        var away = pos == from ? Vector2.FromAngle((float)_rng.NextDouble() * Mathf.Tau) : (pos - from).Normalized();
        Loot.Add(new Loot { Kind = kind, Level = level, Pos = pos, Vel = away * _rng.Next(60, 170), Turn = (float)_rng.NextDouble() * 6f, Red = foe ? 1f : 0f });
        if (Loot.Count > 60) Loot.RemoveAt(0);
    }

    private void Die(Body b, Vector2 pos)
    {
        Events.Add(new Fx(FxKind.Heart, pos, default, b.Size, Kind.Heart, !b.Foe));
        if (!b.Foe)
        {
            Phase = Phase.Dead;
            Killer = string.Join(", ", Foes.Select(f => f.Name).Distinct());
            Events.Add(new Fx(FxKind.Dead, pos));
            return;
        }
        Kills++;
        Killed = b.Name;
        Foes.Remove(b);
        if (b.Size >= 8) Spill(pos, 1 + b.Size / 20);
        if (Songs.Contains(Song.Hunter)) Player.BeatIn = Math.Min(Player.BeatIn, 0.04f);
        foreach (var p in b.Parts.Values)
            if (_rng.NextDouble() < Tuning.LootSurvive) Drift(p.Kind, b.At(p), pos, p.Level, b.Foe);
            else Events.Add(new Fx(FxKind.Break, b.At(p), default, 1f, p.Kind));
        b.Parts.Clear();
        // Mit der Mutter vergeht die Brut.
        if (b.Boss != Boss.Mother) return;
        foreach (var l in Foes.Where(l => l.Brood).ToArray()) Die(l, l.Pos);
        Killed = b.Name;
    }

    private void MoveShots(float dt)
    {
        // Seeigel legen beim Treffer neue Geschosse nach, die sind erst beim nächsten Mal dran.
        // Einmal vorab statt je Geschoss: Davon gibt es Hunderte.
        Body[] own = { Player }, foes = Foes.ToArray();
        float sense = Player.Parts.Values.Where(p => p.Kind == Kind.Line).Sum(p => p.In.Power * Craft(Player, p));
        for (int i = 0, n = Shots.Count; i < n; i++)
        {
            var s = Shots[i];
            if (s.Life <= 0f) continue;
            if (s.Seek) Chase(s, dt);
            // Die Kielspur liegt im Wasser wie Laich und treibt genauso.
            if (s.Trail) s.Vel = s.Vel.Lerp(Ground.Pull(s.Pos) * Tuning.EggDrift, Math.Min(1f, dt * 4f));
            else s.Vel += Ground.Pull(s.Pos) * (s.Seek ? 1f : 2.2f) * dt;
            s.Pos += s.Vel * dt;
            s.Life -= dt;
            if (HitGround(s)) continue;
            if (Clouds.Count > 0 && Clouds.Any(c => c.Foe != s.Foe && c.Pos.DistanceTo(s.Pos) < c.R)) { s.Life = 0f; continue; }
            if (sense > 0f && s.Foe && !s.Trail && !s.Grazed) Graze(s, sense);
            if (foes.Length != Foes.Count) foes = Foes.ToArray();
            foreach (var b in s.Foe ? own : foes)
            {
                if (b.Pos.DistanceTo(s.Pos) > b.Radius + 6f || b.Safe > 0f) continue;
                Part hit = null;
                float near = Tuning.PartRadius + (s.Trail ? 9f : 3f);
                foreach (var p in b.Parts.Values)
                    if (b.At(p).DistanceTo(s.Pos) is var d && d < near && (s.Done == null || !s.Done.Contains(p))) (near, hit) = (d, p);
                if (hit == null) continue;
                // Schwere Geschosse gehen durch mehrere Teile.
                float damage = s.Damage;
                if (s.Pierce-- > 0) { (s.Done ??= new()).Add(hit); s.Damage *= Tuning.PierceKeep; } else s.Life = 0f;
                if (s.Heal && (s.Foe ? Foes.Where(f => f.Parts.Values.Any(p => p.Kind == Kind.Queen)).MinBy(f => f.Pos.DistanceTo(s.Pos)) : Player) is { } home
                    && home.Parts.Values.Where(q => q.Hp < q.MaxHp).MinBy(q => q.Hp / q.MaxHp) is { } weak)
                {
                    weak.Hp = Math.Min(weak.MaxHp, weak.Hp + damage * Tuning.QueenHeal);
                    Events.Add(new Fx(FxKind.Heal, home.At(weak)));
                }
                b.Vel += s.Vel * 0.02f / Math.Max(1f, b.Mass * 0.3f);
                Strike(b, hit, damage, s.Hot, s.Cold, s.Acid);
                break;
            }
            if (Phase == Phase.Dead) return;
        }
        Shots.RemoveAll(s => s.Life <= 0f);
    }

    /// <summary>Ein Schuss geht knapp vorbei. Das zählt erst, wenn er sich schon wieder entfernt.</summary>
    private void Graze(Shot s, float sense)
    {
        if ((s.Pos - Player.Pos).Dot(s.Vel) < 0f || s.Pos.DistanceTo(Player.Pos) > Player.Radius + Tuning.LineReach || !Player.Parts.Values.Any(p => Player.At(p).DistanceTo(s.Pos) < Tuning.LineReach)) return;
        s.Grazed = true;
        _dashIn -= Tuning.LineDash * sense;
        Player.BeatIn -= Math.Min(0.4f, Tuning.LineBeat * sense);
        Events.Add(new Fx(FxKind.Graze, s.Pos, default, sense, Kind.Line, true));
    }

    private void MoveEggs(float dt)
    {
        foreach (var e in Eggs.ToArray())
        {
            e.Arm -= dt;
            e.Life -= dt;
            // Strömung und Strudel reißen Laich mit. So findet er auch Gegner, die sich nicht rühren.
            e.Flow = e.Flow.Lerp(Ground.Pull(e.Pos) * Tuning.EggDrift, Math.Min(1f, dt * 4f));
            if (e.Flow.LengthSquared() > 1f) e.Pos = Ground.Cave.Halls.Count == 0 ? e.Pos + e.Flow * dt : Ground.Cave.Inside(e.Pos + e.Flow * dt, 8f);
            if (e.Life <= 0f) { Eggs.Remove(e); continue; }
            var targets = e.Foe ? new[] { Player } : Foes.ToArray();
            if (e.Hunt && e.Arm <= 0f && targets.MinBy(b => b.Pos.DistanceTo(e.Pos)) is { } prey && prey.Pos.DistanceTo(e.Pos) < Tuning.HuntersSight + prey.Radius && Ground.Cave.Clear(e.Pos, prey.Pos)) e.Pos += (prey.Pos - e.Pos).Normalized() * Tuning.HuntersSpeed * dt;
            if (e.Arm > 0f || !targets.Any(b => b.Pos.DistanceTo(e.Pos) < b.Radius + 24f && b.Parts.Values.Any(p => b.At(p).DistanceTo(e.Pos) < Tuning.PartRadius + 18f))) continue;
            Eggs.Remove(e);
            Events.Add(new Fx(FxKind.Boom, e.Pos, default, Tuning.MineRadius));
            foreach (var b in targets)
                foreach (var p in b.Parts.Values.Where(p => b.At(p).DistanceTo(e.Pos) < Tuning.MineRadius).ToArray())
                    Strike(b, p, e.Damage * 0.6f, e.Hot, e.Cold, e.Acid);
            if (Phase == Phase.Dead) return;
        }
    }

    private void MoveLoot(float dt)
    {
        bool quiet = Quiet;
        foreach (var l in Loot)
        {
            l.Turn += dt * 0.5f;
            if (l.Mix != null && (l.Mixed += dt / Tuning.MixTime) >= 1f) l.Mix = null;
            var to = Player.Pos - l.Pos;
            if (Phase == Phase.Calm || quiet && to.Length() < 900f)
            {
                // In der Ruhe sammelt sich alles, auf der Reise nur, was in der Nähe ist.
                float want = Player.Radius + 75f, d = to.Length();
                l.Vel = l.Vel.Lerp(d > want + 20f ? to / d * Math.Clamp(60f + d, 60f, Math.Max(420f, d * 1.2f)) : d < want - 10f ? -to / Math.Max(1f, d) * 70f : Vector2.Zero, Math.Min(1f, dt * 4f));
                foreach (var o in Loot)
                    if (o != l && o.Pos.DistanceTo(l.Pos) < 42f) l.Vel += (l.Pos - o.Pos + new Vector2(0.1f, 0.2f)).Normalized() * 260f * dt;
            }
            else
            {
                if (!quiet) l.Life -= dt;
                l.Vel *= 1f - Math.Min(1f, dt * 1.6f);
            }
            l.Pos += l.Vel * dt;
            l.Red = Math.Max(0f, l.Red - dt * 1.1f);
            // In der Ruhe liegt nichts unter dem eigenen Körper, sonst sieht man es nicht und es fängt Klicks ab.
            if (Phase == Phase.Calm && l.Pos.DistanceTo(Player.Pos) < Player.Radius + 40f && Player.Parts.Values.Any(p => Player.At(p).DistanceTo(l.Pos) < 46f))
                l.Pos += (l.Pos == Player.Pos ? Vector2.Up : (l.Pos - Player.Pos).Normalized()) * 260f * dt;
            if (!quiet) l.Pos += Ground.Cave.Push(l.Pos, 14f);
        }
        Loot.RemoveAll(l => l.Life <= 0f);
    }

    // ---- Das Meer ----------------------------------------------------------------------------

    private void Nature(float dt)
    {
        // In der Ruhe ist auch das Meer friedlich.
        bool calm = Phase == Phase.Calm;
        if (Ground.Whirl != null && !Foes.Any(f => f.Boss == Boss.Deep && !f.Asleep)) (Ground.Reach, Ground.Force) = (Tuning.WhirlRadius, Mathf.MoveToward(Ground.Force, 1f, dt * 3f));
        Ground.Spin += Ground.Force * dt;
        foreach (var b in Everyone())
        {
            if (!calm && !b.Asleep) b.Pos += Ground.Pull(b.Pos) * dt / (1f + b.Mass * 0.01f);
            Walls(b);
            b.Stuck = !calm && b.Fins < 3 && Ground.Weeds.Any(w => w.Pos.DistanceTo(b.Pos) < w.R + 8f);
            foreach (var r in Ground.Rocks.ToArray())
            {
                r.Flash = Math.Max(0f, r.Flash - dt * 4f);
                if (b.Pos.DistanceTo(r.Pos) > b.Radius + r.R) continue;
                var push = Vector2.Zero;
                foreach (var p in b.Parts.Values)
                {
                    var gap = b.At(p) - r.Pos;
                    float deep = r.R + Tuning.PartRadius - 2f - gap.Length();
                    if (deep > push.Length()) push = gap.Normalized() * deep;
                }
                if (push == Vector2.Zero) continue;
                if (r.Opens && !b.Foe) { Open(r); continue; }
                // Wer schwer genug ist, walzt Felsen nieder. Der Spieler zertrümmert sie auch mit einem Schub.
                if (b.Mass > Tuning.CrushMass || !b.Foe && (b.Safe > 0f || b.Rush > 0f)) { Ground.Rocks.Remove(r); Events.Add(new Fx(FxKind.Smash, r.Pos, default, r.R)); continue; }
                b.Pos += push;
                float into = b.Vel.Dot(push.Normalized());
                if (into < 0f) b.Vel -= push.Normalized() * into;
            }
        }
        if (!calm) foreach (var w in Ground.Weeds.Where(w => w.Lit)) foreach (var f in Foes) if (f.Asleep && f.Pos.DistanceTo(w.Pos) < w.R + f.Radius) { Rouse(f); break; }
        foreach (var w in Ground.Weeds.ToArray())
        {
            if (!w.Lit)
            {
                if (Everyone().Any(b => b.Pos.DistanceTo(w.Pos) < b.Radius + w.R && b.Parts.Values.Any(p => p.Burn > 0f && b.At(p).DistanceTo(w.Pos) < w.R))) Ignite(w);
                continue;
            }
            w.Burn -= dt;
            if (w.Burn < Tuning.WeedBurn - 0.5f) foreach (var o in Ground.Weeds) if (o.Burn < 0f && o.Pos.DistanceTo(w.Pos) < o.R + w.R + 30f) Ignite(o);
            if (!calm) foreach (var b in Everyone())
                foreach (var p in b.Parts.Values.Where(p => b.At(p).DistanceTo(w.Pos) < w.R).ToArray()) Hurt(b, p, Tuning.WeedDamage * dt, true);
            if (w.Burn <= 0f) Ground.Weeds.Remove(w);
        }
        foreach (var v in Ground.Vents)
        {
            if (calm) { v.Clock = Math.Min(v.Clock, Tuning.VentPause); continue; }
            bool before = v.Erupts;
            v.Clock += dt;
            if (v.Clock > Tuning.VentPause + Tuning.VentWarn + Tuning.VentErupt) v.Clock = 0f;
            if (!v.Erupts) continue;
            if (!before) Events.Add(new Fx(FxKind.Vent, v.Pos, default, Tuning.VentRadius));
            foreach (var b in Everyone())
                foreach (var p in b.Parts.Values.Where(p => b.At(p).DistanceTo(v.Pos) < Tuning.VentRadius).ToArray())
                {
                    if (b.Safe > 0f) continue;
                    p.Burn = Math.Max(p.Burn, 1.5f);
                    Hurt(b, p, Tuning.VentDamage * (1f + Depth * 0.1f) * dt * 2f, true);
                }
        }
        foreach (var j in Ground.Jellies.ToArray())
        {
            j.Clock += dt;
            j.Vel = j.Vel.Lerp(Ground.Pull(j.Pos) * 0.5f + Vector2.FromAngle(j.Clock * 0.4f + j.Pos.X) * 14f, dt * 2f);
            j.Pos = Ground.Cave.Inside(j.Pos + j.Vel * dt, 20f);
            if (!calm && Everyone().Any(b => b.Safe <= 0f && b.Pos.DistanceTo(j.Pos) < b.Radius + 20f && b.Parts.Values.Any(p => b.At(p).DistanceTo(j.Pos) < 28f))) Burst(j);
        }
        if (Ground.Stone is { } stone) stone.Glow = Math.Max(0f, stone.Glow - dt * 1.5f);
    }

    /// <summary>Hält Körper aus dem Fels. Der Spieler prallt mit Schwung ab und bekommt einen Teil des Schubs zurück.</summary>
    private void Walls(Body b)
    {
        if (Ground.Cave.Halls.Count == 0) return;
        if (Ground.Cave.Wide(b.Pos, Tuning.WallReach + Tuning.PartRadius)) return;
        for (int i = 0; i < 2; i++)
        {
            var push = Vector2.Zero;
            foreach (var p in b.Parts.Values)
            {
                // Sehr lange Arme dürfen über den Fels ragen, sonst bliebe man in Gängen stecken.
                var off = b.Off(p.At).LimitLength(Tuning.WallReach);
                var deep = Ground.Cave.Push(b.Pos + off, Tuning.PartRadius);
                if (deep.LengthSquared() > push.LengthSquared()) push = deep;
            }
            if (push == Vector2.Zero) return;
            b.Pos += push;
            var way = push.Normalized();
            float into = b.Vel.Dot(way);
            if (into >= 0f) continue;
            bool bounce = !b.Foe && into < -Tuning.BounceSpeed;
            b.Vel -= way * into * (bounce ? 1f + Tuning.BounceKeep : 1f);
            if (!bounce) continue;
            _dashIn -= DashWait * Tuning.BounceDash;
            Events.Add(new Fx(FxKind.Bounce, b.Pos - way * b.Radius, way, -into));
        }
    }

    private void Ignite(Weed w)
    {
        if (w.Burn >= 0f) return;
        w.Burn = Tuning.WeedBurn;
        Events.Add(new Fx(FxKind.Ignite, w.Pos, default, w.R));
    }

    /// <summary>Eine Zapfqualle entlädt sich auf alles, auch auf andere Quallen.</summary>
    private void Burst(Jelly j)
    {
        if (!Ground.Jellies.Remove(j)) return;
        Events.Add(new Fx(FxKind.Jelly, j.Pos, default, Tuning.JellyRadius));
        foreach (var b in Everyone())
            foreach (var p in b.Parts.Values.Where(p => b.At(p).DistanceTo(j.Pos) < Tuning.JellyRadius).OrderBy(p => b.At(p).DistanceTo(j.Pos)).Take(4).ToArray())
            {
                if (!b.Alive) break;
                Events.Add(new Fx(FxKind.Arc, j.Pos, b.At(p), 1f, Kind.Eel));
                Strike(b, p, Tuning.JellyDamage * (1f + Depth * (b.Foe ? 0.3f : 0.12f)), false, false);
            }
        foreach (var o in Ground.Jellies.Where(o => o.Pos.DistanceTo(j.Pos) < Tuning.JellyRadius).ToArray()) Burst(o);
    }

    private void Open(Rock r)
    {
        if (!Ground.Rocks.Remove(r)) return;
        Events.Add(new Fx(FxKind.Shell, r.Pos));
        if (r.Inside is { } kind) Drift(kind, r.Pos, r.Pos);
        if (r.Pearls > 0) Spill(r.Pos, r.Pearls + (Songs.Contains(Song.Gather) ? 1 : 0));
    }

    private void Spill(Vector2 pos, int count)
    {
        for (int i = 0; i < count; i++) Loose.Add(new Pearl { Pos = pos, Vel = Vector2.FromAngle((float)_rng.NextDouble() * Mathf.Tau) * 120f });
    }

    private void MovePearls(float dt)
    {
        foreach (var p in Loose.ToArray())
        {
            var to = Player.Pos - p.Pos;
            float d = to.Length();
            bool near = d < Player.Radius + Tuning.PearlReach || Phase == Phase.Calm;
            p.Vel = near ? p.Vel.Lerp(to / Math.Max(1f, d) * 480f, Math.Min(1f, dt * 5f)) : p.Vel * (1f - Math.Min(1f, dt * 2f));
            p.Pos += p.Vel * dt;
            if (d > Player.Radius + 8f) continue;
            Loose.Remove(p);
            Pearls++;
            Events.Add(new Fx(FxKind.Pearl, p.Pos));
        }
    }

    private bool HitGround(Shot s)
    {
        if (!Ground.Cave.Wide(s.Pos, 0f) && Ground.Cave.Room(s.Pos) < -4f) { s.Life = 0f; return true; }
        if (s.Trail) { if (s.Hot) foreach (var w in Ground.Weeds) if (w.Burn < 0f && w.Pos.DistanceTo(s.Pos) < w.R * 0.8f) Ignite(w); return false; }
        foreach (var r in Ground.Rocks)
        {
            if (r.Pos.DistanceTo(s.Pos) > r.R + 2f) continue;
            if (s.Pierce > 0 && !r.Opens) { if (s.Damage > 1f && s.Vel.Length() > 600f) { s.Pierce--; Ground.Rocks.Remove(r); Events.Add(new Fx(FxKind.Smash, r.Pos, default, r.R)); return false; } }
            s.Life = 0f;
            r.Flash = 1f;
            Events.Add(new Fx(FxKind.Hit, s.Pos, default, 0.3f, Kind.Hull));
            if (r.Opens && !s.Foe && (r.Hp -= s.Damage) <= 0f) Open(r);
            return true;
        }
        if (s.Hot) foreach (var w in Ground.Weeds) if (w.Burn < 0f && w.Pos.DistanceTo(s.Pos) < w.R * 0.8f) Ignite(w);
        foreach (var j in Ground.Jellies)
        {
            if (j.Pos.DistanceTo(s.Pos) > 17f) continue;
            s.Life = 0f;
            Burst(j);
            return true;
        }
        return false;
    }

    private void Chase(Shot s, float dt)
    {
        var goal = Vector2.Zero;
        float d = 520f;
        Body prey = null;
        foreach (var b in s.Foe ? new[] { Player } : Foes.ToArray())
            if (b.Pos.DistanceTo(s.Pos) < d + b.Radius)
                foreach (var p in b.Parts.Values)
                    if (b.At(p).DistanceTo(s.Pos) < d) (d, goal, prey) = (b.At(p).DistanceTo(s.Pos), b.At(p), b);
        if (prey == null || !Ground.Cave.Clear(s.Pos, prey.Pos)) return;
        float speed = Tuning.KrillSpeed * (s.Foe ? 0.7f : 1f);
        if (d < 520f) s.Vel = (s.Vel + (goal - s.Pos).Normalized() * speed * 5f * dt).LimitLength(speed);
    }

    /// <summary>Jeder Herzschlag im Kreis weckt den Klangstein ein Stück. Das lockt einen Wächter an.</summary>
    private void ListenStone()
    {
        if (_route == null) return;
        if (Ground.Stone is not { Awake: false } stone || stone.Pos.DistanceTo(Player.Pos) > Tuning.StoneRadius + Player.Radius * 0.5f) return;
        stone.Beats++;
        stone.Glow = 1f;
        Events.Add(new Fx(FxKind.StoneBeat, stone.Pos, default, stone.Beats));
        if (stone.Beats == 2 && !stone.Guarded)
        {
            stone.Guarded = true;
            var guard = HeartOfTheSea.Foes.Guard(Depth, _rng);
            // Er kommt durch den Gang herein, durch den auch der Spieler kam.
            guard.Group = -1;
            Enter(guard, Ground.Cave.Of(HallKind.Fight).MinBy(h => h.Pos.DistanceTo(stone.Pos)));
            Phase = Phase.Fight;
            _clear = 0f;
            Events.Add(new Fx(FxKind.Guard, guard.Pos));
        }
        if (stone.Beats < Tuning.StoneBeats) return;
        stone.Awake = true;
        Stones++;
        Shots.RemoveAll(s => s.Foe);
        foreach (var f in Foes.Where(f => !f.Asleep)) f.Vel += (f.Pos - stone.Pos).Normalized() * 420f;
        if (Depth + 1 == Tuning.Final) Routes = HeartOfTheSea.Foes.Routes(Depth + 1, Seed, Stones);
        Offer.AddRange(Enum.GetValues<Song>().Where(s => !Songs.Contains(s)).OrderBy(_ => _rng.Next()).Take(3));
        Events.Add(new Fx(FxKind.StoneWake, stone.Pos));
    }

    // ---- Bauen -------------------------------------------------------------------------------

    /// <summary>Dockt ein treibendes Teil an oder tauscht es gegen eines, das dort sitzt.</summary>
    public bool Attach(Loot l, Vector2I cell)
    {
        if (cell == Vector2I.Zero || !Loot.Contains(l)) return false;
        bool swap = Player.Parts.TryGetValue(cell, out var old);
        if (!swap && (Player.Size >= Cap || !Player.Touches(cell))) { Events.Add(new Fx(FxKind.Deny, l.Pos)); return false; }
        Loot.Remove(l);
        if (swap) Drift(old.Kind, Player.At(old), Player.Pos, old.Level);
        var p = Player.Put(l.Kind, cell, l.Level);
        p.Snap = p.Glow = 1f;
        Player.Flow();
        Events.Add(new Fx(FxKind.Attach, Player.At(p), default, p.In.Power, p.Kind, true, p.Step));
        return true;
    }

    /// <summary>Versetzt ein eigenes Teil. Sitzt dort schon eins, tauschen beide den Platz.</summary>
    public bool Move(Vector2I from, Vector2I to)
    {
        if (from == to || from == Vector2I.Zero || to == Vector2I.Zero || !Player.Parts.TryGetValue(from, out var p)) return false;
        Player.Parts.Remove(from);
        if (Player.Parts.TryGetValue(to, out var other)) { other.At = from; Player.Parts[from] = other; }
        else if (!Player.Touches(to)) { Player.Parts[from] = p; Events.Add(new Fx(FxKind.Deny, Player.At(p))); return false; }
        p.At = to;
        Player.Parts[to] = p;
        p.Snap = p.Glow = 1f;
        Release(Player);
        Events.Add(new Fx(FxKind.Attach, Player.At(p), default, p.In.Power, p.Kind, true, p.Step));
        return true;
    }

    /// <summary>Löst ein Teil. Es treibt dort weiter, wo man es loslässt.</summary>
    public void Detach(Vector2I at, Vector2? to = null)
    {
        if (at == Vector2I.Zero || !Player.Parts.Remove(at, out var p)) return;
        Drift(p.Kind, to ?? Player.At(p), Player.Pos, p.Level);
        Events.Add(new Fx(FxKind.Drop, Player.At(p), default, 1f, p.Kind, true));
        Release(Player);
    }

    /// <summary>Puls, den ein Teil an dieser Stelle bekäme.</summary>
    public Pulse? Preview(Vector2I cell)
    {
        if (Player.Parts.TryGetValue(cell, out var there)) return there.In;
        var near = Body.Sides.Where(s => Player.Parts.ContainsKey(cell + s)).Select(s => Player.Parts[cell + s]).ToList();
        if (near.Count == 0) return null;
        int step = near.Min(n => n.Step);
        return near.Where(n => n.Step == step).Select(n => n.In.After(n.Kind, n.Level)).Aggregate((a, b) => a.Join(b));
    }

    /// <summary>Verschmilzt drei Teile. Die neue Zelle sitzt dort, wo man geklickt hat. Was den Halt verliert, rückt nach.</summary>
    public bool Fuse(Vector2I at)
    {
        if (Phase != Phase.Calm || Recipes.Around(at, Recipes.On(Player)).FirstOrDefault() is not { } f) return false;
        var made = Player.Fuse(f);
        made.Snap = made.Glow = 1f;
        Release(Player);
        Events.Add(new Fx(FxKind.Fuse, Player.At(made), default, made.In.Power, made.Kind, true, made.Step));
        return true;
    }

    /// <summary>
    /// Die treibenden Teile, aus denen dieses Rezept entstünde, ohne den Körper anzurühren. Null, wenn etwas fehlt.
    /// Das am besten veredelte ist dabei, weil seine Stufe bleibt, sonst die einfachsten.
    /// </summary>
    public Loot[] Adrift(Recipe r)
    {
        var needs = r.Needs.ToList();
        if (Phase != Phase.Calm || Loot.Where(l => needs.Contains(l.Kind)).MaxBy(l => l.Level) is not { } best) return null;
        var found = new List<Loot> { best };
        needs.Remove(best.Kind);
        foreach (var k in needs)
        {
            if (Loot.Where(l => l.Kind == k && !found.Contains(l)).MinBy(l => l.Level) is not { } next) return null;
            found.Add(next);
        }
        return found.ToArray();
    }

    /// <summary>Der Platz für eine neue Zelle: nah am Herzen, aber ohne den Pulsweg eines anderen Teils zu ändern. Null, wenn das Herz nichts mehr trägt.</summary>
    public Vector2I? Berth(Loot[] from)
    {
        if (Player.Size >= Cap) return null;
        var middle = from.Aggregate(Vector2.Zero, (sum, l) => sum + l.Pos) / from.Length;
        return Player.Free().Select(c => (c, near: Body.Sides.Where(s => Player.Parts.ContainsKey(c + s)).Select(s => Player.Parts[c + s].Step).ToArray()))
            .OrderBy(e => e.near.Count(n => n > e.near.Min() + 1)).ThenBy(e => e.near.Min()).ThenBy(e => Player.Spot(e.c).DistanceTo(middle)).First().c;
    }

    /// <summary>Verschmilzt treibende Teile und setzt die neue Zelle an. Ist kein Platz mehr, treibt sie neben dem Körper.</summary>
    public bool Brew(Recipe r)
    {
        if (Adrift(r) is not { } found) return false;
        int level = found.Max(l => l.Level);
        var cell = Berth(found);
        foreach (var l in found) Loot.Remove(l);
        if (cell is { } at)
        {
            var made = Player.Put(r.Result, at, level);
            made.Mix = found.Select(l => (l.Kind, Player.Inward(l.Pos) - Body.Offset(at))).ToArray();
            made.Snap = made.Glow = 1f;
            Player.Flow();
            Events.Add(new Fx(FxKind.Fuse, Player.At(made), default, made.In.Power, made.Kind, true, made.Step));
            return true;
        }
        var spot = found.MinBy(l => found.Sum(o => o.Pos.DistanceTo(l.Pos))).Pos;
        Loot.Add(new Loot { Kind = r.Result, Level = level, Pos = spot, Mix = found.Select(l => (l.Kind, l.Pos - spot)).ToArray() });
        Events.Add(new Fx(FxKind.Fuse, spot, default, 1f, r.Result, true));
        return true;
    }

    /// <summary>Perlen machen ein Teil haltbarer und stärker.</summary>
    public bool Refine(Vector2I at)
    {
        if (!Player.Parts.TryGetValue(at, out var p)) return false;
        int cost = Parts.Cost(p.Kind, p.Level);
        if (cost == 0 || Pearls < cost) { Events.Add(new Fx(FxKind.Deny, Player.At(p))); return false; }
        Pearls -= cost;
        float worn = p.Hp / p.MaxHp;
        p.Level++;
        p.MaxHp = Parts.Of(p.Kind).Hp * (1f + (p.Level - 1) * Tuning.LevelHp) * Player.Tough;
        p.Hp = p.MaxHp * worn;
        p.Snap = p.Glow = 1f;
        Player.Flow();
        Events.Add(new Fx(FxKind.Refine, Player.At(p), default, p.Level, p.Kind, true, p.Step));
        return true;
    }

    public void Learn(int i)
    {
        if (i < 0 || i >= Offer.Count) return;
        var song = Offer[i];
        Offer.Clear();
        Songs.Add(song);
        if (song == Song.Wide) Cap += 5;
        if (song == Song.Blood) { Player.Heart.MaxHp += 10f; Player.Heart.Hp += 10f; }
        if (song == Song.Thick) foreach (var p in Player.Parts.Values) if (p.Kind != Kind.Heart) (p.Hp, p.MaxHp) = (p.Hp * 1.25f, p.MaxHp * 1.25f);
        Tune();
        Events.Add(new Fx(FxKind.StoneWake, Player.Pos));
    }

    /// <summary>Überträgt die Lieder auf den Körper.</summary>
    private void Tune()
    {
        Player.BeatLength = Tuning.Beat * (Songs.Contains(Song.Quick) ? 0.83f : 1f);
        Player.Swift = Songs.Contains(Song.Swift) ? 1.18f : 1f;
        Player.Tough = Songs.Contains(Song.Thick) ? 1.25f : 1f;
    }

    // ---- Spielstand --------------------------------------------------------------------------

    /// <summary>Gespeichert wird nur in der Ruhe zwischen zwei Tiefen.</summary>
    public string Save() => string.Join("\n",
        $"treibgut 2 {Seed} {Depth} {Cap} {Kills} {Lost} {(int)Time} {Pearls} {Stones}",
        string.Join(" ", Player.Parts.Values.Where(p => p.Kind != Kind.Heart).Select(p => $"{p.Kind},{p.At.X},{p.At.Y},{p.Level}")),
        string.Join(" ", Loot.Select(l => $"{l.Kind},{l.Level}")),
        string.Join(" ", Songs), string.Join(" ", Offer));

    public static Sim Load(string text)
    {
        try
        {
            var lines = text.Replace("\r", "").Split('\n');
            var head = lines[0].Split(' ');
            if (head[0] != "treibgut" || head[1] is not ("1" or "2")) return null;
            var n = head.Skip(2).Select(int.Parse).ToArray();
            var s = new Sim(n[0], false) { Depth = n[1], Cap = n[2], Kills = n[3], Lost = n[4], Time = n[5] };
            // Spielstände aus Version 1 kennen noch keine Perlen, Steine und Lieder.
            if (n.Length > 7) (s.Pearls, s.Stones) = (n[6], n[7]);
            if (lines.Length > 4)
            {
                foreach (var song in lines[3].Split(' ', StringSplitOptions.RemoveEmptyEntries)) s.Songs.Add(Enum.Parse<Song>(song));
                foreach (var song in lines[4].Split(' ', StringSplitOptions.RemoveEmptyEntries)) s.Offer.Add(Enum.Parse<Song>(song));
                s.Tune();
                if (s.Songs.Contains(Song.Blood)) s.Player.Heart.Hp = s.Player.Heart.MaxHp += 10f;
            }
            foreach (var part in lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split(',');
                s.Player.Put(Enum.Parse<Kind>(f[0]), new Vector2I(int.Parse(f[1]), int.Parse(f[2])), f.Length > 3 ? int.Parse(f[3]) : 1);
            }
            s.Player.Flow();
            int i = 0;
            foreach (var k in lines[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(k => k.Split(',')))
                s.Loot.Add(new Loot { Kind = Enum.Parse<Kind>(k[0]), Level = k.Length > 1 ? int.Parse(k[1]) : 1, Pos = Vector2.FromAngle(i++ * 0.7f) * 200f });
            s.Routes = HeartOfTheSea.Foes.Routes(s.Depth + 1, s.Seed, s.Stones);
            if (s.Depth == 0) s.Ground = Terrain.Reef();
            return s;
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException or OverflowException) { return null; }
    }
}
