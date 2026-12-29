using System;
using Godot;

namespace HeartOfTheSea;

/// <summary>
/// Der Pinsel: sammelt alles, was eine Ebene zeichnet, in einem einzigen großen Netz aus Dreiecken.
/// Früher war jede weiche Linie ein eigener Auftrag an die Grafikkarte, das waren Tausende je Bild und der Grund für Ruckler.
/// Fertige weiche Formen liegen dafür zusammen in einem Bild, Steine und Körper erkennt der Shader am Bereich ihrer UV-Werte.
/// Jede Ebene ruft am Anfang <see cref="Begin"/> und am Ende <see cref="End"/>, sonst fehlt der letzte Rest.
/// </summary>
public static partial class Paint
{
    private static Vector2[] _points = new Vector2[16384], _spots = new Vector2[16384];
    private static Color[] _colors = new Color[16384];
    private static int[] _index = new int[49152];
    private static int _np, _ni;
    private static CanvasItem _on;
    private static Flesh _flesh;

    /// <summary>Ab hier zeichnet diese Ebene. Körper brauchen dazu ihren Speicher.</summary>
    public static void Begin(CanvasItem on, Flesh flesh = null)
    {
        // Erst die Bilder, sonst weiß niemand, wo sie liegen.
        _sheet ??= Bake();
        (_on, _flesh, _np, _ni) = (on, flesh, 0, 0);
        flesh?.Clear();
    }

    /// <summary>Schickt das Gesammelte ab. Nötig vor allem, was Godot selbst zeichnet, also vor Schrift.</summary>
    public static void Flush()
    {
        if (_ni > 0) RenderingServer.CanvasItemAddTriangleArray(_on.GetCanvasItem(), new ReadOnlySpan<int>(_index, 0, _ni), new ReadOnlySpan<Vector2>(_points, 0, _np), new ReadOnlySpan<Color>(_colors, 0, _np), new ReadOnlySpan<Vector2>(_spots, 0, _np), ReadOnlySpan<int>.Empty, ReadOnlySpan<float>.Empty, Sheet.GetRid(), -1);
        (_np, _ni) = (0, 0);
    }

    /// <summary>Schluss für dieses Bild. Die Zellen der Körper gehen nur einmal hinaus, denn gemalt wird erst, wenn alle Ebenen fertig sind.</summary>
    public static void End()
    {
        Flush();
        _flesh?.Send();
        _flesh = null;
    }

    /// <summary>Platz für so viele Ecken und Dreieckspunkte. Liefert die Nummer der ersten Ecke.</summary>
    private static int Room(int points, int index)
    {
        if (_np + points > _points.Length)
        {
            int n = Math.Max(_points.Length * 2, _np + points);
            Array.Resize(ref _points, n);
            Array.Resize(ref _spots, n);
            Array.Resize(ref _colors, n);
        }
        if (_ni + index > _index.Length) Array.Resize(ref _index, Math.Max(_index.Length * 2, _ni + index));
        return _np;
    }

    private static void Put(Vector2 p, Color c, Vector2 spot)
    {
        _points[_np] = p;
        _colors[_np] = c;
        _spots[_np++] = spot;
    }

    /// <summary>Eine Ecke für eigene Netze, zusammen mit <see cref="Face"/>.</summary>
    public static int Corner(Vector2 p, Color c)
    {
        int i = Room(1, 0);
        Put(p, c, White);
        return i;
    }

    public static void Face(int a, int b, int c)
    {
        Room(0, 3);
        (_index[_ni], _index[_ni + 1], _index[_ni + 2]) = (a, b, c);
        _ni += 3;
    }

    private static void Quad(int a, int b, int c, int d)
    {
        var to = _index.AsSpan(_ni, 6);
        (to[0], to[1], to[2], to[3], to[4], to[5]) = (a, b, c, a, c, d);
        _ni += 6;
    }

    /// <summary>Ein Bild aus der Sammlung, <paramref name="half"/> ist die halbe Kantenlänge.</summary>
    private static void Stamp(Patch p, Vector2 at, float half, Color c)
    {
        int i = Room(4, 6);
        Put(new(at.X - half, at.Y - half), c, p.Low);
        Put(new(at.X + half, at.Y - half), c, new(p.High.X, p.Low.Y));
        Put(new(at.X + half, at.Y + half), c, p.High);
        Put(new(at.X - half, at.Y + half), c, new(p.Low.X, p.High.Y));
        Quad(i, i + 1, i + 2, i + 3);
    }

