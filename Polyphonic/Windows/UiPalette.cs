using System.Numerics;

namespace Polyphonic.Windows;

internal static class UiPalette
{
    public static Vector4 Section => PolyTheme.Info;
    public static Vector4 Ok => PolyTheme.Success;
    public static Vector4 Warn => PolyTheme.Warning;
    public static Vector4 Error => PolyTheme.Danger;
    public static Vector4 Muted => PolyTheme.TextMuted;

    public static readonly Vector4 ArmedBg = new(0.13f, 0.46f, 0.30f, 0.96f);
    public static readonly Vector4 ArmedHover = new(0.18f, 0.58f, 0.38f, 1.0f);
    public static Vector4 DisarmedBg => PolyTheme.ButtonBg;
    public static Vector4 DisarmedHover => PolyTheme.ButtonHover;
    public static Vector4 ModeHybridBg => PolyTheme.AccentActive with { W = 0.94f };
    public static readonly Vector4 ModeNativeBg = new(0.16f, 0.36f, 0.58f, 0.96f);
    public static readonly Vector4 CyanHover = new(0.28f, 0.86f, 1.0f, 1.0f);

    public static Vector4 SustainBadge => PolyTheme.Warning;
    public static Vector4 PluckBadge => PolyTheme.Success;
    public static readonly Vector4 HammerOn = new(0.24f, 0.92f, 0.54f, 1.0f);

    public static readonly Vector4 FolderIcon = new(0.98f, 0.78f, 0.30f, 1.0f);
    public static Vector4 MidiFileIcon => PolyTheme.Info;
    public static Vector4 FavoriteStar => PolyTheme.Warning;
    public static readonly Vector4 PinnedActive = new(0.38f, 0.86f, 0.98f, 1.0f);

    public static readonly Vector4 PlayBg = new(0.13f, 0.46f, 0.30f, 0.96f);
    public static readonly Vector4 PlayHover = new(0.18f, 0.58f, 0.38f, 1.0f);
    public static readonly Vector4 PlayActive = new(0.10f, 0.38f, 0.25f, 1.0f);
    public static readonly Vector4 PauseBg = new(0.68f, 0.46f, 0.14f, 0.96f);
    public static readonly Vector4 PauseHover = new(0.80f, 0.55f, 0.18f, 1.0f);
    public static readonly Vector4 PauseActive = new(0.58f, 0.38f, 0.11f, 1.0f);

    public static Vector4 GetMidiTrackColor(int trackIndex) => (((trackIndex % 8) + 8) % 8) switch
    {
        0 => new Vector4(0.16f, 0.78f, 0.96f, 1.0f),
        1 => new Vector4(0.24f, 0.88f, 0.56f, 1.0f),
        2 => new Vector4(0.98f, 0.72f, 0.22f, 1.0f),
        3 => new Vector4(0.64f, 0.48f, 0.98f, 1.0f),
        4 => new Vector4(0.96f, 0.44f, 0.34f, 1.0f),
        5 => new Vector4(0.37f, 0.66f, 1.00f, 1.0f),
        6 => new Vector4(0.96f, 0.43f, 0.69f, 1.0f),
        _ => new Vector4(0.64f, 0.90f, 0.21f, 1.0f),
    };
}
