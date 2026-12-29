using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Seiten der Pause: Knöpfe und Steuerung, Rezeptbuch, Nachfrage vor einem neuen Durchgang.</summary>
public enum Page { Pause, Book, Ask }

/// <summary>Verbindet Eingabe, Spiel, Bild, Ton und Spielstand.</summary>
public partial class Main : Node2D
{
    /// <summary>Testläufe fassen den echten Spielstand nicht an.</summary>
    public string SavePath { get; private set; } = "user://treibgut.save";
    private const float MaxStep = 1f / 60f;

    public Sim Sim { get; private set; }
    public Vector2 Mouse = new(640, 200);
    public bool Paused { get; private set; }
    /// <summary>Welche Seite in der Pause offen ist.</summary>
    public Page Page { get; private set; }
    /// <summary>Das Buch wurde mitten im Spiel geöffnet, zurück geht es also dorthin.</summary>
    public bool Direct { get; private set; }
    /// <summary>Lautstärke in Zehnteln.</summary>
    public int Volume { get; private set; } = 10;
    private bool _tuning;
    /// <summary>Hier stand die Maus, bevor die Tastatur den Zeiger durchs Menü bewegt hat. Danach zielt sie wieder dorthin.</summary>
    private Vector2? _rest;
    public string Hint { get; private set; } = "";
    public bool ShowRoutes => !Choosing && !Victory && (Sim.Depth > 0 || _lesson >= 2);
    /// <summary>Genug Perlen, aber noch nie veredelt: Dann zeigt das Spiel, wie es geht.</summary>
    public bool ShowPearls => Sim.Depth > 0 && Sim.Phase == Phase.Calm && !Choosing && Sim.Pearls >= Tuning.Refine2 && Sim.Player.Size > 0 && Sim.Player.Parts.Values.All(p => p.Level == 1);
    /// <summary>Wer sich noch nie gedreht hat, übt es im Riff und bekommt es sonst später noch einmal gesagt.</summary>
    public bool TeachTurn => !_turned && !Holding && (Sim.Depth == 0 ? _lesson == 3 && _hintTime < 40f : Sim.Phase == Phase.Fight && Sim.Quiet && !Choosing && Sim.Kills > 0);
    /// <summary>Beim ersten Hinweis zum Puls sieht man seinen Weg langsam und deutlich.</summary>
    public bool ShowPulse => Sim.Depth == 0 && _lesson == 2 && !Holding;
    public float EndWait { get; private set; }
    /// <summary>Entdeckte Rezepte. Sie gehören der Person, nicht dem Durchgang, und bleiben nach dem Tod.</summary>
    public readonly HashSet<Kind> Known = new();
    /// <summary>Das Herz der Tiefe ist besiegt und der Endbildschirm steht noch.</summary>
    public bool Victory { get; private set; }
    /// <summary>Siege über das Herz der Tiefe und die schnellste Zeit dafür, in Sekunden.</summary>
    public int Wins { get; private set; }
    public int Best { get; private set; }
    public bool Record { get; private set; }
    /// <summary>Kammern, in denen man schon war. Für die kleine Karte.</summary>
    public readonly HashSet<int> Seen = new();
    /// <summary>Was am eigenen Körper gerade verschmelzen könnte.</summary>
    public new List<Fusion> Ready { get; private set; } = new();
    /// <summary>Die Verschmelzung, die ein Klick jetzt auslöst, und welche Teile dabei nachrücken.</summary>
    public (Fusion what, List<(Part part, Vector2I from)> pulls)? HoverFusion { get; private set; }
    private string BookPath => SavePath.Replace(".save", ".rezepte");
    public Loot HoverLoot { get; private set; }
    public Part HoverPart { get; private set; }
    public Vector2I? Target { get; private set; }
    /// <summary>Der Körper, wie er nach dem Loslassen aussähe, und das gehaltene Teil darin. Nur in der Ruhe.</summary>
    public (Body body, Part part)? Trial { get; private set; }
    private (Loot, Vector2I?, Vector2I?, int) _trialOf;
    public bool HoldsLoot => _loot != null;
    public bool HoldsPearl { get; private set; }
    public bool Holding => _loot != null || _part != null || HoldsPearl;
    /// <summary>Der geweckte Klangstein bietet drei Lieder an.</summary>
    public bool Choosing => Sim.Offer.Count > 0 && !Holding && !Victory && (Sim.Phase == Phase.Calm || Sim.Phase == Phase.Fight && _quiet > 0.7f);
    /// <summary>Gerade zielt die Maus. Sonst klickt sie.</summary>
    public bool Aiming => Sim.Phase == Phase.Fight && !Paused && !Choosing;
    private bool CanAct => !Paused && !Choosing && !Victory && Sim.Phase != Phase.Dead;
    /// <summary>Die rechte Maustaste ist gehalten: Der Körper dreht sein Vorne zum Zeiger.</summary>
    public bool Turning => _right >= 0f && _clock - _right > 0.16f && CanAct && !Holding;
    public bool ShowPointer => _auto || GetWindow().HasFocus();
    /// <summary>Unter dem Fadenkreuz liegt ein Gegner.</summary>
    public bool OnFoe { get; private set; }
    public float Zoom => _zoom;
    /// <summary>Die bekannten Rezepte für die Leiste in der Ruhe, mögliche zuerst. Je Zutat, ob sie da ist, und ob es allein mit Treibendem geht.</summary>
    public readonly List<(Recipe what, bool[] have, bool adrift)> Menu = new();
    /// <summary>So viele Zeilen zeigt die Leiste: was geht oder wofür nur ein Teil fehlt. Der Rest steht im Buch.</summary>
    public int Shown { get; private set; }
    public bool ShowMenu => Sim.Phase == Phase.Calm && Sim.Depth > 0 && Known.Count > 0 && !Choosing && !Victory && !Paused;
    public Recipe HoverRecipe { get; private set; }
    /// <summary>Ein angeklicktes Rezept bleibt markiert, damit man es in Ruhe zusammenbauen kann.</summary>
    /// <summary>Nur beim Filmen über 0: so viel näher rückt die Kamera, und die Anzeige wird aufgeräumt.</summary>
    public float Close;
    public Recipe Pinned { get; private set; }
    /// <summary>Ein eigenes Teil ist so weit weggezogen, dass es sich beim Loslassen löst.</summary>
    public bool Pulling => _part != null && Target == null && ToWorld(Mouse).DistanceTo(Sim.Player.Pos) > Sim.Player.Radius + 30f;
    public Kind? HeldKind => _loot?.Kind ?? (_part is { } p && Sim.Player.Parts.TryGetValue(p, out var part) ? part.Kind : null);

