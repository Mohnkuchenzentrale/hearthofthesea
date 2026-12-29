using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>Zeichnet Teile und Körper, in der Welt und auf den Wegkarten gleich.</summary>
public static partial class Paint
{
    private static readonly Vector2[] Corners = Enumerable.Range(0, 6).Select(i => Vector2.FromAngle(Mathf.Pi / 6f + i * Mathf.Pi / 3f)).ToArray();

    public static readonly Color Gold = new(1f, 0.82f, 0.4f);

    public static Color Of(Pulse p)
    {
        var c = new Color(0.75f, 0.9f, 1f);
        if (p.Power > 1f) c = c.Lerp(new Color(1f, 0.93f, 0.5f), 0.75f);
        if (p.Split > 0) c = c.Lerp(new Color(0.55f, 1f, 0.55f), 0.4f);
        if (p.Echo) c = c.Lerp(new Color(0.95f, 0.65f, 1f), 0.45f);
        if (p.Every > 1) c = c.Lerp(new Color(1f, 0.55f, 0.75f), 0.5f);
        if (p.Acid) c = c.Lerp(new Color(0.7f, 1f, 0.2f), 0.55f);
        if (p.Cold) c = c.Lerp(new Color(0.4f, 0.85f, 1f), 0.6f);
        if (p.Hot) c = c.Lerp(new Color(1f, 0.45f, 0.15f), 0.6f);
        return c;
    }

    // Acht Sechsecke im Wechsel: Wer eines holt, zeichnet es sofort, so muss keines neu angelegt werden.
    private static readonly Vector2[][] HexPool = Enumerable.Range(0, 8).Select(_ => new Vector2[6]).ToArray();
    private static int _hexAt;

    /// <summary>Ein Sechseck zum sofortigen Zeichnen. Nicht aufheben, der Speicher wird wiederverwendet.</summary>
    public static Vector2[] Hex(Vector2 at, float r, float angle = 0f)
    {
        var hex = HexPool[_hexAt = (_hexAt + 1) % HexPool.Length];
        for (int i = 0; i < 6; i++) hex[i] = at + (angle == 0f ? Corners[i] : Corners[i].Rotated(angle)) * r;
        return hex;
    }

    public static void Outline(CanvasItem on, Vector2[] hex, Color c, float width)
    {
        // Ein breiter, schwacher Schein unter einer dünnen Linie, damit nichts hart wirkt.
        Path(on, hex, new Color(c, c.A * 0.2f), width * 2.8f, true);
        Path(on, hex, c, width * 0.75f, true);
    }

    /// <summary>Eine einzelne Zelle ohne Körper, für Beute und Rezeptbuch. Frisch Abgetrenntes ist noch rot und verliert dann die Feindfarbe.</summary>
    public static void Cell(CanvasItem on, Kind k, Vector2 at, float scale, float clock, float fade = 1f, float grow = 1f, float red = 0f)
    {
        var color = Parts.Of(k).Color;
        float r = 15.5f * scale * grow;
        bool fused = Recipes.Fused(k);
        Tile(on, at, r, new Color(new Color(0.03f, 0.1f, 0.125f).Lerp(color, 0.13f).Lerp(new Color(0.4f, 0.04f, 0.09f), red), 0.95f * fade), new Color((fused ? Gold : color).Lerp(FoeRim, red), 0.85f * fade));
        Soft(on, at, r * 0.95f, new Color(color, 0.18f * fade));
        if (fused) Crown(on, at, r, scale, fade);
        Icon(on, k, at, scale, new Color(color, fade), Vector2.Zero, clock);
    }

    /// <summary>Sechs goldene Knoten in den Ecken: daran erkennt man verschmolzene Zellen.</summary>
    private static void Crown(CanvasItem on, Vector2 at, float r, float scale, float fade = 1f, float angle = 0f)
    {
        var hex = Hex(at, r, angle);
        Color side = new(Gold, 0.75f * fade), tip = new(Gold.Lightened(0.35f), fade);
        for (int i = 0; i < 6; i++) Soft(on, hex[i], 5.5f * scale, new Color(Gold, 0.4f * fade));
        for (int i = 0; i < 6; i++) Face(Corner(hex[i], tip), Corner(hex[i].Lerp(hex[(i + 5) % 6], 0.24f), side), Corner(hex[i].Lerp(hex[(i + 1) % 6], 0.24f), side));
    }

    /// <summary>Veredelte Teile tragen einen Perlrand und eine Perle je Stufe.</summary>
    public static void Pips(CanvasItem on, Vector2 at, float r, int level, float scale, float angle = 0f)
    {
        if (level < 2) return;
        Outline(on, Hex(at, r * 0.84f, angle), new Color(Scenery.Pearl, level > 2 ? 0.34f : 0.18f), 1f * scale);
        for (int i = 0; i < level - 1; i++)
        {
            var spot = at + new Vector2((i - (level - 2) / 2f) * 6f, 10.5f) * scale;
            Soft(on, spot, 5f * scale, new Color(Scenery.Pearl, 0.35f));
            Dot(on, spot, 1.9f * scale, Scenery.Pearl);
        }
    }

