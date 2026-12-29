using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HeartOfTheSea;

/// <summary>
/// Weiches, lebendiges Gewebe. Haut, Felsen und Schlote rechnet die Grafikkarte je Bildpunkt aus Abständen aus,
/// darum gibt es keine harten Kanten: Licht sitzt im Rand und läuft nach innen und außen aus.
/// Ein einziges Material für die ganze Ebene. Was er zeichnet, erkennt der Shader an der UV-Höhe: unter -1 ein Körper, über 4 ein Stein,
/// alles andere geht unverändert durch. So passt eine ganze Ebene in einen Zeichenaufruf, und die Reihenfolge bleibt erhalten.
/// </summary>
public static partial class Paint
{
    private const string LivingCode = @"
shader_type canvas_item;
uniform sampler2D flesh : filter_nearest, repeat_disable;
varying vec4 tone;
void vertex() { tone = COLOR; }
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float smin(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }
const vec2 SUN = vec2(-0.6, -0.8);
const vec3 NIGHT = vec3(0.008, 0.02, 0.035);
vec4 at(int i) { return texelFetch(flesh, ivec2(i & 255, i >> 8), 0); }
void fragment() {
  vec2 step_uv = fwidth(UV);
  if (UV.y < -1.0) {
    // Ein Körper. Kopf: Ausschnitt, Anzahl und Art, Rand, Lage; dahinter je Zelle Ort, Farbe und Linie, dann die Dornen.
    float row = round(-UV.y * 0.5);
    int base = (int(row) - 1) * 256;
    vec4 box = at(base), kind = at(base + 1), rim = at(base + 2), pose = at(base + 3);
    vec2 p = mix(box.xy, box.zw, vec2(UV.x, UV.y + row * 2.0 + 0.5));
    float px = max(step_uv.x * (box.z - box.x), 0.001), clock = rim.w, foe = kind.y;
    vec2 q = p + 2.6 * (vec2(noise(p * 0.06 + clock * 0.22), noise(p * 0.06 + 31.0 - clock * 0.19)) - 0.5);
    float sum = 0.0, best = 1e9;
    vec2 away = vec2(0.0);
    vec4 cell = vec4(0.0);
    int who = 0, n = int(kind.x);
    for (int i = 0; i < n; i++) {
      vec4 c = at(base + 4 + i * 3);
      vec2 o = q - c.xy;
      float l = length(o), w = exp((c.z - l) * 0.27);
      sum += w; away += o / max(l, 0.01) * w;
      float e = distance(p, c.xy);
      if (e < best) { best = e; who = i; cell = c; }
    }
    float d = -log(max(sum, 1e-9)) / 0.27;
    float lit = dot(away / max(length(away), 1e-5), SUN) * 0.5 + 0.5;
    if (foe > 0.5 && d > -8.0 && d < 27.0) {
      // Dornen wachsen aus der Haut heraus, mit rundem Fuß und feiner Spitze.
      int thorns = int(pose.w);
      float t = 1e9;
      for (int i = 0; i < thorns; i++) {
        vec4 th = at(base + 4 + n * 3 + i);
        vec2 ab = th.zw - th.xy, o = p - th.xy;
        float h = clamp(dot(o, ab) / dot(ab, ab), 0.0, 1.0);
        vec2 side = vec2(-ab.y, ab.x) * (i % 2 == 0 ? 0.16 : -0.16) * h * (1.0 - h) * 4.0;
        t = min(t, length(o - ab * h - side) - 3.5 * pow(1.0 - h, 1.35));
      }
      d = smin(d, t, 2.6);
    }
    float deep = max(-d, 0.0);
    vec3 skin = mix(rim.rgb * vec3(0.13, 0.2, 0.24), rim.rgb * vec3(0.42, 0.47, 0.5), exp(-deep / 4.2));
    if (foe > 0.5) skin = mix(rim.rgb * vec3(0.27, 0.2, 0.34), rim.rgb * vec3(0.66, 0.5, 0.54), exp(-deep / 4.2));
    // Feuchte Schlieren und Bläschen unter der Haut.
    float s = noise(q * 0.085 + vec2(clock * 0.05, 7.0) + deep * 0.05) * 0.85 + noise(q * 0.2 - clock * 0.04) * 0.15;
    float under = smoothstep(1.5, 4.0, deep) * smoothstep(13.0, 6.0, deep);
    skin += rim.rgb * (0.2 * exp(-abs(s - 0.5) * 26.0) + 0.09 * exp(-abs(s - 0.36) * 30.0)) * under;
    skin *= 0.72 + 0.55 * s;
    vec2 grid = floor(p / 5.0);
    skin += rim.rgb * 0.4 * step(0.82, hash(grid)) * smoothstep(1.2, 0.0, distance(p, (grid + 0.3 + 0.4 * hash(grid + 4.0)) * 5.0)) * under;
    // Der Saum: innen weich, oben links heller.
    skin += rim.rgb * exp(-deep / 2.4) * (0.22 + 0.34 * lit) + (rim.rgb * 0.6 + 0.3) * exp(-deep * deep / 1.3) * (0.18 + 0.5 * lit);
    // Die Zelle darunter: dunkles Glas, dünne Wand, die nach beiden Seiten nachleuchtet.
    float ca = cos(-pose.x), sa = sin(-pose.x);
    vec2 r = p - cell.xy; r = abs(vec2(r.x * ca - r.y * sa, r.x * sa + r.y * ca));
    vec4 fill = at(base + 5 + who * 3), line = at(base + 6 + who * 3);
    float hex = max(r.x, dot(r, vec2(0.5, 0.8660254))) - 14.72 * line.w;
    float inside = smoothstep(0.7, -0.7, hex);
    vec3 glass = fill.rgb * (0.72 + 0.75 * exp(hex / 4.5)) * (1.0 + 0.22 * dot(p - cell.xy, SUN) / 15.0);
    glass *= 0.9 + 0.2 * noise(p * 0.2 + 3.0);
    skin = mix(skin, glass, inside * 0.94);
    float wall = exp(-abs(hex) / 0.85), halo = exp(-abs(hex) / 3.4);
    skin = mix(skin, line.rgb, clamp(wall * fill.a + halo * fill.a * 0.2, 0.0, 0.95));
    // Vom Herzen strahlen feine Gefäße aus.
    vec2 v = p - pose.yz;
    float far = length(v);
    float ray = noise(v / max(far, 0.01) * 4.2 + vec2(far * 0.035, 9.0));
    skin += mix(rim.rgb, vec3(1.0), 0.15) * smoothstep(0.62, 0.86, ray) * exp(-far / 11.0) * (0.45 + 0.75 * kind.z) * (1.0 - kind.w);
    skin = mix(skin, NIGHT, kind.w * 0.72);
    float solid = clamp(0.5 - d / max(px * 1.5, 0.9), 0.0, 1.0);
    float glow = (0.42 * exp(-max(d, 0.0) / 3.2) + 0.17 * exp(-max(d, 0.0) / 10.0)) * smoothstep(27.0, 14.0, d) * (1.0 - kind.w * 0.75) * (0.85 + 0.3 * kind.z) * mix(1.0, 0.72, foe);
    COLOR = vec4(mix(rim.rgb * mix(1.0, 0.85, foe), skin, solid), mix(glow, 0.97, solid) * tone.a);
  } else if (UV.y > 4.0) {
    // Ein Stein. In UV stecken Form (Abstand / Radius), Samen und Radius, in der Deckkraft die Art und das Aufleuchten.
    float seed = floor((UV.x + 4.0) / 8.0), R = floor((UV.y + 4.0) / 8.0);
    vec2 l = UV - vec2(seed, R) * 8.0;
    float kind = floor(tone.a * 4.0 + 0.01), flash = (tone.a * 4.0 - kind) * 1.25;
    seed *= 0.37;
    float a = atan(l.y, l.x), r = length(l);
    vec2 way = l / max(r, 0.001);
    float shape = 0.95 + 0.055 * sin(a * 2.0 + seed) + 0.04 * sin(a * 3.0 + seed * 1.7) + 0.022 * sin(a * 7.0 + seed * 2.9);
    float px = max(step_uv.x * R, 0.001);
    if (px > 4.0) px = 0.6;
    float n1 = noise(l * 1.9 + seed * 3.1), n2 = noise(l * 5.0 + seed * 1.3 + 20.0), lit = dot(way, SUN) * 0.5 + 0.5;
    if (kind > 1.5) {
      // Schlot: grober Kegel mit offenem Schlund, die Glut steht in Ring und Rissen.
      shape += (n2 - 0.5) * 0.16;
      float d = (r - shape) * R;
      float bump = noise(l * 6.0 + seed) - noise((l - SUN * 0.12) * 6.0 + seed);
      vec3 c = vec3(0.21, 0.16, 0.175) * (0.6 + 0.75 * lit * smoothstep(0.3, 1.0, r) + 1.7 * bump);
      c *= mix(1.0, 0.45, smoothstep(-5.0, 0.0, d));
      float heat = 0.75 + 0.25 * sin(TIME * 3.0 + seed) + flash * 0.6;
      float mouth = 0.40 + (n1 - 0.5) * 0.08;
      float crack = abs(noise(way * 2.3 + vec2(seed, r * 1.1)) - 0.5);
      float ember = smoothstep(0.05, 0.0, crack) * smoothstep(0.92, 0.5, r) * smoothstep(mouth - 0.02, mouth + 0.06, r) + smoothstep(0.09, 0.0, abs(r - mouth - 0.05));
      c = mix(c, vec3(0.012, 0.006, 0.01), smoothstep(mouth + 0.03, mouth - 0.05, r));
      c += vec3(1.0, 0.36, 0.08) * ember * heat * 0.85 + vec3(1.0, 0.7, 0.3) * pow(clamp(ember, 0.0, 1.0), 4.0) * heat * 0.4;
      c += vec3(0.5, 0.13, 0.03) * exp(-abs(r - mouth) * 7.0) * heat * 0.5;
      COLOR = vec4(c, clamp(0.5 - d / max(px * 1.5, 1.2), 0.0, 1.0));
    } else {
      float d = (r - shape - (n2 - 0.5) * 0.03) * R, t = max(-d + (n2 - 0.5) * 5.0, 0.0);
      vec3 c = tone.rgb * 0.17 + vec3(0.014, 0.018, 0.03);
      c *= 0.7 + 0.7 * n1;
      // Höhlungen: dunkle Mulden mit feinem hellem Rand, als läge Gewebe übereinander.
      float k = n1 * 0.62 + n2 * 0.2 + noise(l * 9.0 + seed) * 0.18, in_deep = smoothstep(0.06, 0.3, t / R);
      c *= 1.0 - 0.55 * smoothstep(0.47, 0.54, k) * in_deep;
      c += tone.rgb * 0.13 * exp(-abs(k - 0.47) * 55.0) * in_deep;
      c += tone.rgb * exp(-t / (R * 0.15 + 2.0)) * (0.22 + 0.32 * lit);
      c += (tone.rgb * 0.65 + 0.12) * exp(-t / 1.7) * (0.35 + 0.55 * lit);
      if (kind > 0.5) {
        // Brüchig: Durch die Risse scheint, was dahinter liegt.
        // Sieben Risse, die sich nach außen winden, überall gleich dünn.
        float beat = 0.7 + 0.3 * sin(TIME * 2.2), turn = 6.2831853 / 7.0;
        float bent = a + (noise(vec2(r * 4.0 + seed, 3.0 + 2.0 * sin(a * 2.0 + seed))) - 0.5) * 0.4 + (noise(vec2(r * 13.0, seed + floor(a * 1.114))) - 0.5) * 0.3 + seed;
        float crack = abs(fract(bent / turn) - 0.5) * turn * r * R;
        c = mix(c, NIGHT, 0.6 * smoothstep(4.0, 1.5, crack));
        c += (vec3(0.95, 0.76, 0.44) * smoothstep(1.6, 0.3, crack) * 0.75 + vec3(0.8, 0.5, 0.2) * 0.22 * exp(-crack / 5.0)) * beat * smoothstep(0.0, 0.1, 1.0 - r);
      }
      c = mix(c, vec3(1.0), flash * 0.35);
      float solid = clamp(0.5 - d / max(px * 1.5, 1.0), 0.0, 1.0);
      COLOR = vec4(mix(tone.rgb, c, solid), max(solid, 0.26 * exp(-max(d, 0.0) / 5.0) * smoothstep(1.5, 1.2, r)));
    }
  }
}";
    private static Shader _shader;
    public static Shader LivingShader => _shader ??= new Shader { Code = LivingCode };

