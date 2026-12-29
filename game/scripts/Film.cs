using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HeartOfTheSea;

/// <summary>Spielt kurze Szenen zum Vorzeigen, gedacht für den Filmmodus von Godot. Aufruf steht in docs/ENTWICKLUNG.md.</summary>
public partial class Autoplay
{
    /// <summary>Welche Szene gefilmt wird.</summary>
    public string Take = "bauen";
    private Vector2 _hand = new(640, 420);

    private async Task Film()
    {
        Game.Close = Take switch { "bauen" => 1.6f, "leviathan" or "herz" => 1.2f, _ => 1.35f };
        switch (Take)
        {
            case "bauen": await FilmBuild(); break;
            case "ringe": await FilmRings(); break;
            case "gefecht": await FilmFight(Stage(6, 12, Place.Kelp), Plan.Builder, 16f); break;
            case "quallen": await FilmFight(Stage(7, 21, Place.Dusk), Plan.Builder, 16f); break;
            case "raucher": await FilmFight(Stage(8, 33, Place.Vents), Plan.Builder, 16f); break;
            case "leviathan": await FilmFight(Stage(Tuning.Depths, 9, null), Plan.Builder, 42f); break;
            case "herz": await FilmFight(Stage(Tuning.Final, 9, null), Plan.Builder, 40f); break;
        }
        Release();
    }

    /// <summary>Ein gewachsener Körper vor seiner nächsten Tiefe.</summary>
    private Sim Stage(int depth, int seed, Place? place)
    {
        var s = new Sim(seed) { Depth = depth - 1, Cap = 45, Stones = 4, Pearls = 6, Kills = 20 };
        foreach (var (k, q, r, level) in new[]
        {
            (Kind.Amp, 0, -1, 2), (Kind.Split, 1, -1, 2), (Kind.Amp, 1, 0, 1), (Kind.Echo, 0, 1, 1), (Kind.Split, -1, 1, 1), (Kind.Amp, -1, 0, 2),
            (Kind.Whaler, 0, -2, 2), (Kind.Storm, 1, -2, 2), (Kind.Whaler, 2, -2, 1), (Kind.Queen, 2, -1, 1), (Kind.Harpoon, 2, 0, 2), (Kind.Fin, 1, 1, 1),
            (Kind.Jet, 0, 2, 1), (Kind.Fin, -1, 2, 1), (Kind.Hunters, -2, 2, 1), (Kind.Flame, -2, 1, 2), (Kind.Storm, -2, 0, 1), (Kind.Siren, -1, -1, 1),
            (Kind.Bulwark, 0, -3, 1), (Kind.Hull, 3, -2, 1), (Kind.Fin, -3, 2, 1),
        }) s.Player.Put(k, new(q, r), level);
        s.Player.Heart.Hp = s.Player.Heart.MaxHp = 160f;
        // Vor einem Boss etwas zäher, damit der Körper bis zum letzten Abschnitt ansehnlich bleibt.
        if (depth >= Tuning.Depths) foreach (var part in s.Player.Parts.Values) part.Hp = part.MaxHp *= 5f;
        s.Player.Flow();
        s.Routes = Foes.Routes(depth, seed, 4);
        if (place is { } p) s.Routes[0].Place = p;
        Game.Known.UnionWith(Recipes.All.Select(r => r.Result));
        Game.Begin(s);
        return s;
    }