    public static void Icon(CanvasItem on, Kind k, Vector2 at, float scale, Color c, Vector2 aim, float clock, float grow = 1f)
    {
        float s = 7.5f * scale * grow, w = 2f * scale;
        var dir = aim == Vector2.Zero ? Vector2.Up : (aim - at).Normalized();
        var side = dir.Orthogonal();
        switch (k)
        {
            case Kind.Bulwark:
                Outline(on, Hex(at, s * 1.2f), c, w * 1.4f);
                Shape(on, Hex(at, s * 0.65f), new Color(c, 0.75f * c.A));
                break;
            case Kind.Coral:
                Line(on, at + new Vector2(0, 1.2f) * s, at + new Vector2(0, -1.2f) * s, c, w * 1.4f);
                foreach (int i in new[] { -1, 1 })
                {
                    Path(on, [at + new Vector2(0, 0.6f) * s, at + new Vector2(i * 0.8f, 0.05f) * s, at + new Vector2(i * 0.95f, -0.8f) * s], c, w * 1.2f);
                    Paint.Disc(on, at + new Vector2(i * 0.95f, -0.9f) * s, s * 0.24f, c);
                }
                Paint.Disc(on, at + new Vector2(0, -1.2f) * s, s * 0.28f, c);
                break;
            case Kind.Steamer:
                Icon(on, Kind.Ember, at + new Vector2(-0.4f, 0.1f) * s, scale * 0.85f, new Color(1f, 0.5f, 0.25f, c.A), aim, clock, grow);
                Icon(on, Kind.Frost, at + new Vector2(0.6f, -0.2f) * s, scale * 0.75f, new Color(0.6f, 0.92f, 1f, c.A), aim, clock, grow);
                break;
            case Kind.Kaleido:
                for (int i = 0; i < 6; i++)
                {
                    var (a, z) = (Vector2.FromAngle(i * Mathf.Pi / 3f + clock * 0.6f), Vector2.FromAngle((i + 1) * Mathf.Pi / 3f + clock * 0.6f));
                    Shape(on, [at, at + a * s * 1.25f, at + z * s * 1.25f], Color.FromHsv(i / 6f, 0.5f, 1f, 0.85f * c.A));
                }
                break;
            case Kind.Kraken:
                for (int i = 0; i < 5; i++)
                {
                    var d = Vector2.FromAngle(i * Mathf.Tau / 5f + clock * 0.4f);
                    Path(on, [at, at + d * s * 0.7f, at + d.Rotated(0.45f) * s * 1.25f, at + d.Rotated(0.95f) * s * 1.05f], c, w * 1.2f);
                }
                Paint.Disc(on, at, s * 0.45f, c);
                break;
            case >= Kind.Whaler:
                Icon(on, Recipes.For(k).A, at, scale, c, aim, clock, grow * 1.3f);
                break;
            case Kind.Heart:
                Heart(on, at, scale * grow, false);
                break;
            case Kind.Hull:
                Outline(on, Hex(at, s * 0.85f), new Color(c, 0.7f), w * 0.8f);
                break;
            case Kind.Harpoon:
                Line(on, at - dir * s, at + dir * s * 1.5f, c, w * 1.3f);
                Path(on, [at + dir * s * 0.6f + side * s * 0.65f, at + dir * s * 1.5f, at + dir * s * 0.6f - side * s * 0.65f], c, w);
                break;
            case Kind.Scatter:
                foreach (float a in new[] { -0.5f, 0f, 0.5f }) Line(on, at - dir * s * 0.5f, at + dir.Rotated(a) * s * 1.2f, c, w * 1.2f);
                break;
            case Kind.Eel:
                Path(on, [at + new Vector2(0.4f, -1f) * s, at + new Vector2(-0.45f, 0.1f) * s, at + new Vector2(0.45f, -0.1f) * s, at + new Vector2(-0.4f, 1f) * s], c, w * 1.1f);
                break;
            case Kind.Saw:
                var teeth = new Vector2[13];
                for (int i = 0; i < 13; i++) teeth[i] = at + Vector2.FromAngle(i * Mathf.Tau / 12f + clock * 5f) * s * (i % 2 == 0 ? 1.25f : 0.7f);
                Path(on, teeth, c, w);
                break;
            case Kind.Mine:
                Paint.Disc(on, at, s * 0.55f, c);
                for (int i = 0; i < 6; i++) { var d = Vector2.FromAngle(i * Mathf.Pi / 3f); Line(on, at + d * s * 0.6f, at + d * s * 1.1f, c, w * 0.9f); }
                break;
            case Kind.Shield:
                Paint.Halo(on, at, s * 0.95f, c, w);
                Arc(on, at, s * 0.55f, Mathf.Pi, Mathf.Pi * 1.6f, 8, c, w * 0.8f);
                break;
            case Kind.Repair:
                Line(on, at - new Vector2(s * 0.85f, 0), at + new Vector2(s * 0.85f, 0), c, w * 1.5f);
                Line(on, at - new Vector2(0, s * 0.85f), at + new Vector2(0, s * 0.85f), c, w * 1.5f);
                break;
            case Kind.Fin:
                Shape(on, [at + new Vector2(0.1f, -1f) * s, at + new Vector2(0.9f, 0.8f) * s, at + new Vector2(0.05f, 0.35f) * s, at + new Vector2(-0.9f, 0.8f) * s], c);
                break;
            case Kind.Amp:
                foreach (float y in new[] { -0.15f, 0.65f }) Path(on, [at + new Vector2(-0.8f, y) * s, at + new Vector2(0, y - 0.75f) * s, at + new Vector2(0.8f, y) * s], c, w * 1.1f);
                break;
            case Kind.Ember:
                Shape(on, [at + new Vector2(0, -1.15f) * s, at + new Vector2(0.75f, 0.15f) * s, at + new Vector2(0.4f, 0.9f) * s, at + new Vector2(-0.4f, 0.9f) * s, at + new Vector2(-0.75f, 0.15f) * s], c);
                break;
            case Kind.Frost:
                for (int i = 0; i < 3; i++) { var d = Vector2.FromAngle(i * Mathf.Pi / 3f + 0.5f) * s; Line(on, at - d, at + d, c, w); }
                break;
            case Kind.Split:
                Line(on, at + new Vector2(0, 1) * s, at, c, w * 1.1f);
                Path(on, [at + new Vector2(-0.9f, -0.9f) * s, at, at + new Vector2(0.9f, -0.9f) * s], c, w * 1.1f);
                break;
            case Kind.Echo:
                Paint.Disc(on, at, s * 0.25f, c);
                Paint.Halo(on, at, s * 0.62f, c, w * 0.8f);
                Paint.Halo(on, at, s * 1.05f, new Color(c, 0.7f), w * 0.8f);
                break;
            case Kind.Krill:
                foreach (var o in new[] { new Vector2(-0.5f, -0.6f), new Vector2(0.45f, 0f), new Vector2(-0.35f, 0.65f) })
                {
                    Arc(on, at + o * s, s * 0.45f, Mathf.Pi * 1.05f, Mathf.Pi * 2f, 8, c, w);
                    Paint.Disc(on, at + o * s + new Vector2(s * 0.42f, 0), w * 0.7f, c);
                }
                break;
            case Kind.Song:
                Paint.Disc(on, at + new Vector2(-0.75f, 0) * s, s * 0.25f, c);
                for (int i = 0; i < 3; i++) Arc(on, at + new Vector2(-0.75f, 0) * s, s * (0.6f + i * 0.5f), -0.75f, 0.75f, 10, new Color(c, 1f - i * 0.2f), w);
                break;
            case Kind.Leech:
                Paint.Halo(on, at, s * 1.05f, c, w);
                for (int i = 0; i < 6; i++) { var d = Vector2.FromAngle(i * Mathf.Pi / 3f + clock); Line(on, at + d * s, at + d * s * 0.45f, c, w * 1.2f); }
                break;
            case Kind.Claw:
                foreach (int i in new[] { -1, 1 }) Path(on, [at - dir * s, at + side * i * s * 0.9f, at + side * i * s * 0.75f + dir * s * 0.7f, at + side * i * s * 0.15f + dir * s * 1.25f], c, w * 1.2f);
                break;
            case Kind.Spines:
                Paint.Disc(on, at, s * 0.45f, c);
                for (int i = 0; i < 9; i++) Line(on, at, at + Vector2.FromAngle(i * Mathf.Tau / 9f) * s * 1.3f, c, w * 0.8f);
                break;
            case Kind.Acid:
                Shape(on, [at + new Vector2(0, -1.2f) * s, at + new Vector2(0.65f, 0.1f) * s, at + new Vector2(0.45f, 0.75f) * s, at + new Vector2(-0.45f, 0.75f) * s, at + new Vector2(-0.65f, 0.1f) * s], new Color(c, 0.45f));
                Paint.Disc(on, at + new Vector2(0.1f, 0.3f) * s, s * 0.32f, c);
                Paint.Disc(on, at + new Vector2(0.8f, -0.7f) * s, s * 0.2f, c);
                break;
            case Kind.Surge:
                Path(on, [at + new Vector2(-0.75f, -1) * s, at + new Vector2(0.75f, -1) * s, at + new Vector2(-0.75f, 1) * s, at + new Vector2(0.75f, 1) * s], c, w, true);
                Paint.Disc(on, at + new Vector2(0, 0.7f) * s, s * 0.25f, c);
                break;
            case Kind.Prism:
                var tip = new[] { at + new Vector2(0, -1) * s, at + new Vector2(0.95f, 0.7f) * s, at + new Vector2(-0.95f, 0.7f) * s };
                Path(on, tip, c, w, true);
                Line(on, at + new Vector2(0.45f, -0.1f) * s, at + new Vector2(1.35f, -0.5f) * s, new Color(1f, 0.6f, 0.5f), w * 0.8f);
                Line(on, at + new Vector2(0.5f, 0.05f) * s, at + new Vector2(1.4f, 0.1f) * s, new Color(0.6f, 1f, 0.6f), w * 0.8f);
                break;
            case Kind.Jet:
                Shape(on, [at + new Vector2(-0.45f, -0.9f) * s, at + new Vector2(0.45f, -0.9f) * s, at + new Vector2(0.8f, 0.2f) * s, at + new Vector2(-0.8f, 0.2f) * s], c);
                for (int i = -1; i < 2; i++) Line(on, at + new Vector2(i * 0.5f, 0.45f) * s, at + new Vector2(i * 0.7f, 1.2f - Math.Abs(i) * 0.25f) * s, new Color(c, 0.75f * c.A), w);
                break;
            case Kind.Spur:
                Shape(on, [at + dir * s * 1.7f, at - dir * s * 0.8f + side * s * 0.55f, at - dir * s * 0.8f - side * s * 0.55f], c);
                for (int i = 0; i < 3; i++) Line(on, at + dir * s * (0.9f - i * 0.55f) + side * s * (0.2f + i * 0.13f), at + dir * s * (0.65f - i * 0.55f) - side * s * (0.25f + i * 0.13f), new Color(0.05f, 0.1f, 0.14f, 0.7f * c.A), w * 0.7f);
                break;
            case Kind.Wake:
                for (int i = -1; i < 2; i++)
                {
                    float sway = Mathf.Sin(clock * 3f + i) * 0.2f;
                    Path(on, [at + new Vector2(i * 0.35f, -0.9f) * s, at + new Vector2(i * 0.6f + sway, -0.1f) * s, at + new Vector2(i * 0.6f - sway, 0.5f) * s, at + new Vector2(i * 0.85f + sway, 1.15f) * s], c, w);
                }
                Paint.Disc(on, at + new Vector2(0, -0.9f) * s, s * 0.5f, c);
                break;
            case Kind.Ink:
                Shape(on, [at + new Vector2(0, -1.25f) * s, at + new Vector2(0.75f, 0.1f) * s, at + new Vector2(0.5f, 0.85f) * s, at + new Vector2(-0.5f, 0.85f) * s, at + new Vector2(-0.75f, 0.1f) * s], c);
                foreach (int i in new[] { -1, 1 }) Paint.Disc(on, at + new Vector2(i * 0.28f, 0.2f) * s, s * 0.17f, new Color(0.05f, 0.04f, 0.1f, c.A));
                break;
            case Kind.Line:
                Arc(on, at + new Vector2(0, 1.4f) * s, s * 1.7f, Mathf.Pi * 1.22f, Mathf.Pi * 1.78f, 12, new Color(c, 0.6f * c.A), w * 0.8f);
                for (int i = 0; i < 5; i++) Paint.Disc(on, at + new Vector2(0, 1.4f) * s + Vector2.FromAngle(Mathf.Pi * (1.22f + i * 0.14f)) * s * 1.7f, s * 0.2f, c);
                break;
            case Kind.Oyster:
                Arc(on, at, s, 0.15f, Mathf.Pi - 0.15f, 14, c, w * 1.3f);
                Arc(on, at - new Vector2(0, s * 0.15f), s, Mathf.Pi + 0.3f, Mathf.Tau - 0.3f, 14, new Color(c, 0.7f), w);
                Paint.Disc(on, at, s * 0.38f, Colors.White);
                break;
        }
    }
}

