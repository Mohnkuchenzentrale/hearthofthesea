using System;
using System.Collections.Generic;
using Godot;

namespace HeartOfTheSea;

public enum Kind { Heart, Hull, Harpoon, Scatter, Eel, Saw, Mine, Shield, Repair, Fin, Amp, Ember, Frost, Split, Echo, Krill, Song, Leech, Claw, Spines, Acid, Surge, Prism, Oyster,
    // Bewegungsteile: Sie antworten auf den Schub und auf Tempo
    Jet, Spur, Wake, Ink, Line,
    // Ab hier verschmolzene Zellen, siehe Recipes
    Whaler, Flame, Storm, Blades, Hunters, Queen, Siren, Vampire, Kraken, Crown, Bulwark, Coral, Steamer, Kaleido, Narwhal, Comet }

/// <summary>Was der Puls auf dem Weg nach außen eingesammelt hat.</summary>
public readonly record struct Pulse(float Power, int Split = 0, bool Hot = false, bool Cold = false, bool Echo = false, bool Acid = false, int Every = 1)
{
    private int Kinds => (Split > 0 ? 1 : 0) + (Hot ? 1 : 0) + (Cold ? 1 : 0) + (Echo ? 1 : 0) + (Acid ? 1 : 0) + (Every > 1 ? 1 : 0);

    /// <summary>So geht der Puls hinter diesem Teil weiter.</summary>
    public Pulse After(Kind k, int level = 1) => k switch
    {
        Kind.Amp => this with { Power = Power + level },
        Kind.Split => this with { Split = Split + level },
        Kind.Ember => this with { Hot = true, Power = Power + (level - 1) * 0.5f },
        Kind.Frost => this with { Cold = true, Power = Power + (level - 1) * 0.5f },
        Kind.Echo => this with { Echo = true, Power = Power + (level - 1) * 0.5f },
        Kind.Acid => this with { Acid = true, Power = Power + (level - 1) * 0.5f },
        Kind.Prism => this with { Power = Power + Kinds * (0.5f + level * 0.5f) },
        Kind.Surge when Every == 1 => this with { Power = Power * (Tuning.SurgeGain + (level - 1) * 0.7f), Every = Tuning.SurgeBeats },
        Kind.Surge => this with { Power = Power + level },
        Kind.Steamer => this with { Hot = true, Cold = true, Power = Power + level + 0.5f },
        Kind.Kaleido => (this with { Split = Split + 1 }) is var s ? s with { Power = s.Power + s.Kinds + level * 0.5f } : this,
        _ => this,
    };

    /// <summary>Treffen sich zwei Wege gleichzeitig, bleibt von beiden das Beste.</summary>
    public Pulse Join(Pulse o) => new(Mathf.Max(Power, o.Power), Mathf.Max(Split, o.Split), Hot || o.Hot, Cold || o.Cold, Echo || o.Echo, Acid || o.Acid, Math.Max(Every, o.Every));

    public string Describe()
    {
        var words = new List<string> { $"Stärke {Power:0.#}" };
        if (Split > 0) words.Add($"{Split + 1}-fach");
        if (Hot) words.Add("Glut");
        if (Cold) words.Add("Frost");
        if (Echo) words.Add("Echo");
        if (Acid) words.Add("Säure");
        if (Every > 1) words.Add($"nur jeder {Every}. Schlag");
        return string.Join(", ", words);
    }
}

public sealed record Info(string Name, string Text, float Hp, float Mass, Color Color, bool Weapon = false, bool Mod = false);