    // ---- Linien und Flächen ------------------------------------------------------------------

    /// <summary>So weit läuft der Rand jeder Linie aus, wie bei Godot selbst.</summary>
    private const float Feather = 1.25f;

    /// <summary>Der weiche Rand macht Linien breiter. Das gleicht der Kern aus, mit derselben Rechnung wie Godot.</summary>
    private static float Core(float w) => w <= Feather * 2f ? w * 0.5f : w <= Feather * 4f ? Mathf.Remap(w, Feather * 2f, Feather * 4f, w * 0.5f, w - Feather * 0.5f) : w - Feather * 0.5f;

    public static void Line(CanvasItem on, Vector2 a, Vector2 b, Color c, float width) => Path(on, [a, b], c, width);

    /// <summary>Ein Linienzug mit weichem Rand.</summary>
    public static void Path(CanvasItem on, ReadOnlySpan<Vector2> line, Color c, float width, bool closed = false)
    {
        int n = line.Length;
        if (n < 2 || c.A <= 0.002f) return;
        float core = Core(width), half = core * 0.5f, soft = core < 1f ? Feather * core : Feather;
        var none = new Color(c, 0f);
        // Haarfeine Linien haben keinen sichtbaren Kern, da genügt eine Kante in der Mitte.
        bool fine = core < 0.7f;
        int wide = fine ? 3 : 4, rows = closed ? n : n + 2, i0 = Room(rows * wide, rows * (wide - 1) * 6);
        void Row(Vector2 at, Vector2 side, Color mid)
        {
            if (fine)
            {
                Put(at + side * (core + soft), none, White);
                Put(at, mid, White);
                Put(at - side * (core + soft), none, White);
                return;
            }
            Put(at + side * (half + soft), none, White);
            Put(at + side * half, mid, White);
            Put(at - side * half, mid, White);
            Put(at - side * (half + soft), none, White);
        }
        var before = closed ? Way(line[n - 1], line[0]) : Vector2.Zero;
        for (int i = 0; i < n; i++)
        {
            var after = i < n - 1 ? Way(line[i], line[i + 1]) : closed ? Way(line[i], line[0]) : before;
            // Doppelte Punkte haben keine Richtung, dann gilt die vorige.
            if (after == Vector2.Zero) after = before;
            if (before == Vector2.Zero) before = after;
            var mean = before + after;
            float len = mean.Length();
            // An Knicken länger, damit die Breite stimmt, aber höchstens dreimal so lang.
            var side = len < 0.01f ? after.Orthogonal() : mean.Orthogonal() / len * Math.Min(3f, 2f / len);
            if (!closed && i == 0) Row(line[0] - after * soft, side, none);
            Row(line[i], side, c);
            if (!closed && i == n - 1) Row(line[i] + after * soft, side, none);
            before = after;
        }
        for (int r = 0; r < (closed ? rows : rows - 1); r++)
        {
            int a = i0 + r * wide, b = i0 + (r + 1) % rows * wide;
            for (int k = 0; k < wide - 1; k++) Quad(a + k, b + k, b + k + 1, a + k + 1);
        }
    }

    private static Vector2 Way(Vector2 a, Vector2 b)
    {
        float x = b.X - a.X, y = b.Y - a.Y, l = x * x + y * y;
        if (l < 1e-12f) return Vector2.Zero;
        l = 1f / MathF.Sqrt(l);
        return new Vector2(x * l, y * l);
    }

    public static void Arc(CanvasItem on, Vector2 at, float r, float from, float to, int points, Color c, float width)
    {
        Span<Vector2> line = stackalloc Vector2[points];
        for (int i = 0; i < points; i++) line[i] = at + Vector2.FromAngle(from + (to - from) * i / (points - 1)) * r;
        Path(on, line, c, width);
    }

    /// <summary>Eine Fläche. Vom ersten Punkt aus muss man alle anderen sehen.</summary>
    public static void Fill(CanvasItem on, ReadOnlySpan<Vector2> points, Color c)
    {
        int n = points.Length, i0 = Room(n, (n - 2) * 3);
        foreach (var p in points) Put(p, c, White);
        for (int i = 1; i < n - 1; i++) Face(i0, i0 + i, i0 + i + 1);
    }

    /// <summary>Eine Fläche mit glattem Rand. Gefüllte Vielecke haben sonst Treppchen.</summary>
    private static void Shape(CanvasItem on, ReadOnlySpan<Vector2> points, Color c)
    {
        Fill(on, points, c);
        Path(on, points, c, 0.9f, true);
    }