/// <summary>Das Meer: Verlauf, Lichtstrahlen, Schwebeteilchen. Wird mit der Tiefe dunkler.</summary>
public partial class SeaLayer : CanvasLayer
{
    private const string Code = @"
shader_type canvas_item;
uniform vec2 cam;
uniform float deep;
uniform vec3 tint;
uniform vec2 origin;
uniform float zoom = 1.0;
uniform bool cave = false;
uniform int hall_n = 0;
uniform int way_n = 0;
uniform int pillar_n = 0;
uniform vec4 halls[24];
uniform vec4 ways[24];
uniform vec4 wide[24];
uniform vec4 pillars[24];
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
// Abstand zur nächsten Wand, negativ im Fels. Rechnet genauso wie Cave.Room.
float room(vec2 p) {
  float d = -1000.0;
  for (int i = 0; i < hall_n; i++) d = max(d, halls[i].z - distance(halls[i].xy, p));
  for (int i = 0; i < way_n; i++) {
    vec2 a = ways[i].xy, ab = ways[i].zw - a;
    d = max(d, wide[i].x - distance(a + ab * clamp(dot(p - a, ab) / dot(ab, ab), 0.0, 1.0), p));
  }
  for (int i = 0; i < pillar_n; i++) d = min(d, distance(pillars[i].xy, p) - pillars[i].z);
  return d;
}
void fragment() {
  vec2 px = UV * vec2(1280.0, 720.0);
  vec3 top = mix(vec3(0.03, 0.23, 0.30), vec3(0.015, 0.03, 0.07), deep);
  vec3 low = mix(vec3(0.01, 0.09, 0.15), vec3(0.005, 0.008, 0.025), deep);
  vec3 c = mix(top, low, UV.y);
  vec2 w = px + cam * 0.35;
  float n = noise(w * 0.004 + TIME * 0.03) * 0.6 + noise(w * 0.011 - TIME * 0.04) * 0.4;
  // Kräftige, dunkle Farbe des Ortes statt Grau.
  vec3 rich = max(mix(vec3(dot(tint, vec3(0.3, 0.55, 0.15))), tint, 1.2), vec3(0.0));
  c = mix(c, rich * (0.30 - 0.16 * UV.y) * (1.0 - deep * 0.3), 0.72);
  c *= 0.72 + n * 0.55;
  float ray = noise(vec2((px.x + px.y * 0.35 + cam.x * 0.2) * 0.009, TIME * 0.12));
  c += (vec3(0.02, 0.06, 0.07) + rich * 0.14) * smoothstep(0.55, 0.95, ray) * (1.0 - UV.y) * (1.0 - deep);
  for (int i = 0; i < 3; i++) {
    float s = 46.0 + float(i) * 34.0;
    vec2 q = px + cam * (0.5 + 0.22 * float(i)) + vec2(sin(TIME * 0.2 + float(i)) * 14.0, TIME * (4.0 + 3.0 * float(i)));
    vec2 cell = floor(q / s);
    vec2 spot = (vec2(hash(cell + float(i) * 7.0), hash(cell + 3.1)) * 0.8 + 0.1) * s;
    float d = length(mod(q, s) - spot);
    c += vec3(0.30, 0.5, 0.52) * smoothstep(1.7, 0.2, d) * 0.4 * step(0.45, hash(cell + 9.2));
  }
  if (cave) {
    vec2 at = (px - origin) / zoom;
    // Der Rand ist zerklüftet, aber nie enger, als er sich anfühlt.
    float e = room(at) + 5.0 + noise(at * 0.021) * 15.0 + noise(at * 0.075) * 6.0;
    float soft = 1.3 / zoom;
    c *= mix(0.5, 1.0, smoothstep(0.0, 75.0, e));
    c += tint * 0.10 * smoothstep(60.0, 0.0, e);
    // Der Fels ist Gewebe wie der Körper: Licht sitzt im Saum und läuft weich nach innen aus.
    float n1 = noise(at * 0.021 + 3.0), n2 = noise(at * 0.055 + 20.0), n3 = noise(at * 0.13 + 8.0);
    float t = max(-e, 0.0), into = smoothstep(8.0, 34.0, t);
    vec3 rock = (rich * 0.15 + vec3(0.012, 0.016, 0.026)) * (0.6 + 0.8 * n1) * (1.0 - deep * 0.2);
    // Lagen laufen in sanften Wellen am Rand entlang.
    float lay = (t + n1 * 52.0 + n2 * 7.0) / 40.0, fold = fract(lay);
    rock *= 0.72 + 0.5 * smoothstep(0.0, 0.85, fold) * smoothstep(1.0, 0.9, fold);
    rock += rich * 0.08 * exp(-abs(fold - 0.88) * 11.0) * exp(-t / 80.0) * into;
    // Mulden mit feinem Rand
    float k = n1 * 0.62 + n2 * 0.24 + n3 * 0.14;
    rock *= 1.0 - 0.5 * smoothstep(0.5, 0.57, k) * into;
    rock += rich * 0.09 * exp(-abs(k - 0.5) * 60.0) * into * exp(-t / 90.0);
    rock *= mix(0.32, 1.0, exp(-t / 110.0));
    float shine = 0.55 + 0.75 * noise(at * 0.03 + 9.0);
    vec3 pale = mix(tint, vec3(dot(tint, vec3(0.34))), 0.12);
    rock += pale * exp(-t / 12.0) * 0.36 * shine + (pale * 0.6 + vec3(0.15)) * exp(-t / 2.6) * 0.62 * shine;
    c += rich * 0.13 * exp(-max(e, 0.0) / 9.0) * shine;
    vec2 cell = floor(at / 23.0);
    float h = hash(cell + 5.0);
    float polyp = distance(at, (cell + 0.25 + 0.5 * vec2(hash(cell + 1.7), hash(cell + 8.3))) * 23.0);
    rock += (rich * 0.7 + vec3(0.12)) * step(0.94, h) * smoothstep(3.6, 0.2, polyp) * smoothstep(-48.0, -16.0, e) * (0.4 + 0.3 * sin(TIME * 1.3 + h * 60.0));
    c = mix(rock, c, smoothstep(-soft, soft, e));
  }
  COLOR = vec4(c, 1.0);
}";
    private ShaderMaterial _look;
    private float _deep;
    private Color _tint = new(0.1f, 0.55f, 0.6f);

    public override void _Ready()
    {
        Layer = -10;
        _look = new ShaderMaterial { Shader = new Shader { Code = Code } };
        AddChild(new ColorRect { Size = new Vector2(1280, 720), Material = _look });
    }

    /// <summary>Schickt die Wände, die gerade zu sehen sind, an die Grafikkarte.</summary>
    public void Walls(Cave cave, Vector2 origin, float zoom)
    {
        _look.SetShaderParameter("cave", cave.Halls.Count > 0);
        _look.SetShaderParameter("origin", origin);
        _look.SetShaderParameter("zoom", zoom);
        var mid = (new Vector2(640, 360) - origin) / zoom;
        float view = 735f / zoom + 260f;
        var halls = cave.Halls.Where(h => h.Pos.DistanceTo(mid) < view + h.R).Take(24).Select(h => new Vector4(h.Pos.X, h.Pos.Y, h.R, 0f)).ToArray();
        var ways = cave.Links.Where(l =>
        {
            var (a, along) = (cave.Halls[l.a].Pos, cave.Halls[l.b].Pos - cave.Halls[l.a].Pos);
            return (a + along * Math.Clamp((mid - a).Dot(along) / along.LengthSquared(), 0f, 1f)).DistanceTo(mid) < view + l.w;
        }).Take(24).ToArray();
        var pillars = cave.Pillars.Where(p => p.pos.DistanceTo(mid) < view + p.r).Take(24).Select(p => new Vector4(p.pos.X, p.pos.Y, p.r, 0f)).ToArray();
        Send("halls", "hall_n", halls);
        Send("ways", "way_n", ways.Select(l => new Vector4(cave.Halls[l.a].Pos.X, cave.Halls[l.a].Pos.Y, cave.Halls[l.b].Pos.X, cave.Halls[l.b].Pos.Y)).ToArray());
        if (ways.Length > 0) _look.SetShaderParameter("wide", ways.Select(l => new Vector4(l.w, 0f, 0f, 0f)).ToArray());
        Send("pillars", "pillar_n", pillars);
    }

