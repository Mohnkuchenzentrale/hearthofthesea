using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Zeichnet, was an einem Ort im Wasser steht.</summary>
public static class Scenery
{
    public static readonly Color Pearl = new(1f, 0.93f, 0.95f), Stone = new(0.55f, 0.95f, 0.85f);

    public static void Draw(CanvasItem on, Sim sim, float clock, Func<Vector2, float, bool> seen)
    {
        var g = sim.Ground;
        foreach (var s in g.Streams) Stream(on, s, clock);
        if (g.Whirl is { } w)
        {
            // Die Bögen wandern so schnell und in die Richtung, wie das Wasser gerade zieht.
            int n = g.Reach > Tuning.WhirlRadius * 1.3f ? 16 : 9;
            float pull = Math.Min(1.6f, Math.Abs(g.Force));
            for (int i = 0; i < n; i++)
            {
                float r = g.Reach * (1f - Mathf.PosMod(g.Spin * 0.16f + i / (float)n, 1f)), a = Math.Abs(g.Spin) * 1.1f + clock * 0.4f + i * 2.4f + r * 0.01f;
                float strong = (0.4f * (1f - r / g.Reach) + 0.06f) * (0.35f + 0.65f * pull) * Math.Min(1f, (g.Reach - r) / 60f);
                Paint.Arc(on, w, r, a, a + 2.1f, 28, new Color(0.75f, 0.5f, 1f, strong), 2.4f + pull * 1.4f);
            }
        }
        foreach (var v in g.Vents) if (seen(v.Pos, 140f)) Vent(on, v, sim.Phase == Phase.Fight, clock);
        if (g.Stone is { } stone) Klangstein(on, stone, clock);
        foreach (var r in g.Rocks) if (!seen(r.Pos, r.R * 2f + 20f)) continue; else if (r.Pearls > 0) Shell(on, r, clock); else if (r.Inside != null) Crate(on, r); else if (r.Brittle) Brittle(on, r, g.Place, clock); else Rock(on, r, g.Place);
        foreach (var j in g.Jellies) if (seen(j.Pos, 60f)) Jelly(on, j, clock);
        foreach (var r in g.Rings) if (seen(r.Pos, 130f)) Hoop(on, r, clock, false);
        foreach (var c in sim.Clouds) Ink(on, c, clock);
        foreach (var p in sim.Loose) Pearls(on, p.Pos, 4.5f);
    }

    /// <summary>Seetang liegt über den Körpern, so wirkt man darin versteckt und gebremst.</summary>
    public static void Above(CanvasItem on, Sim sim, float clock, Func<Vector2, float, bool> seen)
    {
        foreach (var r in sim.Ground.Rings) if (seen(r.Pos, 130f)) Hoop(on, r, clock, true);
        foreach (var w in sim.Ground.Weeds) if (seen(w.Pos, w.R + 80f)) Kelp(on, w, clock, sim.Player.Pos.DistanceTo(w.Pos) < w.R + sim.Player.Radius ? 0.5f : 1f);
    }

