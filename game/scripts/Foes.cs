using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Baut Gegner aus denselben Teilen, die der Spieler benutzt. Was man sieht, kann man erbeuten.</summary>
public static class Foes
{
    private sealed record Plan(string Name, Style Style, int From, Kind[] Inner, Kind[] Outer);

    private static readonly Plan[] Plans =
    {
        new("Stachler", Style.Orbit, 1, new[] { Kind.Amp, Kind.Hull }, new[] { Kind.Harpoon, Kind.Harpoon, Kind.Hull }),
        new("Beißer", Style.Ram, 1, new[] { Kind.Fin, Kind.Hull }, new[] { Kind.Saw, Kind.Fin, Kind.Hull }),
        new("Krabbe", Style.Creep, 1, new[] { Kind.Hull, Kind.Split }, new[] { Kind.Scatter, Kind.Hull, Kind.Scatter }),
        new("Laicher", Style.Flee, 2, new[] { Kind.Fin, Kind.Amp }, new[] { Kind.Mine, Kind.Fin, Kind.Hull }),
        new("Zitterling", Style.Orbit, 2, new[] { Kind.Split, Kind.Amp }, new[] { Kind.Eel, Kind.Hull, Kind.Eel }),
        new("Glutmaul", Style.Creep, 3, new[] { Kind.Ember, Kind.Hull }, new[] { Kind.Scatter, Kind.Hull, Kind.Scatter }),
        new("Eisauge", Style.Orbit, 3, new[] { Kind.Frost, Kind.Amp }, new[] { Kind.Harpoon, Kind.Shield, Kind.Harpoon }),
        new("Panzer", Style.Creep, 4, new[] { Kind.Shield, Kind.Repair, Kind.Amp }, new[] { Kind.Eel, Kind.Hull, Kind.Hull }),
        new("Rufer", Style.Orbit, 4, new[] { Kind.Echo, Kind.Amp }, new[] { Kind.Eel, Kind.Song, Kind.Hull }),
        new("Krillwolke", Style.Flee, 2, new[] { Kind.Amp, Kind.Fin }, new[] { Kind.Krill, Kind.Hull, Kind.Krill }),
        new("Neunauge", Style.Ram, 3, new[] { Kind.Fin, Kind.Amp }, new[] { Kind.Leech, Kind.Hull, Kind.Leech }),
        new("Seeigel", Style.Creep, 3, new[] { Kind.Hull, Kind.Amp }, new[] { Kind.Spines, Kind.Mine, Kind.Spines }),
        new("Ätzling", Style.Creep, 4, new[] { Kind.Acid, Kind.Split }, new[] { Kind.Scatter, Kind.Hull, Kind.Krill }),
        new("Sänger", Style.Orbit, 3, new[] { Kind.Amp, Kind.Echo }, new[] { Kind.Song, Kind.Krill, Kind.Song }),
        new("Räuber", Style.Orbit, 4, new[] { Kind.Fin, Kind.Amp }, new[] { Kind.Claw, Kind.Eel, Kind.Claw }),
        new("Hackmaul", Style.Ram, 4, new[] { Kind.Fin, Kind.Ember }, new[] { Kind.Saw, Kind.Hull, Kind.Saw }),
        new("Lauerer", Style.Orbit, 6, new[] { Kind.Surge, Kind.Prism }, new[] { Kind.Harpoon, Kind.Hull, Kind.Harpoon }),
        new("Rammbock", Style.Ram, 2, new[] { Kind.Jet, Kind.Hull }, new[] { Kind.Spur, Kind.Hull, Kind.Spur }),
        new("Nesselschleppe", Style.Orbit, 3, new[] { Kind.Fin, Kind.Amp }, new[] { Kind.Wake, Kind.Fin, Kind.Wake }),
        new("Tintling", Style.Flee, 4, new[] { Kind.Ink, Kind.Jet }, new[] { Kind.Harpoon, Kind.Line, Kind.Krill }),
        new("Perlhüter", Style.Ram, 3, new[] { Kind.Oyster, Kind.Shield }, new[] { Kind.Leech, Kind.Hull, Kind.Spines }),
    };

    private static readonly Kind[] Rare = { Kind.Amp, Kind.Split, Kind.Echo, Kind.Ember, Kind.Frost, Kind.Shield, Kind.Repair, Kind.Acid, Kind.Surge, Kind.Prism, Kind.Oyster, Kind.Jet, Kind.Ink, Kind.Line };
    private static readonly Kind[] Common = { Kind.Harpoon, Kind.Scatter, Kind.Eel, Kind.Saw, Kind.Mine, Kind.Hull, Kind.Fin, Kind.Krill, Kind.Song, Kind.Leech, Kind.Claw, Kind.Spines, Kind.Spur, Kind.Wake };

    public static Kind Find(Random rng) => rng.Next(100) < 60 ? Rare[rng.Next(Rare.Length)] : Common[rng.Next(Common.Length)];