    private void Send(string name, string count, Vector4[] data)
    {
        _look.SetShaderParameter(count, data.Length);
        if (data.Length > 0) _look.SetShaderParameter(name, data);
    }

    public void Show(Vector2 cam, float deep, Color tint, float dt)
    {
        _tint = _tint.Lerp(tint, Math.Min(1f, dt * 1.5f));
        _look.SetShaderParameter("tint", new Vector3(_tint.R, _tint.G, _tint.B));
        _deep = Mathf.MoveToward(_deep, deep, dt * 0.25f);
        _look.SetShaderParameter("cam", cam);
        _look.SetShaderParameter("deep", _deep);
    }
}

/// <summary>Alles, was im Wasser schwimmt.</summary>
public partial class WorldLayer : Node2D
{
    public Sim Sim;
    public float Clock;
    public Vector2 Mouse;
    public Loot HeldLoot;
    public Vector2I? HeldPart, Target;
    public Loot HoverLoot;
    public bool HeldPearl, Turning, TeachTurn;
    public new List<Fusion> Ready;
    public Fusion HoverFusion;
    /// <summary>Was dabei nachrücken würde.</summary>
    public List<(Part part, Vector2I from)> Pulls;

    private readonly Flesh _flesh = new();
    public override void _Ready() => Material = _flesh.Material;

    /// <summary>Ist von einem Kreis dieser Größe gerade etwas zu sehen?</summary>
    private bool InView(Vector2 at, float r)
    {
        var p = at * Scale + Position;
        r *= Scale.X;
        return p.X > -r && p.X < 1280f + r && p.Y > -r && p.Y < 720f + r;
    }

    public override void _Draw()
    {
        using var lap = Meter.Time(Meter.Of.World);
        Paint.Begin(this, _flesh);
        Scenery.Draw(this, Sim, Clock, InView);
        foreach (var e in Sim.Eggs)
        {
            var c = e.Foe ? new Color(1f, 0.35f, 0.4f) : e.Hot ? new Color(1f, 0.6f, 0.3f) : e.Cold ? new Color(0.5f, 0.9f, 1f) : new Color(0.7f, 0.95f, 0.45f);
            float r = 6f + Mathf.Sin(Clock * 6f + e.Pos.X) * 1.2f;
            // Vom Wasser mitgerissen zieht Laich einen Schweif.
            if (e.Flow.Length() > 25f) Paint.Tail(this, e.Pos, e.Pos - e.Flow * 0.3f, 9f, new Color(c, 0.5f));
            Paint.Disc(this, e.Pos, r + 5f, new Color(c, 0.15f));
            if (e.Hunt)
                for (int i = 0; i < 5; i++)
                {
                    // Jagdlaich rudert mit Beinchen.
                    var leg = Vector2.FromAngle(i * Mathf.Tau / 5f + Clock * 2f);
                    Paint.Path(this, [e.Pos + leg * r, e.Pos + leg.Rotated(0.3f * Mathf.Sin(Clock * 14f + i)) * (r + 9f)], new Color(c, 0.9f), 2f);
                }
            Paint.Disc(this, e.Pos, r, new Color(c, e.Arm > 0f ? 0.35f : 0.9f));
        }
        foreach (var l in Sim.Loot)
        {
            if (l == HeldLoot) continue;
            var info = Parts.Of(l.Kind);
            var at = l.Pos + new Vector2(0, Mathf.Sin(Clock * 1.7f + l.Turn) * 3f);
            float fade = Math.Min(1f, l.Life / 3f) * Paint.Born(l.Mix, l.Mixed);
            Paint.Blend(this, l.Mix, l.Mixed, at, 1f, Clock);
            bool over = l == HoverLoot;
            Paint.Soft(this, at, over ? 38f : 31f, new Color(info.Color.Lerp(Paint.FoeRim, l.Red), (over ? 0.5f : 0.26f) * fade));
            Paint.Cell(this, l.Kind, at, 1f, Clock, fade, over ? 1.15f : 1f, l.Red);
            Paint.Pips(this, at, 16f, l.Level, 1f);
        }
        foreach (var f in Sim.Foes)
        {
            if (!InView(f.Pos, f.Radius + 420f)) continue;
            if (f.Asleep) { if (InView(f.Pos, f.Radius + 60f)) Sleeper(f); continue; }
            if (f.Boss != Boss.None) Warn(f);
            if (Sim.Charging(f) is { } goal)
            {
                // Er holt aus: Der Keil zeigt, wohin er gleich schießt.
                float full = 1f - Math.Clamp(f.ThrustIn / Tuning.Windup, 0f, 1f);
                var d = (goal - f.Pos).Normalized();
                var wide = d.Orthogonal() * Math.Min(f.Radius, 70f);
                var (hot, tip) = (new Color(1f, 0.3f, 0.3f, 0.2f + 0.3f * full), f.Pos + d * (f.Radius + 70f + 330f * full));
                int m = Paint.Corner(f.Pos, hot), t = Paint.Corner(tip, new(hot, 0.12f));
                Paint.Face(m, Paint.Corner(f.Pos + wide, new(hot, 0f)), t);
                Paint.Face(m, t, Paint.Corner(f.Pos - wide, new(hot, 0f)));
            }
            if (f.BeatIn < 0.35f && f.Alive) Paint.Halo(this, f.Pos, 12f + f.BeatIn * 60f, new Color(1f, 0.5f, 0.5f, 0.6f), 1.5f);
            if (InView(f.Pos, f.Radius + 40f)) Paint.Body(this, f, f.Pos, 1f, f.Aim, Clock, f.Act == Act.Daze ? 0.45f : 0f);
            if (f.Hatch > 0f) Shell(f);
            if (f.Act == Act.Daze) Dazed(f);
        }
        if (Sim.Phase != Phase.Dead)
        {
            if (Sim.Player.Safe > 0f) Paint.Halo(this, Sim.Player.Pos, Sim.Player.Radius + 13f, new Color(0.6f, 0.95f, 1f, 0.35f), 2.5f);
            Nose(Sim.Player);
            Paint.Body(this, Sim.Player, Sim.Player.Pos, 1f, Sim.Phase == Phase.Fight ? Sim.Player.Aim : Vector2.Zero, Clock);
        }
        Scenery.Above(this, Sim, Clock, InView);
        // Eigene Geschosse liegen unter den Funken und sind schlank. Feindliche zeichnet ThreatLayer ganz oben.
        foreach (var s in Sim.Shots) if (s.Trail) Trail(s); else if (!s.Foe) Own(s);
        DrawBuilding();
        Paint.End();
    }

    /// <summary>Eigene Geschosse: schlank, golden bis kühl, nie rot.</summary>
    private void Own(Shot s)
    {
        var c = new Color(1f, 0.92f, 0.65f);
        if (s.Hot) c = c.Lerp(new Color(1f, 0.66f, 0.2f), 0.75f);
        if (s.Cold) c = c.Lerp(new Color(0.4f, 0.85f, 1f), s.Hot ? 0.4f : 0.7f);
        if (s.Acid) c = c.Lerp(new Color(0.7f, 1f, 0.2f), 0.6f);
        var way = s.Vel.Normalized();
        if (s.Seek)
        {
            c = c.Lerp(s.Heal ? new Color(0.5f, 1f, 0.7f) : new Color(0.75f, 1f, 0.92f), 0.6f);
            var wag = way.Orthogonal() * Mathf.Sin(Clock * 18f + s.Life * 9f) * 3f;
            Paint.Beam(this, [s.Pos - way * 10f + wag, s.Pos - way * 4f, s.Pos + way * 4f], new Color(c, 0.55f), 2.2f);
            Paint.Dot(this, s.Pos + way * 4f, 2.6f, new Color(c, 0.9f));
            return;
        }
        float size = Math.Min(4.5f, 2f + s.Damage * 0.5f);
        if (s.Pierce > 0 || s.Done != null)
        {
            if (s.Hot && s.Vel.Length() < Tuning.FlameSpeed * 1.3f)
            {
                // Flammen wachsen, während sie verlöschen.
                float gone = 1f - Math.Clamp(s.Life / Tuning.FlameLife, 0f, 1f);
                Paint.Soft(this, s.Pos, 9f + gone * 15f, new Color(1f, 0.6f - gone * 0.2f, 0.18f, 0.55f - gone * 0.3f));
                Paint.Disc(this, s.Pos, 2.6f + gone * 2f, new Color(1f, 0.88f, 0.5f, 0.6f - gone * 0.5f));
                return;
            }
            Paint.Tail(this, s.Pos, s.Pos - way * 46f, size * 1.7f, new Color(c, 0.45f));
            Paint.Beam(this, [s.Pos - way * 20f, s.Pos + way * 8f], new Color(c, 0.85f), 2.6f, 0.45f);
            Paint.Fill(this, [s.Pos + way * 16f, s.Pos + way * 4f + way.Orthogonal() * 5.5f, s.Pos + way * 4f - way.Orthogonal() * 5.5f], c);
            return;
        }
        Paint.Tail(this, s.Pos, s.Pos - way * 22f, size * 1.4f, new Color(c, 0.6f));
        Paint.Soft(this, s.Pos, size * 2.6f, new Color(c, 0.35f));
        Paint.Dot(this, s.Pos, size, new Color(c.Lightened(0.25f), 0.95f));
    }

