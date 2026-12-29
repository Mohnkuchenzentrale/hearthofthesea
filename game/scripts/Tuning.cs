namespace HeartOfTheSea;

/// <summary>Alle Spielwerte an einer Stelle. Längen in Pixeln, Zeiten in Sekunden.</summary>
public static class Tuning
{
    public const float Cell = 17f, PartRadius = 15f;

    // Herzschlag
    public const float Beat = 0.85f, FoeBeat = 1.45f;
    public const float StepTime = 0.07f, EchoDelay = 0.32f;

    // Bewegung
    public const float Speed = 205f, OwnSpeed = 245f, Accel = 3.2f, ThrustGain = 0.16f, MassDrag = 0.016f, OwnMassDrag = 0.008f;
    public const float DashPower = 470f, FoeDashPower = 430f, DashWait = 1.4f, DashSafe = 0.25f, RushTime = 0.4f;
    /// <summary>Schwung über dem eigenen Tempo klingt langsam ab, lässt sich aber lenken.</summary>
    public const float Glide = 1.7f, Bank = 5.5f;
    /// <summary>Ist kein Gegner wach, geht die Reise schneller.</summary>
    public const float Travel = 1.35f;
    public const float BounceSpeed = 300f, BounceKeep = 0.85f, BounceDash = 0.5f;
    public const float RingSize = 92f, RingPush = 330f, RingWait = 6f, RingChain = 3.2f, RingGap = 235f;

    // Bewegungsteile
    public const float JetPower = 0.13f, JetWait = 0.14f, JetDamage = 0.8f;
    public const float SpurSpeed = 300f, SpurReach = 46f, SpurDamage = 1.5f, SpurWait = 0.22f, SpurSafe = 0.2f;
    public const float NarwhalReach = 64f, NarwhalDamage = 2f;
    public const float WakeSpeed = 115f, FoeWakeSpeed = 150f, WakeStep = 0.11f, WakeLife = 2.9f, FoeWakeLife = 1.76f, WakeDamage = 0.32f, CometDamage = 0.5f;
    public const int WakeMax = 150, CometPierce = 2;
    public const float InkRadius = 70f, InkGrow = 16f, InkLife = 3.2f;
    /// <summary>Drehen um die eigene Achse, in Bogenmaß je Sekunde. TurnEase bremst kurz vor dem Ziel.</summary>
    public const float TurnSpeed = 7.5f, TurnDrag = 0.035f, TurnEase = 14f;
    public const float LineReach = 48f, LineDash = 0.3f, LineBeat = 0.1f;

    // Gegner schlafen, bis man in ihre Nähe kommt
    public const float WakeUp = 560f, Windup = 0.55f;

    // Körper
    public const int StartCap = 7, Depths = 10, Final = 11, MidBoss = 5;
    public const float HeartHp = 14f, FoeHeartHp = 5f, FoeHeartPerDepth = 1.6f;
    /// <summary>Teile der Gegner halten mit jeder Tiefe mehr aus und treffen härter.</summary>
    public const float FoeTough = 1.5f, FoeToughPerDepth = 0.32f, FoeDamagePerDepth = 0.082f;
    /// <summary>Ab Tiefe 5 wachsen Gegner schneller, weil auch Verkettungen sich vervielfachen.</summary>
    public const float FoeToughLate = 0.17f, FoeHeartLate = 1.3f, FoeDamageLate = 0.03f;
    public const float ContactDamage = 0.7f, ContactWait = 0.6f;

    // Waffen
    public const float SplitShare = 0.7f, FoeDamage = 0.75f;
    public const float BoltSpeed = 640f, BoltLife = 0.72f, FoeBoltSpeed = 330f, FoeBoltLife = 2.4f;
    public const float ScatterSpeed = 560f, ScatterLife = 0.42f, ScatterDamage = 0.9f;
    public const float EelRange = 245f, EelJump = 90f, EelDamage = 1f;
    public const float SawRange = 72f, SawReach = 1.2f, SawDamage = 3.2f;
    public const float MineRadius = 85f, MineDamage = 2.6f, MineArm = 0.5f, MineLife = 12f;
    public const int MineMax = 24, FoeMineMax = 14;
    /// <summary>So stark reißt Strömung Laich mit, verglichen mit einem Körper.</summary>
    public const float EggDrift = 1.5f;
    public const float BurnTime = 3f, BurnDamage = 0.5f, SlowTime = 1.3f, SlowFactor = 0.45f;
    public const float SteamRadius = 46f, SteamDamage = 0.5f;
    public const float RepairAmount = 0.3f, ShieldAmount = 1f;
    public const int ShieldBeats = 3;

    public const float KrillSpeed = 235f, KrillLife = 4.5f, KrillDamage = 0.8f;
    public const int KrillMax = 36;
    public const float SongRadius = 115f, SongGrow = 16f, SongDamage = 0.3f, SongPush = 170f;
    public const float LeechRange = 165f, LeechDamage = 0.8f, LeechHeal = 0.4f;
    public const float ClawRange = 220f, ClawDamage = 1.2f, ClawRip = 2.5f;
    public const float SpineWait = 0.5f, SpineDamage = 0.6f;
    public const float AcidGain = 0.25f;
    public const int AcidMax = 4;
    public const float SurgeGain = 3.3f;
    public const int SurgeBeats = 3;