public static class Parts
{
    public static readonly Dictionary<Kind, Info> All = new()
    {
        [Kind.Heart] = new("Herz", "Schlägt. Fällt es, ist alles vorbei.", 0, 1, new Color(1f, 0.42f, 0.4f), true),
        [Kind.Hull] = new("Rumpf", "Hält viel aus und leitet den Puls weiter.", 8, 1.2f, new Color(0.62f, 0.7f, 0.76f)),
        [Kind.Harpoon] = new("Harpune", "Schießt bei jedem Puls zum Mauszeiger.", 3, 1, new Color(1f, 0.8f, 0.42f), true),
        [Kind.Scatter] = new("Streuer", "Viele Splitter, aber nur auf kurze Strecke.", 4, 1, new Color(1f, 0.6f, 0.35f), true),
        [Kind.Eel] = new("Zitteraal", "Schickt von selbst einen Blitz zum nächsten Gegner.", 3, 1, new Color(0.72f, 0.62f, 1f), true),
        [Kind.Saw] = new("Säge", "Zerreißt alles, was ihr nahekommt.", 8, 1.2f, new Color(0.95f, 0.45f, 0.55f), true),
        [Kind.Mine] = new("Laich", "Legt bei jedem Puls eine Mine ab.", 3, 1, new Color(0.7f, 0.95f, 0.45f), true),
        [Kind.Shield] = new("Blase", "Schützt sich und ihre Nachbarn vor dem nächsten Treffer.", 4, 1, new Color(0.45f, 0.85f, 1f)),
        [Kind.Repair] = new("Putzerfisch", "Heilt seine Nachbarn bei jedem Puls.", 3, 0.8f, new Color(0.5f, 1f, 0.72f)),
        [Kind.Fin] = new("Flosse", "Macht dich schneller.", 3, 0.4f, new Color(0.4f, 0.72f, 0.95f)),
        [Kind.Amp] = new("Verstärker", "Macht den Puls für alle Teile dahinter stärker.", 3, 1, new Color(1f, 0.95f, 0.6f), false, true),
        [Kind.Ember] = new("Glut", "Die Teile dahinter setzen Gegner in Brand.", 3, 1, new Color(1f, 0.45f, 0.2f), false, true),
        [Kind.Frost] = new("Frost", "Die Teile dahinter bremsen Gegner und deren Herzschlag.", 3, 1, new Color(0.6f, 0.92f, 1f), false, true),
        [Kind.Split] = new("Spalter", "Die Teile dahinter feuern mehrfach.", 3, 1, new Color(0.55f, 0.95f, 0.55f), false, true),
        [Kind.Echo] = new("Echo", "Die Teile dahinter schlagen gleich noch einmal.", 3, 1, new Color(0.95f, 0.75f, 1f), false, true),
        [Kind.Krill] = new("Krillnest", "Schickt hungrigen Krill, der seine Beute selbst findet.", 3, 1, new Color(1f, 0.62f, 0.62f), true),
        [Kind.Song] = new("Walgesang", "Drängt Gegner weg und löscht ihre Geschosse.", 4, 1.2f, new Color(0.5f, 0.75f, 1f), true),
        [Kind.Leech] = new("Neunauge", "Saugt am nächsten Gegner und heilt dich damit.", 4, 1, new Color(0.85f, 0.35f, 0.5f), true),
        [Kind.Claw] = new("Greifer", "Reißt angeschlagene Teile ab und zieht sie zu dir.", 4, 1.1f, new Color(0.85f, 0.78f, 0.6f), true),
        [Kind.Spines] = new("Seeigel", "Schießt Stacheln, wenn er oder ein Nachbar getroffen wird.", 6, 1.1f, new Color(0.7f, 0.5f, 0.85f), true),
        [Kind.Acid] = new("Säure", "Die Teile dahinter ätzen: Jeder Treffer macht den nächsten schlimmer.", 3, 1, new Color(0.75f, 1f, 0.25f), false, true),
        [Kind.Surge] = new("Brecher", "Die Teile dahinter feuern nur bei jedem dritten Schlag, dann aber gewaltig.", 4, 1, new Color(1f, 0.55f, 0.75f), false, true),
        [Kind.Prism] = new("Prisma", "Macht den Puls stärker für jede Wirkung davor, etwa Glut oder Frost.", 3, 1, new Color(0.8f, 1f, 0.95f), false, true),
        [Kind.Oyster] = new("Auster", "Bildet nach jeder Tiefe eine Perle, wenn sie überlebt.", 5, 1, new Color(1f, 0.88f, 0.92f)),
        [Kind.Jet] = new("Düse", "Macht deinen Schub stärker und öfter bereit. Feuert dabei nach hinten.", 4, 0.8f, new Color(0.45f, 0.95f, 1f)),
        [Kind.Spur] = new("Stoßzahn", "Durchbohrt, was er mit Schwung trifft. Je schneller du bist, desto tiefer.", 9, 1, new Color(0.95f, 0.92f, 0.78f), true),
        [Kind.Wake] = new("Nesselschweif", "Zieht eine brennende Spur hinter dir her, solange du schnell bist.", 4, 0.8f, new Color(1f, 0.5f, 0.85f), true),
        [Kind.Ink] = new("Tintenbeutel", "Dein Schub hinterlässt eine Wolke, die Geschosse verschluckt.", 4, 0.8f, new Color(0.55f, 0.5f, 0.85f)),
        [Kind.Line] = new("Seitenlinie", "Geht ein Schuss knapp vorbei, lädt er deinen Schub und treibt dein Herz an.", 4, 0.6f, new Color(0.6f, 1f, 0.8f)),
        [Kind.Whaler] = new("Walfänger", "Ein schwerer Speer, der durch alles hindurchgeht, auch durch Fels.", 14, 1.6f, new Color(1f, 0.8f, 0.42f), true),
        [Kind.Flame] = new("Flammenmaul", "Speit Feuer, das durch jeden Körper weiterbrennt.", 16, 1.6f, new Color(1f, 0.52f, 0.25f), true),
        [Kind.Storm] = new("Gewitter", "Schickt Blitze auf alle Gegner in Reichweite zugleich.", 12, 1.6f, new Color(0.75f, 0.65f, 1f), true),
        [Kind.Blades] = new("Wirbelklinge", "Sägeblätter kreisen weit um deinen Körper.", 26, 1.4f, new Color(0.98f, 0.45f, 0.55f), true),
        [Kind.Hunters] = new("Jagdlaich", "Legt Minen, die ihre Beute selbst suchen.", 12, 1.4f, new Color(0.72f, 0.97f, 0.45f), true),
        [Kind.Queen] = new("Schwarmkönigin", "Ihr Krill bringt von jedem Biss Leben zurück.", 12, 1.4f, new Color(1f, 0.62f, 0.62f), true),
        [Kind.Siren] = new("Sirene", "Wirft gegnerische Geschosse auf ihre Schützen zurück.", 15, 1.6f, new Color(0.5f, 0.78f, 1f), true),
        [Kind.Vampire] = new("Blutsauger", "Saugt an mehreren Gegnern. Was zu viel ist, wird zum Schutzschild.", 16, 1.6f, new Color(0.92f, 0.32f, 0.5f), true),
        [Kind.Kraken] = new("Krake", "Packt mit drei Armen zugleich und reißt Teile heil heraus.", 15, 1.6f, new Color(0.88f, 0.76f, 0.6f), true),
        [Kind.Crown] = new("Stachelkrone", "Schießt Stacheln, sobald irgendein Teil von dir getroffen wird.", 24, 1.6f, new Color(0.75f, 0.52f, 0.9f), true),
        [Kind.Bulwark] = new("Bollwerk", "Hält gewaltig viel aus und legt Schutz um alles in seiner Nähe.", 45, 2.2f, new Color(0.6f, 0.82f, 0.95f)),
        [Kind.Coral] = new("Korallenherz", "Heilt bei jedem Puls deinen ganzen Körper.", 20, 1.4f, new Color(1f, 0.6f, 0.7f)),
        [Kind.Steamer] = new("Dampfkessel", "Die Teile dahinter zünden Gegner an, bremsen sie und schlagen härter zu.", 9, 1.4f, new Color(0.9f, 0.85f, 0.95f), false, true),
        [Kind.Kaleido] = new("Kaleidoskop", "Die Teile dahinter feuern mehrfach, mit Glut oder Frost davor stärker.", 9, 1.4f, new Color(0.7f, 1f, 0.85f), false, true),
        [Kind.Narwhal] = new("Narwal", "Dein Schub geht mitten durch Gegner hindurch und spießt alles auf.", 24, 1.6f, new Color(1f, 0.95f, 0.75f), true),
        [Kind.Comet] = new("Komet", "Zieht einen Feuerschweif, der durch jeden Körper weiterbrennt.", 14, 1.4f, new Color(1f, 0.5f, 0.6f), true),
    };

    /// <summary>Wie viele Perlen die nächste Stufe kostet, 0 wenn es keine gibt.</summary>
    public static int Cost(Kind k, int level) => k == Kind.Heart || level >= Tuning.MaxLevel ? 0 : level == 1 ? Tuning.Refine2 : Tuning.Refine3;

    public static Info Of(Kind k) => All[k];
}