    /// <summary>Die kleine Spitze vor dem Körper zeigt, wo sein Vorne ist. Beim Drehen leuchtet sie und zieht einen Bogen.</summary>
    private void Nose(Body b)
    {
        // So weit vorn, wie der Körper in diese Richtung reicht.
        float reach = 0f;
        foreach (var p in b.Parts.Values) if (Math.Abs(b.Off(p.At).Dot(b.Front.Orthogonal())) < 26f) reach = Math.Max(reach, b.Off(p.At).Dot(b.Front));
        var tip = b.Pos + b.Front * (reach + 38f + (Turning ? 3f * Mathf.Sin(Clock * 12f) : 0f));
        var side = b.Front.Orthogonal() * 10f;
        var c = new Color(0.62f, 0.95f, 1f, Turning ? 0.95f : TeachTurn ? 0.7f + 0.3f * Mathf.Sin(Clock * 5f) : 0.4f);
        Paint.Path(this, [tip - b.Front * 9f + side, tip, tip - b.Front * 9f - side], c, Turning || TeachTurn ? 4f : 2.6f);
        if (Turning) Paint.Arc(this, b.Pos, reach + 26f, b.Front.Angle() - 0.55f, b.Front.Angle() + 0.55f, 20, new Color(c, 0.45f), 2.5f);
    }

    /// <summary>Was ein Boss gleich tut, sieht man vorher: die Bahn des Stoßes oder den Ring mit seiner Lücke.</summary>
    private void Warn(Body f)
    {
        var red = new Color(1f, 0.27f, 0.33f);
        if (f.Act == Act.Aim)
        {
            float full = 1f - Math.Clamp(f.ActIn / Tuning.AimTime, 0f, 1f), wide = Math.Min(f.Radius, 130f) + 12f;
            bool fixedWay = f.ActIn <= Tuning.AimLock;
            var d = (f.Mark - f.Pos).Normalized();
            var side = d.Orthogonal() * wide;
            float far = f.Boss == Boss.Deep ? Tuning.LungeSpeed * 0.6f : 60f;
            // So weit, bis Fels im Weg ist.
            if (f.Boss == Boss.Leviathan) while (far < 1400f && Sim.Ground.Cave.Room(f.Pos + d * far) > wide * 0.7f) far += 40f;
            var (hot, thin) = (new Color(red, fixedWay ? 0.42f : 0.1f + 0.2f * full), new Color(red, 0f));
            var (a, b) = (f.Pos, f.Pos + d * (far + f.Radius * 0.5f));
            int ia = Paint.Corner(a, hot), ib = Paint.Corner(b, hot);
            foreach (int s in new[] { -1, 1 })
            {
                int edge = Paint.Corner(b + side * s, thin);
                Paint.Face(ia, ib, edge);
                Paint.Face(ia, edge, Paint.Corner(a + side * s, thin));
            }
            foreach (int s in new[] { -1, 1 }) Paint.Beam(this, [a + side * s * 0.9f, b + side * s * 0.9f], new Color(red, fixedWay ? 0.8f : 0.3f), fixedWay ? 3f : 2f);
            // Pfeile laufen in Stoßrichtung.
            for (float at = Mathf.PosMod(Clock * 420f, 90f) + f.Radius; at < far; at += 90f)
                Paint.Path(this, [a + d * at + side * 0.35f, a + d * (at + 26f), a + d * at - side * 0.35f], new Color(red, 0.55f * full), 4f);
        }
        if (f.Boss != Boss.Deep) return;
        if (f.Act == Act.Hold)
        {
            // Der Ring zeigt, wo gleich Geschosse fliegen. Die helle Lücke ist sicher.
            float full = 1f - Math.Clamp(f.ActIn / Tuning.HoldTime, 0f, 1f), way = f.Way.Angle();
            for (int i = 0; i < 3; i++)
            {
                float r = f.Radius + 26f + i * 46f + full * 30f;
                Paint.Arc(this, f.Pos, r, way + Tuning.BlowGap, way + Mathf.Tau - Tuning.BlowGap, 64, new Color(red, (0.75f - i * 0.2f) * full), 7f - i * 1.5f);
            }
            var (dir, safe) = (f.Way, new Color(0.55f, 1f, 0.92f, 0.16f + 0.3f * full));
            // Ein Fächer, der nach außen und zu den Seiten ausläuft.
            float o = f.Radius + 20f, e = f.Radius + 420f;
            for (int i = -6; i < 6; i++)
            {
                var (p, q) = (dir.Rotated(i / 6f * Tuning.BlowGap * 0.9f), dir.Rotated((i + 1) / 6f * Tuning.BlowGap * 0.9f));
                Color a = new(safe, safe.A * (1f - Math.Abs(i) / 6f)), z = new(safe, safe.A * (1f - Math.Abs(i + 1) / 6f)), none = new(safe, 0f);
                int near = Paint.Corner(f.Pos + p * o, a), far = Paint.Corner(f.Pos + q * e, none);
                Paint.Face(near, Paint.Corner(f.Pos + q * o, z), far);
                Paint.Face(near, far, Paint.Corner(f.Pos + p * e, none));
            }
        }
    }

    /// <summary>Eine Larve in ihrer Eihülle. Kurz vor dem Schlüpfen zittert sie.</summary>
    private void Shell(Body f)
    {
        float left = f.Hatch / Tuning.HatchTime, shake = left < 0.3f ? Mathf.Sin(Clock * 46f) * 2.5f : 0f;
        var at = f.Pos + new Vector2(shake, 0);
        float r = f.Radius + 17f + 3f * Mathf.Sin(Clock * 4f + f.Pos.X);
        Paint.Soft(this, at, r * 1.35f, new Color(1f, 0.32f, 0.42f, 0.3f + 0.25f * (1f - left)));
        Paint.Bubble(this, at, r, new Color(1f, 0.55f, 0.6f, 0.95f));
        Paint.Halo(this, at, r, new Color(1f, 0.4f, 0.48f, 0.7f), 3f);
    }

    /// <summary>Benommen: Blasen kreisen über ihm, und Gold sagt, dass jetzt die Gelegenheit ist.</summary>
    private void Dazed(Body f)
    {
        float left = Math.Clamp(f.ActIn / Tuning.DazeTime, 0f, 1f);
        Paint.Halo(this, f.Pos, f.Radius + 16f + 4f * Mathf.Sin(Clock * 7f), new Color(Paint.Gold, 0.35f + 0.4f * left), 4f);
        for (int i = 0; i < 6; i++)
        {
            float a = Clock * 2.6f + i * Mathf.Tau / 6f;
            var at = f.Pos + new Vector2(Mathf.Cos(a) * f.Radius * 0.75f, Mathf.Sin(a) * f.Radius * 0.26f - f.Radius * 0.35f);
            Paint.Soft(this, at, 13f, new Color(Paint.Gold, 0.5f));
            Paint.Bubble(this, at, 7f, new Color(1f, 0.93f, 0.7f, 0.95f));
        }
    }

    /// <summary>Schlafende sind dunkel und lassen Blasen steigen.</summary>
    private void Sleeper(Body f)
    {
        Paint.Body(this, f, f.Pos, 1f, f.Aim, Clock, 0.6f);
        foreach (var p in f.Parts.Values) if (p.Kind != Kind.Heart) Paint.Fill(this, Paint.Hex(f.At(p), 17f), new Color(0.01f, 0.03f, 0.06f, 0.42f));
        for (int i = 0; i < 3; i++)
        {
            float up = Mathf.PosMod(Clock * 0.35f + i / 3f + f.Turn * 0.1f, 1f);
            Paint.Halo(this, f.Pos + new Vector2(Mathf.Sin(up * 7f + i) * 8f, -f.Radius * 0.4f - up * 60f), 3f + up * 5f, new Color(0.7f, 0.92f, 1f, 0.6f * (1f - up)), 1.6f);
        }
    }