    private SeaLayer _sea;
    private WorldLayer _world;
    private GlowLayer _glow;
    private ThreatLayer _threat;
    private HudLayer _hud;
    private Sounds _sounds;
    private Loot _loot;
    private Vector2I? _part;
    private Vector2 _cam, _grip;
    private bool _auto, _dash, _melted;
    private float _zoom = 1.3f, _clock, _shake, _stop, _slow, _hintTime;
    private int _lesson, _beats, _chains;
    private float _rush, _quiet, _right = -1f, _swung;
    /// <summary>Hat schon einmal in der Leiste verschmolzen, und wann zuletzt.</summary>
    private bool _brewed;
    private float _brewAt = -9f;
    private bool _turned;
    private Recipe _possible;
    private int _looked;
    private Sim _lookedAt;
    /// <summary>Für dieses Teil steht die Vorschau schon.</summary>
    private Vector2I? _tried;
    private readonly Pace _pace = new();

    public override void _Ready()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => GD.PushError($"Unbehandelt: {e.ExceptionObject}");
#if !WEB || TESTS
        Autoplay autoplay = null;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            // Wer mitspielt, bekommt einen eigenen Spielstand.
            if (arg.StartsWith("--player=") && arg[9..].All(char.IsAsciiLetterOrDigit)) SavePath = $"user://treibgut_{arg[9..].ToLowerInvariant()}.save";
            int? exit = arg == "--selftest" ? SelfTest.Rules() : arg.StartsWith("--bosses") ? SelfTest.Bosses(arg.Contains('=') ? int.Parse(arg[9..].Split(',')[0]) : 5, arg.Contains(',') ? int.Parse(arg.Split(',')[1]) : Tuning.Final) : arg.StartsWith("--balance") ? SelfTest.Balance(arg.Contains('=') ? int.Parse(arg[10..].Split(',')[0]) : 40, arg.Split(',').Skip(1).Select(Enum.Parse<Plan>).ToArray()) : null;
            if (exit is { } code) { SetProcess(false); GetTree().Quit(code); return; }
            if (arg.StartsWith("--shots=")) autoplay = new Autoplay { Game = this, Folder = arg[8..], Part = "a" };
            if (arg.StartsWith("--part=") && autoplay != null) autoplay.Part = arg[7..];
            if (arg.StartsWith("--take=") && autoplay != null) autoplay.Take = arg[7..];
        }
        _auto = autoplay != null;
        if (_auto) SavePath = $"user://probe_{autoplay.Part}.save";
#endif
#if !WEB
        Bot.Warm();