    /// <summary>Ein Büschel Seetang: breite, gewellte Blätter mit leuchtenden Spitzen, alle in einem Aufruf gezeichnet. Vor dem eigenen Körper wird er dünner, damit man ihn noch lesen kann.</summary>
    private static void Kelp(CanvasItem on, Weed w, float clock, float thick)
    {
        var low = w.Lit ? new Color(0.35f, 0.1f, 0.04f, 0.85f * thick) : new Color(0.02f, 0.16f, 0.13f, 0.8f * thick);
        var high = w.Lit ? new Color(1f, 0.6f, 0.2f, 0.9f * thick) : new Color(0.2f, 0.68f, 0.42f, 0.8f * thick);
        Paint.Soft(on, w.Pos, w.R * 1.25f, new Color(low, 0.6f));
        int n = (int)(w.R / 4.5f);
        const int joints = 8;
        Span<Vector2> tips = stackalloc Vector2[n];
        for (int i = 0; i < n; i++)
        {
            var root = w.Pos + Vector2.FromAngle(i * 2.399f) * w.R * 0.9f * Mathf.Sqrt((i + 0.5f) / n);
            float h = 38f + i * 7 % 23, wide = 4.6f + i * 5 % 3 * 1.3f, lean = Mathf.Sin(i * 1.7f) * 7f;
            var last = root;
            var tone = high.Lerp(low, i % 3 * 0.22f);
            // Die Mittelrippe leuchtet, zum Rand hin wird das Blatt durchsichtig.
            int row = Rib(root, Vector2.Zero, low);
            for (int k = 1; k <= joints; k++)
            {
                float t = k / (float)joints, sway = Mathf.Sin(clock * 1.4f + root.X * 0.03f + root.Y * 0.02f - t * 2.2f) * 9f * t;
                var at = root + new Vector2(sway + lean * t * t, -h * t);
                float half = k == joints ? 0f : wide * (0.45f + 0.75f * Mathf.Sin(t * Mathf.Pi));
                int next = Rib(at, (at - last).Orthogonal().Normalized() * half, low.Lerp(tone, t));
                for (int s = 0; s < 2; s++) { Paint.Face(row + s, row + s + 1, next + s + 1); Paint.Face(row + s, next + s + 1, next + s); }
                (last, row) = (at, next);
            }
            tips[i] = last;
        }
        var glow = w.Lit ? new Color(1f, 0.8f, 0.4f) : new Color(0.6f, 1f, 0.75f);
        for (int i = 0; i < n; i += 2) Paint.Disc(on, tips[i], 1.7f, new Color(glow, 0.5f + 0.3f * Mathf.Sin(clock * 2f + i)));
    }

    /// <summary>Linker Rand, Mitte und rechter Rand eines Blatts.</summary>
    private static int Rib(Vector2 at, Vector2 side, Color c)
    {
        var edge = new Color(c, c.A * 0.12f);
        int i = Paint.Corner(at + side, edge);
        Paint.Corner(at, c.Lightened(0.06f));
        Paint.Corner(at - side, edge);
        return i;
    }

    /// <summary>Ein Ring aus Blasen, schräg von der Seite gesehen. Die vordere Hälfte liegt über dem Körper, so schwimmt man sichtbar hindurch.</summary>
    private static void Hoop(CanvasItem on, Ring r, float clock, bool front)
    {
        float ready = r.Wait > 0f ? 0.22f : 1f, wide = Tuning.RingSize * (r.Wait > Tuning.RingWait - 0.4f ? 1.25f : 1f);
        var side = r.Dir.Orthogonal();
        var c = new Color(0.62f, 0.94f, 1f);
        Span<Vector2> arc = stackalloc Vector2[15];
        for (int i = 0; i < 15; i++) { float a = (front ? 0f : Mathf.Pi) + i * Mathf.Pi / 14f; arc[i] = r.Pos + side * Mathf.Cos(a) * wide + r.Dir * Mathf.Sin(a) * wide * 0.3f; }
        Paint.Beam(on, arc, new Color(c, (front ? 0.24f : 0.13f) * ready), front ? 3.4f : 2.2f, 0.5f);
        for (int i = 0; i < 22; i++)
        {
            float a = i * Mathf.Tau / 22f + clock * 0.7f, z = Mathf.Sin(a);
            if (z >= 0f != front) continue;
            var at = r.Pos + side * Mathf.Cos(a) * wide + r.Dir * z * wide * 0.3f;
            float size = (4.5f + i * 7 % 5) * (front ? 1f : 0.7f);
            Paint.Bubble(on, at, size * 1.1f, new Color(c.Lightened(0.3f), (front ? 0.95f : 0.5f) * ready));
        }
        if (front || r.Wait > 0f) return;
        // Pfeile in beide Richtungen: Man darf von jeder Seite hindurch.
        for (int i = -1; i < 2; i += 2)
        {
            float run = Mathf.PosMod(clock * 0.8f, 1f);
            var tip = r.Pos + r.Dir * i * (30f + run * 34f);
            Paint.Path(on, [tip - r.Dir * i * 12f + side * 14f, tip, tip - r.Dir * i * 12f - side * 14f], new Color(c, 0.4f * (1f - run)), 3f);
        }
    }