    public static void Rect(CanvasItem on, Rect2 box, Color c) => Fill(on, [box.Position, new(box.End.X, box.Position.Y), box.End, new(box.Position.X, box.End.Y)], c);

    private const int Bend = 6;
    private static readonly Vector2[] Round = MakeRound();
    private static Vector2[] MakeRound()
    {
        var r = new Vector2[(Bend + 1) * 4];
        for (int i = 0; i < r.Length; i++) r[i] = Vector2.FromAngle(Mathf.Pi + (i / (Bend + 1) + i % (Bend + 1) / (float)Bend) * Mathf.Pi / 2f);
        return r;
    }

    /// <summary>Eine Fläche oder ein Rahmen mit runden Ecken. Bei Breite 0 ist sie gefüllt.</summary>
    public static void Box(CanvasItem on, Rect2 box, Color c, float width = 0f)
    {
        if (box.Size.X < 0.5f || box.Size.Y < 0.5f) return;
        float r = Math.Min(11f, Math.Min(box.Size.X, box.Size.Y) / 2f), soft = 0.35f;
        var none = new Color(c, 0f);
        int n = Round.Length, rings = width > 0f ? 4 : 2, i0 = Room(n * rings, n * 6 * rings);
        for (int i = 0; i < n; i++)
        {
            int side = i / (Bend + 1);
            var middle = new Vector2(side is 0 or 3 ? box.Position.X + r : box.End.X - r, side < 2 ? box.Position.Y + r : box.End.Y - r);
            Put(middle + Round[i] * (r + soft), none, White);
            Put(middle + Round[i] * Math.Max(0f, r - soft), c, White);
            if (width <= 0f) continue;
            // Innen kann der Rahmen breiter sein als die Rundung, dann wird die Ecke eckig.
            var inner = middle + Round[i] * Math.Max(0f, r - width);
            Put(inner + Round[i] * soft, c, White);
            Put(inner - Round[i] * soft, none, White);
        }
        for (int i = 0; i < n; i++)
            for (int k = 0; k < rings - 1; k++)
            {
                int a = i0 + i * rings + k, b = i0 + (i + 1) % n * rings + k;
                Quad(a, b, b + 1, a + 1);
            }
        if (width <= 0f) for (int i = 1; i < n - 1; i++) Face(i0 + 1, i0 + i * 2 + 1, i0 + i * 2 + 3);
    }

    // ---- Die Bildersammlung ------------------------------------------------------------------

    private readonly record struct Patch(Vector2 Low, Vector2 High);

    private const int SheetWide = 660, SheetHigh = 262;
    private static ImageTexture _sheet;
    private static readonly byte[] Pixels = new byte[SheetWide * SheetHigh * 4];
    private static Patch _hexFill, _hexLine, _disc, _soft, _dot, _bubble;
    private static readonly Patch[] Chambers = new Patch[4];
    /// <summary>Ein weißer Fleck: für alles ohne Bild.</summary>
    private static readonly Vector2 White = new((428f + 4f) / SheetWide, (132f + 4f) / SheetHigh);

    /// <summary>Alle weichen Formen in einem Bild. Entsteht beim Start, damit es nicht mitten im Spiel hakt.</summary>
    public static ImageTexture Sheet => _sheet ??= Bake();

