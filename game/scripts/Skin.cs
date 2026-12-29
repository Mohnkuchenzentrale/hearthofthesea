using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>
/// Das Aussehen der Körper (Haut, Felsen und weiche Grundformen in Living.cs): Die Zellen sind präzise, der Körper ist organisch.
/// Eigene Haut ist glatt und türkis, gegnerische gezackt und rot. Das Licht kommt immer von oben links, auch wenn sich der Körper dreht.
/// Nichts addiert sich, damit auch vierzig pulsierende Teile lesbar bleiben.
/// </summary>
public static partial class Paint
{
    public static readonly Color OwnRim = new(0.36f, 0.93f, 0.86f), FoeRim = new(0.97f, 0.24f, 0.34f);
    public static readonly Color Night = new(0.008f, 0.02f, 0.035f);
    private static readonly Vector2 Light = new Vector2(-0.6f, -0.8f);
    /// <summary>So weit reicht die Haut um jede Zelle.</summary>
    private const float Hide = 21.8f;

    /// <summary>Eine weiche Kreisscheibe als Bild: viel billiger als ein gezeichneter Kreis und mit glattem Rand.</summary>
    public static void Disc(CanvasItem on, Vector2 at, float r, Color c) => Stamp(_disc, at, r * 48f / 47f, c);

    /// <summary>Ein Leuchten, das nach außen verschwindet.</summary>
    public static void Soft(CanvasItem on, Vector2 at, float r, Color c) => Stamp(_soft, at, r, c);

    public static void Body(CanvasItem on, Body b, Vector2 at, float scale, Vector2 aim, float clock, float dim = 0f)
    {
        Skin(b, at, scale, clock, dim);
        foreach (var p in b.Parts.Values) foreach (var from in p.From) Vein(on, b, from, p, at, scale);
        foreach (var p in b.Parts.Values) if (p.Kind != Kind.Heart) Organ(on, p, at + b.Shown(p) * scale, scale, aim, clock, b);
        if (b.Alive) BigHeart(on, b, at + b.Shown(b.Heart) * scale, scale, clock, dim);
    }

    /// <summary>Wie weit sich das Herz gerade zusammenzieht, 1 direkt beim Schlag. Die zweite Kammer folgt etwas später.</summary>
    private static float Pump(Body b, float late)
    {
        float since = b.BeatLength - b.BeatIn - late;
        return since < 0f ? 0f : Mathf.Exp(-since * 8f);
    }

    /// <summary>Eine Ader zwischen zwei Teilen. Mehr Puls macht sie breiter, ein Lichtpunkt läuft vom Herzen nach außen.</summary>
    private static void Vein(CanvasItem on, Body b, Part from, Part to, Vector2 at, float scale)
    {
        var (a, z) = (at + b.Shown(from) * scale, at + b.Shown(to) * scale);
        var c = Of(to.In);
        if (b.Foe) c = c.Lerp(FoeRim, 0.45f);
        float lit = Math.Clamp((to.Glow - 0.7f) / 0.3f, 0f, 1f), wide = Math.Min(3f, 1.1f + to.In.Power * 0.32f) * scale;
        var way = z - a;
        Beam(on, [a + way * 0.24f, a + way * 0.76f], new Color(c, 0.2f + 0.5f * lit), wide, 0.3f + 0.3f * lit);
        float run = (1f - from.Glow) / (Tuning.StepTime * 3.2f);
        if (run is <= 0f or >= 1f || lit > 0f) return;
        Soft(on, a + way * run, wide * 2.2f + 3f * scale, new Color(c, 0.5f));
        Dot(on, a + way * run, wide * 0.5f + 1.2f * scale, new Color(c.Lerp(Colors.White, 0.4f), 0.8f));
    }