    private static void Ink(CanvasItem on, Cloud c, float clock)
    {
        float left = Math.Min(1f, c.Life / 0.8f), grow = Math.Min(1f, (Tuning.InkLife - c.Life) * 5f);
        var dark = c.Foe ? new Color(0.16f, 0.02f, 0.07f) : new Color(0.05f, 0.03f, 0.13f);
        Paint.Disc(on, c.Pos, c.R * grow, new Color(dark, 0.4f * left));
        for (int i = 0; i < 7; i++)
        {
            float a = i * 2.4f + clock * 0.35f;
            Paint.Disc(on, c.Pos + Vector2.FromAngle(a) * c.R * 0.55f * grow, c.R * (0.38f + i * 0.017f) * grow, new Color(dark, 0.38f * left));
        }
        Paint.Halo(on, c.Pos, c.R * grow, new Color(c.Foe ? new Color(1f, 0.4f, 0.5f) : new Color(0.65f, 0.5f, 1f), 0.4f * left), 2f);
    }

    public static void Pearls(CanvasItem on, Vector2 at, float r)
    {
        Paint.Disc(on, at, r * 2.2f, new Color(Pearl, 0.16f));
        Paint.Disc(on, at, r, new Color(0.86f, 0.78f, 0.86f));
        Paint.Disc(on, at - new Vector2(r, r) * 0.22f, r * 0.62f, Pearl);
    }

    /// <summary>Zeichen des Klangsteins, auch auf den Wegkarten und oben rechts.</summary>
    public static void Glyph(CanvasItem on, Vector2 at, float r, float light)
    {
        var body = new[] { at + new Vector2(-0.55f, 1f) * r, at + new Vector2(-0.7f, -0.35f) * r, at + new Vector2(0, -1.15f) * r, at + new Vector2(0.7f, -0.35f) * r, at + new Vector2(0.55f, 1f) * r };
        Paint.Fill(on, body, new Color(0.1f, 0.2f, 0.22f).Lerp(Stone, light * 0.45f));
        Paint.Path(on, body, new Color(Stone, 0.35f + light * 0.65f), Math.Max(1.2f, r * 0.08f), true);
        for (int i = 0; i < 3; i++) Paint.Arc(on, at + new Vector2(0, 0.35f) * r, r * (0.2f + i * 0.2f), Mathf.Pi * 1.2f, Mathf.Pi * 1.8f, 8, new Color(Stone, 0.35f + light * 0.65f), Math.Max(1f, r * 0.08f));
    }

