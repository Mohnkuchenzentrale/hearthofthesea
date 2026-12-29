using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Drei Teile, die sich berühren, verschmelzen zu einer Zelle.</summary>
public sealed record Recipe(Kind Result, Kind A, Kind B, Kind C)
{
    public Kind[] Needs { get; } = { A, B, C };
}

/// <summary>Ein Fund auf einem Körper: dieses Rezept mit genau diesen drei Teilen.</summary>
public sealed record Fusion(Recipe Recipe, Vector2I[] Cells);

public static class Recipes
{
    /// <summary>Jede Waffe hat genau eines, damit jede Bauweise ihr Ziel hat. Dazu Schutz und Umwandler.</summary>
    public static readonly Recipe[] All =
    {
        new(Kind.Whaler, Kind.Harpoon, Kind.Harpoon, Kind.Frost),
        new(Kind.Flame, Kind.Scatter, Kind.Scatter, Kind.Ember),
        new(Kind.Storm, Kind.Eel, Kind.Eel, Kind.Split),
        new(Kind.Blades, Kind.Saw, Kind.Saw, Kind.Fin),
        new(Kind.Hunters, Kind.Mine, Kind.Mine, Kind.Fin),
        new(Kind.Queen, Kind.Krill, Kind.Krill, Kind.Repair),
        new(Kind.Siren, Kind.Song, Kind.Song, Kind.Echo),
        new(Kind.Vampire, Kind.Leech, Kind.Leech, Kind.Shield),
        new(Kind.Kraken, Kind.Claw, Kind.Claw, Kind.Eel),
        new(Kind.Crown, Kind.Spines, Kind.Spines, Kind.Hull),
        new(Kind.Narwhal, Kind.Spur, Kind.Spur, Kind.Jet),
        new(Kind.Comet, Kind.Wake, Kind.Wake, Kind.Ember),
        new(Kind.Bulwark, Kind.Hull, Kind.Hull, Kind.Shield),
        new(Kind.Coral, Kind.Repair, Kind.Hull, Kind.Oyster),
        new(Kind.Steamer, Kind.Ember, Kind.Frost, Kind.Amp),
        new(Kind.Kaleido, Kind.Split, Kind.Prism, Kind.Amp),
    };

    private static readonly Dictionary<(Kind, Kind, Kind), Recipe> ByNeeds = All.ToDictionary(r => Key(r.A, r.B, r.C));

    private static (Kind, Kind, Kind) Key(Kind a, Kind b, Kind c)
    {
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        if (a > b) (a, b) = (b, a);
        return (a, b, c);
    }

    public static bool Fused(Kind k) => k >= Kind.Whaler;
    private static readonly Dictionary<Kind, Recipe> ByResult = All.ToDictionary(r => r.Result);
    public static Recipe For(Kind result) => ByResult[result];

    /// <summary>Alle Verschmelzungen, an denen die Zelle beteiligt ist. <paramref name="at"/> sagt, was wo sitzt.</summary>
    public static IEnumerable<Fusion> Around(Vector2I cell, Func<Vector2I, Kind?> at)
    {
        if (at(cell) is not { } own || own == Kind.Heart || Fused(own)) yield break;
        var near = Body.Sides.Select(s => cell + s).Where(c => at(c) is { } k && k != Kind.Heart && !Fused(k)).ToArray();
        var seen = new HashSet<(Vector2I, Vector2I)>();
        foreach (var a in near)
        {
            // Der dritte Partner berührt entweder die Zelle selbst oder den zweiten.
            foreach (var b in near.Concat(Body.Sides.Select(s => a + s)))
            {
                if (b == a || b == cell || at(b) is not { } third) continue;
                if (!ByNeeds.TryGetValue(Key(own, at(a).Value, third), out var recipe)) continue;
                var pair = (a.X, a.Y).CompareTo((b.X, b.Y)) < 0 ? (a, b) : (b, a);
                if (seen.Add(pair)) yield return new Fusion(recipe, new[] { cell, a, b });
            }
        }
    }

    public static Func<Vector2I, Kind?> On(Body b) => c => b.Parts.TryGetValue(c, out var p) ? p.Kind : null;

    /// <summary>Was am eigenen Körper gerade verschmelzen könnte, jeder Fund einmal.</summary>
    public static List<Fusion> Ready(Body b)
    {
        var found = new List<Fusion>();
        var seen = new HashSet<string>();
        foreach (var c in b.Parts.Keys)
            foreach (var f in Around(c, On(b)))
                if (seen.Add(string.Join(";", f.Cells.OrderBy(x => x.X).ThenBy(x => x.Y)))) found.Add(f);
        return found;
    }

    /// <summary>Würde ein Teil an dieser Stelle etwas zum Verschmelzen bringen?</summary>
    public static bool Completes(Body b, Kind kind, Vector2I cell, Vector2I? from = null) =>
        Around(cell, c => c == cell ? kind : c == from ? null : On(b)(c)).Any();

    /// <summary>Ein Rezept, für das alles da ist, das aber noch nicht beieinandersitzt.</summary>
    public static Recipe Possible(IEnumerable<Kind> stock, Func<Recipe, bool> which = null)
    {
        var count = stock.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        return All.FirstOrDefault(r => (which == null || which(r)) && r.Needs.GroupBy(k => k).All(g => count.GetValueOrDefault(g.Key) >= g.Count()));
    }
}
