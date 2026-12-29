using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Godot;

/// <summary>Knoten, Bilder und Eingabe, so weit das Spiel sie braucht.</summary>
public class GodotObject { public void Dispose() { } }

public class Node : GodotObject
{
    public const int NotificationApplicationFocusOut = 2017, NotificationWMCloseRequest = 1006;
    public event Action Ready;
    internal readonly List<Node> Children = new();
    internal Node Parent;
    private bool _in, _process = true;

    public virtual void _Ready() { }
    public virtual void _Process(double delta) { }
    public virtual void _Input(InputEvent e) { }
    public virtual void _Notification(int what) { }

    public void AddChild(Node n)
    {
        n.Parent = this;
        Children.Add(n);
        if (_in || this == SceneTree.Root) n.Enter();
    }

    private void Enter()
    {
        if (_in) return;
        _in = true;
        for (int i = 0; i < Children.Count; i++) Children[i].Enter();
        _Ready();
        Ready?.Invoke();
    }

    public void SetProcess(bool on) => _process = on;
    internal void Run(double delta) { if (_process) _Process(delta); for (int i = 0; i < Children.Count; i++) Children[i].Run(delta); }
    internal void Hear(InputEvent e) { for (int i = 0; i < Children.Count; i++) Children[i].Hear(e); _Input(e); }
    internal void Tell(int what) { for (int i = 0; i < Children.Count; i++) Children[i].Tell(what); _Notification(what); }

    public SceneTree GetTree() => SceneTree.Now;
    public Window GetWindow() => Window.Only;
    public Window GetViewport() => Window.Only;
    public Signal ToSignal(GodotObject from, string name) => from is SceneTreeTimer t ? t.Done : name == RenderingServerInstance.SignalName.FramePostDraw ? SceneTree.Drawn : SceneTree.Next;
}

/// <summary>Worauf die Testspieler warten.</summary>
public sealed class Signal : INotifyCompletion
{
    private List<Action> _waiting = new(), _running = new();
    public Signal GetAwaiter() => this;
    public bool IsCompleted => false;
    public void GetResult() { }
    public void OnCompleted(Action next) => _waiting.Add(next);
    internal void Fire()
    {
        if (_waiting.Count == 0) return;
        (_waiting, _running) = (_running, _waiting);
        foreach (var a in _running) a();
        _running.Clear();
    }
}

public sealed class SceneTreeTimer : GodotObject
{
    public static class SignalName { public const string Timeout = "timeout"; }
    internal readonly Signal Done = new();
    internal double Left;
}

public sealed class SceneTree : GodotObject
{
    public static class SignalName { public const string ProcessFrame = "process_frame"; }
    internal static readonly SceneTree Now = new();
    internal static readonly Node Root = new();
    internal static readonly Signal Next = new(), Drawn = new();
    private static readonly List<SceneTreeTimer> Timers = new();

    public void Quit(int code = 0) => Host.Quit(code);
    public SceneTreeTimer CreateTimer(double seconds) { var t = new SceneTreeTimer { Left = seconds }; Timers.Add(t); return t; }

    internal static void Step(double real, double clock)
    {
        Engine.Frame(real);
        double delta = real * Engine.TimeScale;
        Input.Flush();
        Next.Fire();
        Root.Run(delta);
        for (int i = Timers.Count - 1; i >= 0; i--)
        {
            var t = Timers[i];
            if ((t.Left -= delta) > 0) continue;
            Timers.RemoveAt(i);
            t.Done.Fire();
        }
        Canvas.Render(clock);
        Drawn.Fire();
    }
}

public static class Engine
{
    public static double TimeScale { get; set; } = 1;
    private static double _fps = 60;
    private static ulong _frames;
    public static ulong GetProcessFrames() => _frames;
    internal static void Frame(double delta) { _frames++; if (delta > 0) _fps += (1 / delta - _fps) * 0.1; }
    public static double GetFramesPerSecond() => Math.Round(_fps);
}