    /// <summary>Jedes Lied hat sein eigenes Zeichen, auf den Karten und in der Pause.</summary>
    public static void Sign(CanvasItem on, Song song, Vector2 at, float r, Color c, float clock)
    {
        float w = Math.Max(1.6f, r * 0.12f);
        Vector2 P(float x, float y) => at + new Vector2(x, y) * r;
        switch (song)
        {
            case Song.Quick: Paint.Path(on, [P(-1.1f, 0), P(-0.5f, 0), P(-0.2f, -0.85f), P(0.2f, 0.8f), P(0.5f, 0), P(1.1f, 0)], c, w); break;
            case Song.Deep:
                for (int i = 0; i < 3; i++) Paint.Disc(on, P(-1f + i * 0.45f, 0), r * 0.14f, c);
                Paint.Disc(on, P(0.6f, 0), r * 0.42f, c);
                break;
            case Song.Blood:
                Paint.Heart(on, P(-0.15f, 0.1f), r / 15f, false);
                Paint.Line(on, P(0.6f, -0.65f), P(1.2f, -0.65f), c, w);
                Paint.Line(on, P(0.9f, -0.95f), P(0.9f, -0.35f), c, w);
                break;
            case Song.Wide:
                Paint.Fill(on, Paint.Hex(at, r * 0.36f), c);
                for (int i = 0; i < 6; i++) Paint.Outline(on, Paint.Hex(at + Vector2.FromAngle(i * Mathf.Pi / 3f) * r * 0.8f, r * 0.36f), c, w * 0.7f);
                break;
            case Song.Swift:
                for (int k = -1; k < 2; k++)
                {
                    var wave = new Vector2[13];
                    for (int i = 0; i < 13; i++) wave[i] = P(-1f + i / 6f, k * 0.55f + Mathf.Sin(i * 0.85f) * 0.2f);
                    Paint.Path(on, wave, new Color(c, c.A * (k == 0 ? 1f : 0.65f)), w);
                }
                break;
            case Song.Embers: Paint.Icon(on, Kind.Ember, at, r / 7.5f, c, Vector2.Zero, clock); break;
            case Song.Brittle:
                // Eine Eisblume, in zwei Hälften gebrochen
                foreach (float side in new[] { -1f, 1f })
                    for (int i = -1; i < 2; i++)
                    {
                        var d = Vector2.FromAngle(i * Mathf.Pi / 3f) * new Vector2(side, 1f);
                        var root = new Vector2(side * 0.24f, side * 0.16f);
                        var fork = root + d * 0.6f;
                        Paint.Line(on, P(root.X, root.Y), P(root.X + d.X, root.Y + d.Y), c, w);
                        foreach (float turn in new[] { -0.9f, 0.9f }) { var tip = fork + d.Rotated(turn) * 0.32f; Paint.Line(on, P(fork.X, fork.Y), P(tip.X, tip.Y), c, w * 0.8f); }
                    }
                break;
            case Song.Return:
                Paint.Arc(on, at, r * 0.8f, -Mathf.Pi * 0.75f, Mathf.Pi * 0.8f, 22, c, w);
                Paint.Fill(on, [P(-1f, -0.95f), P(-0.25f, -0.95f), P(-0.7f, -0.2f)], c);
                break;
            case Song.Gather: Pearls(on, P(0, -0.35f), r * 0.32f); Paint.Arc(on, P(0, -0.1f), r * 0.95f, 0.1f, Mathf.Pi - 0.1f, 18, c, w * 1.2f); break;
            case Song.Hunter:
                Paint.Halo(on, at, r * 0.62f, c, w);
                Paint.Disc(on, at, r * 0.2f, c);
                for (int i = 0; i < 4; i++) { var d = Vector2.FromAngle(i * Mathf.Pi / 2f) * r; Paint.Line(on, at + d * 0.62f, at + d * 1.1f, c, w); }
                break;
            case Song.Thick:
                Paint.Outline(on, Paint.Hex(at, r), c, w * 1.6f);
                Paint.Outline(on, Paint.Hex(at, r * 0.58f), c, w * 0.8f);
                break;
        }
    }

    private static void Klangstein(CanvasItem on, Stone s, float clock)
    {
        float light = s.Awake ? 1f : Math.Max(s.Glow, 0.25f + s.Beats / (float)Tuning.StoneBeats * 0.5f);
        if (!s.Awake)
        {
            Paint.Disc(on, s.Pos, Tuning.StoneRadius, new Color(Stone, 0.05f + s.Glow * 0.08f));
            Paint.Halo(on, s.Pos, Tuning.StoneRadius, new Color(Stone, 0.3f), 1.5f);
            for (int i = 0; i < Tuning.StoneBeats; i++)
            {
                float a = -Mathf.Pi / 2f + i * Mathf.Tau / Tuning.StoneBeats;
                Paint.Arc(on, s.Pos, Tuning.StoneRadius, a + 0.06f, a + Mathf.Tau / Tuning.StoneBeats - 0.06f, 10, new Color(Stone, i < s.Beats ? 0.95f : 0.18f), i < s.Beats ? 6f : 3f);
            }
        }
        Paint.Disc(on, s.Pos, 48f + Mathf.Sin(clock * 2f) * 3f, new Color(Stone, 0.1f * light));
        Glyph(on, s.Pos, 30f, light);
    }

