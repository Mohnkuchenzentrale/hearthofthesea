using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Anzeigen, Wegkarten, Hinweise und Menüs.</summary>
public partial class HudLayer : CanvasLayer
{
    public Main Game;
    private Canvas _canvas, _cards;
    private float _dealt;
    private int _over = -1;
    private object _hand;

    public override void _Ready() { Layer = 10; AddChild(_cards = new Canvas { Hud = this, Cards = true }); AddChild(_canvas = new Canvas { Hud = this }); }

    public void Refresh()
    {
        _canvas.QueueRedraw();
        _cards.Visible = Game.Sim.Phase == Phase.Calm && Game.ShowRoutes && Game.Close <= 0f && !Game.Paused;
        if (!_cards.Visible) return;
        // Die Karten zeigen viele kleine Körper. Ihr Atmen braucht keine 164 Bilder je Sekunde, der Zeiger darauf schon.
        int over = Game.Holding ? -1 : Enumerable.Range(0, Game.Sim.Routes.Count).FirstOrDefault(i => RouteBox(i, Game.Sim.Routes.Count).HasPoint(Game.Mouse), -1);
        if (over == _over && _hand == Game.Sim.Routes && Clock >= _dealt && Clock < _dealt + 1f / 30f) return;
        (_over, _hand, _dealt) = (over, Game.Sim.Routes, Clock);
        _cards.QueueRedraw();
    }

    public float HurtLeft, BannerLeft, BannerWait, Clock, Kick;
    public string Banner = "", Under = "";

    public void Say(string banner, string under, float seconds, float wait = 0f) => (Banner, Under, BannerLeft, BannerWait) = (banner, under, seconds, wait);
    /// <summary>Steht gerade etwas groß im Bild oder gleich?</summary>
    public bool Telling => BannerLeft > 0f;

    /// <summary>Die Perlen oben rechts. Von hier zieht man sie auf ein Teil.</summary>
    public static readonly Rect2 Bowl = new(1150, 58, 108, 50);
    public static Rect2 OfferBox(int i, int count) => new(640f - count * 180f + i * 360f + 10f, 270f, 340f, 170f);
    public static Rect2 RouteBox(int i, int count) => new(640f - count * 192f + i * 384f + 8f, 556f, 368f, 146f);
    public static readonly Rect2 EndButton = new(500, 440, 280, 50);
    public static Rect2 WonButton(int i) => new(352 + i * 296, 560, 280, 50);
    /// <summary>Die kleine Karte des Ortes.</summary>
    public static readonly Rect2 Map = new(1078, 142, 180, 124);
    /// <summary>Eine Zeile der Rezeptleiste links, in der Ruhe.</summary>
    public static readonly Rect2 MenuHead = new(20, 116, 152, 22);
    public static Rect2 MenuRow(int i) => new(24, 140 + i * 33, 144, 31);
    /// <summary>Die Pause: Weiter, Rezeptbuch, Ton und mit Abstand der neue Durchgang.</summary>
    public static Rect2 PauseButton(int i) => new(236, 226 + i * 62 + (i == 3 ? 54 : 0), 290, 50);
    /// <summary>Der Lautstärkeregler im dritten Feld.</summary>
    public static readonly Rect2 Slider = new(302, 371, 192, 8);
    public static Rect2 AskButton(int i) => new(386 + i * 264, 384, 244, 50);
    /// <summary>Das Rezeptbuch, zwei Reihen zu acht Karten, darunter ein fester Platz für die Beschreibung.</summary>
    public static Rect2 Card(int i) => new(48 + i % 8 * 149, 140 + i / 8 * 174, 143, 164);
    public static readonly Rect2 Detail = new(48, 494, 1186, 112), BackButton = new(500, 630, 280, 50);

    private static (Vector2 at, float scale) Mini(Rect2 box, List<Body> foes, int i)
    {
        float slot = (box.Size.X - 24f) / foes.Count, scale = Math.Min(0.8f, Math.Min(slot, 80f) / (2f * foes[i].Radius + 24f));
        return (box.Position + new Vector2(12f + slot * (i + 0.5f), 87f), scale);
    }

    private sealed partial class Canvas : Node2D
    {
        public HudLayer Hud;
        /// <summary>Diese Ebene trägt nur die Karten der Tauchwege.</summary>
        public bool Cards;
        private Font _font;

        public override void _Ready() { _font = ThemeDB.FallbackFont; Material = _flesh.Material; }

        private readonly Flesh _flesh = new();

        /// <summary>Alle Flächen haben dieselben weichen Ecken wie die Haut der Körper.</summary>
        private void Plate(Rect2 box, Color fill) => Paint.Box(this, box, fill);
        private void Frame(Rect2 box, Color edge, float width) => Paint.Box(this, box, edge, Math.Max(1f, Mathf.Round(width)));

        /// <summary>Schrift zeichnet Godot selbst, darum muss vorher alles andere auf dem Bild sein.</summary>
        private void Write(Vector2 p, string s, HorizontalAlignment side, float width, int size, Color c)
        {
            if (s == "" || c.A <= 0.004f) return;
            Paint.Flush();
            DrawString(_font, p, s, side, width, size, c);
        }
        private void Text(string s, Vector2 p, int size, Color c) => Write(p, s, HorizontalAlignment.Left, -1, size, c);
        private void Middle(string s, float y, int size, Color c) => Write(new Vector2(0, y), s, HorizontalAlignment.Center, 1280, size, c);
        private void In(Rect2 box, string s, float y, int size, Color c) => Write(box.Position + new Vector2(0, y), s, HorizontalAlignment.Center, box.Size.X, size, c);

        public override void _Draw()
        {
            using var lap = Meter.Time(Meter.Of.Hud);
            Paint.Begin(this, _flesh);
            if (Cards) DrawRoutes(Hud.Game, Hud.Game.Sim); else Paper();
            Paint.End();
        }