/// <summary>Fenster und Ansicht sind im Browser dasselbe. Das Spiel rechnet immer mit 1280 mal 720.</summary>
public sealed class Window : GodotObject
{
    internal static readonly Window Only = new();
    public bool HasFocus() => Host.Focus();
    public Vector2I Size => new(1280, 720);
    public Rid GetViewportRid() => default;
    public Still GetFinalTransform() => default;
    public Window GetTexture() => this;
    public Window GetImage() => this;
    public void SavePng(string path) => Host.Shot(path);
}
/// <summary>Bildpunkte sind schon Spielpunkte, hier wird nichts umgerechnet.</summary>
public readonly struct Still { public static Vector2 operator *(Still _, Vector2 p) => p; }

public readonly struct Rid { internal readonly int Id; internal Rid(int id) => Id = id; }

// ---- Ebenen und was sie zeichnen -------------------------------------------------------------

public enum HorizontalAlignment { Left, Center, Right, Fill }

public class CanvasItem : Node
{
    private static int _count;
    internal readonly int Id = ++_count;
    internal bool Dirty = true;
    public bool Visible = true;
    public ShaderMaterial Material;
    public virtual void _Draw() { }
    public void QueueRedraw() => Dirty = true;
    public Rid GetCanvasItem() => new(Id);

    public void DrawString(Font font, Vector2 at, string s, HorizontalAlignment side = HorizontalAlignment.Left, float width = -1, int size = 16, Color? color = null)
    {
        var c = color ?? Colors.White;
        float x = side == HorizontalAlignment.Left ? 0f : (width - font.Wide(s, size)) * (side == HorizontalAlignment.Center ? 0.5f : 1f);
        Host.Text(Id, s, at.X + x, at.Y, size, c.R, c.G, c.B, c.A);
    }

    public void DrawMultilineString(Font font, Vector2 at, string s, HorizontalAlignment side = HorizontalAlignment.Left, float width = -1, int size = 16, int lines = -1, Color? color = null)
    {
        string line = "";
        foreach (var word in s.Split(' '))
        {
            string longer = line == "" ? word : line + " " + word;
            if (line != "" && font.Wide(longer, size) > width)
            {
                DrawString(font, at, line, side, width, size, color);
                if (--lines == 0) return;
                at.Y += font.Height(size);
                line = word;
            }
            else line = longer;
        }
        DrawString(font, at, line, side, width, size, color);
    }
}

public class Node2D : CanvasItem { public Vector2 Position, Scale = Vector2.One; }
public class CanvasLayer : Node { public int Layer; }
public class ColorRect : CanvasItem
{
    public Vector2 Size;
    public override unsafe void _Draw()
    {
        Vector2* p = stackalloc Vector2[] { new(0, 0), new(Size.X, 0), new(Size.X, Size.Y), new(0, Size.Y) }, uv = stackalloc Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
        Color* c = stackalloc Color[] { Colors.White, Colors.White, Colors.White, Colors.White };
        int* n = stackalloc int[] { 0, 1, 2, 0, 2, 3 };
        Host.Mesh(Id, (IntPtr)n, 6, (IntPtr)p, (IntPtr)c, (IntPtr)uv, 4, 0);
    }
}

public sealed class Font : GodotObject
{
    private readonly Dictionary<(string, int), float> _wide = new();
    internal float Wide(string s, int size)
    {
        if (_wide.TryGetValue((s, size), out float w)) return w;
        if (_wide.Count > 4000) _wide.Clear();
        return _wide[(s, size)] = (float)Host.Measure(s, size);
    }
    internal float Height(int size) => MathF.Round(size * 1.07f) + MathF.Round(size * 0.3f);
    public Vector2 GetStringSize(string s, HorizontalAlignment side = HorizontalAlignment.Left, float width = -1, int size = 16) => new(Wide(s, size), Height(size));
}
public static class ThemeDB { public static readonly Font FallbackFont = new(); }

/// <summary>Bringt alle Ebenen in der richtigen Reihenfolge auf den Bildschirm.</summary>
internal static class Canvas
{
    private static float[] _layers = new float[8 * 16];
    private static readonly List<(int layer, CanvasItem item)> Items = new();

    private static void Collect(Node n, int layer)
    {
        if (n is CanvasLayer l) layer = l.Layer;
        if (n is CanvasItem c) { if (!c.Visible) return; Items.Add((layer, c)); }
        for (int i = 0; i < n.Children.Count; i++) Collect(n.Children[i], layer);
    }

