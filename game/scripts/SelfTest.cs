using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HeartOfTheSea;

/// <summary>Prüft Regeln und Balance ohne Bild. Aufrufe stehen in docs/ENTWICKLUNG.md.</summary>
public static class SelfTest
{
    private const float Dt = 1f / 60f;
    /// <summary>Kampfzeit, ab der ein Bot als festgefahren gilt.</summary>
    private const float Limit = 900f;
    private static int _failed;

    private static void Expect(bool ok, string what)
    {
        GD.Print($"[{(ok ? "ok" : "FEHLER")}] {what}");
        if (!ok) _failed++;
    }

    private static int Finish()
    {
        GD.Print(_failed == 0 ? "SELBSTTEST OK" : $"SELBSTTEST: {_failed} FEHLER");
        return _failed == 0 ? 0 : 1;
    }

    private static Body Build(float hp, params (Kind k, int q, int r)[] parts)
    {
        var b = new Body(hp);
        foreach (var (k, q, r) in parts) b.Put(k, new Vector2I(q, r));
        b.Flow();
        return b;
    }

    /// <summary>Verschmilzt, versetzt und löst an vielen zufälligen Körpern: In der Ruhe geht dabei nichts verloren.</summary>
    private static void Gathering()
    {
        var rng = new Random(5);
        var kinds = Enum.GetValues<Kind>().Where(k => k != Kind.Heart && !Recipes.Fused(k)).ToArray();
        int fused = 0, pulled = 0, lost = 0, loose = 0, torn = 0, late = 0, far = 0;
        for (int n = 0; n < 400; n++)
        {
            var s = new Sim(1, false) { Cap = 60, Player = new Body(50f) };
            var r = Recipes.All[n % Recipes.All.Length];
            int size = rng.Next(4, 42);
            // Dünn verzweigt, damit wirklich Äste abreißen.
            for (int i = 0; i < size; i++)
            {
                var free = s.Player.Free().OrderBy(c => Body.Sides.Count(d => s.Player.Parts.ContainsKey(c + d))).ThenBy(_ => rng.Next()).Take(6).ToArray();
                s.Player.Put(kinds[rng.Next(kinds.Length)], free[rng.Next(free.Length)]);
            }
            s.Player.Flow();
            // Drei zusammenhängende Teile werden zu den Zutaten.
            var a = s.Player.Parts.Values.Where(p => p.Kind != Kind.Heart).OrderBy(_ => rng.Next()).First().At;
            var near = Body.Sides.Select(d => a + d).Where(c => c != Vector2I.Zero && s.Player.Parts.ContainsKey(c)).ToArray();
            if (near.Length >= 2) { s.Player.Put(r.A, a); s.Player.Put(r.B, near[0]); s.Player.Put(r.C, near[1]); }
            s.Player.Flow();
            foreach (int act in new[] { 0, 1, 2 })
            {
                var spots = s.Player.Parts.Keys.Where(c => c != Vector2I.Zero).ToArray();
                if (spots.Length == 0) break;
                var at = act == 0 ? a : spots[rng.Next(spots.Length)];
                int parts = s.Player.Size, treasure = s.Loot.Count, depth = s.Player.Parts.Values.Max(p => p.Step);
                var pairs = s.Player.Parts.Values.SelectMany(p => Body.Sides.Where(d => s.Player.Parts.ContainsKey(p.At + d)).Select(d => (p, q: s.Player.Parts[p.At + d], d))).ToArray();
                int gone = 0;
                var own = s.Player.Parts[at];
                if (act == 0) { if (!s.Fuse(at)) continue; gone = 2; fused++; }
                else if (act == 1) { s.Detach(at); gone = 1; treasure++; }
                else { var to = s.Player.Free().OrderBy(_ => rng.Next()).First(); if (!s.Move(at, to)) continue; }
                var now = s.Player.Parts.Values.ToHashSet();
                if (s.Player.Size != parts - gone || s.Loot.Count != treasure) lost++;
                if (now.Any(p => p.Step < 0) || s.Player.Parts.Any(e => e.Key != e.Value.At)) loose++;
                var slid = now.Where(p => p.Slide != Vector2.Zero).ToHashSet();
                pulled += slid.Count;
                // Nachbarn im selben Ast bleiben Nachbarn, nur das versetzte Teil selbst nicht.
                if (pairs.Any(e => e.p != own && e.q != own && slid.Contains(e.p) && slid.Contains(e.q) && e.p.Slide == e.q.Slide && e.p.At + e.d != e.q.At)) torn++;
                if (s.Player.Parts.Values.Max(p => p.Step) > depth + 1) far++;
                for (int i = 0; i < 90; i++) s.Step(Dt, new Input());
                if (s.Player.Parts.Values.Any(p => p.Slide != Vector2.Zero)) late++;
            }
        }
        Expect(fused > 150 && pulled > 300 && lost == 0 && loose == 0, $"In der Ruhe geht beim Umbauen nichts verloren ({fused}-mal verschmolzen, {pulled} Teile nachgerückt, {lost} verloren, {loose} ohne Halt)");
        Expect(torn == 0 && late == 0, $"Äste rücken als Ganzes nach und sind bald da ({torn} zerrissen, {late} zu spät, {far}-mal längerer Weg zum Herzen)");
    }

    /// <summary>Verschmilzt Treibendes mit einem Klick, an vielen zufälligen Körpern. Der Körper selbst bleibt dabei, wie er ist.</summary>
    private static void Brewing()
    {
        var rng = new Random(8);
        var kinds = Enum.GetValues<Kind>().Where(k => k != Kind.Heart && !Recipes.Fused(k)).ToArray();
        int made = 0, wrong = 0, changed = 0, full = 0;
        for (int n = 0; n < 400; n++)
        {
            var s = new Sim(1, false) { Player = new Body(50f) };
            s.Loot.Clear();
            for (int size = rng.Next(0, 30); size > 0; size--)
            {
                var free = s.Player.Free().OrderBy(_ => rng.Next()).First();
                s.Player.Put(kinds[rng.Next(kinds.Length)], free);
            }
            s.Player.Flow();
            s.Player.Face((float)rng.NextDouble() * 6f - 3f);
            bool room = n % 4 != 0;
            s.Cap = s.Player.Size + (room ? 1 : 0);
            var r = Recipes.All[n % Recipes.All.Length];
            foreach (var k in r.Needs) s.Loot.Add(new Loot { Kind = k, Pos = Vector2.FromAngle(rng.Next(6)) * 260f });
            s.Loot[rng.Next(3)].Level = 2;
            s.Loot.Add(new Loot { Kind = r.A, Pos = new Vector2(0, 300) });
            var before = s.Player.Parts.Values.ToDictionary(p => p, p => (p.At, p.In.Power, p.Step));
            if (s.Adrift(r) is not { Length: 3 } || !s.Brew(r)) { wrong++; continue; }
            made++;
            var fresh = s.Player.Parts.Values.Where(p => !before.ContainsKey(p)).ToArray();
            if (room ? fresh.Length != 1 || fresh[0].Kind != r.Result || fresh[0].Level != 2 || fresh[0].Step < 1 : fresh.Length != 0 || s.Loot[^1].Kind != r.Result || s.Loot[^1].Level != 2) wrong++;
            if (s.Loot.Count != (room ? 1 : 2) || s.Loot[0].Kind != r.A || s.Loot[0].Level != 1) wrong++;
            if (!room) full++;
            // Wer einen gleich langen Weg dazubekommt, darf stärker werden, schwächer nie.
            if (before.Any(e => !s.Player.Parts.ContainsValue(e.Key) || e.Key.At != e.Value.At || e.Key.Step != e.Value.Step || e.Key.In.Power < e.Value.Power - 0.001f)) changed++;
            for (int i = 0; i < 60; i++) s.Step(Dt, new Input());
            if (s.Player.Parts.Values.Any(p => p.Mix != null) || s.Loot.Any(l => l.Mix != null)) wrong++;
        }
        Expect(made == 400 && wrong == 0 && full == 100, $"Ein Klick auf ein Rezept verschmilzt, was treibt ({made}-mal, davon {full} mit vollem Herzen, {wrong} falsch)");
        Expect(changed == 0, $"Dabei behält jedes eigene Teil Platz und Puls ({changed}-mal verändert)");
        var part = new Sim(1, false) { Player = Build(50f, (Kind.Harpoon, 1, 0)) };
        part.Loot.Clear();
        part.Loot.Add(new Loot { Kind = Kind.Harpoon });
        part.Loot.Add(new Loot { Kind = Kind.Frost });
        var whaler = Recipes.For(Kind.Whaler);
        Expect(part.Adrift(whaler) == null && !part.Brew(whaler) && part.Player.Size == 1 && part.Loot.Count == 2, "Angebautes nimmt sich der Klick nie");
        part.Loot.Add(new Loot { Kind = Kind.Harpoon });
        part.Phase = Phase.Fight;
        Expect(!part.Brew(whaler) && part.Loot.Count == 3, "Im Kampf verschmilzt auch Treibendes nicht");
    }