    private async Task FilmFight(Sim s, Plan plan, float seconds)
    {
        s.Dive(0);
        var bot = new Bot(plan, 3);
        // Die Anreise bleibt draußen.
        var first = s.Foes.MinBy(f => f.Group);
        s.Player.Pos = s.Ground.Cave.Inside(first.Pos + (s.Player.Pos - first.Pos).Normalized() * 620f, 110f);
        float end = s.Time + seconds, next = 0f;
        var seen = "";
        while (s.Time < end && s.Phase == Phase.Fight)
        {
            if (s.Time >= next)
            {
                next = s.Time + 0.1f;
                var i = bot.Next(s);
                Steer(i.Move);
                _aim = i.Aim;
                if (i.Dash) await Tap(Key.Space);
            }
            await Glide(Game.ToScreen(_aim), 0.16f);
            var boss = s.Foes.Find(f => f.Boss != Boss.None);
            // Alle Abschnitte sollen in den Film passen.
            if (boss is { Safe: <= 0f } && boss.Stage < Sim.Stages(boss) - 1 && s.Time > end - seconds + (boss.Boss == Boss.Deep ? 11f : 16f) * (boss.Stage + 1)) boss.Heart.Hp = Sim.Floor(boss);
            string now = boss == null ? $"{s.Foes.Count(f => !f.Asleep)} wach" : $"{boss.Stage} {boss.Act}";
            if (now != seen) GD.Print($"FILM {Take} {Engine.GetProcessFrames() / 60f:0.0} s: {seen = now}, Teile {s.Player.Size}, Herz {s.Player.Heart.Hp:0}");
        }
        Release();
        GD.Print($"FILM {Take} {Engine.GetProcessFrames() / 60f:0.0} s: Ende, {s.Phase}");
        await Seconds(2.5f);
    }

    private Vector2 _aim;

    /// <summary>Führt die Maus weich statt sprunghaft.</summary>
    private async Task Glide(Vector2 to, float ease)
    {
        _hand = _hand.Lerp(to, ease);
        await Move(_hand);
    }

    private async Task Reach(System.Func<Vector2> to, float seconds)
    {
        var from = _hand;
        for (float t = 0f; t < 1f; t += 1f / (60f * seconds)) await Move(_hand = from.Lerp(to(), Mathf.SmoothStep(0f, 1f, t)));
        await Move(_hand = to());
    }

    /// <summary>Ruhe nach dem Kampf: drei Teile anbauen, dann mit einem Klick verschmelzen.</summary>
    private async Task FilmBuild()
    {
        var s = new Sim(5) { Depth = 4, Cap = 16, Pearls = 4, Stones = 1, Kills = 12 };
        foreach (var (k, q, r) in new[] { (Kind.Amp, 0, -1), (Kind.Harpoon, 0, -2), (Kind.Fin, -1, 1), (Kind.Fin, 1, 0), (Kind.Hull, -1, 0), (Kind.Hull, 1, -1) }) s.Player.Put(k, new(q, r));
        s.Player.Heart.Hp = s.Player.Heart.MaxHp = 60f;
        s.Player.Flow();
        s.Routes = Foes.Routes(5, 5);
        Game.Known.UnionWith(new[] { Kind.Storm, Kind.Whaler, Kind.Blades, Kind.Hunters, Kind.Crown });
        s.Loot.Clear();
        Game.Begin(s);
        await Move(_hand = new(900, 590));
        await Seconds(2.6f);
        foreach (var (k, x, y) in new[] { (Kind.Split, 170, -75), (Kind.Harpoon, 200, 25), (Kind.Scatter, -170, -60), (Kind.Eel, -190, 40), (Kind.Eel, 150, 105), (Kind.Split, -110, 115) })
            s.Loot.Add(new Loot { Kind = k, Pos = s.Player.Pos + new Vector2(x, y), Life = 999f });
        await Seconds(0.8f);
        GD.Print($"FILM bauen {Engine.GetProcessFrames() / 60f:0.0} s: los");
        foreach (var (k, q, r) in new[] { (Kind.Split, 1, -2), (Kind.Harpoon, 2, -2), (Kind.Scatter, -1, -1) })
        {
            var what = s.Loot.Where(l => l.Kind == k).MaxBy(l => l.Pos.X);
            await Reach(() => Game.ToScreen(what.Pos), 0.45f);
            await Button(_hand, true);
            await Reach(() => At(new(q, r)), 0.6f);
            await Seconds(0.12f);
            await Button(_hand = At(new(q, r)), false);
            await Seconds(0.35f);
        }
        int row = Game.Menu.FindIndex(m => m.what.Result == Kind.Storm);
        GD.Print($"FILM bauen {Engine.GetProcessFrames() / 60f:0.0} s: Rezept in Zeile {row}, treibt {(row >= 0 && Game.Menu[row].adrift)}, Teile {s.Player.Size}");
        await Reach(() => HudLayer.MenuRow(row).GetCenter(), 0.7f);
        await Seconds(0.5f);
        await Click(_hand);
        await Seconds(0.4f);
        await Reach(() => new Vector2(900, 470), 0.8f);
        await Seconds(3f);
    }