    private static ImageTexture Bake()
    {
        Patch At(int x, int y, int n, Func<Vector2, Color> look)
        {
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var c = look(new Vector2(i + 0.5f, j + 0.5f) / n * 2f - Vector2.One);
                    int k = ((y + j) * SheetWide + x + i) * 4;
                    static byte Level(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
                    (Pixels[k], Pixels[k + 1], Pixels[k + 2], Pixels[k + 3]) = (Level(c.R), Level(c.G), Level(c.B), Level(c.A));
                }
            return new Patch(new Vector2(x / (float)SheetWide, y / (float)SheetHigh), new Vector2((x + n) / (float)SheetWide, (y + n) / (float)SheetHigh));
        }
        static Color Pale(float a) => new(1f, 1f, 1f, a);
        // Zwischen den Bildern ist es weiß und durchsichtig, so bekommt kein Rand einen dunklen Saum.
        for (int i = 0; i < Pixels.Length; i++) Pixels[i] = (byte)(i % 4 == 3 ? 0 : 255);
        for (int i = 0; i < 4; i++) { bool foe = i > 1; int side = i % 2 == 0 ? -1 : 1; Chambers[i] = At(2 + i * 130, 2, 128, p => Chamber(p, foe, side)); }
        // Der Radius füllt sieben Zehntel des Bildes, der Rest ist Platz für das Leuchten.
        static float Hexed(Vector2 p) { p = p.Abs(); return Math.Max(p.X, p.X * 0.5f + p.Y * 0.8660254f) - 0.7f * 0.8660254f; }
        _hexFill = At(522, 2, 128, p => { float d = Hexed(p), v = Math.Min(1f, 0.62f + 0.5f * Mathf.Exp(d / 0.16f) + 0.12f * p.Dot(Light)); return new Color(v, v, v, Mathf.SmoothStep(0.02f, -0.02f, d)); });
        _hexLine = At(2, 132, 128, p => { float d = Math.Abs(Hexed(p)); return Pale(Math.Min(1f, 0.85f * Mathf.Exp(-d * d / 0.0011f) + 0.3f * Mathf.Exp(-d / 0.075f) * Mathf.SmoothStep(0.36f, 0.2f, d))); });
        _disc = At(132, 132, 96, p => Pale(47.5f - p.Length() * 48f));
        _soft = At(230, 132, 64, p => { float l = p.Length(); return Pale(l < 0.35f ? 1f - l / 0.35f * 0.55f : 0.45f * (1f - (l - 0.35f) / 0.65f)); });
        _dot = At(296, 132, 64, p => Pale(Mathf.SmoothStep(1f, 0.5f, p.Length())));
        _bubble = At(362, 132, 64, p =>
        {
            float l = p.Length() * 1.25f, rim = Mathf.Exp(-Mathf.Pow((l - 0.92f) / 0.1f, 2f)), shine = Mathf.Exp(-(p - new Vector2(-0.32f, -0.36f)).LengthSquared() / 0.02f);
            return Pale(Math.Clamp(rim * (0.7f + 0.3f * p.Normalized().Dot(Light)) + shine * 0.7f + (l < 0.92f ? 0.1f + 0.12f * l * l : 0f), 0f, 1f) * Mathf.SmoothStep(1.25f, 1.05f, l));
        });
        At(428, 132, 8, _ => Colors.White);
        return ImageTexture.CreateFromImage(Image.CreateFromData(SheetWide, SheetHigh, false, Image.Format.Rgba8, Pixels));
    }
}

/// <summary>
/// Zellen und Dornen aller Körper einer Ebene in einem einzigen Zahlenbild, dazu das Material, das daraus Haut macht.
/// Jeder Körper beginnt in einer neuen Zeile, seine Fläche trägt deren Nummer in der UV-Höhe.
/// </summary>
public sealed class Flesh
{
    public const int Wide = 256, High = 48;
    public readonly ShaderMaterial Material = new() { Shader = Paint.LivingShader };
    private readonly float[] _data = new float[Wide * High * 4];
    private readonly byte[] _bytes = new byte[Wide * High * 16];
    private Image _image;
    private ImageTexture _texture;
    // Meist reichen wenige Zeilen. Das Bild wächst erst, wenn viele Körper zu sehen sind.
    private int _at, _high = 8;
    private bool _new;

    public void Clear() => _at = 0;
    /// <summary>Wie viele Einträge noch hineinpassen.</summary>
    public int Left => Wide * High - _at;
    public void Put(float x, float y, float z, float w)
    {
        int i = _at++ * 4;
        (_data[i], _data[i + 1], _data[i + 2], _data[i + 3]) = (x, y, z, w);
    }
    /// <summary>Beginnt einen Körper und liefert seine Zeile.</summary>
    public int Row()
    {
        _at = (_at + Wide - 1) / Wide * Wide;
        _new = true;
        return _at / Wide;
    }

    public void Send()
    {
        if (!_new) return;
        _new = false;
        Buffer.BlockCopy(_data, 0, _bytes, 0, Math.Min(_bytes.Length, _at * 16));
        int high = _high;
        while (high * Wide < _at) high = Math.Min(High, high * 2);
        var data = new ReadOnlySpan<byte>(_bytes, 0, Wide * high * 16);
        if (_texture == null || high != _high)
        {
            _high = high;
            _image = Image.CreateFromData(Wide, high, false, Image.Format.Rgbaf, data);
            Material.SetShaderParameter("flesh", _texture = ImageTexture.CreateFromImage(_image));
            return;
        }
        _image.SetData(Wide, high, false, Image.Format.Rgbaf, data);
        _texture.Update(_image);
    }
}