        private void Paper()
        {
            var game = Hud.Game;
            var sim = game.Sim;
            var soft = new Color(0.72f, 0.86f, 0.92f);
            if (Hud.HurtLeft > 0f) Paint.Rect(this, new Rect2(0, 0, 1280, 720), new Color(0.8f, 0.08f, 0.12f, Hud.HurtLeft * 0.45f));

            if (game.Close > 0f) { DrawFilm(game, sim); return; }
            if (game.Paused) { DrawPause(game, sim); if (game.ShowPointer) DrawPointer(game, sim); return; }
            // Der Sieg gehört dem eigenen Körper, die Anzeigen schweigen.
            if (game.Victory) { DrawVictory(game, sim); if (game.ShowPointer) DrawPointer(game, sim); return; }
            DrawGoal(sim);
            Text(sim.Depth == 0 ? "Riff" : $"Tiefe {sim.Depth}{(sim.Depth <= Tuning.Final ? $" von {Tuning.Final}" : "")}", new Vector2(28, 38), 20, soft);
            Text(sim.Depth == 0 ? "" : sim.PlaceName, new Vector2(28, 60), 15, new Color(soft, 0.65f));
            DrawHeart(sim);
            DrawTreasure(game, sim);
            DrawMap(game, sim);
            if (sim.Phase == Phase.Fight)
            {
                int left = sim.Foes.Count;
                if (left > 0) Write(new Vector2(1000, 38), $"Noch {left} Gegner{(!sim.Quiet ? "" : left == 1 ? ", er schläft" : ", alle schlafen")}", HorizontalAlignment.Right, 252, 17, sim.Quiet ? new Color(0.72f, 0.86f, 0.92f) : new Color(1f, 0.6f, 0.58f));
                DrawArrows(game, sim);
            }
            if (Hud.BannerLeft > 0f && Hud.BannerWait <= 0f && !game.Paused && !game.Choosing && !game.Victory)
            {
                float a = Math.Min(1f, Hud.BannerLeft * 1.5f);
                // Oben, damit der eigene Körper frei bleibt.
                Middle(Hud.Banner, 132, Hud.Banner.Length > 34 ? 34 : 44, new Color(0.9f, 0.97f, 1f, a));
                Middle(Hud.Under, 166, 19, new Color(soft, a));
            }
            else if (sim.Phase != Phase.Dead && game.Hint is { Length: > 0 } hint)
            {
                // Lange Hinweise werden kleiner, damit sie die Leiste links nicht verdecken.
                int size = _font.GetStringSize(hint, HorizontalAlignment.Left, -1, 20).X > 880f ? 17 : 20;
                float w = _font.GetStringSize(hint, HorizontalAlignment.Left, -1, size).X + 40f;
                Plate(new Rect2(640 - w / 2, 112, w, 42), new Color(0.01f, 0.05f, 0.08f, 0.72f));
                Middle(hint, 140, size, new Color(1f, 0.92f, 0.7f));
            }
            DrawBoss(sim);
            if (game.ShowMenu) DrawMenu(game, sim);
            if (game.Choosing) DrawOffer(game, sim);
            if (sim.Phase == Phase.Dead) DrawEnd(game, sim);
            // Steht die Beschreibung schon groß im Bild, braucht es sie nicht noch einmal am Zeiger.
            else if (!game.Choosing && !(Hud.Telling && game.HoverPart is { } p && Hud.Under == Parts.Of(p.Kind).Text)) { if (game.ShowPulse && Lifter(game, sim) == null) DrawPulse(game, sim); DrawReach(game, sim); DrawTip(game, sim); }
            if (game.ShowPointer) DrawPointer(game, sim);
        }

        /// <summary>Im Film steht nur da, was zur Szene gehört.</summary>
        private void DrawFilm(Main game, Sim sim)
        {
            if (Hud.BannerLeft > 0f && Hud.BannerWait <= 0f && sim.Phase == Phase.Calm)
            {
                float a = Math.Min(1f, Hud.BannerLeft * 1.5f);
                Middle(Hud.Banner, 170, 44, new Color(0.9f, 0.97f, 1f, a));
                Middle(Hud.Under, 206, 19, new Color(0.72f, 0.86f, 0.92f, a));
            }
            DrawBoss(sim);
            if (game.ShowMenu) DrawMenu(game, sim);
            if (sim.Phase == Phase.Calm && !Hud.Telling) DrawTip(game, sim);
            if (game.ShowPointer) DrawPointer(game, sim);
        }

        private static readonly Color Sight = new(1f, 0.93f, 0.3f), Edge = new(0.01f, 0.03f, 0.05f, 0.9f);
        private static readonly Vector2[] Arrow = { new(0, 0), new(0, 27), new(6.5f, 21), new(11, 31), new(16, 28.5f), new(11.5f, 19), new(20, 19) };

        /// <summary>Beim Zielen ein Fadenkreuz mit Punktspur vom Körper, beim Bauen und in Menüs ein großer Pfeil.</summary>
        private void DrawPointer(Main game, Sim sim)
        {
            var at = game.Mouse;
            void Ring(float r, Color c) { Paint.Halo(this, at, r, Edge, 7f); Paint.Halo(this, at, r, c, 3.2f); }
            if (game.Holding) { Ring(23f, Sight); return; }
            if (!game.Aiming)
            {
                var shape = Array.ConvertAll(Arrow, p => at + p);
                Paint.Path(this, shape, Edge, 6f, true);
                Paint.Fill(this, shape, Sight);
                return;
            }
            // Die Punkte laufen im Takt des Herzens vom Körper zum Ziel, das Auge findet daran entlang.
            var from = game.ToScreen(sim.Player.Pos);
            var way = (at - from).Normalized();
            float start = sim.Player.Radius * game.Zoom + 8f, end = from.DistanceTo(at) - 34f, step = 24f;
            float run = Mathf.PosMod(1f - sim.Player.BeatIn / sim.Player.BeatLength, 1f);
            for (float d = start + run * step; d < end; d += step)
            {
                float near = Math.Clamp((d - start) / Math.Max(1f, end - start), 0f, 1f), fade = Math.Min(1f, (d - start) / step);
                Paint.Disc(this, from + way * d, 3.6f, new Color(Edge, 0.4f * fade));
                Paint.Disc(this, from + way * d, 2.2f, new Color(Sight, (0.25f + 0.5f * near) * fade));
            }
            // Über einem Gegner schließt sich das Kreuz und wird weiß.
            var c = game.OnFoe ? Colors.White : Sight;
            float r = (game.OnFoe ? 14f : 17f) + Hud.Kick * 6f;
            Ring(r, c);
            for (int i = 0; i < 4; i++)
            {
                var d = Vector2.FromAngle(i * Mathf.Pi / 2f + (game.OnFoe ? Mathf.Pi / 4f : 0f));
                Paint.Line(this, at + d * (r + 1f), at + d * (r + 14f), Edge, 7f);
                Paint.Line(this, at + d * (r + 2f), at + d * (r + 12f), c, 3.2f);
            }
            Paint.Disc(this, at, 5f, Edge);
            Paint.Disc(this, at, 3f, c);
        }