    private static void Organ(CanvasItem on, Part p, Vector2 at, float scale, Vector2 aim, float clock, Body b)
    {
        var info = Parts.Of(p.Kind);
        float r = Tuning.Cell * 0.92f * scale * (1f + p.Snap * 0.45f), left = p.MaxHp > 0f ? p.Hp / p.MaxHp : 1f;
        if (Recipes.Fused(p.Kind)) Crown(on, at, r, scale, 1f, b.Angle);
        if (left < 0.99f)
        {
            // Risse zeigen, was gleich bricht. Hell mit dunklem Saum, damit man sie im dunklen Gewebe sieht.
            int cracks = left < 0.34f ? 3 : left < 0.67f ? 2 : 1;
            for (int i = 0; i < cracks; i++)
            {
                var d = Vector2.FromAngle(p.At.X * 2.1f + p.At.Y * 1.3f + i * 2.2f);
                ReadOnlySpan<Vector2> line = [at + d * r * 0.92f, at + d.Rotated(0.32f) * r * 0.66f, at + d.Rotated(0.1f) * r * 0.42f, at + d.Rotated(-0.35f) * r * 0.25f];
                Beam(on, line, new Color(Night, 0.7f), 2f * scale, 0.7f);
                Path(on, line, new Color(1f, 0.66f, 0.55f, 0.34f), 0.9f * scale);
            }
        }
        // Das Organ leuchtet durch das Gewebe, beim Puls etwas stärker.
        Soft(on, at, r * 0.95f, new Color(info.Color, (0.15f + p.Glow * 0.24f) * (0.4f + 0.6f * left)));
        // Zwei gemeinsame Bewegungen statt einer je Teil: Waffen zucken zurück, alles andere schwillt an.
        float kick = p.Glow * p.Glow;
        var spot = at;
        if (info.Weapon && aim != Vector2.Zero) spot -= (aim - at).Normalized() * kick * Tuning.Cell * 0.17f * scale;
        var tone = info.Color.Lerp(Colors.White, p.Glow * 0.25f);
        if (left < 1f) tone = tone.Lerp(tone.Darkened(0.4f), 1f - left);
        // Während drei Zutaten zusammenfließen, wächst das neue Organ erst heran.
        float born = Born(p.Mix, p.Mixed);
        if (born > 0.02f) Icon(on, p.Kind, spot, scale, new Color(tone, born), aim, clock, (info.Weapon ? 1f : 1f + kick * 0.16f) * (0.4f + 0.6f * born));
        Blend(on, p.Mix, p.Mixed, at, scale, clock, b.Angle);
        Pips(on, at, r, p.Level, scale, b.Angle);
        for (int i = 0; i < p.Acid; i++) Disc(on, at + Vector2.FromAngle(clock * 1.5f + i * 1.6f) * r * 0.6f, 2.6f * scale, new Color(0.75f, 1f, 0.2f, 0.9f));
        // Schutz liegt als Glasrand auf der Zelle und verdeckt die Nachbarn nicht.
        if (p.Shield > 0f) Outline(on, Hex(at, r * 0.84f, b.Angle), new Color(0.6f, 0.93f, 1f, 0.5f), 1.3f * scale);
    }

    /// <summary>Wie weit eine Zelle herangewachsen ist, deren Zutaten gerade zusammenfließen.</summary>
    public static float Born((Kind kind, Vector2 off)[] mix, float mixed) => mix == null ? 1f : Mathf.SmoothStep(0.35f, 1f, mixed);

    /// <summary>Die Zutaten strömen auf einen Punkt zu und werden dabei kleiner.</summary>
    public static void Blend(CanvasItem on, (Kind kind, Vector2 off)[] mix, float mixed, Vector2 at, float scale, float clock, float angle = 0f)
    {
        float t = Math.Min(1f, mixed / 0.6f), size = 1f - t * t * 0.75f;
        if (mix == null || t >= 1f) return;
        foreach (var (kind, off) in mix) Cell(on, kind, at + off.Rotated(angle) * (1f - t * t) * scale, scale * size, clock, 1f - t * 0.4f);
    }

    private static void BigHeart(CanvasItem on, Body b, Vector2 at, float scale, float clock, float dim)
    {
        var p = b.Heart;
        float left = p.MaxHp > 0f ? p.Hp / p.MaxHp : 1f;
        Soft(on, at, 25f * scale, new Color(b.Foe ? new Color(1f, 0.2f, 0.28f) : new Color(1f, 0.62f, 0.4f), (0.2f + 0.2f * Pump(b, 0f)) * (1f - dim)));
        Heart(on, at, 1.22f * scale * (1f + p.Snap * 0.3f), b.Foe, Pump(b, 0f), Pump(b, 0.12f), left, p.Flash, dim);
        if (p.Shield > 0f) Halo(on, at, 15f * scale, new Color(0.45f, 0.88f, 1f, 0.6f), 1.6f * scale);
    }

    /// <summary>Zwei Kammern, die nacheinander schlagen. Das eigene Herz ist warm, das gegnerische blutrot.</summary>
    public static void Heart(CanvasItem on, Vector2 at, float scale, bool foe, float first = 0f, float second = 0f, float left = 1f, float flash = 0f, float dim = 0f)
    {
        var tone = Colors.White.Lerp(new Color(0.42f, 0.26f, 0.32f), (1f - left) * 0.8f).Lerp(new Color(0.2f, 0.2f, 0.25f), dim * 0.7f) * (1f + flash * 0.8f);
        tone.A = 1f;
        Soft(on, at + new Vector2(0f, 1f) * scale, 17f * scale, new Color(Night, 0.55f));
        for (int side = -1; side < 2; side += 2)
        {
            float half = 16f * scale * (1f + 0.17f * (side < 0 ? first : second));
            Stamp(Chambers[(foe ? 2 : 0) + (side > 0 ? 1 : 0)], at, half, tone);
        }
    }
}