    /// <summary>Ein Kampf gegen eine Zielscheibe aus Rumpf, die nichts tut. Liefert den Schaden an ihr.</summary>
    private static (Sim s, float damage) Range(float distance, float seconds, params (Kind k, int q, int r)[] parts)
    {
        var s = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, parts) };
        var foe = Build(5000f, (Kind.Hull, -1, 0), (Kind.Hull, 0, -1), (Kind.Hull, -1, 1));
        foreach (var p in foe.Parts.Values) p.Hp = p.MaxHp = 5000f;
        (foe.Foe, foe.BeatLength, foe.BeatIn, foe.Pos) = (true, 9999f, 9999f, new Vector2(distance, 0));
        s.Foes.Add(foe);
        for (float t = 0; t < seconds; t += Dt)
        {
            (foe.Pos, foe.Vel, s.Player.Pos, s.Player.Vel) = (new Vector2(distance, 0), Vector2.Zero, Vector2.Zero, Vector2.Zero);
            s.Step(Dt, new Input { Aim = foe.Pos });
        }
        return (s, foe.Parts.Values.Sum(p => p.MaxHp - p.Hp));
    }

    public static int Rules()
    {
        _failed = 0;
        var b = Build(10f, (Kind.Amp, 1, 0), (Kind.Harpoon, 2, 0), (Kind.Harpoon, -1, 0));
        Expect(b.Parts[new(2, 0)].In.Power == 2f && b.Parts[new(-1, 0)].In.Power == 1f, "Verstärker wirkt nur auf das, was dahinter hängt");
        Expect(b.Parts[new(1, 0)].Step == 1 && b.Parts[new(2, 0)].Step == 2, "Der Puls läuft Schritt für Schritt nach außen");
        b = Build(10f, (Kind.Amp, 1, 0), (Kind.Ember, 0, 1), (Kind.Harpoon, 1, 1));
        Expect(b.Parts[new(1, 1)].In is { Power: 2f, Hot: true }, "Treffen sich zwei Wege, bleibt von beiden das Beste");

        float one = Range(200, 4f, (Kind.Harpoon, 1, 0)).damage, none = Range(200, 4f).damage;
        Expect(one > none * 1.5f, $"Harpune trifft ({none:0.0} ohne, {one:0.0} mit)");
        float amp = Range(200, 4f, (Kind.Amp, 1, 0), (Kind.Harpoon, 2, 0)).damage;
        Expect(amp > one * 1.3f, $"Verstärkte Harpune trifft härter ({amp:0.0})");
        Expect(Range(200, 4f, (Kind.Split, 1, 0), (Kind.Harpoon, 2, 0)).damage > one, "Spalter lohnt sich");
        Expect(Range(200, 4f, (Kind.Echo, 1, 0), (Kind.Harpoon, 2, 0)).damage > one * 1.2f, "Echo schlägt ein zweites Mal");
        Expect(Range(200, 4f, (Kind.Ember, 1, 0), (Kind.Harpoon, 2, 0)).damage > one * 1.2f, "Glut brennt weiter");
        var cold = Range(200, 4f, (Kind.Frost, 1, 0), (Kind.Harpoon, 2, 0)).s;
        Expect(cold.Foes[0].Slow > 0f && cold.Foes[0].TopSpeed < Range(200, 1f).s.Foes[0].TopSpeed, "Frost bremst");
        Expect(Range(200, 4f, (Kind.Frost, 1, 0), (Kind.Ember, 2, 0), (Kind.Harpoon, 3, 0)).damage > Range(200, 4f, (Kind.Hull, 1, 0), (Kind.Ember, 2, 0), (Kind.Harpoon, 3, 0)).damage * 1.1f, "Glut und Frost zusammen verdampfen");
        Expect(Range(110, 4f, (Kind.Scatter, 1, 0)).damage > one && Range(330, 4f, (Kind.Scatter, 1, 0)).damage <= Range(330, 4f).damage + 0.1f, "Streuer ist nah stark und fern nutzlos");
        Expect(Range(150, 4f, (Kind.Eel, 1, 0)).damage > Range(150, 4f).damage, "Zitteraal trifft von selbst");
        Expect(Range(95, 4f, (Kind.Saw, 1, 0)).damage > Range(95, 4f).damage * 1.5f, "Säge zerreißt Nahes");
        var laid = Range(300, 4f, (Kind.Mine, 1, 0)).s;
        laid.Foes[0].Pos = laid.Eggs[0].Pos;
        laid.Step(Dt, new Input());
        Expect(laid.Events.Any(e => e.Kind == FxKind.Boom), "Laich explodiert bei Berührung");

        // Verteidigung: gleiche Schüsse auf zwei Körper
        float Taken(params (Kind k, int q, int r)[] parts)
        {
            var s = new Sim(1, false) { Phase = Phase.Fight, Player = Build(200f, parts) };
            var gun = Build(999f, (Kind.Harpoon, -1, 0));
            (gun.Foe, gun.BeatLength) = (true, 0.8f);
            s.Foes.Add(gun);
            for (float t = 0; t < 8f; t += Dt)
            {
                (gun.Pos, gun.Vel, s.Player.Pos, s.Player.Vel) = (new Vector2(300, 0), Vector2.Zero, Vector2.Zero, Vector2.Zero);
                gun.Heart.Hp = 999f;
                s.Step(Dt, new Input { Aim = new Vector2(-900, 0) });
            }
            return s.Player.Parts.Values.Sum(p => p.MaxHp - p.Hp) + s.Lost * 8f;
        }
        float bare = Taken((Kind.Hull, 1, 0));
        Expect(bare > 2f && Taken((Kind.Hull, 1, 0), (Kind.Shield, 0, 1)) < bare * 0.8f, "Blase fängt Treffer ab");
        Expect(Taken((Kind.Hull, 1, 0), (Kind.Repair, 0, 1)) < bare * 0.8f, "Putzerfisch heilt Nachbarn");
        Expect(Build(9f, (Kind.Fin, 1, 0)).TopSpeed > Build(9f).TopSpeed && Build(9f, (Kind.Hull, 1, 0)).TopSpeed < Build(9f).TopSpeed, "Flosse macht schneller, Rumpf langsamer");

        // Abtrennen
        var cut = new Sim(1, false) { Phase = Phase.Fight };
        var limb = Build(50f, (Kind.Hull, -1, 0), (Kind.Harpoon, -2, 0), (Kind.Eel, -3, 0));
        (limb.Foe, limb.Pos, limb.BeatIn) = (true, new Vector2(300, 0), 99f);
        limb.Parts[new(-1, 0)].Hp = 0.1f;
        cut.Foes.Add(limb);
        cut.Shots.Add(new Shot { Pos = limb.At(limb.Parts[new(-1, 0)]), Vel = Vector2.Down, Life = 1f, Damage = 1f });
        cut.Step(Dt, new Input());
        Expect(limb.Alive && limb.Size == 0 && cut.Loot.Count == 2, "Wird die Verbindung getrennt, treibt alles dahinter davon");
        limb.Put(Kind.Hull, new(1, 0));
        limb.Put(Kind.Hull, new(0, 1));
        limb.Flow();
        limb.Heart.Hp = 0.1f;
        cut.Shots.Add(new Shot { Pos = limb.Pos, Vel = Vector2.Down, Life = 1f, Damage = 1f });
        cut.Step(Dt, new Input());
        Expect(cut.Foes.Count == 0 && cut.Kills == 1, "Stirbt das Herz, stirbt der Gegner");

        // Bauen
        var s = new Sim(3);
        int loot = s.Loot.Count;
        Expect(s.Attach(s.Loot[0], new(2, 0)) && s.Player.Size == 2 && s.Loot.Count == loot - 1, "Andocken klappt am Rand");
        Expect(!s.Attach(s.Loot[0], new(5, 5)), "Andocken ohne Kontakt klappt nicht");
        Expect(s.Attach(s.Loot[0], new(1, 0)) && s.Player.Size == 2 && s.Loot.Count == loot - 1, "Besetzter Platz tauscht das Teil");
        Expect(s.Move(new(2, 0), new(1, 0)) && s.Player.Parts[new(1, 0)].Kind == Kind.Amp, "Eigene Teile tauschen den Platz");
        s.Detach(new(1, 0));
        Expect(s.Player.Size == 1 && s.Loot.Count == loot && s.Player.Parts.Values.All(p => p.Step >= 0), "In der Ruhe rückt nach, was hinter einem gelösten Teil hing");
        s.Detach(s.Player.Parts.Keys.First(c => c != Vector2I.Zero));
        s.Cap = 1;
        s.Attach(s.Loot[0], new(1, 0));
        Expect(!s.Attach(s.Loot[0], new(0, 1)), "Mehr als das Herz trägt, geht nicht");
        var copy = Sim.Load(s.Save());
        Expect(copy != null && copy.Save() == s.Save() && copy.Routes.Count == s.Routes.Count, "Spielstand übersteht Speichern und Laden");
        Expect(Enumerable.Range(1, 12).SelectMany(d => Enumerable.Range(0, 30).SelectMany(n => HeartOfTheSea.Foes.Routes(d, n, 4))).SelectMany(r => r.Foes).All(f => f.Parts.Values.Any(p => p.Kind != Kind.Heart && Parts.Of(p.Kind).Weapon)), "Jeder Gegner ist bewaffnet");
        Expect(Sim.Load("kaputt") == null && Sim.Load("treibgut 1 x") == null, "Kaputter Spielstand wird erkannt");

        // Neue Teile
        float plain = Range(200, 8f, (Kind.Hull, 1, 0), (Kind.Harpoon, 2, 0)).damage;
        Expect(Range(200, 8f, (Kind.Acid, 1, 0), (Kind.Harpoon, 2, 0)).damage > plain * 1.2f, "Säure macht jeden weiteren Treffer schlimmer");
        var slow = Build(9f, (Kind.Surge, 1, 0), (Kind.Harpoon, 2, 0));
        Expect(slow.Parts[new(2, 0)].In is { Every: 3, Power: > 3f }, "Brecher bündelt drei Schläge");
        float surged = Range(200, 10f, (Kind.Surge, 1, 0), (Kind.Harpoon, 2, 0)).damage, calm = Range(200, 10f, (Kind.Hull, 1, 0), (Kind.Harpoon, 2, 0)).damage;
        Expect(surged > calm * 0.8f && surged < calm * 1.6f, $"Brecher allein ist fair ({surged:0.0} statt {calm:0.0})");
        Expect(Build(9f, (Kind.Ember, 1, 0), (Kind.Frost, 2, 0), (Kind.Prism, 3, 0), (Kind.Harpoon, 4, 0)).Parts[new(4, 0)].In.Power == 3f, "Prisma zählt die Umwandlungen vor ihm");
        Expect(Range(300, 5f, (Kind.Krill, 1, 0)).damage > Range(300, 5f).damage, "Krill findet sein Ziel");
        Expect(Range(170, 4f, (Kind.Song, 1, 0)).damage > 0f && Taken((Kind.Hull, 1, 0), (Kind.Song, 0, 1)) < bare, "Walgesang löscht Geschosse");
        var hungry = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Leech, 1, 0)) };
        var prey = Build(999f, (Kind.Hull, 1, 0));
        (prey.Foe, prey.Pos, prey.BeatIn, prey.BeatLength) = (true, new Vector2(120, 0), 999f, 999f);
        hungry.Player.Heart.Hp = 10f;
        hungry.Foes.Add(prey);
        for (int i = 0; i < 180; i++) { prey.Pos = new Vector2(120, 0); hungry.Step(Dt, new Input()); }
        Expect(hungry.Player.Heart.Hp > 10.5f, "Neunauge heilt mit, was es saugt");
        var grab = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Claw, 1, 0)) };
        var rich = Build(999f, (Kind.Eel, -1, 0));
        (rich.Foe, rich.Pos, rich.BeatIn, rich.BeatLength) = (true, new Vector2(170, 0), 999f, 999f);
        rich.Parts[new(-1, 0)].Hp = 1f;
        grab.Foes.Add(rich);
        for (int i = 0; i < 150 && grab.Loot.Count == 0; i++) grab.Step(Dt, new Input { Aim = new Vector2(-500, 0) });
        Expect(grab.Loot.Count == 1 && grab.Loot[0].Kind == Kind.Eel, "Greifer reißt ein angeschlagenes Teil heil heraus");
        var sting = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Spines, 1, 0)) };
        sting.Foes.Add(rich);
        sting.Shots.Add(new Shot { Pos = sting.Player.Pos, Vel = Vector2.Down, Life = 1f, Damage = 0.1f, Foe = true });
        sting.Step(Dt, new Input());
        Expect(sting.Shots.Count(x => !x.Foe) >= 7, "Seeigel antwortet auf Treffer");

        // Perlen, Steine, Lieder
        var rich2 = new Sim(5) { Pearls = 3 };
        float was = rich2.Player.Parts[new(1, 0)].MaxHp;
        Expect(rich2.Refine(new(1, 0)) && rich2.Pearls == 0 && rich2.Player.Parts[new(1, 0)] is { Level: 2 } fine && fine.MaxHp > was && !rich2.Refine(new(1, 0)), "Veredeln kostet Perlen und macht stärker");
        Expect(!rich2.Refine(Vector2I.Zero), "Das Herz lässt sich nicht veredeln");
        Sim Dived(Place place, bool stone)
        {
            var d = new Sim(9) { Depth = 4 };
            d.Routes = HeartOfTheSea.Foes.Routes(6, 9);
            (d.Routes[0].Place, d.Routes[0].Stone) = (place, stone);
            d.Dive(0);
            do { d.Foes.Clear(); if (stone) d.Step(Dt, new Input()); } while (stone && d.Foes.Count > 0);
            d.Player.Heart.Hp = d.Player.Heart.MaxHp = 500f;
            return d;
        }
        var sing = Dived(Place.Shallows, true);
        for (int i = 0; i < 900 && sing.Offer.Count == 0; i++) { sing.Player.Pos = sing.Ground.Stone.Pos + new Vector2(60, 0); sing.Step(Dt, new Input()); }
        Expect(sing.Stones == 1 && sing.Offer.Count == 3 && sing.Kills + sing.Foes.Count > 0, "Klangstein singt nach acht Schlägen und lockt einen Wächter");
        sing.Phase = Phase.Calm;
        int depth = sing.Depth;
        sing.Dive(0);
        Expect(sing.Depth == depth, "Erst das Lied wählen, dann tauchen");
        sing.Learn(0);
        Expect(sing.Songs.Count == 1 && sing.Offer.Count == 0, "Ein Lied lernen");
        var again = Sim.Load(sing.Save());
        Expect(again != null && again.Save() == sing.Save() && again.Stones == 1 && again.Songs.SetEquals(sing.Songs), "Perlen, Steine, Lieder und Stufen überstehen das Speichern");
        var old = Sim.Load("treibgut 1 148498 8 32 19 18 807\nHarpoon,1,0 Amp,0,1\nHull Eel");
        Expect(old is { Depth: 8, Cap: 32, Pearls: 0 } && old.Player.Size == 2 && old.Loot.Count == 2, "Spielstände aus Version 1 laufen weiter");
        var ends = Enumerable.Range(0, 5).Select(n => HeartOfTheSea.Foes.Routes(Tuning.Final, 3, n)).ToArray();
        Expect(ends.All(r => r.Count == 1 && r[0].Boss) && ends.Zip(ends.Skip(1)).All(e => e.Second[0].Foes[0].Heart.MaxHp < e.First[0].Foes[0].Heart.MaxHp), "Nach dem Leviathan kommt immer das Herz der Tiefe, jeder Klangstein schwächt es");

        // Verschmelzen
        foreach (var r in Recipes.All)
        {
            var melt = new Sim(1, false) { Player = Build(50f, (r.A, 1, 0), (r.B, 2, 0), (r.C, 1, 1)) };
            bool near = Recipes.Ready(melt.Player).Count == 1 && melt.Fuse(new(2, 0));
            // Vom Rand aus verliert die neue Zelle den Halt und treibt davon, deshalb zählt sie auch als Treibgut.
            var line = new Sim(1, false) { Player = Build(50f, (r.C, 1, 0), (r.A, 2, 0), (r.B, 3, 0)) };
            bool row = line.Fuse(new(1, 0)) && line.Player.Size == 1 && line.Player.Parts[new(1, 0)].Kind == r.Result;
            var back = Sim.Load(line.Save());
            Expect(near && row && melt.Player.Parts.Values.Concat<object>(melt.Loot).Count() == 2 && back?.Player.Parts[new(1, 0)].Kind == r.Result, $"{Parts.Of(r.Result).Name} entsteht und bleibt gespeichert");
        }
        Gathering();
        Brewing();
        var wrong = new Sim(1, false) { Player = Build(50f, (Kind.Harpoon, 1, 0), (Kind.Harpoon, 2, 0), (Kind.Hull, 1, 1)) };
        Expect(!wrong.Fuse(new(1, 0)) && wrong.Player.Size == 3 && Recipes.Ready(wrong.Player).Count == 0, "Was nicht zusammenpasst, bleibt, wie es ist");
        Expect(Recipes.Completes(wrong.Player, Kind.Frost, new(2, -1)) && !Recipes.Completes(wrong.Player, Kind.Fin, new(2, -1)), "Das Spiel erkennt den Platz, der ein Rezept vollmacht");
        var busy = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Harpoon, 1, 0), (Kind.Harpoon, 2, 0), (Kind.Frost, 1, 1)) };
        Expect(!busy.Fuse(new(1, 0)), "Verschmelzen geht nur in der Ruhe");
        foreach (var (kind, far) in new[] { (Kind.Whaler, 200f), (Kind.Flame, 130f), (Kind.Storm, 180f), (Kind.Blades, 95f), (Kind.Hunters, 220f), (Kind.Queen, 250f), (Kind.Siren, 150f), (Kind.Vampire, 140f), (Kind.Kraken, 170f) })
        {
            float heart = Range(far, 8f).damage, simple = Range(far, 8f, (Recipes.For(kind).A, 1, 0)).damage - heart, strong = Range(far, 8f, (kind, 1, 0)).damage - heart;
            Expect(strong > simple * 1.3f && strong > 1f, $"{Parts.Of(kind).Name} ist stärker als das einfache Teil ({strong:0.0} statt {simple:0.0})");
        }
        var crown = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Hull, -1, 0), (Kind.Hull, 1, 0), (Kind.Crown, 2, 0)) };
        crown.Foes.Add(rich);
        crown.Shots.Add(new Shot { Pos = crown.Player.At(crown.Player.Parts[new(-1, 0)]), Vel = Vector2.Down, Life = 1f, Damage = 0.1f, Foe = true });
        crown.Step(Dt, new Input());
        Expect(crown.Shots.Count(x => !x.Foe) >= 10, "Stachelkrone antwortet auf Treffer an jedem Teil");
        var siren = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Siren, 1, 0)) };
        siren.Foes.Add(rich);
        rich.Pos = new Vector2(500, 0);
        for (int i = 0; i < 120 && !siren.Shots.Any(x => !x.Foe && x.Damage > 5f); i++)
        {
            if (siren.Shots.All(x => !x.Foe)) siren.Shots.Add(new Shot { Pos = new Vector2(0, 100), Vel = Vector2.Up, Life = 5f, Damage = 9f, Foe = true });
            siren.Step(Dt, new Input { Aim = new Vector2(-900, 0) });
        }
        Expect(siren.Shots.Any(x => !x.Foe && x.Damage > 5f && x.Vel.X > 0f), "Sirene wirft Geschosse zurück");
        Expect(Taken((Kind.Hull, 1, 0), (Kind.Bulwark, 0, 1)) < bare * 0.6f, "Bollwerk schützt alles in seiner Nähe");
        var reef = new Sim(1, false) { Player = Build(50f, (Kind.Coral, 1, 0), (Kind.Hull, -1, 0), (Kind.Hull, -2, 0)) };
        reef.Phase = Phase.Fight;
        reef.Foes.Add(rich);
        reef.Player.Parts[new(-2, 0)].Hp = 1f;
        for (int i = 0; i < 150; i++) reef.Step(Dt, new Input());
        Expect(reef.Player.Parts[new(-2, 0)].Hp > 1.3f, "Korallenherz heilt auch weit entfernte Teile");
        Expect(Build(9f, (Kind.Steamer, 1, 0), (Kind.Harpoon, 2, 0)).Parts[new(2, 0)].In is { Hot: true, Cold: true, Power: > 1f }, "Dampfkessel gibt Glut, Frost und Stärke");
        Expect(Build(9f, (Kind.Ember, 1, 0), (Kind.Kaleido, 2, 0), (Kind.Harpoon, 3, 0)).Parts[new(3, 0)].In is { Split: >= 1, Power: > 1f }, "Kaleidoskop spaltet und verstärkt");
        var hush = Dived(Place.Shallows, true);
        var noisy = Build(9999f, (Kind.Hull, 1, 0));
        (noisy.Foe, noisy.BeatIn, noisy.BeatLength) = (true, 9999f, 9999f);
        hush.Foes.Add(noisy);
        for (int i = 0; i < 700; i++) { (hush.Player.Pos, noisy.Pos) = (hush.Ground.Stone.Pos + new Vector2(60, 0), hush.Ground.Stone.Pos + new Vector2(-600, 0)); hush.Step(Dt, new Input()); }
        Expect(hush.Ground.Stone.Awake && hush.Offer.Count == 3 && hush.Phase == Phase.Fight && hush.Foes.Contains(noisy), "Klangstein lässt sich mitten im Kampf wecken");
        int room;
        hush.Learn(0);
        room = hush.Cap;
        for (int i = 0; i < 400 && hush.Phase == Phase.Fight; i++) { hush.Foes.Clear(); hush.Step(Dt, new Input()); }
        int gained = hush.Cap - room;
        Expect(hush.Phase == Phase.Calm && gained > 0 && hush.Songs.Count == 1, "Danach endet der Kampf wie sonst, mit einmaliger Belohnung");
        Expect(Enumerable.Range(0, 60).Select(n => Terrain.Make((Place)(n % 7), 2 + n % 3, new Random(n), true, false)).All(t => t.Cave.Of(HallKind.Stone).Any(h => h.Pos == t.Stone.Pos)), "Klangsteine haben immer eine eigene Kammer");

        // Orte
        var wall = Dived(Place.Shallows, false);
        var rock = wall.Ground.Rocks.First(r => !r.Opens);
        wall.Shots.Add(new Shot { Pos = rock.Pos, Vel = Vector2.Zero, Life = 5f, Damage = 1f });
        wall.Step(Dt, new Input());
        Expect(wall.Shots.All(x => x.Life < 1f), "Fels fängt Geschosse ab");
        wall.Player.Pos = rock.Pos + new Vector2(rock.R + 40f, 0);
        for (int i = 0; i < 40; i++) wall.Step(Dt, new Input { Move = Vector2.Left, Dash = true });
        Expect(!wall.Ground.Rocks.Contains(rock), "Mit Schub zertrümmert man Felsen");
        var clam = wall.Ground.Rocks.First(r => r.Pearls > 0);
        int pearls = clam.Pearls;
        wall.Player.Pos = clam.Pos;
        for (int i = 0; i < 240; i++) wall.Step(Dt, new Input());
        Expect(wall.Pearls >= pearls, "Muschel öffnet sich bei Berührung, Perlen fliegen herbei");
        var hot = Dived(Place.Vents, false);
        hot.Foes.Add(Dummy(hot, 900f));
        for (int i = 0; i < 420; i++) { hot.Player.Pos = hot.Ground.Vents[0].Pos; hot.Step(Dt, new Input()); }
        Expect(hot.Player.Heart.Hp < 499f, "Raucher verbrennen, wer darauf bleibt");
        var kelp = Dived(Place.Kelp, false);
        var weed = kelp.Ground.Weeds[0];
        kelp.Player.Pos = weed.Pos;
        kelp.Step(Dt, new Input());
        bool stuck = kelp.Player.Stuck;
        kelp.Shots.Add(new Shot { Pos = weed.Pos, Vel = Vector2.Zero, Life = 1f, Damage = 1f, Hot = true });
        kelp.Step(Dt, new Input());
        Expect(stuck && weed.Lit, "Seetang bremst und fängt durch Glut Feuer");
        var field = Dived(Place.Dusk, false);
        var target = Build(900f, (Kind.Hull, 1, 0));
        (target.Foe, target.Pos) = (true, field.Ground.Jellies[0].Pos + new Vector2(50, 0));
        field.Foes.Add(target);
        field.Shots.Add(new Shot { Pos = field.Ground.Jellies[0].Pos, Vel = Vector2.Zero, Life = 1f, Damage = 1f });
        field.Step(Dt, new Input());
        Expect(target.Parts.Values.Sum(p => p.MaxHp - p.Hp) > 1f, "Beschossene Qualle trifft Gegner daneben");
        Expect(Dived(Place.Current, false).Ground is { Streams.Count: > 2 } g && g.Pull(g.Streams[0].A.Lerp(g.Streams[0].B, 0.5f)).Length() > 100f && Dived(Place.Abyss, false).Ground.Whirl != null, "Strömung und Strudel ziehen");
        Moving();
        return Finish();
    }

    /// <summary>Ein Gegner, der schläft und nur dasteht.</summary>
    private static Body Dummy(Sim s, float away)
    {
        var b = Build(9999f, (Kind.Hull, 1, 0), (Kind.Hull, -1, 0));
        (b.Foe, b.Asleep, b.BeatIn, b.BeatLength) = (true, true, 9999f, 9999f);
        b.Pos = b.Mark = b.Next = s.Player.Pos + new Vector2(away, 0);
        return b;
    }

    /// <summary>Was mit Version 4 dazukam: Höhlen, schlafende Gruppen, Schwung und die Schub-Teile.</summary>
    private static void Moving()
    {
        // Höhlen: Alles ist erreichbar, nichts steckt im Fels, der Hauptweg ist frei.
        int caves = 0, cut = 0, buried = 0, blocked = 0, noStone = 0, noRings = 0;
        foreach (var place in Enum.GetValues<Place>())
            for (int n = 0; n < 12; n++)
            {
                caves++;
                bool stone = n % 2 == 0, boss = n == 11;
                var t = Terrain.Make(place, boss ? 1 : 2 + n % 3, new Random(n * 31 + (int)place), stone, boss);
                foreach (var h in t.Cave.Halls) if (t.Cave.Way(Vector2.Zero, h.Pos).far > 1e5f) cut++;
                foreach (var r in t.Rocks.Where(r => r.Opens)) if (t.Cave.Room(r.Pos) < 0f || t.Cave.Way(Vector2.Zero, r.Pos).far > 1e5f) buried++;
                foreach (var r in t.Rocks.Where(r => !r.Opens && !r.Brittle)) if (t.Cave.OnPath(r.Pos, r.R + 60f)) blocked++;
                if (stone && t.Cave.Of(HallKind.Stone).Count() != 1) noStone++;
                if (t.Rings.Count == 0) noRings++;
            }
        Expect(cut == 0 && buried == 0, $"{caves} Höhlen: jede Kammer und jeder Schatz ist erreichbar ({cut} abgeschnitten, {buried} im Fels)");
        Expect(blocked <= caves / 20 && noStone <= caves / 12 && noRings <= caves / 6, $"Hauptwege sind frei, Klangsteine haben ihre Kammer ({blocked} versperrt, {noStone} ohne Kammer, {noRings} ohne Ringe)");

        // Schlafen und Wecken
        var s = new Sim(7) { Depth = 5 };
        s.Player.Heart.Hp = s.Player.Heart.MaxHp = 900f;
        s.Routes = HeartOfTheSea.Foes.Routes(6, 7);
        s.Dive(0);
        Expect(s.Foes.All(f => f.Asleep && s.Ground.Cave.Room(f.Pos) > 20f) && s.Foes.Select(f => f.Group).Distinct().Count() == s.Ground.Cave.Of(HallKind.Fight).Count(), "In jeder Kammer schläft eine Gruppe");
        for (int i = 0; i < 300; i++) s.Step(Dt, new Input());
        Expect(s.Quiet && s.Player.Heart.Hp == 900f, "Wer wartet, wird in Ruhe gelassen");
        s.Player.Pos = s.Ground.Cave.Inside(s.Foes[0].Pos + new Vector2(200, 0), 60f);
        for (int i = 0; i < 40; i++) s.Step(Dt, new Input());
        Expect(!s.Quiet && s.Foes.Any(f => f.Asleep), "Nähe weckt eine Gruppe, die anderen schlafen weiter");

        // Drehen
        var spin = Build(50f, (Kind.Hull, 1, 0), (Kind.Fin, 0, -1), (Kind.Spur, 1, -2));
        spin.Pos = new Vector2(300, -120);
        spin.Face(2.1f);
        Expect(spin.Parts.Values.All(p => Body.CellAt(spin.Inward(spin.At(p))) == p.At) && Math.Abs(spin.At(spin.Parts[new(1, -2)]).DistanceTo(spin.Pos) - Body.Offset(new(1, -2)).Length()) < 0.01f, "Gedreht findet man jedes Teil dort, wo man es sieht");
        int Steps(int hulls)
        {
            var t = new Sim(1, false) { Phase = Phase.Fight };
            for (int i = 0; i < hulls; i++) t.Player.Put(Kind.Hull, t.Player.Free().MinBy(c => Body.Offset(c).Length()));
            t.Player.Flow();
            t.Foes.Add(Dummy(t, 5000f));
            int n = 0;
            for (; n < 600 && t.Player.Front.Dot(Vector2.Down) < 0.995f; n++) t.Step(Dt, new Input { Aim = t.Player.Pos + new Vector2(3, 200), Turn = true });
            float held = t.Player.Angle;
            for (int i = 0; i < 30; i++) t.Step(Dt, new Input { Aim = t.Player.Pos + Vector2.Right * 90f });
            if (t.Player.Angle != held) return 9999;
            t.Phase = Phase.Calm;
            for (int i = 0; i < 400; i++) t.Step(Dt, new Input());
            return t.Player.Angle == 0f ? n : 9999;
        }
        int quick = Steps(4), slow = Steps(40);
        Expect(quick < 60 && slow > quick * 1.3f && slow < 200, $"Halbe Drehung: klein {quick * Dt:0.0} s, groß {slow * Dt:0.0} s. Losgelassen bleibt sie, in der Ruhe steht man wieder gerade");
        float Gored(bool turn)
        {
            var t = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Hull, 0, -1), (Kind.Spur, 1, -2)) };
            var foe = Build(5000f);
            (foe.Foe, foe.BeatLength, foe.BeatIn) = (true, 9999f, 9999f);
            // Ohne Puls, sonst schießt das Herz mit.
            t.Player.BeatIn = 9999f;
            t.Foes.Add(foe);
            for (int i = 0; i < 90; i++) { (t.Player.Pos, t.Player.Vel, foe.Pos, foe.Vel) = (Vector2.Zero, new Vector2(i < 45 ? 0 : 400, 0), new Vector2(82, 0), Vector2.Zero); t.Step(Dt, new Input { Aim = foe.Pos, Turn = turn }); }
            return 5000f - foe.Heart.Hp;
        }
        Expect(Gored(false) == 0f && Gored(true) > 1f, "Ein Stoßzahn trifft zur Seite erst, wenn man ihn hindreht");
        int stuck = 0;
        for (int n = 0; n < 12; n++)
        {
            // Lange Körper wirbeln mitten im engsten Gang.
            var t = new Sim(1, false) { Phase = Phase.Fight, Ground = Terrain.Make((Place)(n % 7), 3, new Random(n), false, false) };
            for (int i = 0; i < 9; i++) t.Player.Put(Kind.Hull, new Vector2I(i % 2 == 0 ? i / 2 + 1 : -i / 2 - 1, 0));
            t.Player.Flow();
            t.Foes.Add(Dummy(t, 5000f));
            var link = t.Ground.Cave.Links.MinBy(l => l.w);
            var mid = (t.Ground.Cave.Halls[link.a].Pos + t.Ground.Cave.Halls[link.b].Pos) / 2f;
            t.Player.Pos = mid;
            for (int i = 0; i < 480; i++) t.Step(Dt, new Input { Aim = t.Player.Pos + Vector2.FromAngle(i * 0.06f) * 200f, Turn = true });
            // Ein Stück den Gang entlang zu treiben ist in Ordnung, in oder durch den Fels nicht.
            if (!t.Player.Pos.IsFinite() || t.Player.Pos.DistanceTo(mid) > 480f || t.Ground.Cave.Room(t.Player.Pos) < 60f) stuck++;
        }
        Expect(stuck == 0, $"Drehen im engen Gang schiebt niemanden durch die Wand ({stuck} von 12)");

        // Schwung
        var calm = new Sim(1, false) { Phase = Phase.Fight };
        calm.Foes.Add(Dummy(calm, 5000f));
        for (int i = 0; i < 90; i++) calm.Step(Dt, new Input { Move = Vector2.Right });
        float cruise = calm.Player.Vel.Length();
        calm.Step(Dt, new Input { Move = Vector2.Right, Dash = true });
        for (int i = 0; i < 20; i++) calm.Step(Dt, new Input { Move = Vector2.Down });
        Expect(calm.Player.Vel.Length() > cruise * 1.2f && calm.Player.Vel.Y > calm.Player.Vel.X, "Mit Schwung nimmt man das Tempo mit in die Kurve");
        var reef = new Sim(1);
        for (int i = 0; i < 80; i++) reef.Step(Dt, new Input());
        reef.Player.Pos = new Vector2(-330, 0);
        reef.Player.Vel = new Vector2(-700, 0);
        reef.Events.Clear();
        for (int i = 0; i < 30; i++) reef.Step(Dt, new Input());
        Expect(reef.Player.Vel.X > 0f && reef.Events.Any(e => e.Kind == FxKind.Bounce), "Mit Tempo prallt man von der Wand ab");
        reef.Player.Pos = reef.Ground.Rings[0].Pos - reef.Ground.Rings[0].Dir * 60f;
        reef.Player.Vel = reef.Ground.Rings[0].Dir * 260f;
        reef.Events.Clear();
        for (int i = 0; i < 150; i++) reef.Step(Dt, new Input { Move = (reef.Ground.Rings.FirstOrDefault(r => r.Wait <= 0f)?.Pos ?? reef.Player.Pos + Vector2.Right) - reef.Player.Pos });
        Expect(reef.Events.Count(e => e.Kind == FxKind.Ring) == reef.Ground.Rings.Count && reef.Pearls + reef.Loose.Count == 1, "Eine ganze Ringkette bringt eine Perle");
        var wall = reef.Ground.Rocks.First(r => r.Brittle);
        reef.Player.Pos = wall.Pos - new Vector2(wall.R + 40f, 0);
        reef.Player.Vel = Vector2.Zero;
        for (int i = 0; i < 60; i++) reef.Step(Dt, new Input { Move = Vector2.Right });
        bool held = reef.Ground.Rocks.Contains(wall);
        for (int i = 0; i < 60; i++) reef.Step(Dt, new Input { Move = Vector2.Right, Dash = true });
        Expect(held && !reef.Ground.Rocks.Contains(wall), "Brüchiger Fels hält, bis man mit Schub kommt");

        // Teile, die auf den Schub antworten
        Sim Charge(params (Kind k, int q, int r)[] parts)
        {
            var c = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, parts) };
            c.Player.BeatIn = 999f;
            c.Foes.Add(Dummy(c, 260f));
            c.Foes[0].Asleep = false;
            foreach (var p in c.Foes[0].Parts.Values) p.Hp = p.MaxHp = 9999f;
            var at = c.Foes[0].Pos;
            for (int i = 0; i < 80; i++) { c.Foes[0].Pos = at; c.Step(Dt, new Input { Move = Vector2.Right, Dash = i == 0, Aim = new Vector2(900, 0) }); }
            return c;
        }
        float Dealt(Sim c) => c.Foes[0].Parts.Values.Sum(p => p.MaxHp - p.Hp);
        var bare = Charge((Kind.Hull, 1, 0));
        var tusk = Charge((Kind.Spur, 1, 0));
        Expect(Dealt(tusk) > Dealt(bare) + 2f && tusk.Events.Any(e => e.Kind == FxKind.Ram), $"Stoßzahn trifft beim Schub ({Dealt(tusk):0.0} statt {Dealt(bare):0.0})");
        var narwhal = Charge((Kind.Narwhal, 1, 0));
        Expect(Dealt(narwhal) > Dealt(tusk) * 1.3f && narwhal.Player.Pos.X > narwhal.Foes[0].Pos.X, $"Narwal schießt durch Gegner hindurch ({Dealt(narwhal):0.0}, {narwhal.Player.Pos.X - narwhal.Foes[0].Pos.X:0} dahinter)");
        var jet = Charge((Kind.Jet, -1, 0));
        Expect(jet.Events.First(e => e.Kind == FxKind.Jet).To.X < 0f && jet.Player.TopSpeed <= bare.Player.TopSpeed * 1.2f, "Düse stößt nach hinten aus");
        var far = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Jet, -1, 0)) };
        var near = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Hull, -1, 0)) };
        foreach (var c in new[] { far, near }) { c.Foes.Add(Dummy(c, 5000f)); for (int i = 0; i < 40; i++) c.Step(Dt, new Input { Move = Vector2.Right, Dash = i == 0 }); }
        Expect(far.Player.Pos.X > near.Player.Pos.X * 1.05f && far.DashReady > near.DashReady, "Düse macht den Schub weiter und schneller bereit");
        var wake = Charge((Kind.Wake, -1, 0));
        Expect(wake.Shots.Count(x => x.Trail) > 4 || wake.Events.Count(e => e.Kind == FxKind.Hit) > bare.Events.Count(e => e.Kind == FxKind.Hit), "Nesselschweif hinterlässt eine Spur");
        Expect(Charge((Kind.Comet, -1, 0)).Shots.Where(x => x.Trail).All(x => x.Hot && x.Damage > 0f), "Komet zieht einen Feuerschweif");
        var ink = Charge((Kind.Ink, -1, 0));
        ink.Clouds.Add(new Cloud { Pos = new Vector2(-300, 0), R = 80f, Life = 1f });
        ink.Shots.Add(new Shot { Pos = new Vector2(-300, 0), Vel = Vector2.Left, Life = 2f, Damage = 1f, Foe = true });
        ink.Shots.Add(new Shot { Pos = new Vector2(-300, 5), Vel = Vector2.Left, Life = 2f, Damage = 1f });
        bool made = ink.Events.Any(e => e.Kind == FxKind.Ink);
        ink.Step(Dt, new Input());
        Expect(made && ink.Shots.Count(x => x.Pos.X < -290f && x.Pos.X > -310f) == 1, "Tinte verschluckt nur fremde Geschosse");
        var line = new Sim(1, false) { Phase = Phase.Fight, Player = Build(50f, (Kind.Line, 1, 0)) };
        line.Foes.Add(Dummy(line, 5000f));
        line.Shots.Add(new Shot { Pos = new Vector2(25, -120), Vel = new Vector2(0, 300), Life = 3f, Damage = 1f, Foe = true });
        line.Shots[0].Pos += new Vector2(40, 0);
        for (int i = 0; i < 60; i++) line.Step(Dt, new Input());
        Expect(line.Events.Any(e => e.Kind == FxKind.Graze), "Seitenlinie spürt knappe Geschosse");

        Giants();
        // Das Ende
        var end = new Sim(3) { Depth = 10, Stones = 2 };
        end.Routes = HeartOfTheSea.Foes.Routes(Tuning.Final, 3, 2);
        end.Dive(0);
        end.Player.Heart.Hp = end.Player.Heart.MaxHp = 9999f;
        (end.Foes[0].Heart.Hp, end.Foes[0].Stage) = (0.1f, 2);
        for (int i = 0; i < 400 && !end.Won; i++) { if (end.Foes.Count > 0) end.Shots.Add(new Shot { Pos = end.Foes[0].Pos, Vel = Vector2.Down, Life = 0.2f, Damage = 5f }); end.Step(Dt, new Input()); }
        Expect(end.Won && end.Routes.Count >= 2, "Das Herz der Tiefe zu besiegen gewinnt das Spiel, danach geht es endlos weiter");
        var start = Sim.Load(new Sim(4).Save());
        Expect(start.Ground.Cave.Halls.Count == 3 && start.Ground.Rings.Count > 0, "Auch ein geladenes Riff hat seine Übungsstrecke");
    }

    /// <summary>Ein Boss in seiner Halle, wach, gegenüber einem Körper, der viel aushält.</summary>
    private static (Sim s, Body boss) Giant(int depth, float away = 420f)
    {
        var s = new Sim(9) { Depth = depth - 1, Stones = 2 };
        s.Routes = HeartOfTheSea.Foes.Routes(depth, 9, 2);
        s.Dive(0);
        s.Loot.Clear();
        s.Ground.Jellies.Clear();
        s.Player.Heart.Hp = s.Player.Heart.MaxHp = 1e6f;
        var boss = s.Foes[0];
        var hall = s.Ground.Cave.Of(HallKind.Fight).Last();
        (boss.Pos, s.Player.Pos) = (hall.Pos, s.Ground.Cave.Inside(hall.Pos + new Vector2(away, 0), 60f));
        boss.Asleep = false;
        return (s, boss);
    }

    private static void Giants()
    {
        // Laich im Strudel
        var (mill, deep) = Giant(Tuning.Final, 600f);
        foreach (var p in deep.Parts.Values.Where(p => p.Kind != Kind.Heart).ToArray()) p.Hp = p.MaxHp = 1e5f;
        mill.Step(Dt, new Input());
        for (int i = 0; i < 6; i++) mill.Eggs.Add(new Egg { Pos = mill.Ground.Cave.Inside(deep.Pos + Vector2.FromAngle(i * 1.05f + 0.3f) * 330f, 20f), Damage = 1f });
        int hits = 0;
        for (int i = 0; i < 540; i++) { mill.Step(Dt, new Input()); hits += mill.Events.Count(e => e.Kind == FxKind.Boom); mill.Events.Clear(); }
        Expect(hits >= 4, $"Der Strudel zieht Laich in das Herz der Tiefe hinein ({hits} von 6 gezündet)");
        var river = Range(300, 0f).s;
        river.Ground.Streams.Add(new Stream { A = new Vector2(-500, 200), B = new Vector2(900, 200), Width = 90f });
        river.Eggs.Add(new Egg { Pos = new Vector2(0, 200), Damage = 1f });
        for (int i = 0; i < 60; i++) river.Step(Dt, new Input());
        Expect(river.Eggs.Count == 1 && river.Eggs[0].Pos.X > 150f, $"Strömung trägt Laich fort ({river.Eggs.FirstOrDefault()?.Pos.X:0} Pixel in einer Sekunde)");
        river.Shots.Add(new Shot { Pos = new Vector2(0, 200), Life = 2f, Trail = true, Damage = 1f });
        for (int i = 0; i < 60; i++) river.Step(Dt, new Input());
        Expect(river.Shots.Any(x => x.Trail && x.Pos.X > 150f), "Strömung trägt auch die Kielspur fort");

        // Jeder Boss durchläuft alle Abschnitte, auch bei riesigem Schaden
        foreach (int depth in new[] { Tuning.MidBoss, Tuning.Depths, Tuning.Final })
        {
            var (s, boss) = Giant(depth);
            int stages = Sim.Stages(boss), rages = 0;
            float walked = 0f;
            var was = boss.Pos;
            for (int i = 0; i < 60 * 40 && s.Phase == Phase.Fight; i++)
            {
                if (i > 480 && i % 90 == 0 && boss.Alive) s.Shots.Add(new Shot { Pos = boss.Pos, Vel = Vector2.Down * 0.1f, Life = 0.1f, Damage = 1e6f });
                s.Step(Dt, new Input());
                walked += boss.Pos.DistanceTo(was);
                was = boss.Pos;
                rages += s.Events.Count(e => e.Kind == FxKind.Rage);
                s.Events.Clear();
            }
            Expect(rages == stages - 1 && s.Phase == Phase.Calm && s.Foes.Count == 0, $"{boss.Name}: {stages} Abschnitte, keiner lässt sich überspringen, danach ist Ruhe");
            Expect(walked > 300f, $"{boss.Name} bewegt sich ({walked:0} Pixel)");
        }

        // Der Leviathan rennt gegen die Wand und ist dann verwundbar
        var (hunt, whale) = Giant(Tuning.Depths);
        bool aimed = false, crashed = false;
        for (int i = 0; i < 60 * 20 && whale.Act != Act.Daze; i++) { hunt.Step(Dt, new Input { Move = whale.Act is Act.Aim or Act.Charge ? new Vector2(0, 1) : Vector2.Zero }); aimed |= whale.Act == Act.Aim; crashed |= hunt.Events.Any(e => e.Kind == FxKind.Crash); hunt.Events.Clear(); }
        int beats = whale.Beats;
        for (int i = 0; i < 60; i++) hunt.Step(Dt, new Input());
        Expect(aimed && crashed && whale.Act == Act.Daze && whale.Beats == beats, "Der Leviathan holt aus, prallt gegen Fels und ist benommen");

        // Die Mutter frisst, was bei ihr ankommt
        var (nest, mother) = Giant(Tuning.MidBoss);
        nest.Step(Dt, new Input());
        mother.Heart.Hp = Sim.Floor(mother);
        nest.Step(Dt, new Input());
        int young = nest.Foes.Count(f => f.Brood);
        foreach (var p in mother.Parts.Values.Where(p => p.Step >= 2).Take(8).ToArray()) mother.Parts.Remove(p.At);
        mother.Flow();
        int thin = mother.Size, eaten = 0;
        for (int i = 0; i < 60 * 14 && eaten == 0; i++) { nest.Step(Dt, new Input()); eaten += nest.Events.Count(e => e.Kind == FxKind.Gulp); nest.Events.Clear(); }
        Expect(young == 3 && eaten > 0 && mother.Size > thin - 3, $"Die Brutmutter ruft {young} Larven und wächst an ihnen");
        mother.Stage = 1;
        mother.Heart.Hp = 0.01f;
        nest.Shots.Add(new Shot { Pos = mother.Pos, Vel = Vector2.Down * 0.1f, Life = 0.1f, Damage = 1e6f });
        mother.Safe = 0f;
        for (int i = 0; i < 30; i++) nest.Step(Dt, new Input());
        Expect(nest.Foes.Count == 0, "Mit der Mutter vergeht die Brut");
    }

    /// <summary>Wer den Leviathan besiegt hat, versucht das Herz der Tiefe.</summary>
    private static void Deep(Sim[] runs)
    {
        Parallel.ForEach(runs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount / 2) }, s =>
        {
            var bot = new Bot(Plan.Builder, s.Seed);
            s.Learn(0);
            for (int k = 0; k < 40; k++) if (bot.Melt(s) is not { } melt || !s.Fuse(melt)) if (!bot.Build(s)) break;
            while (bot.Polish(s) is { } at && s.Refine(at)) { }
            (s.Stones, s.Routes, s.Time) = (4, HeartOfTheSea.Foes.Routes(Tuning.Depths + 1, s.Seed, 4), 0f);
            s.Dive(0);
            while (s.Phase == Phase.Fight && s.Time < 400f)
            {
                var input = bot.Next(s);
                for (int k = 0; k < 6 && s.Phase == Phase.Fight; k++) { s.Step(Dt, input); input.Dash = false; s.Events.Clear(); }
            }
        });
        int beaten = runs.Count(s => s.Phase == Phase.Calm);
        GD.Print($"Herz der Tiefe: {beaten}/{runs.Length} besiegt, im Mittel {runs.Average(s => s.Time):0} s");
        Expect(beaten > 0 && beaten < runs.Length, "Das Herz der Tiefe ist schaffbar, aber nicht geschenkt");
    }

    /// <summary>Nur die Bosskämpfe: jede Bauweise spielt bis davor, dann zählt allein dieser Kampf. Zeigt Dauer, Abschnitte und Verluste.</summary>
    public static int Bosses(int runs, int last = Tuning.Final)
    {
        _failed = 0;
        var plans = Enum.GetValues<Plan>().Where(p => p is Plan.Builder or >= Plan.Harpoon).ToArray();
        var names = new Dictionary<int, string> { [Tuning.MidBoss] = "Brutmutter", [Tuning.Depths] = "Leviathan", [Tuning.Final] = "Herz der Tiefe" };
        var fights = new System.Collections.Concurrent.ConcurrentBag<(Plan plan, int depth, bool won, float time, float[] stages, int lost, int size, int crashes)>();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(Enumerable.Range(0, plans.Length * runs), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount * 2 / 3) }, job =>
        {
            var plan = plans[job / runs];
            var s = new Sim(job % runs + 100);
            var bot = new Bot(plan, s.Seed);
            while (s.Phase == Phase.Calm && s.Depth < last && s.Time < 2500f)
            {
                s.Learn(0);
                for (int k = 0; k < 30; k++) if (bot.Melt(s) is not { } melt || !s.Fuse(melt)) if (!bot.Build(s)) break;
                while (bot.Polish(s) is { } at && s.Refine(at)) { }
                // Wer unterwegs stirbt, versucht dieselbe Tiefe noch einmal, damit genug Kämpfe zusammenkommen.
                string save = s.Save();
                bool boss = names.ContainsKey(s.Depth + 1);
                for (int trial = 0; trial < 3; trial++)
                {
                    s.Dive(bot.Choose(s));
                    float from = s.Time;
                    int lost = s.Lost, size = s.Player.Size, crashes = 0;
                    var stages = new float[3];
                    var big = s.Foes.Find(f => f.Boss != Boss.None);
                    while (s.Phase == Phase.Fight && s.Time < from + 180f)
                    {
                        var input = bot.Next(s);
                        for (int k = 0; k < 6 && s.Phase == Phase.Fight; k++)
                        {
                            s.Step(Dt, input);
                            input.Dash = false;
                            if (big is { Asleep: false, Alive: true }) stages[big.Stage] += Dt;
                            crashes += s.Events.Count(e => e.Kind == FxKind.Crash);
                            s.Events.Clear();
                        }
                    }
                    bool won = s.Phase == Phase.Calm;
                    if (boss && trial == 0) fights.Add((plan, s.Depth, won, stages.Sum(), stages, s.Lost - lost, size, crashes));
                    if (won) break;
                    s = Sim.Load(save);
                    // Beim letzten Versuch geschenkt.
                    if (trial == 1) (s.Player.Heart.Hp, s.Player.Heart.MaxHp, s.Player.Tough) = (4000f, 4000f, 8f);
                    if (trial == 1) foreach (var p in s.Player.Parts.Values) if (p.Kind != Kind.Heart) (p.Hp, p.MaxHp) = (p.MaxHp * 8f, p.MaxHp * 8f);
                }
                // Selbst geschenkt nicht geschafft: Dieser Durchgang endet hier.
                if (s.Save() == save) break;
            }
        });
        foreach (int depth in names.Keys.Where(d => d <= last))
        {
            var all = fights.Where(f => f.depth == depth).ToArray();
            if (all.Length == 0) { Expect(false, $"{names[depth]}: kein Kampf"); continue; }
            var won = all.Where(f => f.won).ToArray();
            GD.Print($"{names[depth]}: {won.Length * 100 / all.Length} % von {all.Length} gewonnen, {(won.Length > 0 ? won.Average(f => f.time) : 0f):0} s ({(won.Length > 0 ? $"{won.Min(f => f.time):0} bis {won.Max(f => f.time):0}" : "")}), Abschnitte {string.Join(" / ", Enumerable.Range(0, 3).Select(i => $"{won.Select(f => f.stages[i]).DefaultIfEmpty().Average():0}"))} s, verlorene Teile {all.Average(f => f.lost):0} von {all.Average(f => f.size):0}, gegen die Wand {all.Average(f => f.crashes):0.0}; nicht fertig {all.Count(f => !f.won && f.time > 150f)}, gestorben nach Abschnitt {string.Join(" ", Enumerable.Range(0, 3).Select(i => all.Count(f => !f.won && f.stages[i] > 0f && (i == 2 || f.stages[i + 1] <= 0f))))}");
            GD.Print($"   {string.Join(", ", plans.Select(p => $"{p} {all.Count(f => f.plan == p && f.won) * 100 / Math.Max(1, all.Count(f => f.plan == p))} %"))}");
        }
        return Finish();
    }

    /// <summary>Alle Bauweisen, oder zum schnellen Nachstimmen nur einzelne.</summary>
    public static int Balance(int runs, params Plan[] only)
    {
        _failed = 0;
        var won = new int[Enum.GetValues<Plan>().Length];
        var plans = Enum.GetValues<Plan>();
        var melted = new int[plans.Length * runs];
        var all = new (Sim s, float[] fights)[plans.Length * runs];
        // Einzeln verteilt, sonst wartet am Ende alles auf den längsten Block.
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(Enumerable.Range(0, all.Length), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount * 2 / 3) }, job =>
            {
                var plan = plans[job / runs];
                if (only.Length > 0 && !only.Contains(plan)) return;
                int i = job % runs;
                var s = new Sim(i);
                var bot = new Bot(plan, i);
                var fights = new float[Tuning.Depths + 1];
                float calm = 0f;
                var seen = (0, 0, 0, -1);
                var input = new Input();
                while (s.Phase != Phase.Dead && !(s.Phase == Phase.Calm && s.Depth >= Tuning.Depths) && s.Time < Limit)
                {
                    if (s.Phase == Phase.Calm)
                    {
                        s.Learn(0);
                        var stock = (s.Depth, s.Loot.Count, s.Pearls, s.Songs.Count);
                        if (stock != seen)
                        {
                            for (int k = 0; k < 30; k++) if (bot.Melt(s) is { } melt && s.Fuse(melt)) melted[job]++; else if (!bot.Build(s)) break;
                            while (bot.Polish(s) is { } at && s.Refine(at)) { }
                            seen = (s.Depth, s.Loot.Count, s.Pearls, s.Songs.Count);
                        }
                        if (bot.Goal(s) != null && calm < 30f)
                        {
                            for (int k = 0; k < 30 && s.Phase == Phase.Calm; k++) { s.Step(Dt, bot.Next(s)); calm += Dt; s.Events.Clear(); }
                            continue;
                        }
                        calm = 0f;
                        s.Dive(bot.Choose(s));
                    }
                    for (int k = 0; k < 6 && s.Phase == Phase.Fight; k++)
                    {
                        if (k == 0) input = bot.Next(s);
                        s.Step(Dt, input);
                        fights[s.Depth] += Dt;
                        input.Dash = false;
                        s.Events.Clear();
                    }
                }
                if (s.Time >= Limit) GD.Print($"   fest: {plan} {i} hier {fights[s.Depth]:0} s T{s.Depth} {s.Ground.Place} Teile {s.Player.Size} Waffen {s.Player.Parts.Values.Count(p => Parts.Of(p.Kind).Weapon)} bei {s.Player.Pos}, gegen {string.Join("; ", s.Foes.Select(f => $"{f.Name} {f.Size} bei {f.Pos} Herz {f.Heart.Hp:0}: {string.Join(" ", f.Parts.Values.GroupBy(p => p.Kind).Select(g => $"{g.Key}{g.Count()}"))}"))}");
                all[job] = (s, fights);
            });
        foreach (var plan in only)
        {
            int past = all.Skip((int)plan * runs).Take(runs).Count(e => e.s.Phase == Phase.Calm);
            GD.Print($"{plan}: {past * 100 / runs} % am Leviathan vorbei");
            Expect(past * 2 >= runs, $"{plan} trägt einen ganzen Durchgang");
        }
        if (only.Length > 0) return Finish();
        foreach (var plan in plans)
        {
            var ends = all[((int)plan * runs)..(((int)plan + 1) * runs)];
            won[(int)plan] = ends.Count(e => e.s.Phase == Phase.Calm);
            if (plan == Plan.Builder) Deep(ends.Where(e => e.s.Phase == Phase.Calm).Select(e => e.s).ToArray());
            GD.Print($"{plan}: {won[(int)plan]}/{runs} am Leviathan vorbei, gestorben in {string.Join(" ", Enumerable.Range(1, Tuning.Depths).Select(d => $"T{d}:{ends.Count(e => e.s.Phase == Phase.Dead && e.s.Depth == d)}"))}, " +
                     $"Kampfzeit {ends.Average(e => e.s.Time):0} s, Zeit um {ends.Count(e => e.s.Time >= Limit)}, je Tiefe {string.Join(" ", Enumerable.Range(1, Tuning.Depths).Select(d => $"{ends.Where(e => e.fights[d] > 0).Select(e => e.fights[d]).DefaultIfEmpty().Average():0}"))} s, " +
                     $"Teile {ends.Average(e => e.s.Player.Parts.Count):0}, verloren {ends.Average(e => e.s.Lost):0}, Steine {ends.Average(e => e.s.Stones):0.0}, verschmolzen {melted.Skip((int)plan * runs).Take(runs).Average():0.0}");
        }
        Expect(won[(int)Plan.Builder] >= runs / 4, "Wer sinnvoll baut, kann den Leviathan besiegen");
        Expect(won[(int)Plan.Builder] <= runs * 0.9f, "Sinnvoll bauen allein ist keine Garantie");
        Expect(won[(int)Plan.Nothing] == 0, "Ohne Bauen geht es nicht");
        Expect(won[(int)Plan.GunsOnly] * 2 <= won[(int)Plan.Builder], "Nur Waffen anbauen ist deutlich schlechter");
        Expect(won[(int)Plan.HullOnly] == 0, "Nur Panzer anbauen reicht nicht");
        var builds = Enum.GetValues<Plan>().Where(p => p >= Plan.Harpoon).OrderByDescending(p => won[(int)p]).ToArray();
        // Zählt, womit am Ende wirklich geschossen wird, gewichtet nach Pulsstärke. Verschmolzene zählen zu ihrer Waffe.
        var shares = new Dictionary<Plan, float>();
        foreach (var plan in builds)
        {
            var guns = all[((int)plan * runs)..(((int)plan + 1) * runs)].Where(e => e.s.Phase == Phase.Calm).SelectMany(e => e.s.Player.Parts.Values)
                .Where(p => p.Kind != Kind.Heart && Parts.Of(p.Kind).Weapon).GroupBy(p => Bot.Root(p.Kind)).ToDictionary(g => g.Key, g => g.Sum(p => p.In.Power * (Recipes.Fused(p.Kind) ? 3f : 1f)));
            float sum = guns.Values.Sum();
            shares[plan] = sum > 0f ? guns.GetValueOrDefault(Enum.Parse<Kind>(plan.ToString())) / sum : 0f;
            GD.Print($"   {plan}: {string.Join(", ", guns.OrderByDescending(g => g.Value).Take(4).Select(g => $"{g.Key} {g.Value * 100 / sum:0} %"))}");
        }
        GD.Print($"Bauweisen: {string.Join(", ", builds.Select(p => $"{p} {won[(int)p] * 100 / runs} %"))}");
        int low = builds.Min(p => won[(int)p]), high = builds.Max(p => won[(int)p]);
        Expect(low * 2 >= runs, "Jede Waffe trägt einen ganzen Durchgang");
        Expect(high - low <= runs * 0.35f, "Keine Waffe ist den anderen weit voraus");
        Expect(builds.All(p => shares[p] >= 0.15f), "Jede Bauweise kämpft mit ihrer eigenen Waffe");
        return Finish();
    }
}
