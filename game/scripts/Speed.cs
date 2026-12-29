using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HeartOfTheSea;

/// <summary>
/// Misst späte, volle Szenen immer gleich: mit --fixed-fps 60 rechnet jedes Bild dasselbe, gestoppt wird die echte Dauer.
/// Die Prüfsumme sagt, ob das Spiel danach noch genauso verläuft.
/// </summary>
public partial class Autoplay
{
    private static readonly string[] Laps = { "Regeln", "Folgen", "Zielen", "Hinweise", "Kamera", "Welt", "Funken", "Geschosse", "Anzeige", "Bot" };

    private async Task Speed()
    {
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        GD.Print($"TEMPO Fenster {GetWindow().Size}, Szene: Bild üblich / 99 % / schlimmstes in ms");
        foreach (var name in Take == "bauen" ? new[] { "ruhe", "rezept", "schwarm", "raucher", "mutter", "leviathan", "herz" } : Take.Split(','))
        {
            var s = name switch
            {
                "schwarm" => Stage(9, 12, Place.Kelp), "raucher" => Stage(8, 33, Place.Vents), "mutter" => Stage(Tuning.MidBoss, 9, null),
                "leviathan" => Stage(Tuning.Depths, 9, null), "herz" => Stage(Tuning.Final, 9, null), _ => Stage(9, 5, null),
            };
            // Ein ausgewachsener Körper.
            var more = new[] { Kind.Crown, Kind.Harpoon, Kind.Spines, Kind.Krill, Kind.Hull, Kind.Eel, Kind.Kraken };
            for (int i = 0; s.Player.Size < 40; i++) s.Player.Put(more[i % more.Length], s.Player.Free().MinBy(c => Body.Offset(c).Length() + c.X * 0.1f + c.Y * 0.01f), 1 + i % 3);
            foreach (var p in s.Player.Parts.Values) p.Hp = p.MaxHp = 5000f;
            s.Player.Flow();
            bool calm = name is "ruhe" or "rezept";
            if (calm) for (int i = 0; i < 14; i++) s.Loot.Add(new Loot { Kind = more[i % more.Length], Pos = s.Player.Pos + Vector2.FromAngle(i * 0.45f) * 260f, Life = 999f });
            else
            {
                s.Dive(0);
                foreach (var f in s.Foes) { f.Asleep = false; foreach (var p in f.Parts.Values) p.Hp = p.MaxHp *= 4f; }
                var first = s.Foes.MinBy(f => f.Group);
                s.Player.Pos = s.Ground.Cave.Inside(first.Pos + (s.Player.Pos - first.Pos).Normalized() * 520f, 110f);
            }
            for (int i = 0; i < 20; i++) await Frame();
            GC.Collect();
            await Frame();
            await Lap(name, s, view, calm);
        }
    }

    /// <summary>Das Bild zu diesem Augenblick, zum Vergleich zweier Fassungen.</summary>
    private void Photo(string name) => GetViewport().GetTexture().GetImage().SavePng($"{Folder}/t_{name}.png");

    private async Task Lap(string name, Sim s, Rid view, bool calm)
    {
        const int frames = 600;
        var bot = new Bot(Plan.Builder, 3);
        var times = new List<(double ms, int at, double[] laps, string what)>();
        var sum = new double[Laps.Length];
        double cpu = 0, gpu = 0, draws = 0;
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        long bytes = GC.GetTotalAllocatedBytes();
        var pause = GC.GetTotalPauseDuration();
        Meter.On = true;
        double unit = 1000.0 / Stopwatch.Frequency;
        for (int i = 0; i < frames; i++)
        {
            Array.Clear(Meter.Spent);
            long start = Stopwatch.GetTimestamp();
            using (Meter.Time(Meter.Of.Bot))
                if (!calm && i % 6 == 0) { var next = bot.Next(s); Steer(next.Move); _aim = next.Aim; if (next.Dash) Send(Key.Space, true); else Send(Key.Space, false); }
            // In der Ruhe wandert die Maus über den Körper und die Beute, bei "rezept" über die Leiste links.
            var to = !calm ? Game.ToScreen(_aim) : name == "rezept" ? HudLayer.MenuRow(i / 40 % 8).GetCenter() : new Vector2(640, 330) + Vector2.FromAngle(i * 0.03f) * (60f + i % 200);
            await Move(to);
            if (Folder != "" && i % 200 == 100) { Photo($"{name}_{i}"); continue; }
            double ms = (Stopwatch.GetTimestamp() - start) * unit;
            var laps = Meter.Spent.Select(t => t * unit).ToArray();
            times.Add((ms - laps[^1], i, laps, $"{s.Shots.Count} Geschosse, {s.Foes.Count} Gegner"));
            for (int k = 0; k < sum.Length; k++) sum[k] += laps[k];
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu();
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
            draws += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        }
        Meter.On = false;
        Release();
        Send(Key.Space, false);
        var order = times.Select(t => t.ms).OrderBy(t => t).ToArray();
        GD.Print($"TEMPO {name}: {order[order.Length / 2]:0.00} / {order[order.Length * 99 / 100]:0.00} / {order[^1]:0.0} ms, Mittel {order.Average():0.00}, über 6,1 ms: {order.Count(t => t > 6.1)}, über 16,7 ms: {order.Count(t => t > 16.7)}");
        GD.Print($"   je Bild: {string.Join(", ", Laps.Select((l, k) => $"{l} {sum[k] / frames:0.00}"))}; Zeichnen CPU {cpu / frames:0.00}, Grafikkarte {gpu / frames:0.00}, Aufrufe {draws / frames:0}");
        GD.Print($"   Speicher: {(GC.GetTotalAllocatedBytes() - bytes) / 1024 / frames} KB je Bild, Aufräumen {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}, zusammen {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:0} ms");
        foreach (var t in times.OrderByDescending(t => t.ms).Take(3)) GD.Print($"   Bild {t.at}: {t.ms:0.0} ms, {string.Join(", ", Laps.Select((l, k) => (l, ms: t.laps[k])).Where(x => x.ms > 0.8).Select(x => $"{x.l} {x.ms:0.0}"))}, {t.what}");
        GD.Print($"   Prüfsumme {Sum(s):X8}, {s.Phase}, {s.Player.Size} Teile, {s.Foes.Count} Gegner, {s.Shots.Count} Geschosse");
    }

    /// <summary>Fasst den Spielzustand zu einer Zahl zusammen.</summary>
    private static uint Sum(Sim s)
    {
        uint h = 2166136261;
        void Mix(float f) => h = (h ^ BitConverter.SingleToUInt32Bits(f)) * 16777619;
        foreach (var b in s.Foes.Append(s.Player)) { Mix(b.Pos.X); Mix(b.Pos.Y); Mix(b.Angle); foreach (var p in b.Parts.Values) { Mix(p.Hp); Mix(p.Shield); Mix(p.At.X); Mix(p.At.Y); } }
        foreach (var x in s.Shots) { Mix(x.Pos.X); Mix(x.Pos.Y); Mix(x.Life); }
        foreach (var x in s.Loot) { Mix(x.Pos.X); Mix(x.Pos.Y); }
        foreach (var x in s.Eggs) { Mix(x.Pos.X); Mix(x.Pos.Y); }
        return h;
    }
}