    /// <summary>Was Nesselschweif und Komet im Wasser zurücklassen.</summary>
    private void Trail(Shot s)
    {
        float left = Math.Clamp(s.Life / (s.Foe ? Tuning.FoeWakeLife : Tuning.WakeLife), 0f, 1f), sway = Mathf.Sin(Clock * 5f + s.Pos.X * 0.1f) * 2.5f;
        var c = s.Hot ? new Color(1f, 0.5f, 0.15f) : s.Cold ? new Color(0.5f, 0.88f, 1f) : s.Acid ? new Color(0.72f, 1f, 0.25f) : new Color(0.9f, 0.45f, 0.95f);
        if (s.Foe) c = c.Lerp(new Color(1f, 0.25f, 0.35f), 0.6f);
        // Die eigene Spur bleibt blass, die feindliche tut weh und muss auffallen.
        float strong = left * (s.Foe ? 1f : 0.6f);
        Paint.Soft(this, s.Pos, 13f + (1f - left) * 12f, new Color(c, 0.4f * strong));
        Paint.Line(this, s.Pos + new Vector2(sway, -6f), s.Pos + new Vector2(-sway, 6f), new Color(c, 0.75f * strong), 1.8f);
        Paint.Disc(this, s.Pos, s.Foe ? 2.8f : 2f, new Color(c.Lightened(0.4f), 0.9f * strong));
    }

    /// <summary>Teile, die zusammenpassen, leuchten golden. Unter der Maus sieht man, welche drei es wären.</summary>
    private void DrawReady()
    {
        if (Ready == null) return;
        float beat = 0.5f + 0.5f * Mathf.Sin(Clock * 4.5f);
        foreach (var c in Ready.SelectMany(f => f.Cells).Distinct())
            Paint.Outline(this, Paint.Hex(Sim.Player.Spot(c), 17f + beat * 2f, Sim.Player.Angle), new Color(Paint.Gold, 0.35f + beat * 0.45f), 2.4f);
        if (HoverFusion == null) return;
        var spots = HoverFusion.Cells.Select(c => Sim.Player.Spot(c)).ToArray();
        for (int i = 1; i < 3; i++) Paint.Line(this, spots[i], spots[0], new Color(Paint.Gold, 0.5f), 9f);
        foreach (var at in spots) Paint.Outline(this, Paint.Hex(at, 20f, Sim.Player.Angle), new Color(1f, 0.95f, 0.75f), 3.2f);
        // Pfeile zeigen, wohin der Rest nachrückt.
        foreach (var (part, from) in Pulls)
        {
            var (a, z) = (Sim.Player.Spot(from), Sim.Player.Spot(part.At));
            var way = (z - a).Normalized();
            var c = new Color(0.65f, 0.95f, 1f, 0.6f + 0.35f * beat);
            Paint.Outline(this, Paint.Hex(z, 16f, Sim.Player.Angle), new Color(c, c.A * 0.45f), 1.4f);
            Paint.Line(this, a, z - way * 7f, c, 2.4f);
            Paint.Fill(this, [z, z - way * 9f + way.Orthogonal() * 5f, z - way * 9f - way.Orthogonal() * 5f], c);
        }
    }

    private void DrawBuilding()
    {
        if (HeldPearl)
        {
            foreach (var p in Sim.Player.Parts.Values)
            {
                int cost = Parts.Cost(p.Kind, p.Level);
                if (cost == 0) continue;
                bool can = cost <= Sim.Pearls, over = Target == p.At;
                Paint.Outline(this, Paint.Hex(Sim.Player.At(p), over ? 20f : 17f, Sim.Player.Angle), can ? new Color(Scenery.Pearl, over ? 1f : 0.45f + 0.25f * Mathf.Sin(Clock * 5f)) : new Color(1f, 0.4f, 0.4f, over ? 0.9f : 0.12f), over ? 3.5f : 2f);
            }
            Scenery.Pearls(this, Mouse, 8f);
            return;
        }
        if (HeldLoot == null && HeldPart == null) { DrawReady(); return; }
        var kind = HeldLoot?.Kind ?? Sim.Player.Parts[HeldPart.Value].Kind;
        var color = Parts.Of(kind).Color;
        if (HeldLoot == null || Sim.Player.Size < Sim.Cap)
            foreach (var c in Sim.Player.Free())
            {
                var at = Sim.Player.Spot(c);
                if (Sim.Preview(c) is { } u) Paint.Disc(this, at, 3f + u.Power, new Color(Paint.Of(u), 0.55f));
                Paint.Outline(this, Paint.Hex(at, 14f, Sim.Player.Angle), new Color(0.7f, 0.9f, 1f, 0.22f), 1.2f);
                if (Sim.Phase == Phase.Calm && Recipes.Completes(Sim.Player, kind, c, HeldPart)) Paint.Outline(this, Paint.Hex(at, 15f, Sim.Player.Angle), new Color(Paint.Gold, 0.65f + 0.35f * Mathf.Sin(Clock * 6f)), 2.6f);
            }
        else if (Sim.Phase == Phase.Calm)
            foreach (var p in Sim.Player.Parts.Values.Where(p => p.Kind != Kind.Heart && Recipes.Completes(Sim.Player, kind, p.At)))
                Paint.Outline(this, Paint.Hex(Sim.Player.At(p), 17f, Sim.Player.Angle), new Color(Paint.Gold, 0.65f + 0.35f * Mathf.Sin(Clock * 6f)), 2.6f);
        var spot = Target is { } t ? Sim.Player.Spot(t) : Mouse;
        if (Target != null)
        {
            Paint.Fill(this, Paint.Hex(spot, 17f, Sim.Player.Angle), new Color(color, 0.35f));
            Paint.Outline(this, Paint.Hex(spot, 17f, Sim.Player.Angle), Colors.White, 2.5f);
            Paint.Line(this, Mouse, spot, new Color(color, 0.4f), 2f);
        }
        var hand = Paint.Hex(Mouse, 16f);
        Paint.Fill(this, hand, new Color(0.08f, 0.12f, 0.15f, 0.9f));
        Paint.Outline(this, hand, color, 2f);
        Paint.Icon(this, kind, Mouse, 1f, color, Vector2.Zero, Clock);
    }
}

/// <summary>Funken, Wellen, Blitze und Blasen.</summary>
public partial class GlowLayer : Node2D
{
    private struct Spark { public Vector2 Pos, Vel; public float Left, Life, Size; public Color Color; }
    private struct Ring { public Vector2 Pos, To; public float Size, Left, Life; public Color Color; public bool Bolt, Thin; }

    private readonly List<Spark> _sparks = new();
    private readonly List<Ring> _rings = new();
    private struct Strand { public Vector2 A, B; public float Bend, Age, Life; public Color Color; }
    private readonly List<Strand> _strands = new();
    private readonly Random _rng = new();

    public void Clear() { _sparks.Clear(); _rings.Clear(); _strands.Clear(); }

    private void Burst(Vector2 pos, int count, float speed, float size, float life, Color color)
    {
        for (int i = 0; i < count && _sparks.Count < 1500; i++)
        {
            float l = life * (0.5f + (float)_rng.NextDouble());
            _sparks.Add(new Spark { Pos = pos, Vel = Vector2.FromAngle((float)_rng.NextDouble() * Mathf.Tau) * speed * (0.25f + (float)_rng.NextDouble()), Left = l, Life = l, Size = size * (0.6f + (float)_rng.NextDouble() * 0.8f), Color = color });
        }
    }

    private void Wave(Vector2 pos, float size, float life, Color c) => _rings.Add(new Ring { Pos = pos, Size = size, Left = life, Life = life, Color = c });

