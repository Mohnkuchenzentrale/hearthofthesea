using System;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Ab Harpoon baut und spielt der Testspieler auf eine Waffe hin.</summary>
public enum Plan { Builder, Careless, GunsOnly, HullOnly, Nothing, Harpoon, Scatter, Eel, Saw, Mine, Krill, Song, Leech, Claw, Spines, Spur, Wake }

/// <summary>Testspieler. Sie prüfen, ob der Durchgang schaffbar ist und ob ein einzelner Trick alles löst.</summary>
public sealed class Bot
{
    private readonly Plan _plan;
    private readonly Random _rng;
    private float _turn = 1f, _turnIn, _checkIn, _backTill, _hurt, _hurtAt;
    private int _tries;
    private Vector2 _was;

    /// <summary>Die Waffe, auf die gebaut wird, sonst nichts.</summary>
    private readonly Kind? _main;

    public Bot(Plan plan, int seed)
    {
        (_plan, _rng) = (plan, new Random(seed));
        if (plan >= Plan.Harpoon) _main = Enum.Parse<Kind>(plan.ToString());
    }

    /// <summary>Abstand, aus dem eine Waffe am besten wirkt.</summary>
    private static float Reach(Kind k) => k switch
    {
        Kind.Saw => 12f, Kind.Spur => 10f, Kind.Wake => 30f, Kind.Spines => 0f, Kind.Song => 45f, Kind.Scatter => 60f, Kind.Leech => 70f, Kind.Mine => 80f, Kind.Claw => 110f, Kind.Eel => 130f, Kind.Krill => 260f, _ => 190f,
    };