    /// <summary>Haut und Zellen eines Körpers als eine Fläche. Zellen und Haut wachsen von selbst zusammen, auch während Teile rutschen.</summary>
    private static void Skin(Body b, Vector2 at, float scale, float clock, float dim)
    {
        int n = b.Parts.Count, thorns = 0, row = _flesh.Row();
        if (n == 0 || _flesh.Left < 4 + n * 3) return;
        var rim = b.Foe ? FoeRim : OwnRim;
        if (b.Slow > 0f) rim = rim.Lerp(new Color(0.55f, 0.85f, 1f), 0.6f);
        float beat = b.Alive ? Pump(b, 0f) : 0f;
        Vector2 min = new(1e6f, 1e6f), max = new(-1e6f, -1e6f);
        if (b.Foe) foreach (var c in b.Parts.Keys) foreach (var s in HeartOfTheSea.Body.Sides) if (!b.Parts.ContainsKey(c + s)) thorns += 2;
        thorns = Math.Min(thorns, _flesh.Left - 4 - n * 3);
        foreach (var p in b.Parts.Values) { var here = b.Shown(p); (min, max) = (min.Min(here), max.Max(here)); }
        (min, max) = (min - Vector2.One * 54f, max + Vector2.One * 54f);
        var heart = b.Alive ? b.Shown(b.Heart) : new Vector2(1e4f, 1e4f);
        _flesh.Put(min.X, min.Y, max.X, max.Y);
        _flesh.Put(n, b.Foe ? 1f : 0f, beat, dim);
        _flesh.Put(rim.R, rim.G, rim.B, clock);
        _flesh.Put(b.Angle, heart.X, heart.Y, thorns);
        float Swell(Part p) => Hide + (b.Foe ? 0.6f : 0f) + Mathf.Sin(clock * 1.5f + p.At.X * 1.3f + p.At.Y * 2.1f) * 0.6f + beat * 0.9f;
        foreach (var p in b.Parts.Values)
        {
            var here = b.Shown(p);
            var (fill, line, strong) = Glass(b, p, clock);
            _flesh.Put(here.X, here.Y, Swell(p), p.Glow);
            _flesh.Put(fill.R, fill.G, fill.B, strong);
            _flesh.Put(line.R, line.G, line.B, 1f + p.Snap * 0.4f);
        }
        if (thorns > 0)
            foreach (var p in b.Parts.Values)
            {
                var here = b.Shown(p);
                float r = Swell(p);
                for (int i = 0; i < 6; i++)
                {
                    if (b.Parts.ContainsKey(p.At + HeartOfTheSea.Body.Sides[i])) continue;
                    // Dornen nur nach außen: Den Gegner erkennt man auch ohne Farbe.
                    var d = b.Off(HeartOfTheSea.Body.Sides[i]).Normalized();
                    var side = d.Orthogonal();
                    for (int k = -1; k < 2 && thorns > 0; k += 2, thorns--)
                    {
                        float seed = Mathf.PosMod((p.At.X * 7 + p.At.Y * 13 + i * 5 + k) * 0.37f, 1f), sway = Mathf.Sin(clock * 1.3f + seed * 20f) * 0.8f;
                        var foot = here + d * (r - 1.5f) + side * (k * 5.6f + seed * 3f - 1.5f);
                        var tip = here + d * (r + 4.8f + seed * 5f) + side * (k * (6.4f + seed * 3f) + seed * 4f - 2f + sway);
                        _flesh.Put(foot.X, foot.Y, tip.X, tip.Y);
                    }
                }
            }
        Vector2 a = at + min * scale, z = at + max * scale;
        float top = -2f * (row + 1) - 0.5f;
        int q = Room(4, 6);
        Put(a, Colors.White, new(0f, top));
        Put(new(z.X, a.Y), Colors.White, new(1f, top));
        Put(z, Colors.White, new(1f, top + 1f));
        Put(new(a.X, z.Y), Colors.White, new(0f, top + 1f));
        Quad(q, q + 1, q + 2, q + 3);
    }