    /// <summary>Freie Felsen sehen aus wie die Höhlenwand: dunkler Kern, farbiger Saum im Licht.</summary>
    private static void Rock(CanvasItem on, Rock r, Place place)
    {
        var tint = Terrain.Info[place].Tint;
        Boulder(on, r, tint, 0);
        if (place != Place.Wrecks) return;
        for (int i = -1; i < 2; i++)
        {
            var d = Vector2.FromAngle(r.Seed);
            var (a, z) = (r.Pos + d.Orthogonal() * i * r.R * 0.4f - d * r.R * 0.75f, r.Pos + d.Orthogonal() * i * r.R * 0.4f + d * r.R * 0.75f);
            Paint.Line(on, a, z, new Color(0.13f, 0.09f, 0.06f, 0.95f), 6f);
            Paint.Line(on, a - new Vector2(0.8f, 1f), z - new Vector2(0.8f, 1f), new Color(0.44f, 0.32f, 0.2f, 0.95f), 3f);
        }
    }

    private static void Boulder(CanvasItem on, Rock r, Color tint, int kind)
    {
        Paint.Soft(on, r.Pos + new Vector2(5, 9), r.R * 1.45f, new Color(0, 0, 0, 0.45f));
        Paint.Stone(on, r.Pos, r.R, r.Seed, tint, kind, r.Flash);
    }

    /// <summary>Brüchiger Fels: derselbe Stein, aber durch die Risse schimmert, was dahinter liegt. Ein Schub zerschlägt ihn.</summary>
    private static void Brittle(CanvasItem on, Rock r, Place place, float clock)
    {
        Boulder(on, r, Terrain.Info[place].Tint.Lightened(0.12f), 1);
        Paint.Soft(on, r.Pos, r.R * 0.8f, new Color(1f, 0.85f, 0.5f, 0.16f * (0.6f + 0.3f * Mathf.Sin(clock * 2.2f))));
    }

    private static void Shell(CanvasItem on, Rock r, float clock)
    {
        float open = 0.3f + 0.12f * Mathf.Sin(clock * 1.5f + r.Seed);
        var c = new Color(0.86f, 0.56f, 0.68f).Lerp(Colors.White, r.Flash);
        Paint.Soft(on, r.Pos, r.R * 2.1f, new Color(Pearl, 0.17f + 0.07f * Mathf.Sin(clock * 3f + r.Seed)));
        var hinge = r.Pos + new Vector2(-r.R, 0);
        foreach (int side in new[] { -1, 1 })
        {
            var fan = new Vector2[16];
            fan[0] = hinge;
            for (int i = 0; i < 15; i++) fan[i + 1] = hinge + Vector2.FromAngle(side * (open + i * 0.065f)) * r.R * (1.9f - Math.Abs(i - 7f) * 0.05f + (i % 2 == 0 ? 0.05f : -0.03f));
            Paint.Fill(on, fan, side < 0 ? c.Darkened(0.42f) : c.Darkened(0.6f));
            for (int i = 1; i < 16; i += 2) Paint.Line(on, hinge.Lerp(fan[i], 0.18f), fan[i], new Color(c, side < 0 ? 0.75f : 0.45f), 1.1f);
            Paint.Path(on, fan.AsSpan(1), new Color(c.Lightened(0.35f), side < 0 ? 0.95f : 0.6f), 1.6f);
        }
        Pearls(on, r.Pos + new Vector2(r.R * 0.25f, 0), 4f + r.Pearls);
    }