    internal static unsafe void Render(double clock)
    {
        Items.Clear();
        Collect(SceneTree.Root, 0);
        // Wenige Ebenen, und gleiche müssen in ihrer Reihenfolge bleiben.
        for (int i = 1; i < Items.Count; i++) for (int k = i; k > 0 && Items[k - 1].layer > Items[k].layer; k--) (Items[k - 1], Items[k]) = (Items[k], Items[k - 1]);
        if (_layers.Length < Items.Count * 8) _layers = new float[Items.Count * 8];
        for (int i = 0; i < Items.Count; i++)
        {
            var c = Items[i].item;
            if (c.Dirty) { c.Dirty = false; Host.Clear(c.Id); c._Draw(); }
            var (at, scale) = c is Node2D n ? (n.Position, n.Scale) : (Vector2.Zero, Vector2.One);
            int k = i * 8;
            (_layers[k], _layers[k + 1], _layers[k + 2], _layers[k + 3], _layers[k + 4], _layers[k + 5]) = (c.Id, at.X, at.Y, scale.X, scale.Y, c.Material?.Id ?? 0);
        }
        fixed (float* p = _layers) Host.Frame((IntPtr)p, Items.Count, clock);
    }
}

public sealed class RenderingServerInstance : GodotObject { public static class SignalName { public const string FramePostDraw = "frame_post_draw"; } }

public static class RenderingServer
{
    public static readonly RenderingServerInstance Singleton = new();
    public static unsafe void CanvasItemAddTriangleArray(Rid item, ReadOnlySpan<int> index, ReadOnlySpan<Vector2> points, ReadOnlySpan<Color> colors, ReadOnlySpan<Vector2> spots, ReadOnlySpan<int> bones, ReadOnlySpan<float> weights, Rid texture, int count)
    {
        fixed (int* i = index) fixed (Vector2* p = points) fixed (Color* c = colors) fixed (Vector2* s = spots)
            Host.Mesh(item.Id, (IntPtr)i, index.Length, (IntPtr)p, (IntPtr)c, (IntPtr)s, points.Length, texture.Id);
    }
    public static void ViewportSetMeasureRenderTime(Rid _, bool on) { }
    public static double ViewportGetMeasuredRenderTimeCpu(Rid _) => 0;
    public static double ViewportGetMeasuredRenderTimeGpu(Rid _) => 0;
    public static double GetFrameSetupTimeCpu() => 0;
}
public static class Performance { public enum Monitor { RenderTotalDrawCallsInFrame } public static double GetMonitor(Monitor _) => 0; }

public sealed class Shader : GodotObject { public string Code; }

/// <summary>Jedes Material hat im Browser sein eigenes Programm, darum bleiben seine Werte darin stehen.</summary>
public sealed class ShaderMaterial : GodotObject
{
    private static int _count;
    internal readonly int Id = ++_count;
    private Shader _shader;
    public Shader Shader { get => _shader; set { _shader = value; Host.Program(Id, value.Code); } }
    private unsafe void Send(string name, int kind, float* p, int n) => Host.Uniform(Id, name, kind, (IntPtr)p, n);
    public unsafe void SetShaderParameter(string name, float v) => Send(name, 1, &v, 1);
    public unsafe void SetShaderParameter(string name, int v) { float f = v; Send(name, 0, &f, 1); }
    public unsafe void SetShaderParameter(string name, bool v) { float f = v ? 1f : 0f; Send(name, 0, &f, 1); }
    public unsafe void SetShaderParameter(string name, Vector2 v) => Send(name, 2, &v.X, 1);
    public unsafe void SetShaderParameter(string name, Vector3 v) => Send(name, 3, &v.X, 1);
    public unsafe void SetShaderParameter(string name, Vector4[] v) { fixed (Vector4* p = v) Send(name, 4, (float*)p, v.Length); }
    public unsafe void SetShaderParameter(string name, ImageTexture t) { float f = t.Id; Send(name, 5, &f, 1); }
}