    /// <summary>Farbe einer Zelle: dunkles Glas, durch das ihr Organ scheint, und eine dünne Wand.</summary>
    private static (Color fill, Color line, float strong) Glass(Body b, Part p, float clock)
    {
        var color = p.Kind == Kind.Heart ? b.Foe ? FoeRim : OwnRim : Parts.Of(p.Kind).Color;
        float left = p.MaxHp > 0f ? p.Hp / p.MaxHp : 1f;
        var fill = (b.Foe ? new Color(0.115f, 0.022f, 0.045f) : new Color(0.018f, 0.075f, 0.092f)).Lerp(color, 0.075f + p.Glow * 0.09f);
        if (left < 1f) fill = fill.Lerp(Night, (1f - left) * 0.6f);
        if (b.Slow > 0f) fill = fill.Lerp(new Color(0.4f, 0.8f, 1f), 0.2f);
        if (p.Burn > 0f) fill = fill.Lerp(new Color(1f, 0.4f, 0.1f), 0.28f + 0.1f * Mathf.Sin(clock * 20f + p.At.X * 3f));
        if (p.Flash > 0f) fill = fill.Lerp(Colors.White, p.Flash * 0.45f);
        if (Recipes.Fused(p.Kind)) return (fill, Gold, 0.72f + p.Glow * 0.15f);
        var line = b.Foe ? new Color(0.86f, 0.36f, 0.42f).Lerp(color, 0.15f) : OwnRim.Lerp(color, 0.35f);
        return (fill, line, 0.46f + p.Glow * 0.28f);
    }