    private static void Crate(CanvasItem on, Rock r)
    {
        var x = Vector2.FromAngle(r.Seed % 7 * 0.13f);
        var y = x.Orthogonal() * -1f;
        void Board(float x0, float y0, float x1, float y1, Color c) => Paint.Fill(on, [r.Pos + x * x0 + y * y0, r.Pos + x * x1 + y * y0, r.Pos + x * x1 + y * y1, r.Pos + x * x0 + y * y1], c);
        float half = r.R * 0.85f;
        var wood = new Color(0.5f, 0.36f, 0.2f).Lerp(Colors.White, r.Flash * 0.6f);
        Board(-half, -half, half, half, wood.Darkened(0.4f));
        for (int i = 0; i < 3; i++) { float top = -half + 2f + i * r.R * 0.56f; Board(-half + 2f, top, half - 2f, top + r.R * 0.5f, wood); }
        Paint.Path(on, [r.Pos - (x + y) * half, r.Pos + (x - y) * half, r.Pos + (x + y) * half, r.Pos + (y - x) * half], new Color(0.95f, 0.8f, 0.45f, 0.9f), 2f, true);
        Paint.Line(on, r.Pos - (x + y) * half, r.Pos + (x + y) * half, wood.Lightened(0.2f), 3f);
    }

    /// <summary>Durchscheinende Glocke mit einem Licht darin und langen Fäden. Violett, damit sie weder nach Freund noch nach Feind aussieht.</summary>
    private static void Jelly(CanvasItem on, Jelly j, float clock)
    {
        float beat = Mathf.Sin(j.Clock * 3f), wide = 17f * (1f + 0.1f * beat), high = 16f * (1f - 0.09f * beat);
        var c = new Color(0.66f, 0.5f, 1f);
        Paint.Soft(on, j.Pos, 42f, new Color(c, 0.3f));
        Span<Vector2> thread = stackalloc Vector2[6];
        for (int i = -4; i <= 4; i++)
        {
            float x = i * wide * 0.21f, far = 34f - Math.Abs(i) * 3.5f + i * 3 % 4;
            for (int k = 0; k < 6; k++) { float t = k / 5f; thread[k] = j.Pos + new Vector2(x * (1f - 0.25f * t) + Mathf.Sin(clock * 2.3f + i * 0.9f + j.Pos.X - t * 3.2f) * 5.5f * t, 4f + far * t); }
            Paint.Path(on, thread, new Color(c, i % 2 == 0 ? 0.7f : 0.38f), i % 2 == 0 ? 1.7f : 1.1f);
        }
        const int n = 13;
        // Der erste Punkt ist die Mitte, von dort aus wird gefüllt, der letzte schließt den Kreis.
        Span<Vector2> whole = stackalloc Vector2[n + 8];
        var bell = whole.Slice(1, n + 6);
        whole[0] = j.Pos;
        for (int i = 0; i < n; i++) { float a = Mathf.Pi + i * Mathf.Pi / (n - 1); bell[i] = j.Pos + new Vector2(Mathf.Cos(a) * wide, Mathf.Sin(a) * high + 4f); }
        // Der Saum ist gewellt.
        for (int i = 0; i < 6; i++) bell[n + i] = j.Pos + new Vector2(wide * (1f - (i + 1) * 2f / 7f), 4f + (i % 2 == 0 ? 3.2f : 0.4f));
        whole[^1] = bell[0];
        Paint.Fill(on, whole, new Color(0.2f, 0.13f, 0.42f, 0.8f));
        Paint.Soft(on, j.Pos - new Vector2(wide * 0.3f, high * 0.45f), 12f, new Color(0.8f, 0.72f, 1f, 0.5f));
        for (int i = -1; i < 2; i++) Paint.Path(on, [j.Pos + new Vector2(i * wide * 0.12f, -high * 0.68f), j.Pos + new Vector2(i * wide * 0.42f, -high * 0.2f), j.Pos + new Vector2(i * wide * 0.5f, 3f)], new Color(c.Lightened(0.2f), 0.4f), 1f);
        Paint.Path(on, bell, new Color(0.84f, 0.76f, 1f, 0.85f), 1.5f, true);
        Paint.Soft(on, j.Pos - new Vector2(0, 2), 11f, new Color(1f, 0.8f, 0.45f, 0.85f));
        Paint.Disc(on, j.Pos - new Vector2(0, 2), 3f, new Color(1f, 0.95f, 0.72f));
    }


