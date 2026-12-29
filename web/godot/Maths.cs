using System;

namespace Godot;

/// <summary>Rechnen wie in Godot, damit das Spiel im Browser genauso verläuft.</summary>
public static class Mathf
{
    public const float Pi = MathF.PI, Tau = MathF.Tau, Epsilon = 1e-06f;
    public static float Sin(float x) => MathF.Sin(x);
    public static float Cos(float x) => MathF.Cos(x);
    public static float Exp(float x) => MathF.Exp(x);
    public static float Log(float x) => MathF.Log(x);
    public static float Sqrt(float x) => MathF.Sqrt(x);
    public static float Pow(float x, float y) => MathF.Pow(x, y);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Round(float x) => MathF.Round(x);
    public static float Floor(float x) => MathF.Floor(x);
    public static float Ceil(float x) => MathF.Ceiling(x);
    public static int RoundToInt(float x) => (int)MathF.Round(x);
    public static int FloorToInt(float x) => (int)MathF.Floor(x);
    public static int CeilToInt(float x) => (int)MathF.Ceiling(x);
    public static float Abs(float x) => Math.Abs(x);
    public static int Abs(int x) => Math.Abs(x);
    public static float Max(float a, float b) => Math.Max(a, b);
    public static int Max(int a, int b) => Math.Max(a, b);
    public static float Min(float a, float b) => Math.Min(a, b);
    public static int Min(int a, int b) => Math.Min(a, b);
    public static float Clamp(float x, float low, float high) => Math.Clamp(x, low, high);
    public static int Clamp(int x, int low, int high) => Math.Clamp(x, low, high);
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float Remap(float x, float a, float b, float c, float d) => Lerp(c, d, (x - a) / (b - a));
    public static float DegToRad(float x) => x * (Pi / 180f);
    public static float RadToDeg(float x) => x * (180f / Pi);
    public static bool IsEqualApprox(float a, float b) => a == b || Math.Abs(a - b) < Math.Max(Epsilon * Math.Abs(a), Epsilon);
    public static float SmoothStep(float from, float to, float x)
    {
        if (IsEqualApprox(from, to)) return from;
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
    public static float MoveToward(float from, float to, float by) => Math.Abs(to - from) <= by ? to : from + Math.Sign(to - from) * by;
    public static float PosMod(float a, float b) { float c = a % b; return c < 0f && b > 0f || c > 0f && b < 0f ? c + b : c; }
    public static int PosMod(int a, int b) { int c = a % b; return c < 0 && b > 0 || c > 0 && b < 0 ? c + b : c; }
    public static float Wrap(float x, float low, float high) { float r = high - low; return r == 0f ? low : low + ((x - low) % r + r) % r; }
    public static int Wrap(int x, int low, int high) { int r = high - low; return r == 0 ? low : low + ((x - low) % r + r) % r; }
    public static float AngleDifference(float from, float to) { float d = (to - from) % Tau; return 2f * d % Tau - d; }
    public static float LerpAngle(float from, float to, float t) => from + AngleDifference(from, to) * t;
}

public struct Vector2 : IEquatable<Vector2>
{
    public float X, Y;
    public Vector2(float x, float y) { X = x; Y = y; }
    public static Vector2 Zero => default;
    public static Vector2 One => new(1f, 1f);
    public static Vector2 Up => new(0f, -1f);
    public static Vector2 Down => new(0f, 1f);
    public static Vector2 Left => new(-1f, 0f);
    public static Vector2 Right => new(1f, 0f);
    public static Vector2 FromAngle(float a) => new(MathF.Cos(a), MathF.Sin(a));
    public readonly bool IsFinite() => float.IsFinite(X) && float.IsFinite(Y);
    public readonly float Length() => MathF.Sqrt(X * X + Y * Y);
    public readonly float LengthSquared() => X * X + Y * Y;
    public readonly float DistanceTo(Vector2 to) => MathF.Sqrt((X - to.X) * (X - to.X) + (Y - to.Y) * (Y - to.Y));
    public readonly float DistanceSquaredTo(Vector2 to) => (X - to.X) * (X - to.X) + (Y - to.Y) * (Y - to.Y);
    public readonly Vector2 Normalized() { float l = X * X + Y * Y; if (l == 0f) return default; l = MathF.Sqrt(l); return new(X / l, Y / l); }
    public readonly float Dot(Vector2 v) => X * v.X + Y * v.Y;
    public readonly float Cross(Vector2 v) => X * v.Y - Y * v.X;
    public readonly float Angle() => MathF.Atan2(Y, X);
    public readonly float AngleTo(Vector2 v) => MathF.Atan2(Cross(v), Dot(v));
    public readonly float AngleToPoint(Vector2 v) => MathF.Atan2(v.Y - Y, v.X - X);
    public readonly Vector2 DirectionTo(Vector2 v) => new Vector2(v.X - X, v.Y - Y).Normalized();
    public readonly Vector2 Orthogonal() => new(Y, -X);
    public readonly Vector2 Rotated(float a) { float s = MathF.Sin(a), c = MathF.Cos(a); return new(X * c - Y * s, X * s + Y * c); }
    public readonly Vector2 Lerp(Vector2 to, float t) => new(X + (to.X - X) * t, Y + (to.Y - Y) * t);
    public readonly Vector2 LimitLength(float length = 1f)
    {
        float l = Length();
        if (l <= 0f || length >= l) return this;
        return new(X / l * length, Y / l * length);
    }
    public readonly Vector2 MoveToward(Vector2 to, float by) { var d = to - this; float l = d.Length(); return l <= by || l < Mathf.Epsilon ? to : this + d / l * by; }
    public readonly Vector2 Slide(Vector2 n) => this - n * Dot(n);
    public readonly Vector2 Reflect(Vector2 n) => 2f * Dot(n) * n - this;
    public readonly Vector2 Bounce(Vector2 n) => -Reflect(n);
    public readonly Vector2 Abs() => new(Math.Abs(X), Math.Abs(Y));
    public readonly Vector2 Min(Vector2 v) => new(Math.Min(X, v.X), Math.Min(Y, v.Y));
    public readonly Vector2 Max(Vector2 v) => new(Math.Max(X, v.X), Math.Max(Y, v.Y));
    public readonly Vector2 Clamp(Vector2 low, Vector2 high) => new(Math.Clamp(X, low.X, high.X), Math.Clamp(Y, low.Y, high.Y));
    public readonly Vector2 Round() => new(MathF.Round(X), MathF.Round(Y));
    public readonly Vector2 Floor() => new(MathF.Floor(X), MathF.Floor(Y));
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector2 operator -(Vector2 a) => new(-a.X, -a.Y);
    public static Vector2 operator *(Vector2 a, float s) => new(a.X * s, a.Y * s);
    public static Vector2 operator *(float s, Vector2 a) => new(a.X * s, a.Y * s);
    public static Vector2 operator *(Vector2 a, Vector2 b) => new(a.X * b.X, a.Y * b.Y);
    public static Vector2 operator /(Vector2 a, float s) => new(a.X / s, a.Y / s);
    public static Vector2 operator /(Vector2 a, Vector2 b) => new(a.X / b.X, a.Y / b.Y);
    public static bool operator ==(Vector2 a, Vector2 b) => a.X == b.X && a.Y == b.Y;
    public static bool operator !=(Vector2 a, Vector2 b) => a.X != b.X || a.Y != b.Y;
    public readonly bool Equals(Vector2 v) => X == v.X && Y == v.Y;
    public override readonly bool Equals(object o) => o is Vector2 v && Equals(v);
    public override readonly int GetHashCode() => HashCode.Combine(X, Y);
    public override readonly string ToString() => $"({X}, {Y})";
}

public struct Vector2I : IEquatable<Vector2I>
{
    public int X, Y;
    public Vector2I(int x, int y) { X = x; Y = y; }
    public static Vector2I Zero => default;
    public static Vector2I One => new(1, 1);
    public static Vector2I operator +(Vector2I a, Vector2I b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector2I operator -(Vector2I a, Vector2I b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector2I operator -(Vector2I a) => new(-a.X, -a.Y);
    public static Vector2I operator *(Vector2I a, int s) => new(a.X * s, a.Y * s);
    public static bool operator ==(Vector2I a, Vector2I b) => a.X == b.X && a.Y == b.Y;
    public static bool operator !=(Vector2I a, Vector2I b) => a.X != b.X || a.Y != b.Y;
    public static implicit operator Vector2(Vector2I v) => new(v.X, v.Y);
    public readonly bool Equals(Vector2I v) => X == v.X && Y == v.Y;
    public override readonly bool Equals(object o) => o is Vector2I v && Equals(v);
    public override readonly int GetHashCode() => X * 73856093 ^ Y * 19349663;
    public override readonly string ToString() => $"({X}, {Y})";
}

public struct Vector3
{
    public float X, Y, Z;
    public Vector3(float x, float y, float z) { X = x; Y = y; Z = z; }
    public readonly float Dot(Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;
    public readonly Vector3 Normalized() { float l = MathF.Sqrt(Dot(this)); return l == 0f ? default : new(X / l, Y / l, Z / l); }
}

public struct Vector4
{
    public float X, Y, Z, W;
    public Vector4(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
}

public struct Rect2
{
    public Vector2 Position, Size;
    public Rect2(float x, float y, float w, float h) { Position = new(x, y); Size = new(w, h); }
    public Rect2(Vector2 at, Vector2 size) { Position = at; Size = size; }
    public readonly Vector2 End => Position + Size;
    public readonly Vector2 GetCenter() => Position + Size * 0.5f;
    public readonly bool HasPoint(Vector2 p) => p.X >= Position.X && p.Y >= Position.Y && p.X < Position.X + Size.X && p.Y < Position.Y + Size.Y;
    public readonly Rect2 Grow(float by) => new(Position.X - by, Position.Y - by, Size.X + by * 2f, Size.Y + by * 2f);
}

public struct Color : IEquatable<Color>
{
    public float R, G, B, A;
    public Color(float r, float g, float b, float a = 1f) { R = r; G = g; B = b; A = a; }
    public Color(Color c, float a = 1f) { R = c.R; G = c.G; B = c.B; A = a; }
    public readonly Color Lerp(Color to, float t) => new(R + (to.R - R) * t, G + (to.G - G) * t, B + (to.B - B) * t, A + (to.A - A) * t);
    public readonly Color Lightened(float by) => new(R + (1f - R) * by, G + (1f - G) * by, B + (1f - B) * by, A);
    public readonly Color Darkened(float by) => new(R * (1f - by), G * (1f - by), B * (1f - by), A);
    public static Color FromHsv(float h, float s, float v, float a = 1f)
    {
        if (s == 0f) return new(v, v, v, a);
        h = h * 6f % 6f;
        int i = (int)h;
        float f = h - i, p = v * (1f - s), q = v * (1f - s * f), t = v * (1f - s * (1f - f));
        return i switch { 0 => new(v, t, p, a), 1 => new(q, v, p, a), 2 => new(p, v, t, a), 3 => new(p, q, v, a), 4 => new(t, p, v, a), _ => new(v, p, q, a) };
    }
    public static Color operator *(Color c, float s) => new(c.R * s, c.G * s, c.B * s, c.A * s);
    public static Color operator *(float s, Color c) => c * s;
    public static Color operator *(Color a, Color b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
    public static Color operator +(Color a, Color b) => new(a.R + b.R, a.G + b.G, a.B + b.B, a.A + b.A);
    public static bool operator ==(Color a, Color b) => a.Equals(b);
    public static bool operator !=(Color a, Color b) => !a.Equals(b);
    public readonly bool Equals(Color c) => R == c.R && G == c.G && B == c.B && A == c.A;
    public override readonly bool Equals(object o) => o is Color c && Equals(c);
    public override readonly int GetHashCode() => HashCode.Combine(R, G, B, A);
}

public static class Colors { public static Color White => new(1f, 1f, 1f); }