    /// <summary>Wächst spiegelgleich vom Herzen nach außen: innen, was den Puls verändert, außen, was ihn nutzt.</summary>
    private static Body Grow(Plan plan, int size, int depth, Random rng)
    {
        var b = new Body(Tuning.FoeHeartHp + depth * Tuning.FoeHeartPerDepth + Tuning.FoeHeartLate * Late(depth))
        {
            Name = plan.Name, Style = plan.Style, Foe = true, BeatLength = Tuning.FoeBeat * (0.9f + (float)rng.NextDouble() * 0.2f),
            Turn = rng.Next(2) == 0 ? 1f : -1f, Force = Tuning.FoeDamage + Tuning.FoeDamagePerDepth * depth + Tuning.FoeDamageLate * Late(depth),
        };
        // Ganz kleine Gegner bestehen nur aus dem, was wehtut.
        int inner = size < 4 ? 0 : size / 3, i = 0, o = 0;
        while (b.Size < size)
        {
            var spot = b.Free().OrderBy(c => Body.Offset(c).Length() + (float)rng.NextDouble() * 24f).First();
            var twin = new Vector2I(-spot.X - spot.Y, spot.Y);
            var kind = b.Size < inner ? plan.Inner[i++ % plan.Inner.Length] : plan.Outer[o++ % plan.Outer.Length];
            b.Put(kind, spot);
            if (twin != spot && b.Size < size && !b.Parts.ContainsKey(twin) && b.Touches(twin)) b.Put(kind, twin);
        }
        // Ab Tiefe 4 tragen manche schon verschmolzene Zellen. So kann man sich Rezepte abschauen.
        if (depth >= 4 && size >= 6 && rng.Next(100) < 22 + depth * 3)
        {
            var spots = b.Parts.Values.Where(p => Recipes.All.Any(r => r.A == p.Kind && Parts.Of(p.Kind).Weapon && p.Kind != Kind.Heart)).ToArray();
            if (spots.Length > 0)
            {
                var spot = spots[rng.Next(spots.Length)];
                b.Put(Recipes.All.First(r => r.A == spot.Kind).Result, spot.At);
            }
        }
        // Tiefer unten sind manche Teile schon veredelt. Auch die kann man erbeuten.
        foreach (var p in b.Parts.Values)
        {
            if (p.Kind == Kind.Heart) continue;
            if (depth >= 4 && rng.Next(100) < 3 + depth) { p.Level = 2; p.MaxHp *= 1f + Tuning.LevelHp; }
            p.Hp = p.MaxHp = p.MaxHp * (Tuning.FoeTough + Tuning.FoeToughPerDepth * depth + Tuning.FoeToughLate * Late(depth));
        }
        b.Flow();
        return b;
    }

    public static Body Make(int plan, int size, int depth, Random rng) => Grow(Plans[plan], size, depth, rng);

    private static float Late(int depth) => Math.Max(0, depth - 4) * Math.Max(0, depth - 4);

    private static Body Big(Boss boss, Plan plan, int size, float heart, float tough, float beat, int depth, Random rng, float force = 1f)
    {
        var b = Grow(plan, size, depth, rng);
        (b.Boss, b.Heart.Hp, b.Heart.MaxHp, b.BeatLength) = (boss, heart, heart, beat);
        b.Force *= force;
        foreach (var p in b.Parts.Values) if (p.Kind != Kind.Heart) p.Hp = p.MaxHp *= tough;
        return b;
    }

    private static readonly Plan Young = new("Larve", Style.Ram, 5, new[] { Kind.Fin }, new[] { Kind.Krill, Kind.Hull, Kind.Fin });

    /// <summary>Was aus den Eiern der Brutmutter schlüpft.</summary>
    public static Body Larva(int depth, Random rng)
    {
        var b = Grow(Young, 3, depth, rng);
        // Sie lenken ab und zerplatzen schnell. Gefährlich werden sie erst, wenn man sie zur Mutter lässt.
        (b.Brood, b.Force, b.Heart.Hp, b.Heart.MaxHp) = (true, b.Force * 0.45f, b.Heart.MaxHp * 0.5f, b.Heart.MaxHp * 0.5f);
        foreach (var p in b.Parts.Values) if (p.Kind != Kind.Heart) p.Hp = p.MaxHp *= 0.6f;
        return b;
    }

    private static Body Mother(int depth, Random rng) => Big(Boss.Mother, new Plan("Brutmutter", Style.Creep, 5,
        new[] { Kind.Amp, Kind.Split, Kind.Hull, Kind.Repair },
        new[] { Kind.Krill, Kind.Hull, Kind.Hull, Kind.Song, Kind.Hull, Kind.Hull }), 24 + Math.Max(0, depth - 5) * 2, 130f + depth * 4f, 1.7f, 1.6f, depth, rng, 0.75f);

    private static Body Leviathan(int depth, Random rng) => Big(Boss.Leviathan, new Plan("Leviathan", Style.Creep, 10,
        new[] { Kind.Amp, Kind.Split, Kind.Repair, Kind.Echo, Kind.Shield, Kind.Hull },
        new[] { Kind.Harpoon, Kind.Hull, Kind.Eel, Kind.Hull, Kind.Scatter, Kind.Spines, Kind.Mine }), 44 + Math.Max(0, depth - 10) * 2, 1500f, 3.2f, 1.6f, depth, rng);