    public void Show(Fx f)
    {
        var color = Parts.Of(f.Part).Color;
        switch (f.Kind)
        {
            case FxKind.Bolt: Burst(f.Pos, f.Mine ? 2 : 3, 80f, f.Mine ? 6f : 8f, 0.15f, f.Mine ? new Color(1f, 0.85f, 0.5f, 0.6f) : new Color(1f, 0.35f, 0.4f)); break;
            case FxKind.Arc: _rings.Add(new Ring { Pos = f.Pos, To = f.To, Left = 0.17f, Life = 0.17f, Color = f.Mine ? new Color(0.78f, 0.7f, 1f, 0.7f) : new Color(1f, 0.45f, 0.62f), Bolt = true, Thin = f.Mine }); Burst(f.To, 3, 100f, 7f, 0.2f, new Color(0.75f, 0.6f, 1f, 0.6f)); break;
            case FxKind.Boom: Wave(f.Pos, f.Size, 0.35f, new Color(1f, 0.75f, 0.4f)); Burst(f.Pos, 26, 230f, 18f, 0.4f, new Color(1f, 0.6f, 0.3f)); break;
            case FxKind.Steam: Wave(f.Pos, f.Size, 0.3f, new Color(0.85f, 0.95f, 1f, 0.7f)); Burst(f.Pos, 8, 90f, 16f, 0.45f, new Color(0.6f, 0.75f, 0.8f)); break;
            case FxKind.Hit: Burst(f.Pos, 2 + (int)Math.Min(f.Mine ? 6f : 3f, f.Size * 2f), 140f, f.Mine ? 8f : 6f, 0.22f, f.Mine ? new Color(1f, 0.4f, 0.35f) : new Color(1f, 0.85f, 0.55f, 0.7f)); break;
            case FxKind.Break: Burst(f.Pos, 14, 210f, 11f, 0.5f, color); Wave(f.Pos, 28f, 0.2f, color); break;
            case FxKind.Cut: Fibres(f.Pos, f.To, f.Mine ? Paint.OwnRim : Paint.FoeRim, 4 + (int)Math.Min(6f, f.Size)); Wave(f.Pos, 40f + f.Size * 12f, 0.35f, Colors.White); Burst(f.Pos, 10 + (int)f.Size * 3, 260f, 11f, 0.5f, new Color(1f, 0.95f, 0.8f)); break;
            case FxKind.Heart: Wave(f.Pos, 90f + f.Size * 8f, 0.55f, new Color(1f, 0.6f, 0.5f)); Burst(f.Pos, Math.Min(90, 26 + (int)f.Size * 4), 330f, 17f, 0.8f, new Color(1f, 0.5f, 0.42f)); break;
            case FxKind.Hurt: Burst(f.Pos, 22, 260f, 13f, 0.5f, new Color(1f, 0.25f, 0.3f)); break;
            case FxKind.Block: Wave(f.Pos, 24f, 0.2f, new Color(0.45f, 0.88f, 1f)); break;
            case FxKind.Heal: Burst(f.Pos, 2, 30f, 9f, 0.4f, new Color(0.4f, 1f, 0.65f)); break;
            case FxKind.Attach: Wave(f.Pos, 38f, 0.25f, color); Burst(f.Pos, 12, 130f, 10f, 0.35f, color); break;
            case FxKind.Latch: Wave(f.Pos, 28f, 0.2f, color); Burst(f.Pos, 6, 100f, 9f, 0.3f, color); break;
            case FxKind.Dash: Burst(f.Pos + f.To * 20f, 16, 130f, 12f, 0.45f, new Color(0.45f, 0.75f, 0.85f)); break;
            case FxKind.Ring:
                Wave(f.Pos, 95f + f.Size * 14f, 0.45f, new Color(0.6f, 0.95f, 1f));
                Wave(f.Pos, 60f, 0.3f, Colors.White);
                Burst(f.Pos, 22 + (int)f.Size * 6, 260f, 13f, 0.6f, f.Size >= 3f ? Paint.Gold : new Color(0.55f, 0.9f, 1f));
                break;
            case FxKind.Bounce: Wave(f.Pos, 40f + f.Size * 0.05f, 0.25f, new Color(0.7f, 0.95f, 1f)); Burst(f.Pos, 14, 200f, 12f, 0.4f, new Color(0.6f, 0.85f, 0.95f)); break;
            case FxKind.Ink: Wave(f.Pos, f.Size, 0.4f, new Color(0.45f, 0.3f, 0.8f)); break;
            case FxKind.Ram: Wave(f.Pos, 36f + Math.Min(60f, f.Size * 5f), 0.25f, new Color(1f, 0.97f, 0.85f)); Burst(f.Pos, 12 + (int)Math.Min(16f, f.Size), 300f, 11f, 0.35f, new Color(1f, 0.95f, 0.8f)); break;
            case FxKind.Graze: Burst(f.Pos, 5, 120f, 10f, 0.3f, new Color(0.45f, 1f, 0.9f)); break;
            case FxKind.Alarm: Wave(f.Pos, f.Size + 60f, 0.5f, new Color(1f, 0.45f, 0.4f)); Wave(f.Pos, f.Size + 20f, 0.3f, new Color(1f, 0.7f, 0.5f)); break;
            case FxKind.Jet: for (int i = 0; i < 4; i++) Burst(f.Pos + f.To * i * 12f, 4, 110f, 15f - i * 2f, 0.3f, i < 2 ? new Color(1f, 0.85f, 0.5f) : new Color(0.5f, 0.8f, 1f)); break;
            case FxKind.Krill: Burst(f.Pos, 5, 90f, 8f, 0.3f, color); break;
            case FxKind.Song: Wave(f.Pos, f.Size, 0.5f, f.Mine ? new Color(0.5f, 0.75f, 1f, 0.38f) : new Color(1f, 0.45f, 0.6f, 0.6f)); break;
            case FxKind.Leech: _rings.Add(new Ring { Pos = f.Pos, To = f.To, Left = 0.28f, Life = 0.28f, Color = f.Mine ? new Color(0.6f, 1f, 0.75f, 0.7f) : new Color(1f, 0.35f, 0.5f), Bolt = true, Thin = f.Mine }); Burst(f.To, 2, 40f, 7f, 0.3f, new Color(0.4f, 1f, 0.65f, 0.7f)); break;
            case FxKind.Claw: _rings.Add(new Ring { Pos = f.Pos, To = f.To, Left = 0.25f, Life = 0.25f, Color = new Color(color, f.Mine ? 0.75f : 1f), Bolt = true, Thin = f.Mine }); break;
            case FxKind.Spine: Wave(f.Pos, 34f, 0.2f, color); Burst(f.Pos, 8, 190f, 8f, 0.25f, color); break;
            case FxKind.Shell: Wave(f.Pos, 34f, 0.25f, Scenery.Pearl); Burst(f.Pos, 14, 150f, 11f, 0.5f, Scenery.Pearl); break;
            case FxKind.Pearl: Burst(f.Pos, 7, 80f, 10f, 0.4f, Scenery.Pearl); break;
            case FxKind.Refine: Wave(f.Pos, 60f, 0.45f, Scenery.Pearl); Wave(f.Pos, 34f, 0.3f, color); Burst(f.Pos, 26, 190f, 13f, 0.6f, color); break;
            case FxKind.Jelly: Wave(f.Pos, f.Size, 0.35f, new Color(0.8f, 0.6f, 1f)); Burst(f.Pos, 20, 240f, 13f, 0.4f, new Color(0.75f, 0.6f, 1f)); break;
            case FxKind.Vent: Wave(f.Pos, f.Size, 0.4f, new Color(1f, 0.5f, 0.2f)); Burst(f.Pos, 24, 200f, 20f, 0.6f, new Color(1f, 0.45f, 0.15f)); break;
            case FxKind.Ignite when f.Part == Kind.Flame: Burst(f.Pos, 4, 70f, 12f, 0.25f, new Color(1f, 0.55f, 0.2f)); break;
            case FxKind.Ignite: Burst(f.Pos, 18, 150f, 20f, 0.7f, new Color(1f, 0.5f, 0.15f)); break;
            case FxKind.StoneBeat: Wave(f.Pos, 60f + f.Size * 10f, 0.6f, new Color(Scenery.Stone, 0.8f)); Burst(f.Pos, 6, 60f, 14f, 0.6f, Scenery.Stone); break;
            case FxKind.StoneWake: for (int i = 1; i < 5; i++) Wave(f.Pos, 130f * i, 0.4f + i * 0.2f, Scenery.Stone); Burst(f.Pos, 70, 380f, 18f, 1.1f, Scenery.Stone); break;
            case FxKind.Smash: Wave(f.Pos, f.Size * 1.8f, 0.3f, new Color(0.7f, 0.85f, 0.9f)); Burst(f.Pos, 24, 240f, 13f, 0.5f, new Color(0.6f, 0.75f, 0.8f)); break;
            case FxKind.Rage:
                for (int i = 1; i < 6; i++) Wave(f.Pos, f.Size + 90f * i, 0.35f + i * 0.12f, new Color(1f, 0.35f, 0.42f, 0.9f));
                Burst(f.Pos, 70, 460f, 20f, 0.9f, new Color(1f, 0.4f, 0.45f));
                break;
            case FxKind.Lay: Wave(f.Pos, 60f, 0.4f, new Color(1f, 0.45f, 0.55f)); Burst(f.Pos, 14, 110f, 13f, 0.6f, new Color(1f, 0.5f, 0.6f)); break;
            case FxKind.Gulp: Wave(f.Pos, f.Size + 40f, 0.45f, new Color(1f, 0.4f, 0.5f)); Burst(f.Pos, 26, 180f, 16f, 0.6f, new Color(1f, 0.45f, 0.55f)); break;
            case FxKind.Crash:
                for (int i = 1; i < 4; i++) Wave(f.Pos, 90f * i, 0.3f + i * 0.13f, new Color(0.85f, 0.9f, 0.95f, 0.9f));
                Burst(f.Pos, 60, 420f, 20f, 0.9f, new Color(0.62f, 0.72f, 0.78f));
                Burst(f.Pos, 24, 240f, 24f, 1.1f, Paint.Gold);
                break;
            case FxKind.Inhale: break;
            case FxKind.Exhale: for (int i = 1; i < 5; i++) Wave(f.Pos, f.Size + 130f * i, 0.4f + i * 0.13f, new Color(0.82f, 0.55f, 1f, 0.8f)); break;
            case FxKind.Guard: Wave(f.Pos, 120f, 0.7f, new Color(1f, 0.4f, 0.4f)); break;
            case FxKind.Fuse:
                for (int i = 1; i < 4; i++) Wave(f.Pos, 45f * i, 0.3f + i * 0.13f, i == 2 ? color : Paint.Gold);
                Burst(f.Pos, 46, 300f, 16f, 0.8f, Paint.Gold);
                Burst(f.Pos, 24, 150f, 20f, 0.6f, color);
                break;
            case FxKind.Reflect: Wave(f.Pos, 22f, 0.2f, color); Burst(f.Pos, 4, 150f, 9f, 0.25f, color); break;
            case FxKind.Saw when f.Part == Kind.Blades: Blades(f, color); break;
            case FxKind.Saw: Burst(f.Pos, 9, 220f, 8f, 0.22f, color); Wave(f.Pos, Tuning.SawRange, 0.16f, new Color(color, 0.4f)); break;
        }
    }

