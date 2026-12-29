using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;

namespace Godot;

/// <summary>Die Verbindung zum Browser. Gegenstück ist wwwroot/host.js.</summary>
public static partial class Host
{
    [JSImport("program", "host")] internal static partial void Program(int id, string code);
    [JSImport("uniform", "host")] internal static unsafe partial void Uniform(int program, string name, int kind, IntPtr data, int count);
    [JSImport("texture", "host")] internal static partial void Texture(int id, int wide, int high, bool numbers, IntPtr data);
    [JSImport("clear", "host")] internal static partial void Clear(int item);
    [JSImport("mesh", "host")] internal static partial void Mesh(int item, IntPtr index, int ni, IntPtr points, IntPtr colors, IntPtr spots, int np, int texture);
    [JSImport("text", "host")] internal static partial void Text(int item, string s, double x, double y, double size, double r, double g, double b, double a);
    [JSImport("measure", "host")] internal static partial double Measure(string s, double size);
    [JSImport("frame", "host")] internal static partial void Frame(IntPtr layers, int count, double clock);
    [JSImport("sound", "host")] internal static partial void Sound(int id, IntPtr data, int bytes, int rate, bool loop);
    [JSImport("play", "host")] internal static partial void Play(int sound, int bus, double pitch, double db, double pan);
    [JSImport("bus", "host")] internal static partial void Bus(int id, int to);
    [JSImport("effect", "host")] internal static partial int Effect(int bus, string kind, double[] values);
    [JSImport("tune", "host")] internal static partial void Tune(int effect, double value);
    [JSImport("volume", "host")] internal static partial void Volume(int bus, double db);
    [JSImport("load", "host")] internal static partial string Load(string name);
    [JSImport("store", "host")] internal static partial void Store(string name, string text);
    [JSImport("remove", "host")] internal static partial void Remove(string name);
    [JSImport("log", "host")] internal static partial void Log(string text, bool bad);
    [JSImport("focus", "host")] internal static partial bool Focus();
    [JSImport("args", "host")] internal static partial string Args();
    [JSImport("shot", "host")] internal static partial void Shot(string name);
    [JSImport("tape", "host")] internal static partial void Tape(string path);
    [JSImport("quit", "host")] internal static partial void Quit(int code);

    [JSImport("sine", "host")] private static partial void Sine(IntPtr data, int count, double[] v);
    [JSImport("noise", "host")] private static partial void Noise(IntPtr data, int count, double[] v);
    [JSImport("wave", "host")] private static partial void Wave(IntPtr data, IntPtr to, int count, double peak, int fade);
    public static unsafe void Wave(double[] data, byte[] to, double peak, int fade) { fixed (double* p = data) fixed (byte* t = to) Wave((IntPtr)p, (IntPtr)t, data.Length, peak, fade); }
    /// <summary>Die beiden Grundformen aller Klänge. Dieselben Formeln stehen in Sounds.cs.</summary>
    public static unsafe void Sine(double[] data, params double[] v) { fixed (double* p = data) Sine((IntPtr)p, data.Length, v); }
    public static unsafe void Noise(double[] data, params double[] v) { fixed (double* p = data) Noise((IntPtr)p, data.Length, v); }

    private static double _last = -1;
    private static HeartOfTheSea.Main _game;

    /// <summary>Wo der gespeicherte Durchgang steht, für die Startseite.</summary>
    [JSExport] internal static string Resume() => _game.Resume;

    [JSExport]
    internal static void Start()
    {
        // Deutsche Zahlen ohne die großen Sprachtabellen.
        var de = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        de.NumberFormat.NumberDecimalSeparator = ",";
        de.NumberFormat.NumberGroupSeparator = ".";
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = de;
        SceneTree.Root.AddChild(_game = new HeartOfTheSea.Main());
    }

    /// <summary>Ein Bild: Eingaben, Spiel, dann zeichnen. Die Zeit kommt vom Browser.</summary>
    [JSExport]
    internal static void Tick(double ms)
    {
        double delta = _last < 0 ? 1.0 / 60 : Math.Clamp((ms - _last) / 1000, 0, 0.25);
        _last = ms;
        SceneTree.Step(delta, ms / 1000);
    }

    [JSExport] internal static void OnKey(string code, bool down, bool echo) { if (Keys.TryGetValue(code, out var key)) Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down, Echo = echo }); }
    [JSExport] internal static void OnMouse(double x, double y) => Input.ParseInputEvent(new InputEventMouseMotion { Position = new((float)x, (float)y) });
    [JSExport] internal static void OnButton(double x, double y, int button, bool down) => Input.ParseInputEvent(new InputEventMouseButton { Position = new((float)x, (float)y), ButtonIndex = button == 2 ? MouseButton.Right : MouseButton.Left, Pressed = down });
    [JSExport] internal static void OnBlur() { Input.Drop(); SceneTree.Root.Tell(Node.NotificationApplicationFocusOut); }
    [JSExport] internal static void OnLeave() => SceneTree.Root.Tell(Node.NotificationWMCloseRequest);

    private static readonly Dictionary<string, Key> Keys = new()
    {
        ["KeyW"] = Key.W, ["KeyA"] = Key.A, ["KeyB"] = Key.B, ["KeyS"] = Key.S, ["KeyD"] = Key.D, ["KeyR"] = Key.R, ["Space"] = Key.Space, ["Escape"] = Key.Escape, ["Enter"] = Key.Enter, ["NumpadEnter"] = Key.KpEnter,
        ["ArrowUp"] = Key.Up, ["ArrowLeft"] = Key.Left, ["ArrowDown"] = Key.Down, ["ArrowRight"] = Key.Right,
    };

    private static void Main() { }
}
