using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HeartOfTheSea;

/// <summary>Spielt mit echten Tasten- und Mausereignissen und speichert Bilder. Aufrufe stehen in docs/ENTWICKLUNG.md.</summary>
public partial class Autoplay : Node
{
    public Main Game;
    public string Folder;
    /// <summary>"a" prüft Einstieg, Bauen und Menüs, "b" lässt den Bot einen Durchgang spielen, "c" zeigt alle Orte und schneidet den Ton mit, "d" prüft Schwung, Ringe, Schub-Teile und das Ende.</summary>
    public string Part;
    private int _shot;
    private Sim S => Game.Sim;

    public override async void _Ready()
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(Folder);
            await Seconds(0.4f);
            if (Part == "b") await Run(); else if (Part == "c") await Tour(); else if (Part == "d") await Flying(); else if (Part == "e") await Giants(); else if (Part == "f") await Film(); else if (Part == "t") await Speed(); else await Steps();
        }
        catch (System.Exception e) { GD.PushError(e.ToString()); }
        GetTree().Quit();
    }

    private async Task Steps()
    {
        await Seconds(1.5f);
        Check(S.Phase == Phase.Calm && S.Depth == 0 && !Game.ShowRoutes, "Ohne Eingabe passiert nichts");
        await Shot("start");
        await Hold(Key.D, 0.6f);
        Check(S.Player.Pos.X > 40f, "D schwimmt");
        await Seconds(0.8f);
        await Drag(S.Loot.First(l => l.Kind == Kind.Amp), new Vector2I(-1, 0), "ziehen");
        Check(S.Player.Parts.TryGetValue(new(-1, 0), out var amp) && amp.Kind == Kind.Amp, "Verstärker lässt sich mit der Maus andocken");
        await Move(new Vector2(640, 560));
        Check(Game.ShowPulse, "Beim ersten Hinweis zum Puls sieht man seinen Weg");
        for (int i = 0; i < 200 && S.Player.BeatLength - S.Player.BeatIn is < 0.09f or > 0.14f; i++) await Frame();
        await Shot("puls");
        await Drag(S.Loot.First(l => l.Kind == Kind.Harpoon), new Vector2I(-2, 0));
        Check(S.Player.Parts.TryGetValue(new(-2, 0), out var gun) && gun.In.Power == 2f, "Harpune dahinter bekommt Stärke 2");
        await Drag(new Vector2I(1, 0), new Vector2I(-2, 1));
        Check(S.Player.Parts.TryGetValue(new(-2, 1), out var moved) && moved.Kind == Kind.Harpoon, "Eigenes Teil lässt sich verschieben");
        int size = S.Player.Size;
        await Click(At(new Vector2I(-2, 1)), MouseButton.Right);
        Check(S.Player.Size == size, "Ein kurzer Rechtsklick lässt den Körper in Ruhe");
        var off = At(new Vector2I(-2, 1)) + new Vector2(-150, 70);
        await Button(At(new Vector2I(-2, 1)), true);
        for (int i = 0; i < 3; i++) await Move(off);
        await Seconds(0.2f);
        Check(Game.Pulling, "Weit genug weggezogen sagt das Spiel, dass sich das Teil löst");
        await Shot("wegziehen");
        await Button(off, false);
        Check(S.Player.Size == size - 1 && Game.ToScreen(S.Loot[^1].Pos).DistanceTo(off) < 40f, "Wegziehen löst ein Teil, es treibt dort weiter");
        await Seconds(1.2f);
        while (S.Loot.Count > 0 && S.Player.Size < S.Cap)
        {
            int before = S.Loot.Count;
            await Drag(S.Loot[0], S.Player.Free().MinBy(c => Body.Offset(c).Length()));
            if (S.Loot.Count == before) break;
        }
        Check(S.Loot.Count == 0, "Alle Teile vom Anfang lassen sich anbauen");
        Check(FileAccess.GetFileAsString(Game.SavePath) == S.Save(), "Der Umbau steht im Spielstand");
        await Frame();
        Check(Game.TeachTurn && Game.Hint.StartsWith("Halt die rechte"), "Danach erklärt das Riff das Drehen");
        await Shot("drehen");
        var there = Game.ToScreen(S.Player.Pos) + new Vector2(260, 20);
        await Button(there, true, MouseButton.Right);
        await Seconds(1.4f);
        await Button(there, false, MouseButton.Right);
        await Seconds(1f);
        Check(S.Player.Front.Dot(Vector2.Right) > 0.98f && !Game.TeachTurn, "Losgelassen bleibt der Körper auch im Riff so stehen, der Hinweis geht weg");
        await Shot("gedreht");
        there = Game.ToScreen(S.Player.Pos) + new Vector2(0, -200);
        await Button(there, true, MouseButton.Right);
        await Seconds(1.4f);
        await Button(there, false, MouseButton.Right);
        await Move(At(new Vector2I(-2, 0)));
        await Seconds(0.3f);
        await Shot("gebaut");
        await Move(At(new Vector2I(-1, 0)));
        await Seconds(0.3f);
        await Shot("dahinter");
        // Beim Versetzen zeigt eine Probe schon vorher, was der Verstärker dort täte.
        var plan = S.Player.Parts.ToDictionary(p => p.Key, p => p.Value.Kind);
        await Button(At(new Vector2I(-1, 0)), true);
        for (int i = 0; i < 3; i++) await Move(At(new Vector2I(1, 0)));
        await Seconds(0.2f);
        Check(Game.Trial is { } trial && trial.part.At == new Vector2I(1, 0) && trial.part.Kind == Kind.Amp && S.Player.Parts.Count == plan.Count && S.Player.Parts.All(p => plan[p.Key] == p.Value.Kind), "Beim Ziehen rechnet eine Probe, ohne am Körper etwas zu ändern");
        await Shot("probe");
        for (int i = 0; i < 3; i++) await Move(At(new Vector2I(-1, 0)));
        await Button(At(new Vector2I(-1, 0)), false);
        await Frame();
        Check(Game.Trial == null && S.Player.Parts.All(p => plan[p.Key] == p.Value.Kind), "Zurückgelegt ist alles wie vorher");
        await Tap(Key.Escape);
        Check(Game.Paused, "Esc macht Pause");
        await Shot("pause");
        var slider = HudLayer.Slider;
        await Move(slider.GetCenter());
        await Button(slider.GetCenter(), true);
        await Move(slider.Position + new Vector2(slider.Size.X * 0.3f, 4));
        await Button(slider.Position + new Vector2(slider.Size.X * 0.3f, 4), false);
        Check(Game.Volume == 3 && FileAccess.GetFileAsString(Game.SavePath.Replace(".save", ".rezepte")).Contains("ton=3"), "Der Ton lässt sich ziehen und bleibt gespeichert");
        await Click(slider.End - new Vector2(1, 4));
        Check(Game.Volume == 10, "Ein Klick stellt den Ton wieder laut");
        await Click(HudLayer.PauseButton(0).GetCenter());
        Check(!Game.Paused, "Weiter beendet die Pause");
        // Dasselbe ohne Maus
        var aimed = new Vector2(700, 600);
        await Move(aimed);
        await Tap(Key.Escape);
        await Tap(Key.Down);
        Check(HudLayer.PauseButton(0).HasPoint(Game.Mouse), "Die erste Pfeiltaste wählt den obersten Knopf");
        await Tap(Key.Down);
        await Tap(Key.Down);
        await Tap(Key.Left);
        Check(Game.Volume == 9, "Pfeil nach links macht leiser");
        await Tap(Key.Right);
        await Shot("tasten");
        await Tap(Key.Up);
        await Tap(Key.Enter);
        Check(Game.Page == Page.Book && Game.Volume == 10, "Enter öffnet das Rezeptbuch");
        await Tap(Key.Up);
        Check(Enumerable.Range(8, 8).Any(i => HudLayer.Card(i).HasPoint(Game.Mouse)), "Im Buch führen die Pfeile zu den Rezepten");
        await Tap(Key.Escape);
        await Tap(Key.Escape);
        await Frame();
        Check(!Game.Paused && Game.Mouse.DistanceTo(aimed) < 2f, $"Danach zielt die Maus wieder dorthin, wo sie stand: {Game.Mouse}, Pause {Game.Paused}");
        await Tap(Key.B);
        Check(Game.Paused && Game.Page == Page.Book && Game.Direct, "B öffnet das Rezeptbuch");
        await Shot("buch_leer");
        await Tap(Key.Escape);
        Check(!Game.Paused, "Esc führt aus dem Buch direkt zurück ins Spiel");
        await Move(HudLayer.RouteBox(0, S.Routes.Count).GetCenter());
        await Seconds(0.2f);
        await Shot("wege");
        await Click(HudLayer.RouteBox(0, S.Routes.Count).GetCenter());
        Check(S.Phase == Phase.Fight && S.Depth == 1 && S.Foes.Count > 0, "Klick auf einen Weg startet den Kampf");
        await Seconds(1.5f);
        await Move(new Vector2(960, 250));
        await Shot("kampf");
        Check(Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Hidden && Game.Aiming && !Game.OnFoe, "Im Kampf zeichnet das Spiel ein Fadenkreuz statt des Mauszeigers");
        Send(Key.A, true);
        await Tap(Key.Space);
        await Seconds(0.1f);
        Check(S.DashReady < 1f, "Leertaste gibt Schub");
        Send(Key.A, false);
        await Seconds(1f);
        Check(S.Foes.All(f => f.Asleep) && S.Player.Heart.Hp == S.Player.Heart.MaxHp, "Schlafende Gegner tun nichts");
        Engine.TimeScale = 4;
        foreach (var f in S.Foes) f.Asleep = false;
        for (int i = 0; i < 6000 && S.Phase == Phase.Fight; i++) { S.Player.Heart.Hp = Mathf.Min(S.Player.Heart.Hp, 2f); await Move(new Vector2(20, 20)); }
        Engine.TimeScale = 1;
        Check(S.Phase == Phase.Dead, "Wer nichts tut, stirbt");
        Check(!FileAccess.FileExists(Game.SavePath), "Nach dem Tod ist der Spielstand weg");
        await Seconds(1.6f);
        await Shot("tot");
        var old = S;
        await Click(HudLayer.EndButton.GetCenter());
        Check(S != old && S.Depth == 0 && S.Phase == Phase.Calm, "Neuer Durchgang startet sofort");
        await Melting();
    }

    /// <summary>Verschmelzen mit echter Maus, Rezeptbuch und alle neuen Zellen im Kampf.</summary>
    private async Task Melting()
    {
        var s = new Sim(12) { Depth = 3, Cap = 16 };
        s.Loot.Clear();
        foreach (var (k, q, r) in new[] { (Kind.Harpoon, 1, 0), (Kind.Harpoon, 2, 0), (Kind.Amp, -1, 0), (Kind.Scatter, -2, 0), (Kind.Hull, 0, 1), (Kind.Fin, 0, -1), (Kind.Eel, 3, 0), (Kind.Repair, 4, 0), (Kind.Fin, 4, -1), (Kind.Hull, 1, 2) }) s.Player.Put(k, new(q, r));
        s.Player.Flow();
        s.Loot.Add(new Loot { Kind = Kind.Frost, Pos = new Vector2(150, -90) });
        s.Routes = Foes.Routes(4, 12);
        Game.Begin(s);
        await Seconds(1.8f);
        Check(Game.Ready.Count == 0, "Ohne dritten Partner leuchtet nichts");
        await Click(At(new Vector2I(-1, 0)));
        Check(s.Player.Parts.TryGetValue(new(-1, 0), out var still) && still.Kind == Kind.Amp && s.Player.Size == 10, "Ein bloßer Klick versetzt nichts");
        await Drag(s.Loot[0], new Vector2I(1, 1), "passt");
        await Seconds(0.3f);
        Check(Game.Ready.Count == 1 && Game.Hint.Contains("golden"), "Drei passende Teile leuchten, ein Hinweis erklärt es");
        await Move(At(new Vector2I(1, 0)));
        await Seconds(0.3f);
        await Shot("leuchten");
        int drifting = s.Loot.Count;
        await Click(At(new Vector2I(1, 0)));
        await Seconds(0.05f);
        Check(s.Player.Size == 9 && s.Loot.Count == drifting && s.Player.Parts.Values.Any(p => p.Slide != Vector2.Zero), "Was am Verschmolzenen hing, rückt nach statt abzufallen");
        await Seconds(0.2f);
        await Shot("nachruecken");
        Check(s.Player.Parts[new(1, 0)].Kind == Kind.Whaler && Game.Known.Contains(Kind.Whaler), "Klick verschmilzt drei Teile, das Rezept steht im Buch");
        await Seconds(0.25f);
        await Seconds(0.4f);
        Check(s.Player.Parts.Values.All(p => p.Slide == Vector2.Zero), "Nach einer guten halben Sekunde sitzt alles");
        await Shot("verschmolzen");
        s.Loot.Add(new Loot { Kind = Kind.Kaleido, Pos = s.Player.Pos + new Vector2(-150, 60) });
        await Frame();
        await Drag(s.Loot[^1], new Vector2I(-1, 1));
        await Seconds(0.05f);
        Check(Game.Known.Contains(Kind.Kaleido), "Eine erbeutete Zelle verrät ihr Rezept");
        await Seconds(0.5f);
        await Tap(Key.Escape);
        var run = S;
        await Click(HudLayer.PauseButton(3).GetCenter());
        Check(S == run && Game.Page == Page.Ask, "Ein neuer Durchgang fragt erst nach");
        await Shot("nachfrage");
        await Click(HudLayer.AskButton(0).GetCenter());
        Check(S == run && Game.Paused && Game.Page == Page.Pause, "Abbrechen führt zurück in die Pause");
        await Click(HudLayer.PauseButton(1).GetCenter());
        Check(Game.Page == Page.Book && !Game.Direct, "Die Pause öffnet das Rezeptbuch");
        await Move(HudLayer.Card(0).GetCenter());
        await Seconds(0.2f);
        await Shot("rezeptbuch");
        await Click(HudLayer.Card(0).GetCenter());
        Check(Game.Paused, "Ein Klick ins Buch beendet die Pause nicht");
        await Click(HudLayer.BackButton.GetCenter());
        Check(Game.Paused && Game.Page == Page.Pause, "Zurück führt in die Pause");
        await Click(HudLayer.PauseButton(3).GetCenter());
        await Click(HudLayer.AskButton(1).GetCenter());
        Check(S != run && S.Depth == 0 && !Game.Paused, "Neu beginnen startet einen neuen Durchgang");
        var all = new Sim(21) { Depth = 6, Cap = 60 };
        foreach (var r in Recipes.All) all.Player.Put(r.Result, all.Player.Free().MinBy(c => Body.Offset(c).Length()));
        all.Player.Heart.Hp = all.Player.Heart.MaxHp = 200f;
        all.Player.Flow();
        all.Routes = Foes.Routes(7, 21);
        Game.Begin(all);
        await Seconds(2.2f);
        await Shot("alle_zellen");
        all.Dive(0);
        for (int i = 0; i < 3; i++)
        {
            for (float end = all.Time + 1.6f; all.Time < end && all.Phase == Phase.Fight && all.Foes.Count > 0;) { await Move(Game.ToScreen(all.Foes[0].Pos)); all.Player.Pos = all.Player.Pos.MoveToward(all.Foes[0].Pos + new Vector2(-190, 60), 6f); await Frame(); }
            for (int k = 0; k < 120 && !all.Shots.Any(x => x.Pierce > 0 && !x.Foe && x.Life < 0.45f); k++) await Frame();
            await Shot("alle_kampf");
        }
    }

    /// <summary>Hält die Tasten, die zu einer Richtung passen.</summary>
    private void Steer(Vector2 way)
    {
        Send(Key.A, way.X < -0.38f);
        Send(Key.D, way.X > 0.38f);
        Send(Key.W, way.Y < -0.38f);
        Send(Key.S, way.Y > 0.38f);
    }

    /// <summary>Schwimmt mit echten Tasten zu einem Punkt.</summary>
    private async Task SwimTo(Vector2 goal, float near, bool dash = false, float limit = 9f)
    {
        for (float end = S.Time + limit; S.Time < end && S.Player.Pos.DistanceTo(goal) > near;)
        {
            Steer((S.Ground.Cave.Way(S.Player.Pos, goal).next - S.Player.Pos).Normalized());
            if (dash && S.DashReady >= 1f) await Tap(Key.Space); else await Frame();
        }
    }

    private async Task Flying()
    {
        // Riff: Ringe, Schub, brüchiger Fels
        await Seconds(0.8f);
        await Shot("ziel");
        await SwimTo(new Vector2(120, -30), 60f);
        await SwimTo(S.Ground.Rings[^1].Pos + S.Ground.Rings[^1].Dir * 40f, 40f, true);
        await Shot("ringe");
        Check(S.Ground.Rings.Count(r => r.Wait > 0f) >= S.Ground.Rings.Count - 1, $"Blasenringe durchschwommen: {S.Ground.Rings.Count(r => r.Wait > 0f)} von {S.Ground.Rings.Count}");
        await SwimTo(S.Ground.Cave.Halls[2].Pos + new Vector2(40, 10), 40f, true);
        Release();
        await Seconds(1.2f);
        Check(!S.Ground.Rocks.Any(r => r.Brittle), "Ein Schub zerbricht den brüchigen Fels");
        Check(S.Pearls >= 2, $"Dahinter liegen Perlen: {S.Pearls}");
        await Shot("nische");
        // Schub-Teile gegen eine wache Gruppe
        foreach (var (name, parts) in new[] { ("stoss", new[] { Kind.Spur, Kind.Spur, Kind.Jet, Kind.Jet }), ("nessel", new[] { Kind.Wake, Kind.Wake, Kind.Comet, Kind.Jet }), ("tinte", new[] { Kind.Ink, Kind.Line, Kind.Narwhal, Kind.Harpoon }) })
        {
            var s = new Sim(31) { Depth = 4, Cap = 40 };
            foreach (var k in parts.Concat(new[] { Kind.Hull, Kind.Fin, Kind.Amp, Kind.Fin })) s.Player.Put(k, s.Player.Free().MinBy(c => Body.Offset(c).Length() + c.X * 0.1f));
            s.Player.Heart.Hp = s.Player.Heart.MaxHp = 90f;
            s.Player.Flow();
            s.Routes = Foes.Routes(5 + (name == "tinte" ? 1 : -1), 31);
            Game.Begin(s);
            s.Dive(0);
            await Seconds(0.4f);
            if (name == "stoss") await Shot("schlaf");
            var foe = s.Foes.MinBy(f => f.Group);
            s.Player.Pos = s.Ground.Cave.Inside(foe.Pos + (s.Player.Pos - foe.Pos).Normalized() * 480f, 90f);
            await Seconds(0.5f);
            if (name == "stoss") Check(!foe.Asleep, "Wer nah herankommt, weckt die Gruppe");
            for (int i = 0; i < 4 && s.Phase == Phase.Fight && s.Foes.Count > 0; i++)
            {
                var near = s.Foes.MinBy(f => f.Pos.DistanceTo(s.Player.Pos));
                await Move(Game.ToScreen(near.Pos));
                Steer((near.Pos - s.Player.Pos).Normalized());
                await Tap(Key.Space);
                await Seconds(0.28f);
                if (i is 1 or 3) await Shot(name);
                Steer((s.Player.Pos - near.Pos).Normalized().Rotated(1.2f));
                await Seconds(0.7f);
            }
            Release();
        }
        // Drehen mit der rechten Maustaste
        var d = new Sim(31) { Depth = 4, Cap = 40 };
        foreach (var (k, q, r) in new[] { (Kind.Spur, 0, -1), (Kind.Spur, 1, -1), (Kind.Harpoon, 1, 0), (Kind.Harpoon, -1, 0), (Kind.Jet, 0, 1), (Kind.Jet, -1, 1), (Kind.Spur, 1, -2), (Kind.Whaler, -1, 2) }) d.Player.Put(k, new(q, r), k == Kind.Harpoon ? 2 : 1);
        d.Player.Heart.Hp = d.Player.Heart.MaxHp = 90f;
        d.Player.Flow();
        d.Routes = Foes.Routes(5, 31);
        Game.Begin(d);
        d.Dive(0);
        d.Kills = 1;
        await Seconds(3.6f);
        Check(Game.Hint.StartsWith("Halt die rechte"), "Ein Hinweis erklärt das Drehen");
        await Shot("gerade");
        var side = new Vector2(1010, 420);
        await Move(side);
        await Button(side, true, MouseButton.Right);
        await Seconds(0.3f);
        await Shot("dreht");
        await Seconds(1.2f);
        var way = (side - Game.ToScreen(d.Player.Pos)).Normalized();
        Check(Game.Turning && d.Player.Front.Dot(way) > 0.99f, "Rechte Maustaste halten dreht das Vorne zum Fadenkreuz");
        await Button(side, false, MouseButton.Right);
        int parts9 = d.Player.Size;
        await Seconds(0.4f);
        Check(!Game.Turning && d.Player.Front.Dot(way) > 0.98f && d.Player.Size == parts9, "Loslassen lässt den Körper so stehen und löst nichts");
        await Move(At(new Vector2I(1, -2)));
        await Shot("gedreht");
        Check(Game.HoverPart?.At == new Vector2I(1, -2), "Die Maus findet ein gedrehtes Teil");
        d.Loot.Add(new Loot { Kind = Kind.Frost, Pos = d.Player.Pos + new Vector2(-120, 60), Life = 99f });
        await Frame();
        await Drag(d.Loot[^1], new Vector2I(2, -2));
        Check(d.Player.Parts.TryGetValue(new(2, -2), out var iced) && iced.Kind == Kind.Frost, "Am gedrehten Körper lässt sich anbauen");
        var off = At(new Vector2I(2, -2)) + new Vector2(220, 60);
        await Button(At(new Vector2I(2, -2)), true);
        for (int i = 0; i < 3; i++) await Move(off);
        await Button(off, false);
        Check(!d.Player.Parts.ContainsKey(new(2, -2)), "Auch am gedrehten Körper löst Wegziehen ein Teil");
        d.Foes.Clear();
        for (int i = 0; i < 600 && d.Phase == Phase.Fight; i++) await Frame();
        await Seconds(1.8f);
        Check(d.Player.Angle == 0f, "In der Ruhe steht der Körper wieder gerade");
        await Shot("ruhe_gerade");
        // Das Ende
        var last = new Sim(77) { Depth = 10, Cap = 50, Stones = 3, Kills = 61, Lost = 44, Time = 1264f };
        foreach (var k in new[] { Kind.Whaler, Kind.Amp, Kind.Storm, Kind.Bulwark, Kind.Fin, Kind.Jet, Kind.Echo, Kind.Harpoon, Kind.Fin, Kind.Coral, Kind.Spur, Kind.Shield }) last.Player.Put(k, last.Player.Free().MinBy(c => Body.Offset(c).Length()));
        last.Player.Heart.Hp = last.Player.Heart.MaxHp = 300f;
        last.Player.Flow();
        last.Routes = Foes.Routes(11, 77, 3);
        Game.Begin(last);
        await Seconds(1.6f);
        Check(last.Routes.Count == 1 && last.Routes[0].Boss, "Nach dem Leviathan führt nur ein Weg weiter: das Herz der Tiefe");
        await Shot("letzter_weg");
        await Click(HudLayer.RouteBox(0, 1).GetCenter());
        await Seconds(1f);
        var heart = last.Foes[0];
        last.Player.Pos = last.Ground.Cave.Inside(heart.Pos + (last.Player.Pos - heart.Pos).Normalized() * 420f, 120f);
        await Move(Game.ToScreen(heart.Pos));
        await Seconds(2.2f);
        await Move(Game.ToScreen(heart.Pos));
        await Frame();
        Check(Game.OnFoe, "Über einem Gegner schließt sich das Fadenkreuz");
        await Shot("herz");
        for (int i = 0; i < 600 && !Game.Victory; i++) { if (heart.Alive) (heart.Heart.Hp, heart.Stage) = (0.1f, 2); last.Player.Heart.Hp = 300f; if (i % 20 == 0) last.Shots.Add(new HeartOfTheSea.Shot { Pos = heart.Pos, Vel = Vector2.Down, Life = 0.3f, Damage = 3f }); await Frame(); }
        Check(Game.Victory && Game.Wins == 1, "Wer das Herz besiegt, hat gewonnen");
        await Seconds(2.6f);
        await Shot("gewonnen");
        await Click(HudLayer.WonButton(0).GetCenter());
        Check(!Game.Victory && S == last && Game.ShowRoutes && S.Routes.Count >= 2, "Danach kann man weitertauchen");
        Check(FileAccess.GetFileAsString(Game.SavePath.Replace(".save", ".rezepte")).Contains("win=1"), "Der Sieg bleibt aufgeschrieben");
    }

    /// <summary>Die drei Bosskämpfe. Fotografiert wird, sobald einer etwas Neues tut.</summary>
    private async Task Giants()
    {
        foreach (int depth in new[] { Tuning.MidBoss, Tuning.Depths, Tuning.Final })
        {
            var s = new Sim(9) { Depth = depth - 1, Cap = 40, Stones = 2 };
            foreach (var k in new[] { Kind.Amp, Kind.Harpoon, Kind.Fin, Kind.Mine, Kind.Hull, Kind.Fin, Kind.Split, Kind.Mine, Kind.Eel, Kind.Mine, Kind.Hull, Kind.Harpoon, Kind.Shield, Kind.Hull, Kind.Eel, Kind.Fin }) s.Player.Put(k, s.Player.Free().MinBy(c => Body.Offset(c).Length()));
            s.Player.Heart.Hp = s.Player.Heart.MaxHp = 9000f;
            foreach (var p in s.Player.Parts.Values) p.Hp = p.MaxHp = 9000f;
            s.Player.Flow();
            s.Routes = Foes.Routes(depth, 9, 2);
            Game.Begin(s);
            s.Dive(0);
            var boss = s.Foes[0];
            await Seconds(0.8f);
            await Shot($"{depth}_titel");
            s.Player.Pos = s.Ground.Cave.Inside(boss.Pos + (s.Player.Pos - boss.Pos).Normalized() * 380f, 120f);
            var seen = new HashSet<string>();
            int fps = 0, frames = 0;
            float upto = s.Time + 26f;
            string last = "";
            float since = 0f;
            for (int i = 0; i < 6000 && s.Phase == Phase.Fight && s.Time < upto; i++)
            {
                // Nach und nach in den nächsten Abschnitt.
                if (boss.Alive && s.Time > upto - 26f + 9f * (boss.Stage + 1) && boss.Safe <= 0f && boss.Stage < Sim.Stages(boss) - 1) boss.Heart.Hp = Sim.Floor(boss);
                await Move(Game.ToScreen(boss.Pos));
                await Frame();
                (fps, frames) = (fps + (int)Engine.GetFramesPerSecond(), frames + 1);
                string now = $"{boss.Stage}_{boss.Act}{(s.Foes.Any(f => f.Hatch > 0f) ? "_ei" : "")}";
                if (now != last) (last, since) = (now, s.Time);
                float wait = boss.Act switch { Act.Aim => 0.75f, Act.In => 1.6f, Act.Hold => 0.6f, Act.Out => 0.35f, Act.Charge => 0.2f, _ => 0.5f };
                if (s.Time - since > wait && seen.Add(now)) await Shot($"{depth}_{now}");
            }
            GD.Print($"{boss.Name}: Abschnitt {boss.Stage + 1}, gesehen {string.Join(" ", seen)}, Bildrate {fps / System.Math.Max(1, frames)}");
            Check(boss.Stage == Sim.Stages(boss) - 1 && seen.Count >= 3, $"{boss.Name} zeigt alle Abschnitte");
        }
    }

    /// <summary>Jeder Ort ein paar Sekunden in echter Geschwindigkeit, mit Tonaufnahme.</summary>
    private async Task Tour()
    {
        var tape = Sounds.Record();
        var kinds = System.Enum.GetValues<Kind>().Where(k => k != Kind.Heart).ToArray();
        int fps = 0, frames = 0;
        foreach (var place in System.Enum.GetValues<Place>())
        {
            var s = new Sim(40 + (int)place) { Depth = 2 + (int)place, Cap = 40, Pearls = 9, Stones = 2 };
            for (int i = 0; i < 14; i++) s.Player.Put(kinds[(i * 5 + (int)place * 3) % kinds.Length], s.Player.Free().MinBy(c => Body.Offset(c).Length() + c.X * 0.1f), 1 + i % 3);
            s.Player.Heart.Hp = s.Player.Heart.MaxHp = 60f;
            s.Player.Flow();
            s.Routes = Foes.Routes(3 + (int)place, 40 + (int)place);
            (s.Routes[0].Place, s.Routes[0].Stone) = (place, true);
            Game.Begin(s);
            await Seconds(0.3f);
            if (place == Place.Kelp) { await Move(HudLayer.RouteBox(0, s.Routes.Count).GetCenter()); await Seconds(0.2f); await Shot("wege"); }
            s.Dive(0);
            var bot = new Bot(Plan.Builder, 3);
            for (float end = s.Time + 4.6f; s.Time < end && s.Phase == Phase.Fight;)
            {
                var i = bot.Next(s);
                Send(Key.A, i.Move.X < -0.38f);
                Send(Key.D, i.Move.X > 0.38f);
                Send(Key.W, i.Move.Y < -0.38f);
                Send(Key.S, i.Move.Y > 0.38f);
                await Move(Game.ToScreen(i.Aim));
                await Frame();
                fps += (int)Engine.GetFramesPerSecond();
                frames++;
            }
            Release();
            await Shot(place.ToString());
        }
        GD.Print($"Bildrate im Mittel: {fps / System.Math.Max(1, frames)}");
        // Klangstein mit echten Tasten: hinschwimmen, wecken, Lied wählen
        var last = S;
        var asleep = last.Foes.OrderByDescending(f => f.Pos.DistanceTo(last.Ground.Stone.Pos)).First();
        last.Foes.RemoveAll(f => f != asleep);
        last.Shots.Clear();
        asleep.Asleep = true;
        (last.Player.Pos, last.Player.Heart.Hp) = (last.Ground.Stone.Pos + new Vector2(70, 40), 60f);
        last.Ground.Stone.Guarded = true;
        for (int i = 0; i < 1500 && !Game.Choosing; i++) { last.Player.Pos = last.Ground.Stone.Pos + new Vector2(70, 40); if (i == 300) await Shot("klangstein"); await Frame(); }
        Check(Game.Choosing && last.Phase == Phase.Fight && last.Foes.Count == 1, "Klangstein vor dem Ende des Kampfes geweckt, drei Lieder zur Wahl");
        float still = last.Time;
        await Seconds(1.5f);
        Check(last.Time == still, "Beim Wählen steht die Zeit still");
        await Move(HudLayer.OfferBox(1, last.Offer.Count).GetCenter());
        await Shot("lieder");
        await Tap(Key.Right);
        var wanted = last.Offer[2];
        await Tap(Key.Enter);
        Check(last.Songs.Count == 1 && last.Songs.Contains(wanted) && !Game.Choosing, "Pfeil und Enter lernen das gewählte Lied");
        await Tap(Key.Escape);
        await Shot("pause_lied");
        await Tap(Key.Escape);
        // Alle Zeichen einmal nebeneinander
        for (int i = 0; i < Songs.All.Count; i += 3)
        {
            last.Offer.Clear(); last.Offer.AddRange(Songs.All.Keys.Skip(i).Take(3));
            await Seconds(0.1f);
            await Shot("zeichen");
        }
        last.Offer.Clear();
        await Frame();
        last.Foes.Clear();
        for (int i = 0; i < 600 && last.Phase == Phase.Fight; i++) await Frame();
        Check(last.Phase == Phase.Calm, "Danach geht der Kampf normal zu Ende");
        var dull = last.Player.Put(Kind.Harpoon, last.Player.Free().First());
        last.Player.Flow();
        await Seconds(1f);
        int had = last.Pearls;
        await Button(HudLayer.Bowl.GetCenter(), true);
        await Drop(dull.At, "perle");
        Check(dull.Level == 2 && last.Pearls == had - Tuning.Refine2, "Perle auf ein Teil gezogen: veredelt");
        await Seconds(1.5f);
        await Shot("ruhe");
        // Die Rezeptleiste mit allen Rezepten
        Game.Known.UnionWith(Recipes.All.Select(r => r.Result));
        last.Loot.Add(new Loot { Kind = Kind.Frost, Pos = last.Player.Pos + new Vector2(210, -60), Life = 999f });
        last.Loot.Add(new Loot { Kind = Kind.Harpoon, Pos = last.Player.Pos + new Vector2(-190, 90), Life = 999f });
        await Seconds(0.3f);
        Check(Game.Menu.Count == 16 && Game.Menu[0].have.All(h => h) && Game.Shown is > 0 and <= 8 && Game.Menu.Take(Game.Shown).All(m => m.have.Count(h => h) >= 2), "Die Leiste zeigt nur, was geht oder fast geht, Mögliches zuerst");
        int row = Game.Menu.FindIndex(m => m.what.Result == Kind.Whaler);
        await Move(HudLayer.MenuRow(row).GetCenter());
        await Seconds(0.2f);
        Check(Game.HoverRecipe?.Result == Kind.Whaler, "Die Maus auf einer Zeile erklärt das Rezept");
        await Shot("leiste");
        await Click(HudLayer.MenuRow(Game.Shown).GetCenter());
        Check(Game.Page == Page.Book && Game.Paused, "Die Zeile darunter öffnet das Buch mit allen anderen");
        await Tap(Key.Escape);
        await Click(HudLayer.MenuRow(row).GetCenter());
        await Move(At(new Vector2I(1, 0)));
        await Seconds(0.2f);
        Check(Game.Pinned?.Result == Kind.Whaler, "Ein Klick lässt die Teile markiert");
        await Shot("gemerkt");
        // Alles für ein Rezept treibt: Ein Klick auf die Zeile genügt.
        await Click(HudLayer.MenuRow(Game.Menu.FindIndex(m => m.what.Result == Kind.Whaler)).GetCenter());
        foreach (var (k, at) in new[] { (Kind.Eel, new Vector2(230, 60)), (Kind.Eel, new Vector2(-220, -70)), (Kind.Split, new Vector2(120, 210)) })
            last.Loot.Add(new Loot { Kind = k, Pos = last.Player.Pos + at, Life = 999f });
        last.Cap = last.Player.Size + 1;
        await Seconds(0.6f);
        Check(Game.Menu[0].adrift && Game.Hint.Contains("links"), "Was allein aus Treibendem geht, steht oben und leuchtet");
        var line = HudLayer.MenuRow(Game.Menu.FindIndex(m => m.what.Result == Kind.Storm)).GetCenter();
        await Move(line);
        await Seconds(0.3f);
        await Shot("leiste_treibend");
        int own = last.Player.Size, afloat = last.Loot.Count;
        await Click(line);
        await Seconds(0.12f);
        await Shot("leiste_fliesst");
        Check(Game.HoverRecipe == null, "Beim Verschmelzen drängt sich keine Erklärung davor");
        Check(last.Player.Size == own + 1 && last.Loot.Count == afloat - 3 && last.Player.Parts.Values.Any(p => p.Kind == Kind.Storm), "Ein Klick auf das Rezept verschmilzt die treibenden Teile und baut die Zelle an");
        Check(FileAccess.GetFileAsString(Game.SavePath) == last.Save(), "Das steht auch im Spielstand");
        await Seconds(1.2f);
        await Shot("leiste_fertig");
        foreach (var (k, at) in new[] { (Kind.Saw, new Vector2(230, 60)), (Kind.Saw, new Vector2(240, -70)), (Kind.Fin, new Vector2(190, 160)) })
            last.Loot.Add(new Loot { Kind = k, Pos = last.Player.Pos + at, Life = 999f });
        await Seconds(0.4f);
        line = HudLayer.MenuRow(Game.Menu.FindIndex(m => m.what.Result == Kind.Blades)).GetCenter();
        await Move(line);
        await Seconds(0.2f);
        await Shot("leiste_voll");
        await Click(line);
        await Seconds(0.1f);
        await Shot("leiste_voll_fliesst");
        await Seconds(1f);
        Check(last.Player.Size == own + 1 && last.Loot.Any(l => l.Kind == Kind.Blades), "Ist das Herz voll, treibt die neue Zelle neben dem Körper");
        tape.SetRecordingActive(false);
        tape.GetRecording().SaveToWav($"{Folder}/ton.wav");
    }

    private async Task Run()
    {
        Engine.TimeScale = 3.5;
        var bot = new Bot(Plan.Builder, 1);
        ulong start = Time.GetTicksMsec();
        float next = 0f, nextShot = 0f;
        int fps = 0, frames = 0;
        while (S.Phase != Phase.Dead && Time.GetTicksMsec() - start < 50000)
        {
            if (S.Phase == Phase.Fight && Game.Choosing)
            {
                int had = S.Songs.Count;
                await Click(HudLayer.OfferBox(0, S.Offer.Count).GetCenter());
                Check(S.Songs.Count == had + 1, $"Lied im laufenden Kampf gelernt: {string.Join(", ", S.Songs)}");
                continue;
            }
            if (S.Phase == Phase.Calm)
            {
                Release();
                await Seconds(1.5f);
                if (S.Depth >= Tuning.Depths) { await Shot("sieg"); break; }
                if (Game.Choosing)
                {
                    int known = S.Songs.Count;
                    await Shot($"lied{S.Stones}");
                    await Click(HudLayer.OfferBox(0, S.Offer.Count).GetCenter());
                    Check(S.Songs.Count == known + 1, $"Lied gelernt: {string.Join(", ", S.Songs)}");
                }
                float until = S.Time + 15f;
                while (bot.Goal(S) != null && S.Phase == Phase.Calm && !Game.Choosing && S.Time < until)
                {
                    var step = bot.Next(S);
                    Send(Key.A, step.Move.X < -0.38f);
                    Send(Key.D, step.Move.X > 0.38f);
                    Send(Key.W, step.Move.Y < -0.38f);
                    Send(Key.S, step.Move.Y > 0.38f);
                    if (S.DashReady >= 1f) await Tap(Key.Space);
                    await Frame();
                }
                Release();
                if (S.Phase == Phase.Fight || Game.Choosing) continue;
                await Seconds(1f);
                if (Game.ShowPearls) { await Shot("perlenhinweis"); Check(Game.Hint.StartsWith("Zieh die Perle"), "Hinweis erklärt die Perlen"); }
                for (int i = 0; i < 6 && bot.Polish(S) is { } dull; i++)
                {
                    int had = S.Pearls;
                    await Button(HudLayer.Bowl.GetCenter(), true);
                    await Drop(dull, null);
                    if (i == 0) Check(S.Pearls < had, "Perle auf ein Teil gezogen: veredelt");
                }
                for (int i = 0; i < 16; i++)
                {
                    if (bot.Melt(S) is { } melt)
                    {
                        int size = S.Player.Size;
                        await Click(At(melt));
                        Check(S.Player.Size <= size - 2, $"Verschmolzen: {Parts.Of(S.Player.Parts.TryGetValue(melt, out var made) ? made.Kind : Kind.Heart).Name}");
                    }
                    else if (bot.Wish(S) is { } w) await Drag(w.what, w.at);
                    else break;
                }
                await Shot($"ruhe{S.Depth}");
                int depth = S.Depth, pick = bot.Choose(S);
                await Click(HudLayer.RouteBox(pick, S.Routes.Count).GetCenter());
                Check(S.Depth == depth + 1, $"Tiefe {S.Depth} mit {S.Player.Size} Teilen");
                nextShot = S.Time + 4f;
                continue;
            }
            if (S.Time >= next)
            {
                next = S.Time + 0.1f;
                var i = bot.Next(S);
                Send(Key.A, i.Move.X < -0.38f);
                Send(Key.D, i.Move.X > 0.38f);
                Send(Key.W, i.Move.Y < -0.38f);
                Send(Key.S, i.Move.Y > 0.38f);
                await Move(Game.ToScreen(i.Aim));
                if (i.Dash) await Tap(Key.Space);
                if (S.Time > nextShot) { nextShot = S.Time + 25f; await Shot($"tiefe{S.Depth}"); }
            }
            await Frame();
            fps += (int)Engine.GetFramesPerSecond();
            frames++;
        }
        Release();
        Engine.TimeScale = 1;
        await Seconds(1.6f);
        await Shot("ende");
        Check(S.Depth >= 2, $"Durchgang mit echten Tasten und Maus: {S.Phase} in Tiefe {S.Depth}, {S.Kills} Gegner, {S.Time:0} s Spielzeit");
        GD.Print($"Bildrate im Mittel: {fps / System.Math.Max(1, frames)}");
    }

    private void Release() { foreach (var k in new[] { Key.A, Key.D, Key.W, Key.S }) Send(k, false); }
    private static void Check(bool ok, string what) => GD.Print($"[{(ok ? "ok" : "FEHLER")}] {what}");
    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    private async Task Seconds(float s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    private Vector2 At(Vector2I cell) => Game.ToScreen(S.Player.Spot(cell));

    private static void Send(Key key, bool pressed) => Godot.Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = pressed });
    private async Task Tap(Key key) { Send(key, true); await Frame(); Send(key, false); await Frame(); }
    private async Task Hold(Key key, float seconds) { Send(key, true); await Seconds(seconds); Send(key, false); await Frame(); }

    private async Task Move(Vector2 p)
    {
        p = GetViewport().GetFinalTransform() * p;
        Godot.Input.ParseInputEvent(new InputEventMouseMotion { Device = Main.Robot, Position = p, GlobalPosition = p });
        await Frame();
    }

    private async Task Button(Vector2 p, bool down, MouseButton button = MouseButton.Left)
    {
        p = GetViewport().GetFinalTransform() * p;
        Godot.Input.ParseInputEvent(new InputEventMouseButton { Device = Main.Robot, ButtonIndex = button, Pressed = down, Position = p, GlobalPosition = p });
        await Frame();
    }

    private async Task Click(Vector2 p, MouseButton button = MouseButton.Left) { await Button(p, true, button); await Button(p, false, button); }

    private async Task Drag(Loot what, Vector2I to, string shot = null)
    {
        var seen = what.Pos;
        await Button(Game.ToScreen(seen), true);
        if (!Game.HoldsLoot) GD.Print($"   Griff ging daneben: {what.Kind} zog in einem Bild {seen.DistanceTo(what.Pos):0} weiter, Tempo {what.Vel.Length():0}, {Engine.GetFramesPerSecond()} Bilder/s, Fenster im Vordergrund: {GetWindow().HasFocus()}, Maus weg vom Ziel: {Game.Mouse.DistanceTo(Game.ToScreen(seen)):0}");
        await Drop(to, shot);
    }

    private async Task Drag(Vector2I from, Vector2I to)
    {
        await Button(At(from), true);
        await Drop(to, null);
    }

    private async Task Drop(Vector2I to, string shot)
    {
        for (int i = 0; i < 3; i++) await Move(At(to));
        if (shot != null) { await Seconds(0.2f); await Move(At(to)); await Shot(shot); }
        await Button(At(to), false);
    }

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{Folder}/{Part}{_shot++}_{name}.png");
    }
}