        /// <summary>Die bekannten Rezepte, eine Zeile je Rezept. Hell ist, was da ist, dunkel, was fehlt.</summary>
        private void DrawMenu(Main game, Sim sim)
        {
            var soft = new Color(0.72f, 0.86f, 0.92f);
            int more = game.Menu.Count - game.Shown;
            Plate(new Rect2(20, 116, 152, 28 + game.Shown * 33 + (more > 0 ? 24 : 0)), new Color(0.01f, 0.05f, 0.07f, 0.62f));
            if (game.OverBook) Frame(MenuHead, new Color(0.45f, 0.95f, 0.92f), 1.5f);
            Text($"Rezepte {game.Known.Count}/{Recipes.All.Length} (B)", new Vector2(29, 132), 13, game.OverBook ? Colors.White : new Color(Paint.Gold, 0.85f));
            // Der Rest ist eingeklappt, ein Klick öffnet das Buch.
            if (more > 0) Text(game.Shown > 0 ? $"{more} weitere im Buch" : $"{more} im Buch", MenuRow(game.Shown).Position + new Vector2(5, 14), 12, game.OverBook ? Colors.White : new Color(soft, 0.7f));
            var touched = game.HeldKind ?? game.HoverLoot?.Kind ?? game.HoverPart?.Kind;
            for (int i = 0; i < game.Shown; i++)
            {
                var (r, have, adrift) = game.Menu[i];
                var row = MenuRow(i);
                bool all = have.All(h => h), pinned = game.Pinned == r;
                // Was golden pulsiert, verschmilzt mit einem Klick auf die Zeile.
                if (adrift) Plate(row, new Color(Paint.Gold, 0.22f + 0.12f * Mathf.Sin(Hud.Clock * 5f)));
                if (pinned || game.HoverRecipe == r) Frame(row, new Color(Paint.Gold, pinned ? 1f : 0.6f), pinned ? 2f : 1.2f);
                float y = row.GetCenter().Y;
                for (int k = 0; k < 3; k++)
                {
                    var at = new Vector2(41 + k * 29, y);
                    Paint.Cell(this, r.Needs[k], at, 0.88f, Hud.Clock, have[k] ? 1f : 0.3f);
                    if (r.Needs[k] == touched) Paint.Outline(this, Paint.Hex(at, 15f), Colors.White, 2f);
                }
                var c = all ? Paint.Gold : new Color(soft, 0.3f);
                Paint.Line(this, new Vector2(116, y), new Vector2(125, y), c, 2f);
                Paint.Fill(this, [new Vector2(124, y - 4.5f), new Vector2(131, y), new Vector2(124, y + 4.5f)], c);
                Paint.Cell(this, r.Result, new Vector2(149, y), 0.88f, Hud.Clock, all ? 1f : 0.45f);
            }
            if ((game.HoverRecipe ?? game.Pinned) is not { } mark) return;
            // Zeigt, welche Teile gemeint sind, am Körper und im Wasser.
            float beat = 0.5f + 0.5f * Mathf.Sin(Hud.Clock * 6f);
            var glow = Sight.Lerp(Colors.White, beat * 0.6f);
            var spots = sim.Player.Parts.Values.Where(p => mark.Needs.Contains(p.Kind)).Select(p => (sim.Player.At(p), sim.Player.Angle)).Concat(sim.Loot.Where(l => mark.Needs.Contains(l.Kind)).Select(l => (l.Pos, 0f)));
            if (game.HoverRecipe == mark && sim.Adrift(mark) is { } three)
            {
                // Ein Klick nimmt genau diese drei. Der goldene Platz ist ihr Ziel.
                spots = three.Select(l => (l.Pos, 0f));
                if (sim.Berth(three) is { } goal)
                {
                    var to = game.ToScreen(sim.Player.Spot(goal));
                    foreach (var l in three) Paint.Beam(this, [game.ToScreen(l.Pos), to], new Color(Paint.Gold, 0.22f + 0.12f * beat), 3f);
                    Paint.Cell(this, mark.Result, to, game.Zoom, Hud.Clock, 0.45f + 0.25f * beat);
                    Paint.Outline(this, Paint.Hex(to, 18f * game.Zoom, sim.Player.Angle), Paint.Gold, 3f);
                }
            }
            foreach (var (spot, angle) in spots)
            {
                var at = game.ToScreen(spot);
                var edge = at.Clamp(new Vector2(12, 12), new Vector2(1268, 708));
                if (edge != at) { Paint.Disc(this, edge, 8f, Edge); Paint.Disc(this, edge, 6f, glow); continue; }
                var hex = Paint.Hex(at, (20f + beat * 3f) * game.Zoom, angle);
                Paint.Outline(this, hex, Edge, 7f);
                Paint.Outline(this, hex, glow, 4f);
            }
        }

        /// <summary>Oben die Hülle, darunter das Herz des Bosses. Kerben zeigen, wo er sich verändert.</summary>
        private void DrawBoss(Sim sim)
        {
            if (sim.Phase != Phase.Fight || sim.Foes.Find(f => f.Boss != Boss.None) is not { Asleep: false, Shell: > 0f } b) return;
            var red = new Color(1f, 0.3f, 0.36f);
            const float x = 440f, w = 400f, y = 676f;
            int stages = Sim.Stages(b);
            float husk = Math.Clamp(Sim.Husk(b) / b.Shell, 0f, 1f), heart = b.Heart.Hp / b.Heart.MaxHp;
            Paint.Heart(this, new Vector2(x - 24f, y + 9f), 1.25f, true, Mathf.Exp(-(b.BeatLength - b.BeatIn) * 7f));
            Plate(new Rect2(x, y - 5f, w, 8f), new Color(0.03f, 0.05f, 0.08f, 0.8f));
            if (husk > 0.02f) Plate(new Rect2(x, y - 5f, w * husk, 8f), new Color(0.72f, 0.5f, 0.56f));
            Plate(new Rect2(x, y + 7f, w, 14f), new Color(0.03f, 0.05f, 0.08f, 0.8f));
            if (heart > 0.03f) Plate(new Rect2(x, y + 7f, w * heart, 14f), b.Safe > 0f ? Colors.White.Lerp(red, 0.4f) : b.Act == Act.Daze ? Paint.Gold : red);
            for (int i = 1; i < stages; i++) Paint.Line(this, new Vector2(x + w * i / stages, y - 7f), new Vector2(x + w * i / stages, y + 23f), new Color(0.02f, 0.03f, 0.05f, stages - i > b.Stage ? 0.95f : 0.3f), 3f);
            In(new Rect2(x, y - 32f, w, 24f), b.Name, 17, 15, new Color(1f, 0.8f, 0.78f, 0.9f));
        }

        private void DrawHeart(Sim sim)
        {
            float y = sim.Phase == Phase.Calm ? 90f : 676f, hp = sim.Player.Alive ? sim.Player.Heart.Hp / sim.Player.Heart.MaxHp : 0f;
            var red = new Color(1f, 0.42f, 0.4f);
            float since = sim.Player.BeatLength - sim.Player.BeatIn;
            Paint.Heart(this, new Vector2(37, y + 3), 1.25f, false, Mathf.Exp(-since * 8f), since > 0.12f ? Mathf.Exp((0.12f - since) * 8f) : 0f);
            Plate(new Rect2(56, y - 7, 170, 14), new Color(0.02f, 0.05f, 0.08f, 0.8f));
            Plate(new Rect2(56, y - 7, 170 * hp, 14), red);
            bool full = sim.Player.Size >= sim.Cap;
            Text($"Teile {Math.Max(0, sim.Player.Size)} / {sim.Cap}", new Vector2(240, y + 6), 16, full ? new Color(1f, 0.85f, 0.5f) : new Color(0.72f, 0.86f, 0.92f));
            float dash = sim.DashReady;
            Plate(new Rect2(56, y + 13, 170, 5), new Color(0.02f, 0.05f, 0.08f, 0.8f));
            Plate(new Rect2(56, y + 13, 170 * dash, 5), dash >= 1f ? new Color(0.55f, 0.92f, 1f) : new Color(0.3f, 0.5f, 0.6f));
            if (sim.Phase == Phase.Fight || sim.Depth == 0) Text("Leertaste: Schub", new Vector2(56, y + 33), 13, new Color(0.72f, 0.86f, 0.92f, 0.6f));
        }

        /// <summary>Perlen und Klangsteine, die beiden Dinge, die man neben dem Kämpfen sammelt.</summary>
        private void DrawTreasure(Main game, Sim sim)
        {
            if (sim.Depth == 0 && sim.Pearls == 0) return;
            bool over = Bowl.HasPoint(game.Mouse) && sim.Pearls > 0 || game.HoldsPearl;
            Plate(Bowl, new Color(0.02f, 0.07f, 0.1f, 0.75f));
            Frame(Bowl, new Color(Scenery.Pearl, over ? 1f : sim.Pearls >= Tuning.Refine2 ? 0.6f : 0.2f), over ? 2.5f : 1.5f);
            Scenery.Pearls(this, Bowl.Position + new Vector2(28, 25), 10f);
            Text($"{sim.Pearls}", Bowl.Position + new Vector2(54, 34), 26, Scenery.Pearl);
            if (game.ShowPearls && !game.Holding && !game.Paused)
            {
                // Eine Perle macht vor, wohin sie soll.
                float beat = 0.5f + 0.5f * Mathf.Sin(Hud.Clock * 5f), run = Mathf.PosMod(Hud.Clock * 0.45f, 1f);
                Frame(Bowl.Grow(3f + beat * 5f), new Color(Scenery.Pearl, 0.9f - beat * 0.5f), 3f);
                var part = sim.Player.Parts.Values.Where(p => p.Kind != Kind.Heart).OrderByDescending(p => Parts.Of(p.Kind).Weapon).ThenBy(p => p.Step).First();
                var (start, goal) = (Bowl.Position + new Vector2(28, 25), game.ToScreen(sim.Player.At(part)));
                for (int i = 1; i < 14; i++) Paint.Disc(this, start.Lerp(goal, i / 14f), 2f, new Color(Scenery.Pearl, 0.3f));
                Paint.Outline(this, Paint.Hex(goal, 26f, sim.Player.Angle), new Color(Scenery.Pearl, 0.4f + beat * 0.6f), 3f);
                Scenery.Pearls(this, start.Lerp(goal, Mathf.SmoothStep(0f, 1f, Math.Min(1f, run * 1.3f))), 8f);
            }
            if (sim.Depth == 0) return;
            if (Bowl.HasPoint(game.Mouse) && !game.HoldsPearl) Write(new Vector2(660, 288), $"Perlen stecken in Muscheln. Zieh sie auf ein Teil, dann wird es stärker. Beim ersten Mal kostet das {Tuning.Refine2}", HorizontalAlignment.Right, 598, 13, Scenery.Pearl);
            if (new Rect2(850, 34, 90, 26).HasPoint(game.Mouse)) Write(new Vector2(342, 78), $"{Math.Min(sim.Stones, Tuning.StonesNeeded)} von {Tuning.StonesNeeded} Klangsteinen geweckt. Jeder schwächt das Herz der Tiefe", HorizontalAlignment.Right, 598, 14, Scenery.Stone);
        }