    /// <summary>Ein Stein: 0 Fels, 1 brüchiger Fels, 2 Schlot. Das Aussehen steckt im Shader.</summary>
    public static void Stone(CanvasItem on, Vector2 at, float r, int seed, Color tint, int kind, float flash = 0f)
    {
        var middle = new Vector2(seed & 255, Mathf.Round(r)) * 8f;
        var c = new Color(tint, kind * 0.25f + Math.Clamp(flash, 0f, 1f) * 0.19f);
        float far = r * 1.5f;
        int i = Room(4, 6);
        Put(at + new Vector2(-far, -far), c, middle + new Vector2(-1.5f, -1.5f));
        Put(at + new Vector2(far, -far), c, middle + new Vector2(1.5f, -1.5f));
        Put(at + new Vector2(far, far), c, middle + new Vector2(1.5f, 1.5f));
        Put(at + new Vector2(-far, far), c, middle + new Vector2(-1.5f, 1.5f));
        Quad(i, i + 1, i + 2, i + 3);
    }

    /// <summary>Eine Kugel mit weichem Rand.</summary>
    public static void Dot(CanvasItem on, Vector2 at, float r, Color c) => Stamp(_dot, at, r * 1.25f, c);

    /// <summary>Eine Luftblase: heller Saum, oben links ein Glanz.</summary>
    public static void Bubble(CanvasItem on, Vector2 at, float r, Color c) => Stamp(_bubble, at, r * 1.25f, c);