    /// <summary>Beim Abtrennen reißen Fasern zwischen Körper und Teil: Erst spannen sie sich, dann schnellen sie zurück.</summary>
    private void Fibres(Vector2 torn, Vector2 body, Color c, int count)
    {
        var way = (body - torn).Normalized();
        for (int i = 0; i < count && _strands.Count < 120; i++)
        {
            var side = way.Orthogonal() * ((float)_rng.NextDouble() * 24f - 12f);
            _strands.Add(new Strand { A = torn + side + way * 4f, B = torn + side * 1.3f + way * (30f + (float)_rng.NextDouble() * 10f), Bend = (float)_rng.NextDouble() * 16f - 8f, Life = 0.24f + (float)_rng.NextDouble() * 0.16f, Color = c });
        }
    }

    /// <summary>Vier Sägeblätter ziehen einen Kreis um die Zelle.</summary>
    private void Blades(Fx f, Color color)
    {
        for (int i = 0; i < 4; i++)
            for (int k = 0; k < 6; k++)
            {
                float a = i * Mathf.Pi / 2f + k * 0.16f + (float)_rng.NextDouble() * 0.1f;
                var d = Vector2.FromAngle(a);
                _sparks.Add(new Spark { Pos = f.Pos + d * Tuning.BladesRange * 0.85f, Vel = d.Orthogonal() * 420f - d * 60f, Left = 0.28f, Life = 0.28f, Size = 6f + k * 1.4f, Color = new Color(color, f.Size > 0f ? 1f : 0.45f) });
            }
        if (f.Size > 0f) Wave(f.Pos, Tuning.BladesRange, 0.2f, new Color(color, 0.5f));
    }

    /// <summary>Blasen im Kielwasser, je schneller, desto mehr.</summary>
    public void Rush(Vector2 pos, Vector2 vel, float radius)
    {
        var back = pos - vel.Normalized() * radius * 0.7f + vel.Normalized().Orthogonal() * ((float)_rng.NextDouble() * 2f - 1f) * radius * 0.7f;
        if (_sparks.Count < 1500) _sparks.Add(new Spark { Pos = back, Vel = -vel * 0.12f, Left = 0.55f, Life = 0.55f, Size = 5f + (float)_rng.NextDouble() * 9f, Color = new Color(0.5f, 0.85f, 1f, 0.8f) });
    }

    /// <summary>Flammen, solange etwas brennt oder ausbricht.</summary>
    public void Burn(Vector2 pos, float radius)
    {
        if (_rng.NextDouble() < 0.5) Burst(pos + Vector2.FromAngle((float)_rng.NextDouble() * Mathf.Tau) * radius * (float)_rng.NextDouble(), 1, 45f, 15f, 0.5f, new Color(1f, 0.45f, 0.15f, 0.6f));
    }

    public void Advance(float dt)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Left -= dt;
            if (s.Left <= 0f) { _sparks[i] = _sparks[^1]; _sparks.RemoveAt(_sparks.Count - 1); continue; }
            s.Pos += s.Vel * dt;
            s.Vel = s.Vel * (1f - Math.Min(1f, dt * 4f)) + new Vector2(0, -18f * dt);
            _sparks[i] = s;
        }
        for (int i = _rings.Count - 1; i >= 0; i--)
        {
            var r = _rings[i];
            r.Left -= dt;
            if (r.Left <= 0f) _rings.RemoveAt(i); else _rings[i] = r;
        }
        for (int i = _strands.Count - 1; i >= 0; i--)
        {
            var f = _strands[i];
            f.Age += dt;
            if (f.Age >= f.Life) _strands.RemoveAt(i); else _strands[i] = f;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        using var lap = Meter.Time(Meter.Of.Glow);
        Paint.Begin(this);
        foreach (var f in _strands)
        {
            // Bis zur Hälfte gespannt, danach ziehen sich beide Enden zurück.
            float t = f.Age / f.Life, back = Math.Max(0f, t - 0.45f) / 0.55f;
            var mid = (f.A + f.B) / 2f;
            var side = (f.B - f.A).Orthogonal().Normalized() * f.Bend * back * 1.6f;
            var c = new Color(f.Color.Lightened(0.25f), 1f - back * 0.8f);
            Paint.Path(this, [f.A, f.A.Lerp(mid, (1f - back) * 0.6f) + side, f.A.Lerp(mid, 1f - back) - side], c, 2.2f - back);
            Paint.Path(this, [f.B, f.B.Lerp(mid, (1f - back) * 0.6f) - side, f.B.Lerp(mid, 1f - back) + side], c, 2.2f - back);
        }
        foreach (var r in _rings)
        {
            float t = r.Left / r.Life;
            if (!r.Bolt) { Paint.Halo(this, r.Pos, r.Size * (1f - t * t * 0.75f), new Color(r.Color, r.Color.A * t), 1f + 6f * t); continue; }
            var side = (r.To - r.Pos).Orthogonal() * 0.12f;
            Paint.Beam(this, [r.Pos, r.Pos.Lerp(r.To, 0.3f) + side, r.Pos.Lerp(r.To, 0.65f) - side, r.To], new Color(r.Color, r.Color.A * t), (1f + 3f * t) * (r.Thin ? 0.75f : 1f), 0.4f);
        }
        foreach (var s in _sparks)
        {
            float t = s.Left / s.Life, size = s.Size * (0.35f + t * 0.65f);
            // Normal gemischt, nicht addiert: Viele Funken werden dichter, aber nie weiß.
            Paint.Soft(this, s.Pos, size, new Color(s.Color, s.Color.A * t * 0.75f));
        }
        Paint.End();
    }
}

/// <summary>Was einen gleich trifft, liegt über allem anderen: feindliche Geschosse, rot glühend mit hellem Kern.</summary>
public partial class ThreatLayer : Node2D
{
    public Sim Sim;
    public float Clock;

    public override void _Draw()
    {
        using var lap = Meter.Time(Meter.Of.Threat);
        Paint.Begin(this);
        foreach (var s in Sim.Shots)
        {
            if (!s.Foe || s.Trail) continue;
            var c = new Color(1f, 0.24f, 0.36f);
            if (s.Hot) c = c.Lerp(new Color(1f, 0.42f, 0.1f), 0.55f);
            if (s.Cold) c = c.Lerp(new Color(0.75f, 0.55f, 1f), 0.6f);
            if (s.Acid) c = c.Lerp(new Color(0.85f, 0.9f, 0.2f), 0.45f);
            var way = s.Vel.Normalized();
            float size = Math.Min(6.5f, 4.2f + s.Damage * 0.7f), tail = s.Pierce > 0 || s.Done != null ? 30f : 13f;
            // Ein weicher Schatten hebt sie vom Grund ab, auch wenn das Wasser selbst rot ist.
            Paint.Soft(this, s.Pos, size * 3.4f, new Color(Paint.Night, 0.5f));
            if (s.Seek)
            {
                var wag = way.Orthogonal() * Mathf.Sin(Clock * 18f + s.Life * 9f) * 3.5f;
                Paint.Tail(this, s.Pos, s.Pos - way * 22f + wag * 2f, 5f, c);
                size = 4f;
            }
            else Paint.Tail(this, s.Pos, s.Pos - way * (tail + 8f), size * 1.5f, new Color(c, 0.95f));
            Paint.Soft(this, s.Pos, size * 3.1f, new Color(c, 0.6f));
            Paint.Dot(this, s.Pos, size * 1.12f, c.Lightened(0.08f));
            Paint.Dot(this, s.Pos - new Vector2(0.5f, 0.6f), size * 0.62f, new Color(1f, 0.93f, 0.92f, 0.96f));
        }
        Paint.End();
    }
}