        /// <summary>Der ganze Weg hinab: Wo man ist und was am Ende wartet.</summary>
        private void DrawGoal(Sim sim)
        {
            const float x = 440f, gap = 40f, y = 26f;
            var soft = new Color(0.72f, 0.86f, 0.92f);
            var gold = Paint.Gold;
            Paint.Line(this, new Vector2(x, y), new Vector2(x + gap * (Tuning.Final - 1), y), new Color(soft, 0.22f), 2f);
            if (sim.Depth > 1) Paint.Line(this, new Vector2(x, y), new Vector2(x + gap * (Math.Min(sim.Depth, Tuning.Final) - 1), y), new Color(soft, 0.75f), 3f);
            for (int d = 1; d <= Tuning.Final; d++)
            {
                var at = new Vector2(x + gap * (d - 1), y);
                bool boss = d is Tuning.MidBoss or Tuning.Depths, end = d == Tuning.Final, done = d < sim.Depth || d == sim.Depth && sim.Phase == Phase.Calm;
                var c = end ? new Color(1f, 0.42f, 0.4f) : boss ? new Color(1f, 0.72f, 0.45f) : soft;
                float r = end ? 11f + Mathf.Sin(Hud.Clock * 3f) * 1.3f : boss ? 8f : 5f;
                Paint.Disc(this, at, r, done ? c : new Color(0.02f, 0.08f, 0.11f));
                if (end && !done) Paint.Disc(this, at, r * 0.55f, c);
                Paint.Halo(this, at, r, new Color(c, done ? 1f : 0.75f), 2f);
                if (d == sim.Depth) Paint.Halo(this, at, r + 5f + Mathf.Sin(Hud.Clock * 4f), gold, 2.2f);
                if (boss || end)
                {
                    string name = d == Tuning.MidBoss ? "Brutmutter" : end ? "Herz der Tiefe" : "Leviathan";
                    Write(at + new Vector2(end ? 18 : -60, end ? 5 : 28), name, end ? HorizontalAlignment.Left : HorizontalAlignment.Center, 120, end ? 14 : 12, new Color(c, done ? 0.5f : 0.95f));
                }
            }
            // Jeder Klangstein nimmt dem Herz etwas Kraft, das sieht man hier.
            for (int i = 0; i < Tuning.StonesNeeded && sim.Depth > 0; i++) Scenery.Glyph(this, new Vector2(x + gap * (Tuning.Final - 1) + 26 + i * 18, y + 20), 6.5f, i < sim.Stones ? 1f : 0f);
        }

        /// <summary>Kammern, Gegnergruppen und Schätze des Ortes. Was man schon gesehen hat, ist heller.</summary>
        private void DrawMap(Main game, Sim sim)
        {
            var cave = sim.Ground.Cave;
            if (sim.Depth == 0 || cave.Halls.Count == 0 || game.Paused || game.Choosing || game.Victory || sim.Phase == Phase.Dead) return;
            var low = new Vector2(cave.Halls.Min(h => h.Pos.X - h.R), cave.Halls.Min(h => h.Pos.Y - h.R));
            var high = new Vector2(cave.Halls.Max(h => h.Pos.X + h.R), cave.Halls.Max(h => h.Pos.Y + h.R));
            float scale = Math.Min((Map.Size.X - 16f) / (high.X - low.X), (Map.Size.Y - 16f) / (high.Y - low.Y));
            Vector2 On(Vector2 p) => Map.GetCenter() + (p - (low + high) / 2f) * scale;
            Plate(Map, new Color(0.01f, 0.05f, 0.07f, 0.82f));
            var tint = Terrain.Info[sim.Ground.Place].Tint.Lightened(0.25f);
            Color Shade(bool seen) => new Color(0.05f, 0.11f, 0.14f).Lerp(tint, seen ? 0.55f : 0.2f);
            foreach (var (a, b, w) in cave.Links) Paint.Line(this, On(cave.Halls[a].Pos), On(cave.Halls[b].Pos), Shade(game.Seen.Contains(a) && game.Seen.Contains(b)), Math.Max(3f, w * 1.7f * scale));
            for (int i = 0; i < cave.Halls.Count; i++) Paint.Disc(this, On(cave.Halls[i].Pos), cave.Halls[i].R * scale, Shade(game.Seen.Contains(i)));
            foreach (var r in sim.Ground.Rocks.Where(r => r.Brittle)) Paint.Disc(this, On(r.Pos), 2.6f, new Color(1f, 0.93f, 0.75f, 0.8f));
            foreach (var r in sim.Ground.Rocks.Where(r => r.Opens)) Paint.Disc(this, On(r.Pos), 1.6f, r.Inside != null ? Paint.Gold : Scenery.Pearl);
            if (sim.Ground.Stone is { } stone) Scenery.Glyph(this, On(stone.Pos), 6f, stone.Awake ? 1f : 0.35f);
            foreach (var f in sim.Foes) Paint.Disc(this, On(f.Pos), f.Size > 20 ? 4.2f : 2.8f, f.Asleep ? new Color(0.95f, 0.5f, 0.5f, 0.65f) : new Color(1f, 0.3f, 0.32f));
            var me = On(sim.Player.Pos);
            Paint.Halo(this, me, 5f + Mathf.Sin(Hud.Clock * 5f), Colors.White, 1.4f);
            Paint.Disc(this, me, 2.4f, Colors.White);
        }