    /// <summary>Eine freie Zelle, zum Beispiel Beute: dunkles Glas mit weich leuchtender Wand.</summary>
    private static void Tile(CanvasItem on, Vector2 at, float r, Color fill, Color line)
    {
        Stamp(_hexFill, at, r / 0.7f, fill);
        Stamp(_hexLine, at, r / 0.7f, line);
    }

    private static readonly Dictionary<int, Vector2[]> Circles = new();

    /// <summary>Ein Kreis aus Licht: heller Kern, der nach innen und außen ausläuft.</summary>
    public static void Halo(CanvasItem on, Vector2 at, float r, Color c, float width)
    {
        if (r <= 0.5f || c.A <= 0.004f) return;
        int n = r < 14f ? 16 : r < 60f ? 36 : 64;
        if (!Circles.TryGetValue(n, out var circle)) Circles[n] = circle = Enumerable.Range(0, n).Select(i => Vector2.FromAngle(i * Mathf.Tau / n)).ToArray();
        float soft = width * 0.9f + 2.4f, r0 = Math.Max(0f, r - soft), r1 = Math.Max(0f, r - width * 0.55f), r3 = r + width * 0.55f, r4 = r + soft;
        Color none = new(c, 0f), some = new(c, c.A * 0.42f);
        int i0 = Room(n * 5, n * 24);
        for (int i = 0; i < n; i++)
        {
            var d = circle[i];
            Put(at + d * r0, none, White);
            Put(at + d * r1, some, White);
            Put(at + d * r, c, White);
            Put(at + d * r3, some, White);
            Put(at + d * r4, none, White);
            int a = i0 + i * 5, z = i0 + (i + 1) % n * 5;
            for (int k = 0; k < 4; k++) Quad(a + k, z + k, z + k + 1, a + k + 1);
        }
    }