    /// <summary>Wie gut eine Waffe in der Hand des Spielers ist. Hält die Bauweisen gleich stark, ohne die Gegner zu ändern.</summary>
    public static float Craft(Kind k) => k switch
    {
        Kind.Harpoon or Kind.Whaler => 0.65f,
        Kind.Scatter or Kind.Flame => 2.05f,
        Kind.Eel or Kind.Storm => 1.35f,
        Kind.Saw or Kind.Blades => 1.78f,
        Kind.Mine or Kind.Hunters => 3.4f,
        Kind.Krill or Kind.Queen => 1.32f,
        Kind.Song or Kind.Siren => 1.02f,
        Kind.Leech or Kind.Vampire => 1.35f,
        Kind.Claw or Kind.Kraken => 1.15f,
        Kind.Spur or Kind.Narwhal => 2f,
        Kind.Wake or Kind.Comet => 2.8f,
        Kind.Spines or Kind.Crown => 2.4f,
        _ => 1f,
    };

    // Verschmolzene Zellen
    public const float PierceKeep = 0.7f, WhalerDamage = 1.5f, WhalerSpeed = 760f;
    public const int WhalerPierce = 2, FlamePierce = 2;
    public const float FlameDamage = 0.68f, FlameSpeed = 420f, FlameLife = 0.55f;
    public const float StormDamage = 1.1f, StormRange = 1.3f;
    public const int StormFoes = 4;
    public const float BladesRange = 138f, BladesDamage = 3.4f;
    public const float HuntersDamage = 3.2f, HuntersSpeed = 95f, HuntersSight = 330f;
    public const float QueenDamage = 0.9f, QueenHeal = 0.35f;
    public const float SirenDamage = 0.5f, SirenReach = 45f;
    public const float VampireDamage = 0.9f, VampireRange = 1.25f, VampireShield = 0.5f;
    public const float KrakenDamage = 1.1f, KrakenRange = 1.2f;
    public const float CrownDamage = 0.55f;
    public const float BulwarkShield = 1.5f, BulwarkReach = 62f;
    public const float CoralHeal = 0.22f;

    // Veredeln: Kosten für Stufe 2 und 3
    public const int Refine2 = 3, Refine3 = 6, MaxLevel = 3;
    public const float LevelHp = 0.5f, LevelPower = 0.4f;

    // Orte
    public const float VentPause = 3.4f, VentWarn = 1.3f, VentErupt = 1.1f, VentRadius = 64f, VentDamage = 0.8f;
    /// <summary>Ab dieser Masse brechen Felsen beim Berühren. So weit außen dürfen Arme höchstens an Wände stoßen.</summary>
    public const float CrushMass = 26f, WallReach = 95f;
    public const float StreamPull = 165f, WhirlRadius = 330f, WhirlPull = 125f;
    public const float WeedSlow = 0.6f, WeedBurn = 3.5f, WeedDamage = 1.1f;
    public const float JellyRadius = 135f, JellyDamage = 1.8f;
    public const float PearlReach = 150f;

    // Bosse
    public const float RageSafe = 1.3f, RagePush = 520f;
    public const float LayPause = 6f, HatchTime = 4f;
    public const int BroodMax = 4, LastBrood = 6;
    public const float AimTime = 1.05f, AimLock = 0.42f, ChargeSpeed = 860f, LungeSpeed = 760f;
    /// <summary>Benommen nimmt er so viel mehr Schaden.</summary>
    public const float DazeTime = 2.8f, DazeGain = 1.6f;
    /// <summary>Ist die Hülle fast weg, trifft es das Herz härter.</summary>
    public const float BareGain = 2.2f;
    public const float TireAfter = 35f, TireGain = 0.05f;
    public const float TrampleDamage = 2f;
    public const int TrampleParts = 5, VentMost = 14;
    public const float BreathReach = 640f, BreathIn = 1.9f, BreathOut = 3f, BreathTime = 3.2f, BreathPause = 3f, HoldTime = 0.85f;
    public const int BlowShots = 26;
    public const float BlowGap = 0.8f, BlowDamage = 0.7f;

    // Klangsteine
    public const int StoneBeats = 8, StonesNeeded = 4;
    public const float StoneRadius = 115f;

    // Treibgut
    public const float LootSurvive = 0.75f, LootLife = 40f, GrabRadius = 31f, SnapRadius = 48f;
    public const float CalmDelay = 1.3f;

    // Gefühl
    /// <summary>So lange fließen die drei Zutaten beim Verschmelzen zusammen, erst danach steht der Name im Bild.</summary>
    public const float MixTime = 0.55f;
    /// <summary>Lautstärke von Herzschlag, Bass, Takt und Pulstönen in Dezibel. Minus 5 klingt etwa 30 Prozent leiser.</summary>
    public const float PulseVolume = -5f;
    public const float HoldSlow = 0.22f;
    /// <summary>Nachrücken in der Ruhe: Pause davor, Dauer je Teil, Abstand zwischen zweien und Obergrenze für alle zusammen.</summary>
    public const float PullWait = 0.12f, PullTime = 0.2f, PullGap = 0.05f, PullMost = 0.5f;
}