        /// <summary>Das Ende des Spiels. In der Mitte steht der Körper, der es geschafft hat.</summary>
        private void DrawVictory(Main game, Sim sim)
        {
            if (game.EndWait > 0.9f) return;
            float a = 1f - Math.Clamp(game.EndWait / 0.9f, 0f, 1f);
            var soft = new Color(0.72f, 0.86f, 0.92f, a);
            Paint.Rect(this, new Rect2(0, 0, 1280, 720), new Color(0.005f, 0.03f, 0.045f, 0.88f * a));
            Middle("Das Herz der Tiefe ist besiegt", 92, 46, new Color(Paint.Gold, a));
            Middle("Du hast es geschafft. Mit diesem Körper bist du bis ganz nach unten getaucht.", 126, 18, soft);
            Paint.Soft(this, new Vector2(640, 254), 190f, new Color(0.2f, 0.75f, 0.72f, 0.16f * a));
            Paint.Body(this, sim.Player, new Vector2(640, 254), Math.Min(1.3f, 100f / sim.Player.Radius), Vector2.Zero, Hud.Clock);
            Figures(396, a, ("Minuten", Main.Clock(sim.Time)), ("Gegner zerlegt", $"{sim.Kills}"), ("Teile verloren", $"{sim.Lost}"), ("Klangsteine", $"{sim.Stones}"));
            if (game.Wins > 1) Write(new Vector2(300, 440), game.Record ? "Neue Bestzeit" : $"Bestzeit {Main.Clock(game.Best)}", HorizontalAlignment.Center, 170, 14, game.Record ? new Color(Paint.Gold, a) : soft);
            Middle($"{(game.Wins == 1 ? "Dein erster Sieg" : $"Dein {game.Wins}. Sieg")}, {game.Known.Count} von {Recipes.All.Length} Rezepten entdeckt", 478, 16, soft);
            Middle("Unter dem Herzen geht das Meer weiter, ohne Boden und immer härter.", 536, 16, new Color(1f, 0.95f, 0.8f, a));
            if (game.EndWait > 0f) return;
            DrawButton(game, WonButton(0), "Weitertauchen", Look.Main);
            DrawButton(game, WonButton(1), "Neuer Durchgang");
        }

        /// <summary>Zahlen nebeneinander, darunter klein, was sie zählen.</summary>
        private void Figures(float y, float a, params (string what, string many)[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                var at = new Vector2(640f + (i - list.Length / 2f) * 170f, y);
                Write(at, list[i].many, HorizontalAlignment.Center, 170, 32, new Color(1f, 0.95f, 0.8f, a));
                Write(at + new Vector2(0, 23), list[i].what, HorizontalAlignment.Center, 170, 14, new Color(0.72f, 0.86f, 0.92f, 0.8f * a));
            }
        }

        private void DrawOffer(Main game, Sim sim)
        {
            Paint.Rect(this, new Rect2(0, 0, 1280, 720), new Color(0.005f, 0.03f, 0.04f, 0.6f));
            Middle("Welches Lied lernt dein Herz?", 232, 30, Scenery.Stone);
            for (int i = 0; i < sim.Offer.Count; i++)
            {
                var box = OfferBox(i, sim.Offer.Count);
                var (name, text) = Songs.All[sim.Offer[i]];
                bool over = box.HasPoint(game.Mouse);
                Plate(box, over ? new Color(0.06f, 0.22f, 0.22f, 0.98f) : new Color(0.02f, 0.09f, 0.1f, 0.95f));
                Frame(box, new Color(Scenery.Stone, over ? 1f : 0.45f), over ? 3f : 1.5f);
                Paint.Soft(this, box.Position + new Vector2(170, 40), 46f, new Color(Scenery.Stone, over ? 0.28f : 0.12f));
                Scenery.Sign(this, sim.Offer[i], box.Position + new Vector2(170, 40), 21f, new Color(Scenery.Stone, over ? 1f : 0.8f), Hud.Clock);
                In(box, name, 92, 21, new Color(1f, 0.95f, 0.8f));
                Paint.Flush();
                DrawMultilineString(_font, box.Position + new Vector2(20, 120), text, HorizontalAlignment.Center, box.Size.X - 40, 15, 3, new Color(0.82f, 0.93f, 0.95f));
            }
        }

        /// <summary>Pfeile zeigen auf Gegner außerhalb des Bildes.</summary>
        private void DrawArrows(Main game, Sim sim)
        {
            // Von den Schlafenden zeigt nur die nächste Gruppe, wo es weitergeht.
            var next = sim.Quiet ? sim.Foes.MinBy(f => f.Group) : null;
            foreach (var f in sim.Foes)
            {
                if (f.Asleep && f != next) continue;
                var goal = f.Asleep ? sim.Ground.Cave.Way(sim.Player.Pos, f.Pos).next : f.Pos;
                var p = f.Asleep ? new Vector2(640, 360) + (goal - sim.Player.Pos).Normalized() * 2000f : game.ToScreen(f.Pos);
                if (new Rect2(0, 0, 1280, 720).HasPoint(p) || f.Asleep && new Rect2(0, 0, 1280, 720).HasPoint(game.ToScreen(f.Pos))) continue;
                var edge = p.Clamp(new Vector2(34, 34), new Vector2(1246, 686));
                var d = (p - new Vector2(640, 360)).Normalized();
                Paint.Fill(this, [edge + d * 12f, edge - d * 7f + d.Orthogonal() * 9f, edge - d * 7f - d.Orthogonal() * 9f], f.Asleep ? new Color(0.72f, 0.95f, 1f, 0.6f + 0.3f * Mathf.Sin(Hud.Clock * 4f)) : new Color(1f, 0.4f, 0.42f, 0.85f));
            }
        }

        private void DrawRoutes(Main game, Sim sim)
        {
            var routes = sim.Routes;
            // Eine Zeile für beides: Zeigt die Maus auf einen Weg, steht hier, was an dem Ort besonders ist.
            int seen = game.Holding ? -1 : Enumerable.Range(0, routes.Count).FirstOrDefault(i => RouteBox(i, routes.Count).HasPoint(game.Mouse), -1);
            if (routes.Count > 1) Middle("Wohin tauchst du?", 522, 20, new Color(0.9f, 0.97f, 1f));
            if (seen >= 0) Middle($"{Terrain.Info[routes[seen].Place].Name}: {Terrain.Info[routes[seen].Place].Hint}", 545, 15, Terrain.Info[routes[seen].Place].Tint.Lightened(0.5f));
            else if (routes.Count > 1) Middle("Was du dort besiegst, kannst du zerlegen und bei dir anbauen.", 545, 15, new Color(0.72f, 0.86f, 0.92f, 0.85f));
            for (int i = 0; i < routes.Count; i++)
            {
                var r = routes[i];
                var box = RouteBox(i, routes.Count);
                bool over = box.HasPoint(game.Mouse) && !game.Holding;
                Plate(box, over ? new Color(0.05f, 0.17f, 0.22f, 0.96f) : new Color(0.015f, 0.06f, 0.09f, 0.9f));
                Frame(box, new Color(0.45f, 0.85f, 0.92f, over ? 1f : 0.4f), over ? 3f : 1.5f);
                var tint = Terrain.Info[r.Place].Tint;
                Plate(new Rect2(box.Position + new Vector2(14, 4), new Vector2(box.Size.X - 28, 4)), tint.Lightened(0.15f));
                In(box, r.Name, 24, 17, new Color(1f, 0.92f, 0.75f));
                In(box, Terrain.Info[r.Place].Name + (r.Stone ? ", Klangstein" : ""), 42, 13, tint.Lightened(0.45f));
                if (r.Stone) Scenery.Glyph(this, box.Position + new Vector2(box.Size.X - 22, 26), 12f, 0.8f);
                for (int k = 0; k < r.Foes.Count; k++)
                {
                    var (at, scale) = Mini(box, r.Foes, k);
                    Paint.Body(this, r.Foes[k], at, scale, at + Vector2.Down * 100f, Hud.Clock);
                }
                for (int k = 0; k < r.Finds.Count; k++) Paint.Icon(this, r.Finds[k], box.Position + new Vector2(64 + k * 60, 78), 1.4f, Parts.Of(r.Finds[k]).Color, Vector2.Zero, Hud.Clock);
                In(box, sim.Depth + 1 == Tuning.Final ? (sim.Stones == 0 ? "Das Ziel. Kein Klangstein schwächt es" : $"Das Ziel. {Math.Min(sim.Stones, Tuning.StonesNeeded)} {(sim.Stones == 1 ? "Klangstein schwächt" : "Klangsteine schwächen")} es") : r.Foes.Count == 0 ? $"Keine Gegner. 3 Perlen und Platz für {r.Cap} weiteres Teil" : $"Danach hast du Platz für {r.Cap} weitere Teile", 138, 13, new Color(0.72f, 0.86f, 0.92f, 0.8f));
            }
        }