    /// <summary>Strömung: lange, auslaufende Fäden mit Schwebeteilchen an der Spitze.</summary>
    private static void Stream(CanvasItem on, Stream s, float clock)
    {
        var side = s.Dir.Orthogonal();
        float far = s.A.DistanceTo(s.B);
        var c = new Color(0.65f, 0.92f, 1f);
        for (int i = 0; i < 24; i++)
        {
            float off = Mathf.PosMod(i * 0.618f, 1f) * 2f - 1f, run = Mathf.PosMod(i * 0.37f + clock * (0.26f + i % 3 * 0.05f), 1f), fade = Math.Min(1f, Math.Min(run, 1f - run) * 7f) * (1f - Math.Abs(off) * 0.4f);
            Vector2 Spot(float back) => s.A + side * (off * s.Width * 0.9f + Mathf.Sin(run * 7f - back * 0.02f + i) * 7f) + s.Dir * (run * far - back);
            var (tip, mid, tail) = (Spot(0f), Spot(32f), Spot(74f));
            if (fade <= 0.01f) continue;
            Color c1 = new(c, 0.5f * fade), c2 = new(c, 0.26f * fade);
            int a = Paint.Corner(tip + side * 1.7f, c1), b = Paint.Corner(tip - side * 1.7f, c1), l = Paint.Corner(mid + side * 1.1f, c2), r = Paint.Corner(mid - side * 1.1f, c2);
            Paint.Face(a, b, l);
            Paint.Face(b, r, l);
            Paint.Face(l, r, Paint.Corner(tail, new(c, 0f)));
            Paint.Disc(on, tip, 2.3f, new Color(c.Lightened(0.4f), 0.75f * fade));
        }
    }


    /// <summary>Ein Schlot mit glühenden Rissen und Rauch. Der Gefahrenkreis ist immer zu sehen und füllt sich vor dem Ausbruch.</summary>
    private static void Vent(CanvasItem on, Vent v, bool active, float clock)
    {
        float heat = 0.65f + 0.25f * Mathf.Sin(clock * 3f + v.Pos.X);
        int seed = (int)v.Pos.X;
        Paint.Halo(on, v.Pos, Tuning.VentRadius, new Color(1f, 0.55f, 0.22f, 0.34f), 1.8f);
        Paint.Soft(on, v.Pos, 48f, new Color(1f, 0.35f, 0.1f, 0.3f * heat));
        Paint.Stone(on, v.Pos, 30f, seed, new Color(1f, 0.5f, 0.2f), 2, v.Warns && active ? 0.6f : 0f);
        for (int i = 0; i < 7; i++)
        {
            float t = Mathf.PosMod(clock * 0.22f + i / 7f, 1f);
            Paint.Soft(on, v.Pos + new Vector2(Mathf.Sin(t * 5f + i + seed) * 9f + t * 26f, -6f - t * 82f), 9f + t * 25f, new Color(0.17f, 0.13f, 0.14f, 0.5f * (1f - t) * Math.Min(1f, t * 6f)));
        }
        if (!active || !v.Warns) return;
        float full = Math.Min(1f, (v.Clock - Tuning.VentPause) / Tuning.VentWarn);
        Paint.Disc(on, v.Pos, Tuning.VentRadius * full, new Color(1f, 0.4f, 0.12f, v.Erupts ? 0.42f : 0.2f));
        Paint.Halo(on, v.Pos, Tuning.VentRadius, new Color(1f, 0.68f, 0.3f), 3f);
    }
}