    /// <summary>Jeder geweckte Klangstein nimmt ihm etwas von seiner Kraft.</summary>
    private static Body DeepHeart(int depth, int stones, Random rng) => Big(Boss.Deep, new Plan("Herz der Tiefe", Style.Creep, 11,
        new[] { Kind.Amp, Kind.Prism, Kind.Acid, Kind.Frost, Kind.Split, Kind.Repair, Kind.Shield },
        new[] { Kind.Harpoon, Kind.Song, Kind.Hull, Kind.Krill, Kind.Leech, Kind.Hull, Kind.Eel, Kind.Claw }), 58, 3000f * Armor(stones), 4.4f * Armor(stones), 1.15f, depth, rng, 0.8f);

    public static float Armor(int stones) => 1.6f - 0.15f * Math.Min(stones, Tuning.StonesNeeded);

    /// <summary>Erscheint, sobald man einen Klangstein weckt.</summary>
    public static Body Guard(int depth, Random rng)
    {
        var open = Enumerable.Range(0, Plans.Length).Where(i => Plans[i].From <= depth + 2 && Plans[i].From >= Math.Min(3, depth)).ToList();
        var b = Grow(Plans[open[rng.Next(open.Count)]], 6 + depth * 2, depth, rng);
        (b.Name, b.Guard) = ($"Wächter ({b.Name})", true);
        return b;
    }

    /// <summary>Die Wege, zwischen denen man vor jeder Tiefe wählt.</summary>
    public static List<Route> Routes(int depth, int seed, int stones = 0)
    {
        var rng = new Random(seed * 131 + depth * 7919);
        var routes = new List<Route>();
        if (depth % Tuning.Depths == 0 || depth == Tuning.MidBoss)
        {
            bool mid = depth == Tuning.MidBoss;
            var boss = new Route { Halls = 1, Name = mid ? "Die Brutmutter" : "Der Leviathan", Cap = 4, Boss = true, Place = mid ? Place.Dusk : Place.Vents };
            boss.Foes.Add(mid ? Mother(depth, rng) : Leviathan(depth, rng));
            routes.Add(boss);
            return routes;
        }
        if (depth == Tuning.Final)
        {
            var end = new Route { Halls = 1, Name = "Das Herz der Tiefe", Cap = 6, Boss = true, Place = Place.Abyss };
            end.Foes.Add(DeepHeart(depth, stones, rng));
            routes.Add(end);
            return routes;
        }
        // Neuere Gegner kommen eher dran, damit jede Tiefe etwas Neues zeigt.
        var open = Enumerable.Range(0, Plans.Length).Where(i => Plans[i].From <= depth).OrderBy(i => rng.NextDouble() + (depth - Plans[i].From) * 0.06).ToList();
        var places = Enum.GetValues<Place>().Where(p => Terrain.Info[p].From <= depth).OrderBy(p => rng.NextDouble() + (depth - Terrain.Info[p].From) * 0.08).ToList();
        int withStone = depth < 2 ? -1 : rng.Next(2);
        for (int k = 0; k < 2; k++)
        {
            bool many = (k + depth) % 2 == 0;
            int main = open[k % open.Count], halls = depth < 3 ? 2 : depth < 8 ? 3 : 4;
            float budget = (3 + depth * 4 + depth * depth / 3) * (0.8f + 0.22f * halls);
            var route = new Route { Cap = 3, Place = places[k % places.Count], Stone = k == withStone, Halls = halls };
            // Entweder ein Schwarm kleiner Gegner oder wenige große. In jeder Kammer wartet eine Gruppe, die letzte ist die stärkste.
            int count = many ? Math.Min(9, halls + 1 + depth / 2) : halls;
            for (int i = 0; i < count; i++)
            {
                int plan = (many ? i % 3 < 2 : i % 2 == 0) ? main : open[(k + 2) % open.Count];
                float share = many ? 1f / count : 2f * (i + 2) / (halls * (halls + 3));
                var foe = Grow(Plans[plan], Math.Max(1, (int)(budget * share)), depth, rng);
                foe.Group = many ? i * halls / count : i;
                route.Foes.Add(foe);
            }
            route.Name = many ? $"Schwarm: {Plans[main].Name}" : $"Jagdrevier: {Plans[main].Name}";
            routes.Add(route);
        }
        if (depth % 3 == 0)
        {
            var wreck = new Route { Name = "Stilles Wrack", Halls = 2, Cap = 1, Place = Place.Wrecks };
            for (int i = 0; i < 5; i++) wreck.Finds.Add(Find(rng));
            routes.Add(wreck);
        }
        return routes;
    }
}

public sealed class Route
{
    public string Name;
    /// <summary>So viel mehr Teile trägt das Herz danach.</summary>
    public int Cap;
    public Place Place;
    public bool Stone, Boss;
    /// <summary>So viele Kammern mit Gegnern liegen auf dem Weg.</summary>
    public int Halls;
    public readonly List<Body> Foes = new();
    public readonly List<Kind> Finds = new();
}