        /// <summary>Erklärt das Teil unter der Maus.</summary>
        private void DrawTip(Main game, Sim sim)
        {
            Kind? kind = null;
            string extra = "", melt = "";
            int level = 1;
            if (game.HoldsPearl)
            {
                if (game.Target is not { } spot || !sim.Player.Parts.TryGetValue(spot, out var own2)) return;
                int cost = Parts.Cost(own2.Kind, own2.Level);
                (kind, level, extra) = (own2.Kind, own2.Level, $"Stufe {own2.Level + 1} für {cost} Perlen: hält mehr aus und wirkt stärker{(cost > sim.Pearls ? cost - sim.Pearls == 1 ? ". Dir fehlt noch 1" : $". Dir fehlen noch {cost - sim.Pearls}" : "")}");
            }
            else if (game.HeldKind is { } held)
            {
                kind = held;
                extra = game.Target is { } t && sim.Preview(t) is { } u ? $"Puls hier: {(game.Trial?.part.In ?? u).Describe()}" : sim.Player.Size >= sim.Cap && game.HoldsLoot ? "Kein Platz mehr. Zieh es auf ein anderes Teil, um zu tauschen" : game.Pulling ? "Lass los, dann löst es sich von deinem Körper" : "";
            }
            else if (sim.Phase == Phase.Calm && game.ShowRoutes && Enumerable.Range(0, sim.Routes.Count).Any(i => RouteBox(i, sim.Routes.Count).HasPoint(game.Mouse)))
            {
                int i = Enumerable.Range(0, sim.Routes.Count).First(n => RouteBox(n, sim.Routes.Count).HasPoint(game.Mouse));
                var r = sim.Routes[i];
                for (int k = 0; k < r.Foes.Count; k++)
                {
                    var (at, scale) = Mini(RouteBox(i, sim.Routes.Count), r.Foes, k);
                    if (r.Foes[k].Parts.TryGetValue(Body.CellAt((game.Mouse - at) / scale), out var p)) (kind, extra) = (p.Kind, $"Teil von: {r.Foes[k].Name}");
                    if (p != null) level = p.Level;
                }
                for (int k = 0; k < r.Finds.Count; k++) if (game.Mouse.DistanceTo(RouteBox(i, sim.Routes.Count).Position + new Vector2(64 + k * 60, 78)) < 24f) kind = r.Finds[k];
            }
            else if (sim.Phase == Phase.Calm && game.HoverLoot is { } l) (kind, level) = (l.Kind, l.Level);
            else if (sim.Phase == Phase.Calm && game.HoverPart is { } own) (kind, level, extra) = (own.Kind, own.Level, own.Kind == Kind.Heart ? "" : $"Puls hier: {own.In.Describe()}");
            else if (game.HoverRecipe is { } r)
            {
                var (_, have, adrift) = game.Menu.First(m => m.what == r);
                kind = r.Result;
                extra = $"Zutaten: {string.Join(", ", r.Needs.Select(k => Parts.Of(k).Name))}";
                melt = adrift ? (sim.Player.Size < sim.Cap ? "Klick aufs Rezept: Die drei verschmelzen und docken bei dir an" : "Klick aufs Rezept: Die drei verschmelzen. Du hast keinen Platz mehr, darum treibt die Zelle neben dir") : !have.All(h => h) ? $"Dir fehlt noch: {string.Join(", ", r.Needs.Where((_, i) => !have[i]).Select(k => Parts.Of(k).Name))}" : game.Ready.Any(x => x.Recipe == r) ? "Die drei berühren sich schon. Klick auf eines, das golden leuchtet" : game.Pinned == r ? "Alle drei sind da. Bau sie so an, dass sie sich berühren" : "Alle drei sind da. Klick aufs Rezept, dann bleiben sie markiert";
            }
            if (game.HoverFusion is { } f)
                melt = (game.Known.Contains(f.what.Recipe.Result) ? $"Ein Klick macht daraus: {Parts.Of(f.what.Recipe.Result).Name}" : "Ein Klick macht daraus etwas Neues") + (f.pulls.Count > 0 ? $". {(f.pulls.Count == 1 ? "1 Teil rückt" : $"{f.pulls.Count} Teile rücken")} nach" : "");
            else if (game.Holding && !game.HoldsPearl && kind is { } mine && game.Target is { } goal && game.Completes(mine, goal)) melt = "Hier passt es zu zwei Teilen daneben";
            if (kind is not { } what) return;
            var info = Parts.Of(what);
            if (Lifter(game, sim) is { } lift)
            {
                var (_, by) = lift;
                // Prisma und Kaleidoskop zählen, was vor ihnen sitzt. Hier steht, was das gerade bringt.
                if (by.Kind is Kind.Prism or Kind.Kaleido) extra += by.In.After(by.Kind, by.Level).Power - by.In.Power is var gain && gain > 0f ? $". Gibt hier {gain:0.#} Stärke dazu" : ". Davor fehlt noch eine Wirkung";
                extra += Reach(lift.body, by).Count is var n && n == 0 ? ". Dahinter hängt noch nichts" : n == 1 ? ". Wirkt auf 1 Teil dahinter" : $". Wirkt auf {n} Teile dahinter";
            }
            // Geht es um den eigenen Körper, steht die Beschreibung daneben, nie darauf. Dafür bricht sie um.
            var mid = game.ToScreen(sim.Player.Pos);
            float rim = sim.Player.Radius * game.Zoom + 30f, room = 1264f - mid.X - rim - 26f;
            bool own3 = game.HoverPart != null || game.Holding;
            bool beside = own3 && room >= 200f;
            float most = game.HoverRecipe != null ? 256f : beside ? Math.Min(300f, room) : own3 ? 300f : 620f;
            var lines = Wrap(info.Text, 14, most).Select(s => (s, new Color(0.85f, 0.93f, 0.97f))).Concat(Wrap(extra, 14, most).Select(s => (s, new Color(1f, 0.92f, 0.6f)))).Concat(Wrap(melt, 14, most).Select(s => (s, Paint.Gold))).ToList();
            string title = info.Name + (level > 1 ? $", Stufe {level}" : "");
            var size = new Vector2(26f + Math.Max(120f, Math.Max(Wide(title, 17), lines.Max(l => Wide(l.s, 14)))), 32f + lines.Count * 21f);
            var pos = game.Mouse + new Vector2(26, 22);
            if (pos.X + size.X > 1270) pos.X = game.Mouse.X - size.X - 20;
            if (pos.Y + size.Y > 712) pos.Y = game.Mouse.Y - size.Y - 16;
            if (beside)
            {
                Vector2 At(float x) => new(x, Math.Clamp(game.Mouse.Y - size.Y / 2f, x + size.X > 1066f ? 276f : 178f, 512f - size.Y));
                pos = At(mid.X + rim);
                // Das gehaltene Teil soll nicht darunter verschwinden.
                if (game.Holding && new Rect2(pos, size).Grow(34f).HasPoint(game.Mouse) && mid.X - rim - size.X > 176f) pos = At(mid.X - rim - size.X);
            }
            else if (game.HoverLoot != null && game.Mouse.X < mid.X && game.Mouse.X - size.X - 24f > 176f) pos.X = game.Mouse.X - size.X - 24f;
            if (game.HoverRecipe != null) pos = new Vector2(184, Math.Clamp(game.Mouse.Y - 24f, 178f, 510f - size.Y));
            Plate(new Rect2(pos, size), new Color(0.01f, 0.04f, 0.07f, 0.94f));
            Frame(new Rect2(pos, size), new Color(info.Color, 0.8f), 1.5f);
            Text(title, pos + new Vector2(13, 22), 17, info.Color);
            for (int i = 0; i < lines.Count; i++) Text(lines[i].s, pos + new Vector2(13, 43 + i * 21), 14, lines[i].Item2);
        }