    /// <summary>Mit Schub durch die Blasenringe und dann mitten in die erste Gruppe.</summary>
    private async Task FilmRings()
    {
        var s = new Sim(5) { Depth = 2, Cap = 20, Kills = 9 };
        foreach (var (k, q, r) in new[] { (Kind.Amp, 0, -1), (Kind.Narwhal, 0, -2), (Kind.Spur, 1, -2), (Kind.Spur, -1, -1), (Kind.Fin, -1, 0), (Kind.Fin, 1, -1), (Kind.Fin, 1, 0), (Kind.Comet, -1, 1), (Kind.Comet, 0, 1), (Kind.Jet, -1, 2) }) s.Player.Put(k, new(q, r));
        s.Player.Heart.Hp = s.Player.Heart.MaxHp = 90f;
        s.Player.Flow();
        s.Routes = Foes.Routes(3, 5);
        s.Routes[0].Place = Place.Dusk;
        Game.Begin(s);
        s.Dive(0);
        await Seconds(0.6f);
        // Nur die letzte Gruppe wartet, davor ist freie Bahn.
        int last = s.Foes.Max(f => f.Group);
        s.Foes.RemoveAll(f => f.Group != last);
        var foe = s.Foes[0];
        var open = s.Ground.Rings.Where(g => g.Pos.DistanceTo(foe.Pos) < s.Player.Pos.DistanceTo(foe.Pos)).OrderByDescending(g => g.Pos.DistanceTo(foe.Pos)).ToList();
        GD.Print($"FILM ringe {Engine.GetProcessFrames() / 60f:0.0} s: los, {open.Count} Ringe");
        while (open.Count > 0 && foe.Asleep)
        {
            var ring = open[0];
            open.Remove(ring);
            for (float until = s.Time + 5f; s.Time < until && s.Player.Pos.DistanceTo(ring.Pos) > 34f && ring.Wait <= 0f && foe.Asleep;)
            {
                var to = Clear(s, (s.Ground.Cave.Way(s.Player.Pos, ring.Pos).next - s.Player.Pos).Normalized());
                Steer(to);
                if (s.DashReady >= 1f) await Tap(Key.Space);
                await Glide(Game.ToScreen(s.Player.Pos + to * 300f), 0.08f);
            }
        }
        GD.Print($"FILM ringe {Engine.GetProcessFrames() / 60f:0.0} s: Gruppe {(foe.Asleep ? "schläft" : "wach")}");
        float end = s.Time + 9f;
        while (s.Time < end && s.Phase == Phase.Fight && s.Foes.Count > 0)
        {
            var near = s.Foes.MinBy(f => f.Pos.DistanceTo(s.Player.Pos));
            var to = (s.Ground.Cave.Way(s.Player.Pos, near.Pos).next - s.Player.Pos).Normalized();
            // Anlauf nehmen, zustoßen, wieder lösen.
            Steer(Clear(s, s.DashReady >= 0.75f || near.Asleep ? to : to.Rotated(2.2f)));
            if (s.DashReady >= 1f) await Tap(Key.Space);
            await Glide(Game.ToScreen(near.Pos), 0.15f);
        }
        Release();
        await Seconds(1.6f);
        GD.Print($"FILM ringe {Engine.GetProcessFrames() / 60f:0.0} s: Ende, noch {s.Foes.Count}");
    }

    /// <summary>Biegt um Felsen, die nicht brechen.</summary>
    private static Vector2 Clear(Sim s, Vector2 to)
    {
        foreach (var rock in s.Ground.Rocks.Where(k => !k.Brittle))
        {
            var gap = s.Player.Pos - rock.Pos;
            float free = gap.Length() - rock.R - s.Player.Radius;
            if (free < 90f && gap.Dot(to) < 0f) to += gap.Normalized() * (1f - Mathf.Max(0f, free) / 90f) * 1.2f + gap.Orthogonal().Normalized() * (gap.Orthogonal().Dot(to) >= 0f ? 0.8f : -0.8f);
        }
        return to.Normalized();
    }
}