    /// <summary>
    /// Lässt beim Start im Hintergrund kurz spielen. .NET übersetzt Code erst beim ersten Aufruf,
    /// ohne das hakt das Bild, wenn im Kampf eine Waffe oder ein Gegner zum ersten Mal vorkommt.
    /// </summary>
    public static void Warm()
    {
        void Play()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; clock.ElapsedMilliseconds < 1500; i++)
            {
                var s = new Sim(i);
                var bot = new Bot(Plan.Harpoon + i % 12, i);
                while (s.Phase != Phase.Dead && s.Depth < Tuning.Final && clock.ElapsedMilliseconds < 1500)
                {
                    if (s.Phase == Phase.Calm)
                    {
                        for (int k = 0; k < 30; k++) if (bot.Melt(s) is not { } melt || !s.Fuse(melt)) if (!bot.Build(s)) break;
                        // Mit etwas Geschenk kommt auch das vor, was erst tief unten wartet.
                        foreach (var p in s.Player.Parts.Values) p.Hp = p.MaxHp = 60f;
                        s.Dive(bot.Choose(s));
                    }
                    s.Step(1f / 60f, bot.Next(s));
                    s.Events.Clear();
                }
            }
        }
        var task = new System.Threading.Thread(() => { try { Play(); } catch (Exception e) { GD.PushError($"Aufwärmen: {e}"); } }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
        task.Start();
    }

    public Input Next(Sim s)
    {
        var input = new Input();
        var me = s.Player;
        var foe = s.Foes.Where(f => !f.Asleep).MinBy(f => f.Pos.DistanceTo(me.Pos) - f.Radius);
        if (foe == null && s.Phase == Phase.Fight && s.Foes.Where(f => f.Asleep).OrderBy(f => f.Group).ThenBy(f => f.Pos.DistanceTo(me.Pos)).FirstOrDefault() is { } next)
        {
            input.Move = Toward(s, next.Pos);
            input.Aim = next.Pos;
            input.Dash = Stuck(s);
            return input;
        }
        // Trifft lange nichts, wird es Zeit, näher heranzugehen.
        float sum = s.Foes.Sum(f => f.Parts.Values.Sum(p => p.Hp));
        if (foe == null || sum < _hurt - 0.5f || sum > _hurt + 5f) (_hurt, _hurtAt) = (sum, s.Time);
        if (foe != null && (s.Time > _hurtAt + 12f || !s.Ground.Cave.Clear(me.Pos, foe.Pos, 12f)))
        {
            // Der Gegner steckt hinter Fels: entgegenschwimmen, bis er zu sehen ist.
            input.Move = Toward(s, foe.Pos);
            input.Aim = foe.Pos;
            input.Dash = Stuck(s);
            return input;
        }
        if (foe == null) { input.Move = Roam(s); input.Dash = input.Move != Vector2.Zero; return input; }
        input.Aim = foe.Pos + foe.Vel * (foe.Pos.DistanceTo(me.Pos) / Tuning.BoltSpeed) * 0.8f;
        if (s.Time > _turnIn) { _turnIn = s.Time + 1.5f + (float)_rng.NextDouble() * 2f; _turn = -_turn; }
        var to = foe.Pos - me.Pos;
        if (foe.Boss != Boss.None && foe.Act is Act.Aim or Act.Charge)
        {
            // Quer aus der Bahn, im letzten Moment mit Schub.
            var lane = foe.Act == Act.Charge ? foe.Way : (foe.Mark - foe.Pos).Normalized();
            float off = (me.Pos - foe.Pos).Dot(lane.Orthogonal());
            input.Move = (lane.Orthogonal() * (off >= 0f ? 1f : -1f) + Avoid(s) * 0.5f).LimitLength(1f);
            input.Dash = (foe.Act == Act.Charge || foe.ActIn < 0.2f) && Math.Abs(off) < foe.Radius + me.Radius && to.Length() < 700f;
            return input;
        }
        float gap = to.Length() - foe.Radius - me.Radius;
        // Der Abstand richtet sich nach den Waffen, die gerade dran sind.
        var guns = me.Parts.Values.Where(p => p.Kind != Kind.Heart && Parts.Of(p.Kind).Weapon).ToArray();
        float want = guns.Length == 0 ? 190f : guns.Sum(p => Reach(Root(p.Kind)) * p.In.Power) / guns.Sum(p => p.In.Power);
        if (_main is { } main && guns.Count(p => Root(p.Kind) == main) * 2 >= guns.Length) want = Reach(main);
        bool close = want < 100f;
        var dir = to.Normalized();
        // Stoßzähne leben vom Anlauf: zustoßen, wenn der Schub bereit ist, sonst Abstand halten.
        bool armed = _main is { } mine && guns.Any(p => Root(p.Kind) == mine);
        if (_main == Kind.Spur && armed)
        {
            if (s.DashReady >= 1f && gap < 230f) { input.Move = dir; input.Dash = true; return input; }
            want = s.DashReady >= 0.6f ? 90f : 170f;
        }
        var move = dir * Mathf.Clamp((gap - want) / 60f, -1f, 1f) + dir.Orthogonal() * _turn * (_main == Kind.Wake && armed ? 1.5f : 0.7f);
        if (_plan != Plan.Careless)
            foreach (var b in s.Shots.Where(b => b.Foe && b.Pos.DistanceTo(me.Pos) < me.Radius + 130f))
            {
                var side = b.Vel.Normalized().Orthogonal();
                move += side * ((me.Pos - b.Pos).Dot(side) >= 0f ? 0.5f : -0.5f);
            }
        foreach (var e in s.Eggs.Where(e => e.Foe && e.Pos.DistanceTo(me.Pos) < me.Radius + 80f)) move += (me.Pos - e.Pos).Normalized();
        foreach (var v in s.Ground.Vents.Where(v => v.Warns && v.Pos.DistanceTo(me.Pos) < me.Radius + Tuning.VentRadius)) move += (me.Pos - v.Pos).Normalized() * 1.5f;
        foreach (var j in s.Ground.Jellies.Where(j => j.Pos.DistanceTo(me.Pos) < me.Radius + 40f)) move += (me.Pos - j.Pos).Normalized();
        move += Avoid(s);
        float room = s.Ground.Cave.Room(me.Pos) - Math.Min(me.Radius, 125f);
        if (room < 45f) move += s.Ground.Cave.Push(me.Pos, Math.Min(me.Radius, 125f) + 45f).Normalized() * 1.3f;
        input.Move = move.LimitLength(1f);
        // Wer am Felsen klebt, bricht mit dem Schub durch.
        input.Dash = Stuck(s) || _main == Kind.Wake && armed && s.DashReady >= 1f && gap < 300f && foe.Boss == Boss.None || gap < 30f && !close || s.Shots.Count(b => b.Foe && b.Pos.DistanceTo(me.Pos) < me.Radius + 40f) > 3;
        return input;
    }

    private bool Stuck(Sim s)
    {
        if (s.Time <= _checkIn) return false;
        bool stuck = _was.DistanceTo(s.Player.Pos) < 25f;
        (_was, _checkIn) = (s.Player.Pos, s.Time + 1.5f);
        if (stuck) { _tries++; if (_tries % 2 == 0) (_backTill, _turn) = (s.Time + 0.8f, -_turn); }
        else _tries = 0;
        return stuck;
    }

    /// <summary>Durch die Gänge zum Ziel. Brüchigen Fels räumt der Schub weg.</summary>
    private Vector2 Toward(Sim s, Vector2 goal)
    {
        var way = (s.Ground.Cave.Way(s.Player.Pos, goal).next - s.Player.Pos).Normalized();
        // Verkeilt: kurz von der Wand weg und seitlich vorbei.
        return s.Time < _backTill ? (s.Ground.Cave.Push(s.Player.Pos, 400f).Normalized() + way.Orthogonal() * _turn).Normalized() : way;
    }


    private static Vector2 Avoid(Sim s)
    {
        var away = Vector2.Zero;
        foreach (var r in s.Ground.Rocks.Where(r => !r.Opens && !r.Brittle && r.Pos.DistanceTo(s.Player.Pos) < r.R + s.Player.Radius + 25f))
        {
            var gap = (s.Player.Pos - r.Pos).Normalized();
            away += gap * 0.8f + gap.Orthogonal() * 0.7f;
        }
        return away;
    }

    /// <summary>Nach dem Kampf: Muscheln einsammeln, dann den Klangstein wecken.</summary>
    public Vector2? Goal(Sim s)
    {
        if (_plan is Plan.Nothing || s.Depth == 0) return null;
        if (s.Ground.Rocks.Where(r => r.Opens && r.Pos.DistanceTo(s.Player.Pos) < 1600f).MinBy(r => r.Pos.DistanceTo(s.Player.Pos)) is { } shell) return shell.Pos;
        return s.Ground.Stone is { Awake: false } stone ? stone.Pos : null;
    }

    private Vector2 Roam(Sim s) => Goal(s) is { } g && g.DistanceTo(s.Player.Pos) > 20f ? Toward(s, g) : Vector2.Zero;

    /// <summary>Welches Teil am meisten von Perlen hat.</summary>
    public Vector2I? Polish(Sim s)
    {
        if (_plan is Plan.Nothing or Plan.HullOnly or Plan.GunsOnly) return null;
        float best = 0f;
        Vector2I? at = null;
        foreach (var p in s.Player.Parts.Values)
        {
            int cost = Parts.Cost(p.Kind, p.Level);
            if (cost == 0 || cost > s.Pearls) continue;
            p.Level++;
            s.Player.Flow();
            float w = Worth(s.Player) / cost;
            p.Level--;
            if (w > best) (best, at) = (w, p.At);
        }
        s.Player.Flow();
        return at;
    }

    /// <summary>Schätzt, wie gut ein Körper ist.</summary>
    private float Worth(Body b)
    {
        float fire = 0f, hold = 0f;
        foreach (var p in b.Parts.Values)
        {
            var u = p.In;
            float many = u.Split > 0 ? (1 + u.Split) * Tuning.SplitShare : 1f;
            float gain = u.Power * many * (u.Echo ? 1.9f : 1f) * (u.Hot ? 1.3f : 1f) * (u.Cold ? 1.15f : 1f) * (u.Acid ? 1.3f : 1f) / u.Every * (1f + (p.Level - 1) * Tuning.LevelPower);
            float like = _main == null || p.Kind == Kind.Heart ? 1f : Root(p.Kind) == _main ? 2f : 0.35f;
            fire += like * p.Kind switch { Kind.Heart => 1f, Kind.Harpoon => gain, Kind.Scatter => gain * 1.2f, Kind.Eel => gain * 0.9f, Kind.Saw => gain * 0.6f, Kind.Mine => gain * 0.6f, Kind.Krill => gain * 0.9f, Kind.Song => gain * 0.4f, Kind.Leech => gain * 0.8f, Kind.Claw => gain * 0.5f, Kind.Spines => gain * 0.5f, Kind.Spur => gain * 0.8f, Kind.Wake => gain * 0.7f, Kind.Narwhal => gain * 2.4f, Kind.Comet => gain * 2.2f,
                Kind.Whaler => gain * 2.4f, Kind.Flame => gain * 2.6f, Kind.Storm => gain * 2.6f, Kind.Blades => gain * 2f, Kind.Hunters => gain * 2f, Kind.Queen => gain * 2.2f,
                Kind.Siren => gain * 2f, Kind.Vampire => gain * 2.6f, Kind.Kraken => gain * 2.4f, Kind.Crown => gain * 2.2f, _ => 0f };
            hold += p.MaxHp + (p.Kind == Kind.Bulwark ? 25f : p.Kind == Kind.Coral ? 25f : p.Kind is Kind.Siren or Kind.Vampire ? 15f : p.Kind == Kind.Shield ? 6f : p.Kind is Kind.Repair or Kind.Song or Kind.Leech ? 6f : p.Kind == Kind.Spines ? 4f : p.Kind == Kind.Fin && b.Fins < 4 ? 5f : p.Kind is Kind.Ink or Kind.Line ? 5f : p.Kind == Kind.Jet ? _main is Kind.Spur or Kind.Wake ? 14f : 5f : 0f);
        }
        // Wer nah heran muss, braucht mehr Haut.
        return Mathf.Log(1f + fire) * 2f + Mathf.Log(10f + hold) * (_main is { } m && Reach(m) < 100f ? 1.6f : 1f);
    }

    /// <summary>Die Waffe, aus der eine Zelle entstanden ist.</summary>
    public static Kind Root(Kind k) => Recipes.Fused(k) ? Recipes.For(k).A : k;

    /// <summary>Lohnt sich eine Verschmelzung? Zwei freie Plätze zählen mit.</summary>
    public Vector2I? Melt(Sim s)
    {
        if (_plan is Plan.Nothing or Plan.HullOnly or Plan.GunsOnly) return null;
        float best = Worth(s.Player) - 0.12f;
        Vector2I? at = null;
        foreach (var cell in s.Player.Parts.Keys.ToArray())
        {
            if (Recipes.Around(cell, Recipes.On(s.Player)).FirstOrDefault() is not { } f) continue;
            var trial = s.Player.Copy();
            trial.Fuse(f);
            trial.Gather();
            float w = Worth(trial);
            if (w > best) (best, at) = (w, cell);
        }
        return at;
    }

    /// <summary>Ein Handgriff in der Ruhe. Falsch, wenn nichts mehr zu tun ist.</summary>
    public bool Build(Sim s) => Wish(s) is { } w && s.Attach(w.what, w.at);

    /// <summary>Welches Teil als nächstes wohin soll.</summary>
    public (Loot what, Vector2I at)? Wish(Sim s)
    {
        if (_plan == Plan.Nothing || s.Loot.Count == 0) return null;
        bool full = s.Player.Size >= s.Cap;
        if (_plan is Plan.GunsOnly or Plan.HullOnly)
        {
            var pick = s.Loot.Find(l => _plan == Plan.HullOnly ? l.Kind == Kind.Hull : l.Kind is Kind.Harpoon or Kind.Scatter or Kind.Eel);
            return pick == null || full ? null : (pick, s.Player.Free().MinBy(c => Body.Offset(c).Length()));
        }
        float now = Worth(s.Player), best = now + 0.01f;
        (Loot l, Vector2I at) choice = default;
        foreach (var l in s.Loot.GroupBy(l => l.Kind).Select(g => g.First()))
            foreach (var at in full ? s.Player.Parts.Keys.Where(k => k != Vector2I.Zero).ToArray() : s.Player.Free().ToArray())
            {
                var trial = s.Player.Copy();
                trial.Put(l.Kind, at, l.Level);
                trial.Flow();
                // Umwandler lohnen sich erst mit dem, was später dahinter kommt.
                // Wer ein Rezept vollmacht, bekommt danach zwei Plätze zurück.
                float w = Worth(trial) + (Recipes.Completes(s.Player, l.Kind, at) ? 0.2f : 0f) + (!full && Parts.Of(l.Kind).Mod && trial.Parts[at].Step <= 2 ? 0.25f : 0f);
                if (w > best) (best, choice) = (w, (l, at));
            }
        return choice.l == null ? null : choice;
    }

    /// <summary>Wer auf eine Waffe baut, taucht dorthin, wo sie zu holen ist.</summary>
    public int Choose(Sim s) => _main is { } main
        ? Enumerable.Range(0, s.Routes.Count).MaxBy(i => s.Routes[i].Foes.Sum(f => f.Parts.Values.Count(p => Root(p.Kind) == main)) + s.Routes[i].Finds.Count(k => k == main) + (float)_rng.NextDouble())
        : _rng.Next(s.Routes.Count);
}