        private float Wide(string s, int size) => _font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;

        private List<string> Wrap(string s, int size, float width)
        {
            var lines = new List<string>();
            foreach (var word in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (lines.Count > 0 && Wide(lines[^1] + " " + word, size) <= width) lines[^1] += " " + word; else lines.Add(word);
            return lines;
        }

        /// <summary>Der Umwandler unter der Maus, dessen Wirkung gerade gezeigt wird. Beim Ziehen am Körper, wie er danach wäre.</summary>
        private static (Body body, Part part)? Lifter(Main game, Sim sim) =>
            sim.Phase != Phase.Calm ? null
            : game.Holding ? game.Trial is { } t && Parts.Of(t.part.Kind).Mod ? t : null
            : game.HoverPart is { } p && Parts.Of(p.Kind).Mod ? (sim.Player, p) : null;

        /// <summary>Alles, was der Puls erst nach diesem Teil erreicht.</summary>
        private static List<Part> Reach(Body body, Part from)
        {
            var on = new HashSet<Part> { from };
            foreach (var p in body.Parts.Values.OrderBy(p => p.Step)) if (p.From.Any(on.Contains)) on.Add(p);
            on.Remove(from);
            return on.ToList();
        }

        /// <summary>Zeigt, was "dahinter" heißt: Punkte laufen vom Umwandler zu allen Teilen, auf die er wirkt.</summary>
        private void DrawReach(Main game, Sim sim)
        {
            if (Lifter(game, sim) is not { } lift) return;
            var (body, from) = lift;
            var on = Reach(body, from);
            var light = new Color(0.8f, 1f, 0.95f);
            float run = Mathf.PosMod(Hud.Clock * 1.4f, 1f);
            Vector2 On(Part p) => game.ToScreen(sim.Player.Spot(p.At));
            foreach (var p in on) Paint.Outline(this, Paint.Hex(On(p), 17f * game.Zoom, sim.Player.Angle), new Color(light, 0.85f), 2.5f);
            foreach (var p in on)
                foreach (var q in p.From.Where(q => q == from || on.Contains(q)))
                {
                    Paint.Beam(this, [On(q), On(p)], new Color(light, 0.3f), 3f);
                    Paint.Disc(this, On(q).Lerp(On(p), run), 3.4f, light);
                }
            Paint.Outline(this, Paint.Hex(On(from), 19f * game.Zoom, sim.Player.Angle), Colors.White, 3.5f);
        }

        /// <summary>Für den ersten Hinweis: Der Puls läuft sichtbar vom Herzen nach außen, langsamer als in Wirklichkeit.</summary>
        private void DrawPulse(Main game, Sim sim)
        {
            var body = sim.Player;
            float t = (body.BeatLength - body.BeatIn) / 0.2f;
            var light = new Color(1f, 0.93f, 0.7f);
            Vector2 On(Part p) => game.ToScreen(body.At(p));
            Paint.Halo(this, On(body.Heart), (17f + Math.Min(t, 3f) * 5f) * game.Zoom, new Color(light, 0.8f * Mathf.Exp(-t * 1.4f)), 3f);
            foreach (var p in body.Parts.Values)
            {
                if (p.Step < 1) continue;
                float way = t - (p.Step - 1);
                foreach (var q in p.From)
                {
                    Paint.Beam(this, [On(q), On(p)], new Color(light, 0.45f), 4f);
                    if (way is > 0f and < 1f) { Paint.Soft(this, On(q).Lerp(On(p), way), 26f, new Color(light, 0.75f)); Paint.Disc(this, On(q).Lerp(On(p), way), 7f, light); }
                }
                if (way < 1f) continue;
                float fade = Mathf.Exp(-(way - 1f) * 1.1f);
                Paint.Outline(this, Paint.Hex(On(p), (17f + 5f * (1f - fade)) * game.Zoom, body.Angle), new Color(light, fade), 5f);
            }
        }

        /// <summary>Main ist der Knopf, den man meistens will. Danger verwirft etwas.</summary>
        private enum Look { Plain, Main, Danger }

        private void DrawButton(Main game, Rect2 box, string text, Look look = Look.Plain, string note = "")
        {
            bool over = box.HasPoint(game.Mouse);
            var edge = look == Look.Danger ? new Color(1f, 0.6f, 0.5f) : new Color(0.45f, 0.85f, 0.92f);
            Plate(box, look == Look.Main ? over ? new Color(0.1f, 0.44f, 0.46f) : new Color(0.06f, 0.31f, 0.34f) : over ? new Color(0.07f, 0.22f, 0.28f) : new Color(0.02f, 0.08f, 0.12f));
            Frame(box, new Color(edge, over || look == Look.Main ? 1f : 0.5f), over ? 3f : 1.5f);
            if (note == "") { In(box, text, box.Size.Y / 2f + 7f, 19, Colors.White); return; }
            Text(text, box.Position + new Vector2(20, box.Size.Y / 2f + 7f), 19, Colors.White);
            Write(box.Position + new Vector2(0, box.Size.Y / 2f + 6f), note, HorizontalAlignment.Right, box.Size.X - 20f, 16, Paint.Gold);
        }

        private static readonly (string keys, string what)[] Controls =
        {
            ("W A S D", "Schwimmen"), ("Leertaste", "Schub"), ("Maus", "Zielen"), ("Teil ziehen", "Anbauen, versetzen, ablösen"), ("Perle ziehen", "Teil verstärken"),
            ("Rechte Maustaste halten", "Körper zur Maus drehen"), ("B", "Rezeptbuch"), ("Esc", "Pause"),
#if WEB
            ("F", "Vollbild an und aus"),
#endif
        };

        /// <summary>Links, was man tun kann, rechts die Steuerung.</summary>
        private void DrawPause(Main game, Sim sim)
        {
            var soft = new Color(0.72f, 0.86f, 0.92f);
            Paint.Rect(this, new Rect2(0, 0, 1280, 720), new Color(0.005f, 0.02f, 0.035f, 0.93f));
            if (game.Page == Page.Book) { DrawBook(game); return; }
            if (game.Page == Page.Ask)
            {
                Middle("Neuen Durchgang beginnen?", 306, 32, new Color(0.9f, 0.97f, 1f));
                Middle("Dein jetziger Durchgang geht dabei verloren. Entdeckte Rezepte behältst du.", 344, 17, soft);
                DrawButton(game, AskButton(0), "Abbrechen", Look.Main);
                DrawButton(game, AskButton(1), "Neu beginnen", Look.Danger);
                return;
            }
            Text("Pause", new Vector2(236, 160), 40, new Color(0.9f, 0.97f, 1f));
            Text(sim.Depth == 0 ? sim.PlaceName : $"Tiefe {sim.Depth}, {sim.PlaceName}", new Vector2(238, 192), 16, soft);
            DrawButton(game, PauseButton(0), "Weiter", Look.Main);
            DrawButton(game, PauseButton(1), "Rezeptbuch", Look.Plain, $"{game.Known.Count} von {Recipes.All.Length}");
            DrawButton(game, PauseButton(3), "Neuer Durchgang");
            Middle("Pfeiltasten und Enter gehen in den Menüs auch.", 606, 14, new Color(soft, 0.6f));
            if (sim.Songs.Count > 0)
            {
                // Was das Herz schon gelernt hat, sonst nachzulesen gibt es das nirgends.
                float wide = sim.Songs.Sum(s => Wide(Songs.All[s].name, 15) + 56f), sx = Math.Max(30f, 640f - wide / 2f);
                foreach (var s in sim.Songs)
                {
                    Scenery.Sign(this, s, new Vector2(sx + 14, 650), 11f, Scenery.Stone, Hud.Clock);
                    Text(Songs.All[s].name, new Vector2(sx + 32, 655), 15, new Color(1f, 0.95f, 0.8f));
                    sx += Wide(Songs.All[s].name, 15) + 56f;
                }
            }
            // Der Ton: ziehen oder klicken
            var ton = PauseButton(2);
            bool over = ton.HasPoint(game.Mouse);
            Plate(ton, new Color(0.02f, 0.08f, 0.12f));
            Frame(ton, new Color(0.45f, 0.85f, 0.92f, over ? 1f : 0.5f), over ? 3f : 1.5f);
            Text("Ton", ton.Position + new Vector2(20, 32), 19, Colors.White);
            Plate(Slider, new Color(1f, 1f, 1f, 0.14f));
            float at = Slider.Size.X * game.Volume / 10f;
            if (at > 8f) Plate(new Rect2(Slider.Position, new Vector2(at, 8)), new Color(0.36f, 0.93f, 0.86f));
            Paint.Disc(this, Slider.Position + new Vector2(at, 4), 9f, Colors.White);
            Paint.Line(this, new Vector2(590, 130), new Vector2(590, 576), new Color(soft, 0.16f), 1.5f);
            Text("Steuerung", new Vector2(646, 160), 22, Paint.Gold);
            for (int i = 0; i < Controls.Length; i++)
            {
                float y = 192f + i * 39f, x = 646f;
                foreach (var key in Controls[i].keys == "W A S D" ? ["W", "A", "S", "D"] : new[] { Controls[i].keys })
                {
                    var cap = new Rect2(x, y, Math.Max(28f, Wide(key, 15) + 20f), 28);
                    Plate(cap, new Color(0.05f, 0.14f, 0.18f));
                    Frame(cap, new Color(soft, 0.45f), 1.5f);
                    In(cap, key, 20, 15, Colors.White);
                    x += cap.Size.X + 5f;
                }
                Text(Controls[i].what, new Vector2(868, y + 20), 17, soft);
            }
        }

        private Recipe _read;

        /// <summary>Unbekannte Rezepte zeigen zwei Zutaten. Die dritte findet man selbst.</summary>
        private void DrawBook(Main game)
        {
            var soft = new Color(0.72f, 0.86f, 0.92f);
            Text("Rezeptbuch", new Vector2(48, 66), 32, new Color(0.9f, 0.97f, 1f));
            Write(new Vector2(48, 64), $"{game.Known.Count} von {Recipes.All.Length} entdeckt", HorizontalAlignment.Right, 1186, 19, Paint.Gold);
            Text("Drei passende Teile, die sich berühren, werden nach dem Kampf mit einem Klick zu einer Zelle.", new Vector2(48, 98), 16, soft);
            Text("Geht die Zelle kaputt, sind alle drei verloren.", new Vector2(48, 121), 16, new Color(1f, 0.8f, 0.66f));
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                var r = Recipes.All[i];
                var box = Card(i);
                if (box.HasPoint(game.Mouse)) _read = r;
                bool known = game.Known.Contains(r.Result), over = _read == r;
                var info = Parts.Of(r.Result);
                Plate(box, over ? new Color(0.04f, 0.15f, 0.19f) : new Color(0.02f, 0.08f, 0.11f, 0.9f));
                Frame(box, over ? new Color(0.45f, 0.95f, 0.92f) : known ? new Color(Paint.Gold, 0.6f) : new Color(soft, 0.2f), over ? 2.5f : 1.5f);
                var top = box.Position + new Vector2(71.5f, known ? 52 : 60);
                if (known) Paint.Cell(this, r.Result, top, 1.7f, Hud.Clock);
                else
                {
                    Paint.Outline(this, Paint.Hex(top, 27f), new Color(soft, 0.3f), 2f);
                    In(box, "?", 70, 28, new Color(soft, 0.5f));
                }
                if (known) In(box, info.Name, 104, 16, info.Color);
                for (int k = 0; k < 3; k++) Ingredient(r, k, known, box.Position + new Vector2(71.5f + (k - 1) * 42, 134));
            }
            Plate(Detail, new Color(0.02f, 0.08f, 0.11f, 0.9f));
            if (_read is { } read)
            {
                bool known = game.Known.Contains(read.Result);
                var info = Parts.Of(read.Result);
                Text(known ? info.Name : "Noch nicht entdeckt", Detail.Position + new Vector2(24, 36), 22, known ? info.Color : soft);
                if (known) Text(info.Text, Detail.Position + new Vector2(24, 62), 16, new Color(0.85f, 0.93f, 0.97f));
                for (int k = 0; k < (known ? 3 : 2); k++) Ingredient(read, k, known, Detail.Position + new Vector2(38 + k * 34, known ? 88 : 72));
                Text(known ? string.Join(", ", read.Needs.Select(n => Parts.Of(n).Name)) : $"{Parts.Of(read.A).Name}, {Parts.Of(read.B).Name} und noch etwas", Detail.Position + new Vector2(known ? 134 : 100, known ? 94 : 78), 16, new Color(1f, 0.92f, 0.6f));
            }
            else In(Detail, game.Known.Count == 0 ? "Zwei Teile von jedem Rezept siehst du schon. Findest du das dritte?" : "Zeig auf ein Rezept, dann steht hier, was es kann.", 63, 17, soft);
            DrawButton(game, BackButton, game.Direct ? "Zurück zum Spiel" : "Zurück zur Pause", Look.Main);
        }