public sealed class Image : GodotObject
{
    public enum Format { Rgba8, Rgbaf }
    internal int Wide, High;
    internal bool Numbers;
    internal byte[] Data;
    public static Image CreateFromData(int w, int h, bool mips, Format f, ReadOnlySpan<byte> data) { var i = new Image(); i.SetData(w, h, mips, f, data); return i; }
    public void SetData(int w, int h, bool mips, Format f, ReadOnlySpan<byte> data)
    {
        (Wide, High, Numbers) = (w, h, f == Format.Rgbaf);
        if (Data?.Length != data.Length) Data = new byte[data.Length];
        data.CopyTo(Data);
    }
}

public sealed class ImageTexture : GodotObject
{
    private static int _count;
    internal readonly int Id = ++_count;
    public static ImageTexture CreateFromImage(Image i) { var t = new ImageTexture(); t.Update(i); return t; }
    public unsafe void Update(Image i) { fixed (byte* p = i.Data) Host.Texture(Id, i.Wide, i.High, i.Numbers, (IntPtr)p); }
    public Rid GetRid() => new(Id);
}

// ---- Eingabe ---------------------------------------------------------------------------------

public enum Key { None, Space = 32, A = 65, B = 66, D = 68, R = 82, S = 83, W = 87, Escape = 4194305, Enter = 4194309, KpEnter, Left = 4194319, Up, Right, Down }
public enum MouseButton { None, Left, Right, Middle }

public class InputEvent : GodotObject { public int Device; }
public class InputEventKey : InputEvent { public Key PhysicalKeycode, Keycode; public bool Pressed, Echo; }
public class InputEventMouse : InputEvent { public Vector2 Position, GlobalPosition; }
public class InputEventMouseMotion : InputEventMouse { }
public class InputEventMouseButton : InputEventMouse { public MouseButton ButtonIndex; public bool Pressed; }

public static class Input
{
    public enum MouseModeEnum { Visible, Hidden, Captured, Confined, ConfinedHidden }
    /// <summary>Der Browser zeigt über dem Spiel nie einen eigenen Zeiger, einsperren darf man ihn dort nicht.</summary>
    public static MouseModeEnum MouseMode { get; set; }
    private static readonly HashSet<Key> Held = new();
    private static readonly List<InputEvent> Coming = new();
    public static bool IsPhysicalKeyPressed(Key k) => Held.Contains(k);
    public static void ParseInputEvent(InputEvent e) => Coming.Add(e);
    internal static void Drop() => Held.Clear();
    internal static void Flush()
    {
        for (int i = 0; i < Coming.Count; i++)
        {
            if (Coming[i] is InputEventKey k) { if (k.Pressed) Held.Add(k.PhysicalKeycode); else Held.Remove(k.PhysicalKeycode); }
            SceneTree.Root.Hear(Coming[i]);
        }
        Coming.Clear();
    }
}

// ---- Uhr, Speicher, Protokoll ----------------------------------------------------------------

public static class GD
{
    private static readonly Random Dice = new();
    public static uint Randi() => (uint)Dice.NextInt64(0, 1L << 32);
    public static void Print(string s) => Host.Log(s, false);
    public static void PushError(string s) => Host.Log(s, true);
}
public static class Time
{
    private static readonly long Start = Stopwatch.GetTimestamp();
    public static ulong GetTicksMsec() => (ulong)Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
    public static string GetDatetimeStringFromSystem() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
}
public static class OS { public static string[] GetCmdlineUserArgs() => Host.Args().Split(' ', StringSplitOptions.RemoveEmptyEntries); }
public enum Error { Ok, Failed }

/// <summary>Spielstände liegen im Speicher des Browsers.</summary>
public sealed class FileAccess : IDisposable
{
    public enum ModeFlags { Read = 1, Write = 2 }
    private string _path, _text = "";
    public static FileAccess Open(string path, ModeFlags mode) => new() { _path = path };
    public static Error GetOpenError() => Error.Ok;
    public static bool FileExists(string path) => Host.Load(path) != null;
    public static string GetFileAsString(string path) => Host.Load(path) ?? "";
    public void StoreString(string s) => _text += s;
    public void Dispose() => Host.Store(_path, _text);
}
public static class DirAccess
{
    public static Error RemoveAbsolute(string path) { Host.Remove(path); return Error.Ok; }
    public static Error MakeDirRecursiveAbsolute(string path) => Error.Ok;
}
public static class ProjectSettings { public static string GlobalizePath(string path) => path; }
