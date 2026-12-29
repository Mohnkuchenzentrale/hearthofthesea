using System.Collections.Generic;

namespace HeartOfTheSea;

public enum Song { Quick, Deep, Blood, Wide, Swift, Embers, Brittle, Return, Gather, Hunter, Thick }

/// <summary>Lieder der Klangsteine verändern das Herz für den ganzen Durchgang.</summary>
public static class Songs
{
    public static readonly Dictionary<Song, (string name, string text)> All = new()
    {
        [Song.Quick] = ("Rascher Takt", "Dein Herz schlägt ein Sechstel schneller."),
        [Song.Deep] = ("Tiefer Schlag", "Jeder vierte Herzschlag hat 2 Stärke mehr."),
        [Song.Blood] = ("Dickes Blut", "Dein Herz hat 10 Lebenspunkte mehr und heilt im Kampf langsam."),
        [Song.Wide] = ("Weites Herz", "Du hast sofort Platz für 5 weitere Teile."),
        [Song.Swift] = ("Strömungskind", "Du schwimmst schneller, und der Schub ist öfter bereit."),
        [Song.Embers] = ("Nachglühen", "Was du in Brand setzt, brennt doppelt so lang und heißer."),
        [Song.Brittle] = ("Kältebruch", "Gebremste Gegner nehmen ein Drittel mehr Schaden."),
        [Song.Return] = ("Heimkehr", "Zerstörte Teile treiben nach dem Kampf oft wieder heran."),
        [Song.Gather] = ("Perlentaucher", "Jede Muschel enthält eine Perle mehr."),
        [Song.Hunter] = ("Blutrausch", "Fällt ein Gegner, schlägt dein Herz sofort noch einmal."),
        [Song.Thick] = ("Alte Schale", "Alle deine Teile halten ein Viertel mehr aus."),
    };
}