        private void Ingredient(Recipe r, int k, bool known, Vector2 at)
        {
            if (known || k < 2) { Paint.Cell(this, r.Needs[k], at, 1f, Hud.Clock); return; }
            var soft = new Color(0.72f, 0.86f, 0.92f);
            Paint.Outline(this, Paint.Hex(at, 16f), new Color(soft, 0.35f), 1.5f);
            In(new Rect2(at.X - 20f, at.Y, 40f, 10f), "?", 7, 18, new Color(soft, 0.6f));
        }

        private void DrawEnd(Main game, Sim sim)
        {
            if (game.EndWait > 0f) return;
            Paint.Rect(this, new Rect2(0, 0, 1280, 720), new Color(0.005f, 0.02f, 0.035f, 0.8f));
            Middle("Versunken", 226, 54, new Color(0.75f, 0.9f, 1f));
            Middle($"Tiefe {sim.Depth}, {sim.PlaceName}", 262, 20, new Color(0.72f, 0.86f, 0.92f));
            Figures(326, 1f, ("Minuten", Main.Clock(sim.Time)), ("Gegner zerlegt", $"{sim.Kills}"), ("Teile verloren", $"{sim.Lost}"));
            if (sim.Killer != "") Middle($"Zuletzt gegen: {sim.Killer}", 398, 16, new Color(1f, 0.6f, 0.58f));
            DrawButton(game, EndButton, "Neuer Durchgang", Look.Main);
        }
    }
}