    /// <summary>Ein Strahl aus Licht: heller, dünner Kern in einem weichen Schein.</summary>
    public static void Beam(CanvasItem on, ReadOnlySpan<Vector2> line, Color c, float width, float shine = 0.35f)
    {
        int n = line.Length;
        if (n < 2) return;
        float half = width * 1.5f + 3.5f, middle = (_soft.Low.X + _soft.High.X) / 2f;
        var pale = new Color(c, c.A * shine);
        int i0 = Room(n * 2, (n - 1) * 6);
        var before = Way(line[0], line[1]);
        for (int i = 0; i < n; i++)
        {
            // An Knicken teilen sich beide Stücke dieselbe Kante, damit der Schein keine Kerben bekommt.
            var after = i < n - 1 ? Way(line[i], line[i + 1]) : before;
            var way = (before + after).Normalized();
            var side = way.Orthogonal() * half / Math.Max(0.5f, Math.Abs(way.Dot(before)));
            // Die Mitte des weichen Flecks, in die Länge gezogen
            Put(line[i] - side, pale, new(middle, _soft.Low.Y));
            Put(line[i] + side, pale, new(middle, _soft.High.Y));
            before = after;
            int k = i0 + i * 2;
            if (i < n - 1) Quad(k, k + 1, k + 3, k + 2);
        }
        Path(on, line, c, width * 0.7f);
    }

    /// <summary>Ein Schweif, der nach hinten dünner und durchsichtig wird.</summary>
    public static void Tail(CanvasItem on, Vector2 head, Vector2 end, float width, Color c)
    {
        var side = Way(head, end).Orthogonal() * width;
        var none = new Color(c, 0f);
        int i = Room(4, 6);
        Put(head, c, White);
        Put(head + side, none, White);
        Put(end, none, White);
        Put(head - side, none, White);
        Quad(i, i + 1, i + 2, i + 3);
    }

    /// <summary>Eine Herzkammer mit Wölbung, Glanz und warmem Rand.</summary>
    private static Color Chamber(Vector2 p, bool foe, int side)
    {
        var q = (p * 16f - new Vector2(side * 4.5f, -0.6f)).Rotated(-side * 0.6f);
        float y = q.Y / (q.Y > 0f ? 10.2f : 6.4f), x = q.X / (5.3f * (1f - 0.42f * Math.Clamp(y, 0f, 1f))), v = Mathf.Sqrt(x * x + y * y);
        if (v > 1.25f) return new Color(0, 0, 0, 0);
        float high = Mathf.Sqrt(Math.Max(0f, 1f - v * v));
        var up = new Vector3(new Vector2(x, y).Rotated(side * 0.6f).X, new Vector2(x, y).Rotated(side * 0.6f).Y, high).Normalized();
        float lit = Math.Max(0f, up.Dot(new Vector3(-0.45f, -0.62f, 0.64f).Normalized())), shine = Mathf.Pow(lit, 22f);
        var flesh = foe ? new Color(0.9f, 0.13f, 0.22f) : new Color(1f, 0.58f, 0.38f);
        // Zur Naht in der Mitte hin wird es dunkel, am äußeren Rand scheint Licht durch.
        float seam = Mathf.SmoothStep(0.2f, 3.2f, p.X * 16f * side + 0.6f), through = Mathf.SmoothStep(0.62f, 0.95f, v) * 0.22f;
        var c = flesh * (0.5f + 0.62f * lit) * (0.5f + 0.5f * seam);
        c = c.Lerp(flesh.Lightened(0.35f), through * seam).Lerp(new Color(1f, 0.95f, 0.88f), shine * 0.62f);
        return new Color(c, Mathf.SmoothStep(1.06f, 0.93f, v));
    }
}
