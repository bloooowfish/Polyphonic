using System.Numerics;

namespace Polyphonic.Windows;

internal static class UiPalette
{
    public static readonly Vector4 Section = new(0.45f, 0.80f, 1.0f, 1.0f);
    public static readonly Vector4 Ok = new(0.35f, 0.92f, 0.58f, 1.0f);
    public static readonly Vector4 Warn = new(1.0f, 0.76f, 0.24f, 1.0f);
    public static readonly Vector4 Error = new(1.0f, 0.36f, 0.36f, 1.0f);
    public static readonly Vector4 Muted = new(0.68f, 0.72f, 0.78f, 1.0f);

    public static readonly Vector4 ArmedBg = new(0.14f, 0.48f, 0.30f, 0.96f);
    public static readonly Vector4 ArmedHover = new(0.18f, 0.58f, 0.36f, 1.0f);
    public static readonly Vector4 DisarmedBg = new(0.24f, 0.25f, 0.30f, 0.92f);
    public static readonly Vector4 DisarmedHover = new(0.32f, 0.34f, 0.40f, 1.0f);
    public static readonly Vector4 ModeHybridBg = new(0.45f, 0.16f, 0.42f, 0.96f);
    public static readonly Vector4 ModeNativeBg = new(0.16f, 0.36f, 0.56f, 0.96f);
    public static readonly Vector4 CyanHover = new(0.15f, 0.90f, 1.0f, 1.0f);

    public static readonly Vector4 SustainBadge = new(1.0f, 0.74f, 0.26f, 1.0f);
    public static readonly Vector4 PluckBadge = new(0.35f, 0.92f, 0.58f, 1.0f);
    public static readonly Vector4 HammerOn = new(0.24f, 0.92f, 0.48f, 1.0f);

    public static readonly Vector4 FolderIcon = new(1.0f, 0.78f, 0.28f, 1.0f);
    public static readonly Vector4 MidiFileIcon = new(0.45f, 0.80f, 1.0f, 1.0f);
    public static readonly Vector4 FavoriteStar = new(1.0f, 0.80f, 0.24f, 1.0f);
    public static readonly Vector4 PinnedActive = new(0.35f, 0.86f, 0.96f, 1.0f);

    public static readonly Vector4 PlayBg = new(0.14f, 0.48f, 0.30f, 0.96f);
    public static readonly Vector4 PlayHover = new(0.18f, 0.58f, 0.36f, 1.0f);
    public static readonly Vector4 PlayActive = new(0.11f, 0.39f, 0.24f, 1.0f);
    public static readonly Vector4 PauseBg = new(0.68f, 0.45f, 0.12f, 0.96f);
    public static readonly Vector4 PauseHover = new(0.80f, 0.54f, 0.16f, 1.0f);
    public static readonly Vector4 PauseActive = new(0.58f, 0.38f, 0.10f, 1.0f);
}