#endif
        AddChild(_sea = new SeaLayer());
        AddChild(_world = new WorldLayer());
        AddChild(_glow = new GlowLayer());
        AddChild(_threat = new ThreatLayer());
        AddChild(_hud = new HudLayer { Game = this });
        AddChild(_sounds = new Sounds());
        GD.Print($"Heart of the Sea, Version 6.4, gestartet {Time.GetDatetimeStringFromSystem()}, {SavePath}");
        if (_auto) { Forget(); DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(BookPath)); }
        if (FileAccess.FileExists(BookPath))
            foreach (var word in FileAccess.GetFileAsString(BookPath).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (word.StartsWith("win=") && int.TryParse(word[4..], out int wins)) Wins = wins;
                else if (word.StartsWith("best=") && int.TryParse(word[5..], out int best)) Best = best;
                else if (word.StartsWith("ton=") && int.TryParse(word[4..], out int loud)) Volume = Math.Clamp(loud, 0, 10);
                else if (word == "melted") _melted = true;
                else if (word == "dreht") _turned = true;
                else if (word == "brewed") _brewed = true;
                else if (Enum.TryParse<Kind>(word, out var known) && Recipes.Fused(known)) Known.Add(known);
        Louder(Volume);
        if (FileAccess.FileExists(SavePath) && Sim.Load(FileAccess.GetFileAsString(SavePath)) is { } saved)
        {
            Begin(saved);
            GD.Print($"Spielstand geladen: Tiefe {saved.Depth}, {saved.Player.Size} Teile");
        }
        else NewRun();
        // Beim Start steht zuerst der Titel im Bild. Im Browser wartet das Spiel ohnehin auf den Knopf der Startseite.
        _hud.Say("Heart of the Sea", Sim.Depth > 0 ? $"Willkommen zurück in Tiefe {Sim.Depth}" : $"{_hud.Banner}. {_hud.Under}", 5f);
#if !WEB
        Paused = !_auto && !GetWindow().HasFocus();
#endif
#if !WEB || TESTS
        if (_auto) { AudioServer.SetBusMute(0, autoplay.Part != "f"); AddChild(autoplay); }
#endif
    }

    public void NewRun()
    {
        Begin(new Sim((int)(GD.Randi() % 1000000)));
        Forget();
        _hud.Say($"In Tiefe {Tuning.Final} schlägt das Herz der Tiefe", Wins == 0 ? "Bau dir einen Körper, tauch ganz nach unten und besieg es." : $"Schon {Wins}-mal besiegt{(Best > 0 ? $", am schnellsten in {Clock(Best)}" : "")}.", 5f);
        GD.Print($"Neuer Durchgang {Sim.Seed}");
    }

    public void Begin(Sim sim)
    {
        Sim = sim;
        HoldsPearl = false;
        _world.Sim = _threat.Sim = sim;
        _glow.Clear();
        (_loot, _part, _cam, _lesson, _hintTime, _stop, _slow, _shake, EndWait, Paused) = (null, null, sim.Player.Pos, 0, 0f, 0f, 0f, 0f, 0f, false);
        (Page, Direct) = (Page.Pause, false);
        (Victory, Record, Pinned, _quiet, _right) = (false, false, null, 0f, -1f);
        Seen.Clear();
        _hud.BannerLeft = 0f;
        if (sim.Depth > 0) _hud.Say($"Tiefe {sim.Depth}", "Willkommen zurück", 2f);
    }

    private void Forget()
    {
        if (FileAccess.FileExists(SavePath)) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(SavePath));
    }

    private void Store()
    {
        if (Sim.Phase != Phase.Calm) return;
        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file == null) GD.PushError($"Speichern ging nicht: {FileAccess.GetOpenError()}");
        else file.StoreString(Sim.Save());
    }

    /// <summary>Trägt ein Rezept ins Buch ein. Wahr, wenn es neu ist.</summary>
    private bool Discover(Kind kind)
    {
        if (!Recipes.Fused(kind) || !Known.Add(kind)) return false;
        Note();
        return true;
    }

    /// <summary>Schreibt auf, was über den Durchgang hinaus bleibt: Rezepte, Siege, Bestzeit.</summary>
    private void Note()
    {
        using var file = FileAccess.Open(BookPath, FileAccess.ModeFlags.Write);
        if (file == null) GD.PushError($"Rezeptbuch speichern ging nicht: {FileAccess.GetOpenError()}");
        else file.StoreString(string.Join(" ", Known) + (_melted ? " melted" : "") + (_turned ? " dreht" : "") + (_brewed ? " brewed" : "") + (Volume < 10 ? $" ton={Volume}" : "") + (Wins > 0 ? $" win={Wins} best={Best}" : ""));
    }

    /// <summary>Für die Startseite im Browser: wo der gespeicherte Durchgang steht, leer, solange nichts gebaut ist.</summary>
    public string Resume => !FileAccess.FileExists(SavePath) || Sim.Depth == 0 && Sim.Player.Size <= 1 ? "" : $"{(Sim.Depth == 0 ? "" : $"Tiefe {Sim.Depth}, ")}{Sim.PlaceName}, {Sim.Player.Size} {(Sim.Player.Size == 1 ? "Teil" : "Teile")}";

    // ---- Pause -------------------------------------------------------------------------------

    private void Open(Page page, bool direct = false) => (Paused, Page, Direct) = (true, page, direct);

    /// <summary>Eine Ebene zurück: von einer Seite in die Pause, von der Pause ins Spiel.</summary>
    private void Back()
    {
        if (Page == Page.Pause || Direct) (Paused, Page, Direct) = (false, Page.Pause, false);
        else Page = Page.Pause;
    }

    /// <summary>Im Riff ist noch nichts verloren, danach fragt das Spiel erst nach.</summary>
    private void Restart() { if (Sim.Depth > 0) Open(Page.Ask); else NewRun(); }

    private void Louder(int volume)
    {
        Volume = Math.Clamp(volume, 0, 10);
        AudioServer.SetBusVolumeDb(0, Volume == 0 ? -80f : 20f * Mathf.Log(Volume / 10f) / Mathf.Log(10f) * 1.5f);
    }

    private void Tune()
    {
        int now = Mathf.RoundToInt((Mouse.X - HudLayer.Slider.Position.X) / HudLayer.Slider.Size.X * 10f);
        if (Math.Clamp(now, 0, 10) == Volume) return;
        Louder(now);
        _sounds.Pearl(640f);
    }

    /// <summary>Was man im offenen Menü anwählen kann, das Wichtigste zuerst. Leer, wenn keines offen ist.</summary>
    private List<Rect2> Spots()
    {
        var list = new List<Rect2>();
        if (Sim.Phase == Phase.Dead) { if (EndWait <= 0f) list.Add(HudLayer.EndButton); }
        else if (Paused)
        {
            if (Page == Page.Pause) for (int i = 0; i < 4; i++) list.Add(HudLayer.PauseButton(i));
            if (Page == Page.Ask) for (int i = 0; i < 2; i++) list.Add(HudLayer.AskButton(i));
            if (Page == Page.Book) { list.Add(HudLayer.BackButton); for (int i = 0; i < Recipes.All.Length; i++) list.Add(HudLayer.Card(i)); }
        }
        else if (Victory) { if (EndWait <= 0f) for (int i = 0; i < 2; i++) list.Add(HudLayer.WonButton(i)); }
        else if (Choosing) for (int i = 0; i < Sim.Offer.Count; i++) list.Add(HudLayer.OfferBox(i, Sim.Offer.Count));
        return list;
    }

    /// <summary>Pfeile oder WASD setzen den Zeiger auf das nächste Feld, Enter klickt es an. So leuchtet auf, was auch bei der Maus aufleuchtet.</summary>
    private bool Steer(List<Rect2> spots, Key key)
    {
        var way = key switch
        {
            Key.Up or Key.W => Vector2.Up,
            Key.Down or Key.S => Vector2.Down,
            Key.Left or Key.A => Vector2.Left,
            Key.Right or Key.D => Vector2.Right,
            _ => Vector2.Zero,
        };
        bool enter = key is Key.Enter or Key.KpEnter;
        if (!enter && way == Vector2.Zero) return false;
        int on = spots.FindIndex(s => s.HasPoint(Mouse));
        bool ton = Paused && Page == Page.Pause && on == 2;
        if (on < 0) Point(spots[0]);
        else if (ton && way.X != 0f) { Louder(Volume + (int)way.X); _sounds.Pearl(640f); Note(); }
        else if (enter)
        {
            if (ton) return true;
            Press();
            Release();
            // Auf einer neuen Seite ist gleich das Wichtigste gewählt, nicht das, was zufällig an derselben Stelle liegt.
            if (Spots() is { Count: > 0 } now && !now.SequenceEqual(spots)) Point(now[0]);
        }
        else
        {
            var from = spots[on].GetCenter();
            var next = spots.Where(s => (s.GetCenter() - from).Dot(way) > 5f).OrderBy(s => (s.GetCenter() - from).Dot(way) + 2.5f * Math.Abs((s.GetCenter() - from).Dot(way.Orthogonal()))).ToList();
            if (next.Count > 0) Point(next[0]);
        }
        return true;
    }

    private void Point(Rect2 box)
    {
        _rest ??= Mouse;
        Mouse = box.GetCenter();
    }

    private void PressPause()
    {
        if (Page == Page.Pause)
        {
            if (HudLayer.PauseButton(0).HasPoint(Mouse)) Back();
            else if (HudLayer.PauseButton(1).HasPoint(Mouse)) Open(Page.Book);
            else if (HudLayer.PauseButton(2).HasPoint(Mouse)) { _tuning = true; Tune(); }
            else if (HudLayer.PauseButton(3).HasPoint(Mouse)) Restart();
        }
        else if (Page == Page.Ask)
        {
            if (HudLayer.AskButton(0).HasPoint(Mouse)) Back();
            else if (HudLayer.AskButton(1).HasPoint(Mouse)) NewRun();
        }
        else if (HudLayer.BackButton.HasPoint(Mouse)) Back();
    }

    public static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    // ---- Eingabe -----------------------------------------------------------------------------

    /// <summary>Kennung der gespielten Maus. In Testläufen zählt nur sie, die echte darf sich derweil bewegen.</summary>
    public const int Robot = 77;

    public override void _Input(InputEvent e)
    {
        if (_auto && e is InputEventMouse && e.Device != Robot) return;
        switch (e)
        {
            case InputEventMouseMotion move: (Mouse, _rest) = (move.Position, null); if (_tuning) Tune(); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                Mouse = click.Position;
                if (click.Pressed) Press(); else Release();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } click:
                Mouse = click.Position;
                if (Holding) (_loot, _part, HoldsPearl) = (null, null, false);
                else if (CanAct) _right = _clock;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } click:
                Mouse = click.Position;
                _right = -1f;
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                if (Spots() is { Count: > 0 } spots && Steer(spots, key.PhysicalKeycode)) break;
                if (key.PhysicalKeycode == Key.Space) _dash = true;
                if (key.PhysicalKeycode == Key.Escape && Sim.Phase != Phase.Dead) { if (Paused) Back(); else Open(Page.Pause); }
                if (key.PhysicalKeycode == Key.B && Sim.Phase != Phase.Dead && !Victory && !Holding) { if (Paused && Page == Page.Book) Back(); else Open(Page.Book, !Paused || Direct); }
                if (key.PhysicalKeycode == Key.R && Sim.Phase == Phase.Dead && EndWait <= 0f) NewRun();
                break;
        }
    }

    /// <summary>Wer das Fenster verlässt, verliert dabei nichts.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && !_auto && Sim != null && Sim.Phase != Phase.Dead && !Paused) Open(Page.Pause);
        if (what == NotificationWMCloseRequest && Sim != null) Store();
    }

    public Vector2 ToScreen(Vector2 world) => world * _world.Scale.X + _world.Position;
    private Vector2 ToWorld(Vector2 screen) => (screen - _world.Position) / _world.Scale.X;

    private Part Own() => Sim.Player.Parts.TryGetValue(Body.CellAt(Sim.Player.Inward(ToWorld(Mouse))), out var p) ? p : null;

    /// <summary>Beute unter der Maus. Liegt sie unter dem eigenen Körper, gilt das Teil, das man obenauf sieht.</summary>
    private Loot Near()
    {
        if (Own() != null) return null;
        var at = ToWorld(Mouse);
        return Sim.Loot.Where(l => l.Pos.DistanceTo(at) < Tuning.GrabRadius).MinBy(l => l.Pos.DistanceTo(at));
    }

    private int RouteUnderMouse()
    {
        if (Sim.Phase == Phase.Calm && ShowRoutes)
            for (int i = 0; i < Sim.Routes.Count; i++) if (HudLayer.RouteBox(i, Sim.Routes.Count).HasPoint(Mouse)) return i;
        return -1;
    }

    /// <summary>Die Überschrift der Rezeptleiste öffnet das Buch.</summary>
    public bool OverBook => ShowMenu && !Holding && (HudLayer.MenuHead.HasPoint(Mouse) || Shown < Menu.Count && HudLayer.MenuRow(Shown).HasPoint(Mouse));

    private Recipe RecipeUnderMouse()
    {
        if (ShowMenu) for (int i = 0; i < Shown; i++) if (HudLayer.MenuRow(i).HasPoint(Mouse)) return Menu[i].what;
        return null;
    }

    /// <summary>
    /// Sucht Rezepte am Körper und im Wasser. Das ist aufwendig und ändert sich selten,
    /// darum nur, wenn ein Teil dazukommt, geht oder den Platz wechselt.
    /// </summary>
    private void Look()
    {
        var hash = new HashCode();
        hash.Add(Sim.Phase); hash.Add(Choosing); hash.Add(ShowMenu); hash.Add(Known.Count); hash.Add(_melted); hash.Add(Pinned?.Result);
        foreach (var p in Sim.Player.Parts.Values) { hash.Add(p.At); hash.Add(p.Kind); }
        foreach (var l in Sim.Loot) hash.Add(l.Kind);
        int now = hash.ToHashCode();
        if (now == _looked && _lookedAt == Sim) return;
        (_looked, _lookedAt, _tried) = (now, Sim, null);
        Ready = Sim.Phase == Phase.Calm && !Choosing ? Recipes.Ready(Sim.Player) : new();
        // Bekannte Rezepte zeigt schon die Leiste links, der Hinweis gilt den unbekannten.
        _possible = Sim.Phase == Phase.Calm ? Recipes.Possible(Sim.Player.Parts.Values.Select(p => p.Kind).Concat(Sim.Loot.Select(l => l.Kind)), r => !_melted || !Known.Contains(r.Result)) : null;
        Stock();
    }

    /// <summary>Was von den bekannten Rezepten geht mit dem, was dran ist und was treibt?</summary>
    private void Stock()
    {
        Menu.Clear();
        Shown = 0;
        if (!ShowMenu) return;
        var stock = Sim.Player.Parts.Values.Select(p => p.Kind).Concat(Sim.Loot.Select(l => l.Kind)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        foreach (var r in Recipes.All.Where(r => Known.Contains(r.Result)))
            Menu.Add((r, r.Needs.Select((k, i) => stock.GetValueOrDefault(k) > r.Needs.Take(i).Count(n => n == k)).ToArray(), Sim.Adrift(r) != null));
        var sorted = Menu.OrderByDescending(m => m.adrift).ThenByDescending(m => m.have.Count(h => h)).ToList();
        Menu.Clear();
        Menu.AddRange(sorted);
        // Was man sich gemerkt hat, bleibt immer sichtbar.
        Shown = Math.Max(Math.Min(8, Menu.Count(m => m.have.Count(h => h) >= 2)), Menu.FindIndex(m => m.what == Pinned) + 1);
    }

    private void Press()
    {
        if (Sim.Phase == Phase.Dead)
        {
            if (EndWait <= 0f && HudLayer.EndButton.HasPoint(Mouse)) NewRun();
            return;
        }
        if (Paused)
        {
            PressPause();
            return;
        }
        if (Victory)
        {
            if (EndWait > 0f) return;
            if (HudLayer.WonButton(1).HasPoint(Mouse)) NewRun();
            else if (HudLayer.WonButton(0).HasPoint(Mouse)) { Victory = false; Store(); }
            return;
        }
        if (Choosing)
        {
            for (int i = 0; i < Sim.Offer.Count; i++)
                if (HudLayer.OfferBox(i, Sim.Offer.Count).HasPoint(Mouse))
                {
                    GD.Print($"{Sim.Time:0} s: lernt {Songs.All[Sim.Offer[i]].name}");
                    var (name, text) = Songs.All[Sim.Offer[i]];
                    Sim.Learn(i);
                    _hud.Say(name, text, 2.2f);
                    Store();
                    return;
                }
            return;
        }
        if (Sim.Pearls > 0 && HudLayer.Bowl.HasPoint(Mouse)) { HoldsPearl = true; return; }
        int route = RouteUnderMouse();
        if (route >= 0)
        {
            Store();
            GD.Print($"{Sim.Time:0} s: taucht in Tiefe {Sim.Depth + 1}, {Sim.Routes[route].Name}, {Terrain.Info[Sim.Routes[route].Place].Name}{(Sim.Routes[route].Stone ? " mit Klangstein" : "")}, {Sim.Pearls} Perlen, {Sim.Stones} Steine, {Sim.Player.Size}/{Sim.Cap} Teile, veredelt {Sim.Player.Parts.Values.Count(p => p.Level > 1)}: {string.Join(" ", Sim.Player.Parts.Values.GroupBy(p => p.Kind).Select(g => $"{Parts.Of(g.Key).Name} {g.Count()}"))}");
            Sim.Dive(route);
            Pinned = null;
            return;
        }
        // Die Leiste liegt über dem Wasser, also gilt sie zuerst.
        if (OverBook) { Open(Page.Book, true); return; }
        if (RecipeUnderMouse() is { } r) { Choose(r); return; }
        _loot = Near();
        _grip = Mouse;
        if (_loot == null && Own() is { Kind: not Kind.Heart } own) _part = own.At;
    }

    /// <summary>Klick auf ein Rezept: Treibt alles dafür im Wasser, verschmilzt es sofort. Sonst bleiben seine Teile markiert.</summary>
    private void Choose(Recipe r)
    {
        // Die Zeilen rücken nach dem Verschmelzen auf. Ein Doppelklick soll nicht gleich das nächste treffen.
        if (_clock - _brewAt < Tuning.MixTime) return;
        if (!Sim.Brew(r)) { Pinned = Pinned == r ? null : r; return; }
        _brewAt = _clock;
        if (!_brewed) { _brewed = true; Note(); }
        GD.Print($"{Sim.Time:0} s: verschmilzt aus der Leiste {string.Join(", ", r.Needs.Select(k => Parts.Of(k).Name))} zu {Parts.Of(r.Result).Name}, {Sim.Player.Size}/{Sim.Cap} Teile");
        Store();
    }

    private void Release()
    {
        if (_tuning) { _tuning = false; Note(); return; }
        var at = ToWorld(Mouse);
        if (HoldsPearl)
        {
            if (Target is { } spot && Sim.Refine(spot)) GD.Print($"{Sim.Time:0} s: veredelt {Parts.Of(Sim.Player.Parts[spot].Kind).Name} auf Stufe {Sim.Player.Parts[spot].Level}");
        }
        else if (_loot != null)
        {
            if (Target is { } cell) Sim.Attach(_loot, cell);
            else (_loot.Pos, _loot.Vel) = (at, Vector2.Zero);
        }
        else if (_part is { } from)
        {
            // Ein Klick ohne Ziehen verschmilzt, was dort leuchtet.
            if (Mouse.DistanceTo(_grip) < 8f)
            {
                var needs = Recipes.Around(from, Recipes.On(Sim.Player)).FirstOrDefault()?.Recipe;
                if (Sim.Fuse(from)) GD.Print($"{Sim.Time:0} s: verschmilzt {string.Join(", ", needs.Needs.Select(k => Parts.Of(k).Name))} zu {Parts.Of(needs.Result).Name}{(Known.Contains(needs.Result) ? "" : ", neu entdeckt")}");
            }
            else if (Target is { } to) Sim.Move(from, to);
            else if (Pulling) Sim.Detach(from, at);
        }
        else return;
        (_loot, _part, Target, HoldsPearl) = (null, null, null, false);
        Store();
    }

    /// <summary>Sucht den Platz, an dem das gehaltene Teil einrasten würde.</summary>
    private void Aim()
    {
        if (_loot != null && !Sim.Loot.Contains(_loot)) _loot = null;
        if (_part is { } p && !Sim.Player.Parts.ContainsKey(p)) _part = null;
        Target = null;
        Look();
        // Nach dem Verschmelzen gehört der Blick erst der neuen Zelle, nicht dem nächsten Rezept.
        // Unten kehrt diese Methode früh zurück, darum steht die Probe vom letzten Bild hier auf dem Prüfstand.
        if (!Holding || HoldsPearl) (Trial, _trialOf) = (null, default);
        HoverRecipe = Holding || _clock - _brewAt < 1.3f ? null : RecipeUnderMouse();
        HoverLoot = Holding || HoverRecipe != null || RouteUnderMouse() >= 0 ? null : Near();
        HoverPart = Holding || HoverRecipe != null || HoverLoot != null || RouteUnderMouse() >= 0 || Sim.Phase == Phase.Dead ? null : Own();
        var aim = ToWorld(Mouse);
        OnFoe = Aiming && Sim.Foes.Any(f => f.Pos.DistanceTo(aim) < f.Radius + 20f && f.Parts.Values.Any(q => f.At(q).DistanceTo(aim) < Tuning.Cell * 1.1f));
        if (Ready.Count == 0 || HoverPart is not { } touched) (HoverFusion, _tried) = (null, null);
        else if (_tried != touched.At)
        {
            (HoverFusion, _tried) = (null, touched.At);
            if (Recipes.Around(touched.At, Recipes.On(Sim.Player)).FirstOrDefault() is { } fusion)
            {
                var trial = Sim.Player.Copy();
                trial.Fuse(fusion);
                HoverFusion = (fusion, trial.Gather());
            }
        }
        if (!Holding) return;
        if (HoldsPearl) { if (Own() is { } mine && Parts.Cost(mine.Kind, mine.Level) > 0) Target = mine.At; return; }
        Target = Spot();
        if (_trialOf == (_loot, _part, Target, _looked)) return;
        (Trial, _trialOf) = (Try(), (_loot, _part, Target, _looked));
    }

    private (Body, Part)? Try()
    {
        if (Target is not { } to || Sim.Phase != Phase.Calm) return null;
        var trial = Sim.Player.Copy();
        Part held;
        if (_part is { } from)
        {
            trial.Parts.Remove(from, out held);
            if (trial.Parts.TryGetValue(to, out var other)) { other.At = from; trial.Parts[from] = other; }
            held.At = to;
            trial.Parts[to] = held;
        }
        else held = trial.Put(_loot.Kind, to, _loot.Level);
        trial.Gather();
        return (trial, held);
    }

    private Vector2I? Spot()
    {
        var at = Sim.Player.Inward(ToWorld(Mouse));
        var cell = Body.CellAt(at);
        if (cell == _part) return null;
        if (cell != Vector2I.Zero && Sim.Player.Parts.ContainsKey(cell)) return cell;
        if (_loot != null && Sim.Player.Size >= Sim.Cap) return null;
        var free = Sim.Player.Free().Where(c => Body.Offset(c).DistanceTo(at) < Tuning.SnapRadius).ToList();
        return free.Count > 0 ? free.MinBy(c => Body.Offset(c).DistanceTo(at)) : null;
    }

    // ---- Bild für Bild -----------------------------------------------------------------------

    public override void _Process(double delta)
    {
        float frame = Math.Min((float)delta, 0.1f), left = frame;
        _hud.Clock = _clock;
        _sounds.Paused(Paused && !_tuning);
        Pointer();
        if (_rest is { } rest && Spots().Count == 0) (Mouse, _rest) = (rest, null);
        if (Paused) { _right = -1f; _hud.Refresh(); return; }
        _clock += frame;
        _pace.Add(delta);
        _quiet = Sim.Quiet ? _quiet + frame : 0f;
        using (Meter.Time(Meter.Of.Aim)) Aim();
        if (_stop > 0f) { _stop -= frame; left = 0f; }
        if (_slow > 0f) { _slow -= frame; left *= 0.3f; }
        // Bauen im Kampf geht, die Zeit läuft dabei langsam.
        if (Holding && !Sim.Quiet) left *= Tuning.HoldSlow;
        // Während man mitten in der Tiefe ein Lied wählt, steht alles still.
        if (Choosing && Sim.Phase == Phase.Fight) (left, _dash) = (0f, false);
        float before = Sim.Player.Angle;
        while (left > 1e-5f)
        {
            float dt = Math.Min(left, MaxStep);
            left -= dt;
            using (Meter.Time(Meter.Of.Rules)) Sim.Step(dt, new Input { Move = ReadMove(), Aim = ToWorld(Mouse), Dash = _dash, Turn = Turning });
            _dash = false;
            using (Meter.Time(Meter.Of.React)) React();
        }
        if (Turning && !_turned && (_swung += Math.Abs(Mathf.AngleDifference(before, Sim.Player.Angle))) > 1.2f) { _turned = true; _hintTime = 0f; Note(); }
        React();
        using (Meter.Time(Meter.Of.Teach)) Teach(frame);
        using (Meter.Time(Meter.Of.Show)) Present(frame);
    }

    /// <summary>Das Spiel zeichnet seinen eigenen Zeiger. Beim Zielen bleibt die Maus im Fenster, sonst klickt man daneben und das Spiel hält an.</summary>
    private void Pointer()
    {
        var mode = !ShowPointer ? Godot.Input.MouseModeEnum.Visible : Aiming && !_auto ? Godot.Input.MouseModeEnum.ConfinedHidden : Godot.Input.MouseModeEnum.Hidden;
        if (Godot.Input.MouseMode != mode) Godot.Input.MouseMode = mode;
    }

    private static Vector2 ReadMove()
    {
        static float Axis(Key minus, Key plus) =>
            (Godot.Input.IsPhysicalKeyPressed(plus) ? 1f : 0f) - (Godot.Input.IsPhysicalKeyPressed(minus) ? 1f : 0f);
        return new Vector2(Axis(Key.A, Key.D), Axis(Key.W, Key.S));
    }

    /// <summary>Rückmeldung wächst mit dem, was gelungen ist.</summary>
    private void React()
    {
        foreach (var f in Sim.Events)
        {
            _glow.Show(f);
            float x = ToScreen(f.Pos).X;
            switch (f.Kind)
            {
                case FxKind.Pulse:
                    if (f.Mine && f.Step > 0) _sounds.Note(f.Part, f.Step - 1 + (int)Math.Min(6f, f.Size) - 1, (Sim.Phase == Phase.Fight ? -5f : 0f) + Tuning.PulseVolume, x);
                    break;
                case FxKind.Beat when f.Mine:
                    _beats++;
                    _hud.Kick = Math.Max(_hud.Kick, 0.5f);
                    _sounds.Beat(_beats, Sim.Player.BeatLength, Sim.Phase == Phase.Fight, Sim.Foes.Count == 0 ? 0f : Math.Min(1f, Sim.Foes.Sum(b => b.Size) / 30f), Sim.Ground.Place);
                    break;
                case FxKind.Beat: break;
                case FxKind.Hit: _sounds.Play(FxKind.Hit, x, f.Mine ? 5f : Math.Min(6f, f.Size * 1.5f)); if (f.Mine) Shake(3f); break;
                case FxKind.Break: _sounds.Play(FxKind.Break, x, f.Mine ? 5f : 0f); Shake(f.Mine ? 7f : 2.5f); break;
                case FxKind.Cut:
                    _sounds.Play(FxKind.Cut, x, Math.Min(4f, f.Size * 0.6f), 1.1f - Math.Min(0.3f, f.Size * 0.03f));
                    Shake(4f + f.Size);
                    if (!f.Mine) _hud.Kick = 1f;
                    if (!f.Mine) _stop = Math.Max(_stop, Math.Min(0.08f, 0.02f + f.Size * 0.012f));
                    break;
                case FxKind.Heart:
                    _sounds.Play(FxKind.Heart, x, 0f, 1.3f - Math.Min(0.6f, f.Size * 0.02f));
                    Shake(5f + Math.Min(9f, f.Size * 0.6f));
                    if (f.Mine) break;
                    _hud.Kick = 1.5f;
                    _sounds.Chord((int)f.Size);
                    _stop = Math.Max(_stop, Math.Min(0.1f, 0.03f + f.Size * 0.006f));
                    if (Sim.Foes.Count == 0) _slow = 0.6f;
                    else if (Sim.Quiet) _slow = 0.3f;
                    break;
                case FxKind.Hurt: _sounds.Play(FxKind.Hurt, x); Shake(9f); _hud.HurtLeft = 0.5f; _stop = 0.05f; break;
                case FxKind.Smash: _sounds.Play(f.Kind, x); Shake(8f); _stop = 0.04f; break;
                case FxKind.Boom or FxKind.Jelly: _sounds.Play(f.Kind, x); Shake(5f); break;
                case FxKind.Attach: _sounds.Play(FxKind.Attach, x); _sounds.Note(f.Part, f.Step + (int)Math.Min(6f, f.Size), 5f, x); if (Discover(f.Part)) { _hud.Say($"Rezept entdeckt: {Parts.Of(f.Part).Name}", "Vom Gegner abgeschaut. Im Rezeptbuch (B) siehst du, woraus es entsteht.", 3.2f); GD.Print($"{Sim.Time:0} s: schaut {Parts.Of(f.Part).Name} ab"); } break;
                case FxKind.Latch: _sounds.Play(FxKind.Attach, x, -7f, 1.25f); _sounds.Note(f.Part, f.Step + (int)Math.Min(6f, f.Size), 3f, x); Shake(1.5f); break;
                case FxKind.Pearl: _sounds.Pearl(x); if (Sim.Phase == Phase.Calm) Store(); break;
                case FxKind.Refine: _sounds.Play(FxKind.Refine, x, 0f, 0.9f + f.Size * 0.12f); Shake(4f); _stop = 0.05f; break;
                case FxKind.Fuse:
                    _sounds.Play(FxKind.Fuse, x);
                    _sounds.Chord(10);
                    Shake(9f);
                    _stop = 0.09f;
                    bool fresh = Discover(f.Part);
                    Pinned = null;
                    if (!_melted) { _melted = true; Note(); }
                    _hud.Say(fresh ? $"Entdeckt: {Parts.Of(f.Part).Name}" : Parts.Of(f.Part).Name, Parts.Of(f.Part).Text, fresh ? 3.6f : 2.2f, Tuning.MixTime);
                    break;
                case FxKind.StoneBeat: _sounds.Stone((int)f.Size, x); Shake(2f); break;
                case FxKind.StoneWake:
                    _sounds.Play(FxKind.StoneWake, x);
                    Shake(10f);
                    if (Sim.Ground.Stone is { Awake: true } && Sim.Offer.Count > 0)
                    {
                        _hud.Say("Der Stein singt", Sim.Stones <= Tuning.StonesNeeded ? $"Das Herz der Tiefe wird schwächer. {(Sim.Quiet ? "Und du lernst" : "Sobald kein Gegner mehr wach ist, lernst du")} eines seiner Lieder." : "Du lernst eines seiner Lieder.", 3f);
                        GD.Print($"{Sim.Time:0} s: Klangstein {Sim.Stones} geweckt");
                        Store();
                    }
                    break;
                case FxKind.Rage:
                    _sounds.Play(FxKind.Rage, x);
                    Shake(13f);
                    (_stop, _slow) = (0.09f, 0.35f);
                    if (Sim.Foes.Find(b => b.Boss != Boss.None) is not { } mad) break;
                    var (loud, low) = (mad.Boss, f.Step) switch
                    {
                        (Boss.Mother, _) => ("Sie ruft ihre Brut zurück", "Jede Larve, die ankommt, lässt sie nachwachsen"),
                        (Boss.Leviathan, _) => ("Der Leviathan tobt", ""),
                        (_, 1) => ("Es reißt sich los", ""),
                        _ => ("Das nackte Herz", ""),
                    };
                    _hud.Say(loud, low, 2.4f);
                    GD.Print($"{Sim.Time:0} s: {mad.Name}, Abschnitt {f.Step + 1}, eigene Teile {Sim.Player.Size}");
                    break;
                case FxKind.Crash: _sounds.Play(FxKind.Crash, x); Shake(14f); _stop = 0.07f; break;
                case FxKind.Gulp: _sounds.Play(FxKind.Gulp, x); Shake(4f); break;
                case FxKind.Inhale or FxKind.Exhale: _sounds.Play(f.Kind, x); if (f.Kind == FxKind.Exhale) Shake(7f); break;
                case FxKind.Guard: _sounds.Play(FxKind.Guard, x); Shake(6f); _hud.Say("Ein Wächter erwacht", "", 1.6f); break;
                case FxKind.Dive:
                    _sounds.Play(FxKind.Dive, 640f);
                    (_cam, _chains) = (Vector2.Zero, 0);
                    Seen.Clear();
                    _glow.Clear();
                    var big = Sim.Foes.Find(b => b.Boss != Boss.None);
                    _hud.Say(big?.Name ?? Sim.PlaceName, big?.Boss switch
                    {
                        Boss.Mother => "Sie kämpft nicht gern allein",
                        Boss.Leviathan => "Er rennt gegen alles an, was sich bewegt",
                        Boss.Deep => $"Der Mahlstrom ist sein Atem. {Math.Min(Sim.Stones, Tuning.StonesNeeded)} von {Tuning.StonesNeeded} Klangsteinen schwächen es.",
                        _ => Terrain.Info[Sim.Ground.Place].Hint,
                    }, 3.2f);
                    break;
                case FxKind.Clear:
                    _sounds.Chord(12);
                    GD.Print($"{Sim.Time:0} s: Tiefe {Sim.Depth} geschafft, trägt jetzt {Sim.Cap} Teile, verloren bisher {Sim.Lost}, {Sim.Pearls} Perlen. {_pace.Tell()}");
                    if (Sim.Won) Finish();
                    else if (Sim.Depth == Tuning.Depths) _hud.Say("Der Leviathan ist gefallen", "Noch eine Tiefe, dann erreichst du das Herz der Tiefe.", 5f);
                    else if (Sim.Depth == Tuning.MidBoss) _hud.Say("Die Brutmutter ist gefallen", $"Halbzeit. Du hast jetzt Platz für {Sim.Cap} Teile.", 3f);
                    else _hud.Say("Ruhe", $"Alles ist geheilt. Du hast jetzt Platz für {Sim.Cap} Teile.", 2f);
                    Store();
                    break;
                case FxKind.Dead:
                    _sounds.Play(FxKind.Dead, 640f);
                    (EndWait, _slow, _loot, _part, HoldsPearl) = (1.3f, 0f, null, null, false);
                    GD.Print($"{Sim.Time:0} s: TOT in Tiefe {Sim.Depth} ({Sim.PlaceName}) gegen {Sim.Killer}, {Sim.Kills} Gegner, {Sim.Lost} Teile verloren, {Sim.Stones} Steine. {_pace.Tell()}");
                    Forget();
                    break;
                case FxKind.Ignite when f.Part == Kind.Flame: _sounds.Play(f.Kind, x, -9f, 1.4f); break;
                case FxKind.Ring: _sounds.Ring((int)f.Size, x); _rush = 1f; if (Sim.Ground.Paid.Count > _chains) { _chains = Sim.Ground.Paid.Count; _sounds.Chord(8); } break;
                case FxKind.Bounce: _sounds.Play(f.Kind, x, Math.Min(4f, (f.Size - 300f) * 0.02f)); Shake(Math.Min(6f, f.Size * 0.012f)); _rush = 0.6f; break;
                case FxKind.Ram: _sounds.Play(f.Kind, x, f.Mine ? Math.Min(4f, f.Size * 0.4f) : -4f, 1.1f - Math.Min(0.3f, f.Size * 0.02f)); Shake(Math.Min(8f, 2f + f.Size * 0.5f)); if (f.Mine) _stop = Math.Max(_stop, Math.Min(0.05f, 0.015f + f.Size * 0.003f)); break;
                case FxKind.Alarm: _sounds.Play(f.Kind, x); break;
                case FxKind.Dash when f.Mine: _sounds.Play(f.Kind, x); _rush = 1f; break;
                default: _sounds.Play(f.Kind, x, f.Mine || f.Kind is FxKind.Dash or FxKind.Deny or FxKind.Shell or FxKind.Vent or FxKind.Ignite ? 0f : -5f, f.Mine ? 1f : 0.8f); break;
            }
        }
        Sim.Events.Clear();
    }

    /// <summary>Das Ende: Endbildschirm, Sieg und Bestzeit.</summary>
    private void Finish()
    {
        (Victory, EndWait, _loot, _part, HoldsPearl) = (true, 2.2f, null, null, false);
        Wins++;
        Record = Best == 0 || Sim.Time < Best;
        if (Record) Best = (int)Sim.Time;
        Note();
        _sounds.Play(FxKind.StoneWake, 640f);
        _glow.Show(new Fx(FxKind.StoneWake, Sim.Player.Pos));
        GD.Print($"{Sim.Time:0} s: GEWONNEN, Sieg {Wins}, Bestzeit {Best} s, {Sim.Kills} Gegner, {Sim.Lost} Teile verloren, {Sim.Stones} Steine");
    }

    /// <summary>Bringt das gehaltene Teil an diesem Platz ein Rezept zusammen?</summary>
    public bool Completes(Kind kind, Vector2I cell) => Sim.Phase == Phase.Calm && Recipes.Completes(Sim.Player, kind, cell, _part);

    private void Shake(float size) => _shake = Math.Max(_shake, Math.Min(14f, size));

    /// <summary>Kurze Hinweise, die verschwinden, sobald man es getan hat.</summary>
    private void Teach(float dt)
    {
        _hintTime += dt;
        if (Sim.Depth == 0)
        {
            int now = _lesson;
            if (_lesson == 0 && Sim.Player.Pos.Length() > 50f) _lesson = 1;
            if (_lesson <= 1 && Sim.Player.Size >= 2) _lesson = 2;
            if (_lesson == 2 && (Sim.Loot.Count == 0 || Sim.Player.Size >= 5)) _lesson = 3;
            if (now != _lesson) _hintTime = 0f;
            Hint = _lesson switch
            {
                0 => "Schwimm mit W A S D",
                1 => "Zieh ein treibendes Teil mit der Maus an deinen Körper",
                2 => "Der Puls läuft vom Herzen nach außen. Verstärker wirken auf alle Teile, die er danach erreicht",
                _ when TeachTurn => "Halt die rechte Maustaste: Dein Körper dreht sich zur Maus und bleibt danach so stehen",
                // Eine Übungsstrecke: Ringe, dann der brüchige Fels.
                _ when Sim.Ground.Rocks.Any(r => r.Brittle) && Sim.Ground.Rings.All(r => r.Wait <= 0f) && _hintTime < 40f => "Mit der Leertaste gibst du Schub. Probier rechts die Blasenringe oder klick unten auf einen Weg",
                _ when Sim.Ground.Rocks.Any(r => r.Brittle) && _hintTime < 40f => "Brüchiger Fels zerspringt, wenn du mit Schub hineinschwimmst",
                _ => "Fertig gebaut? Dann klick unten auf einen Weg",
            };
        }
        else if (Victory) Hint = "";
        else if (!_melted && Ready.Count > 0) Hint = "Drei deiner Teile passen zusammen. Klick auf eines, das golden leuchtet";
        else if (!_brewed && ShowMenu && Menu.Any(m => m.adrift)) Hint = "Leuchtet links ein Rezept, treiben alle drei Teile bei dir. Klick es an, dann verschmelzen sie";
        else if (ShowPearls) Hint = "Zieh die Perle von oben rechts auf eines deiner Teile. Dann wird es stärker";
        else if (TeachTurn) Hint = "Halt die rechte Maustaste: Dein Körper dreht sich zur Maus und bleibt danach so stehen";
        else if (Sim.Depth == 1 && Sim.Phase == Phase.Fight)
            Hint = Sim.Kills == 0 ? "Deine Waffen feuern bei jedem Puls zum Mauszeiger. Ziel aufs Herz oder schieß Teile ab" : "";
        else if (Sim.Depth == 1 && Sim.Phase == Phase.Calm)
            Hint = Sim.Loot.Count > 0 ? "Bau die treibenden Teile an. Eigene Teile kannst du verschieben oder ganz wegziehen" : "";
        else if (Choosing) Hint = "";
        else if (Sim.Stones == 0 && Sim.Quiet && Sim.Ground.Stone is { Awake: false } stone && (Sim.Phase == Phase.Calm || stone.Pos.DistanceTo(Sim.Player.Pos) < 420f)) Hint = "Bleib acht Herzschläge im Kreis des Klangsteins, dann singt er. Das lockt einen Wächter an";
        else if (Sim.Depth <= 2 && Sim.Phase == Phase.Fight && Sim.Quiet && Sim.Kills > 0) Hint = "Die nächste Gruppe schläft noch. Die Karte rechts zeigt den Weg";
        else if (Sim.Phase == Phase.Calm && Ready.Count == 0 && _possible is { } r) Hint = _melted ? "Drei deiner Teile ergeben etwas Neues. Das Rezeptbuch (B) verrät dir zwei davon" : $"{Parts.Of(r.A).Name}, {Parts.Of(r.B).Name} und {Parts.Of(r.C).Name} lassen sich verschmelzen. Sie müssen sich nur berühren";
        else if (Sim.Phase == Phase.Calm && Sim.Player.Size >= Sim.Cap && Sim.Loot.Count > 0) Hint = "Kein Platz mehr. Zieh ein Teil auf ein anderes, um sie zu tauschen";
        else Hint = "";
    }

    private void Present(float dt)
    {
        if (EndWait > 0f) EndWait -= dt;
        if ((_hud.BannerWait -= dt) <= 0f) _hud.BannerLeft -= dt;
        _hud.HurtLeft -= dt;
        _hud.Kick = Mathf.MoveToward(_hud.Kick, 0f, dt * 4f);
        _shake = Mathf.MoveToward(_shake, 0f, dt * 30f);
        bool calm = Sim.Phase == Phase.Calm;
        float speed = Sim.Player.Vel.Length();
        // Beim Bauen nah heran, beim Schwimmen weiter weg und vorausschauend, sonst fliegt man blind in die Wand.
        bool still = calm && (speed < 60f || Holding);
        _rush = Mathf.MoveToward(_rush, 0f, dt * 1.6f);
        float zoom = Mathf.Clamp((still ? 1.5f : 1.16f) - Sim.Player.Radius * (still ? 0.0032f : 0.0024f), still ? 0.78f : 0.68f, 1.4f) - (still ? 0f : Math.Clamp((speed - 260f) / 500f, 0f, 1f) * 0.1f);
        // Große Gegner brauchen Überblick, sonst sieht man ihre Bahnen nicht kommen.
        if (Sim.Phase == Phase.Fight && Sim.Foes.Any(b => b.Boss != Boss.None && !b.Asleep)) zoom = Math.Max(0.62f, zoom * 0.84f);
        if (Close > 0f) zoom *= Close;
        _zoom = Mathf.Lerp(_zoom, zoom, Math.Min(1f, dt * (still ? 2f : 2.6f)));
        var look = Sim.Player.Pos + (still ? new Vector2(0, 75f) : Sim.Player.Vel.LimitLength(560f) * 0.3f + (ToWorld(Mouse) - Sim.Player.Pos).LimitLength(420f) * 0.12f);
        // Im Film sind beide Seiten im Bild.
        if (Close > 0f) look = Sim.Player.Pos + (still ? new Vector2(0, -34f) : Sim.Player.Vel.LimitLength(500f) * 0.15f) + (Sim.Foes.Where(f => !f.Asleep).MinBy(f => f.Pos.DistanceTo(Sim.Player.Pos)) is { } near ? (near.Pos - Sim.Player.Pos).LimitLength(560f) * 0.45f : Vector2.Zero);
        _cam = _cam.Lerp(look, Math.Min(1f, dt * 4.5f));
        if (Sim.Phase != Phase.Dead && (_rush > 0f || speed > Sim.Player.TopSpeed * 1.15f) && speed > 200f) for (int i = 0; i < 2; i++) _glow.Rush(Sim.Player.Pos, Sim.Player.Vel, Sim.Player.Radius);
        for (int i = 0; i < Sim.Ground.Cave.Halls.Count; i++) if (Sim.Ground.Cave.Halls[i].Pos.DistanceTo(Sim.Player.Pos) < Sim.Ground.Cave.Halls[i].R + 60f) Seen.Add(i);
        var shake = new Vector2(Mathf.Sin(_clock * 71f), Mathf.Cos(_clock * 83f)) * _shake;
        _world.Scale = _glow.Scale = _threat.Scale = Vector2.One * _zoom;
        _world.Position = _glow.Position = _threat.Position = new Vector2(640, 360) - _cam * _zoom + shake;
        (_world.Clock, _world.Mouse, _world.HeldLoot, _world.HeldPart, _world.Target, _world.HoverLoot) = (_clock, ToWorld(Mouse), _loot, _part, Target, HoverLoot);
        _sea.Show(_cam, Math.Min(1f, Sim.Depth / (float)Tuning.Depths), Terrain.Info[Sim.Ground.Place].Tint, dt);
        _sea.Walls(Sim.Ground.Cave, _world.Position, _zoom);
        _glow.Advance(dt);
        (_world.HeldPearl, _world.Turning, _world.TeachTurn) = (HoldsPearl, Turning, TeachTurn);
        (_world.Ready, _world.HoverFusion, _world.Pulls) = (Holding ? null : Ready, HoverFusion?.what, HoverFusion?.pulls);
        foreach (var v in Sim.Ground.Vents) if (v.Erupts && Sim.Phase == Phase.Fight) for (int i = 0; i < 3; i++) _glow.Burn(v.Pos, Tuning.VentRadius);
        foreach (var w in Sim.Ground.Weeds) if (w.Lit) for (int i = 0; i < 2; i++) _glow.Burn(w.Pos, w.R);
        _sounds.Advance(dt);
        _world.QueueRedraw();
        _threat.Clock = _clock;
        _threat.QueueRedraw();
        _hud.Refresh();
    }
}
