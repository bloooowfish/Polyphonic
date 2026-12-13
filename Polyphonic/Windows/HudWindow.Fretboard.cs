using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow
{
    private const int MaxDiagramFrets = 15;

    private void DrawCollapsibleFretboard(ResolvedChord? resolved)
    {
        if (!ImGui.CollapsingHeader("Fretboard Diagram (Frets 0-15)###HudFretboardHeader"))
            return;

        var availWidth = MathF.Max(300f, ImGui.GetContentRegionAvail().X);
        const float boardHeight = 132f;
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(pos, new Vector2(pos.X + availWidth, pos.Y + boardHeight), ImGui.GetColorU32(new Vector4(0.08f, 0.07f, 0.06f, 0.94f)), 4f);
        drawList.AddRect(pos, new Vector2(pos.X + availWidth, pos.Y + boardHeight), ImGui.GetColorU32(WedgeNormalBorder), 4f);

        const float leftPad = 32f;
        const float rightPad = 14f;
        const float topPad = 20f;
        const float bottomPad = 16f;
        var fretSpanW = MathF.Max(150f, availWidth - leftPad - rightPad);
        var fretStep = fretSpanW / MaxDiagramFrets;
        var nutX = pos.X + leftPad;
        var topY = pos.Y + topPad;
        var bottomY = pos.Y + boardHeight - bottomPad;
        var rowStep = (bottomY - topY) / (PitchConstants.StringCount - 1);

        // Nut + frets 1..15.
        drawList.AddLine(new Vector2(nutX, topY - 2f), new Vector2(nutX, bottomY + 2f), ImGui.GetColorU32(new Vector4(0.90f, 0.88f, 0.82f, 0.95f)), 3.0f);
        for (var f = 1; f <= MaxDiagramFrets; f++)
        {
            var x = nutX + (f * fretStep);
            drawList.AddLine(new Vector2(x, topY), new Vector2(x, bottomY), ImGui.GetColorU32(new Vector4(0.45f, 0.45f, 0.48f, 0.65f)), 1.0f);
            if (f is 1 or 3 or 5 or 7 or 9 or 12 or 15)
            {
                var fText = f.ToString(CultureInfo.InvariantCulture);
                var ts = ImGui.CalcTextSize(fText);
                drawList.AddText(new Vector2(x - (fretStep * 0.5f) - (ts.X * 0.5f), pos.Y + 3f), ImGui.GetColorU32(UiPalette.Muted), fText);
            }
        }

        // Fretboard inlays.
        var inlayColor = ImGui.GetColorU32(new Vector4(0.75f, 0.78f, 0.85f, 0.25f));
        var midY = (topY + bottomY) * 0.5f;
        foreach (var inlayFret in new[] { 3, 5, 7, 9, 15 })
        {
            var ix = nutX + ((inlayFret - 0.5f) * fretStep);
            drawList.AddCircleFilled(new Vector2(ix, midY), 3.5f, inlayColor, 12);
        }
        var x12 = nutX + (11.5f * fretStep);
        drawList.AddCircleFilled(new Vector2(x12, topY + rowStep * 1.5f), 3.5f, inlayColor, 12);
        drawList.AddCircleFilled(new Vector2(x12, topY + rowStep * 3.5f), 3.5f, inlayColor, 12);

        // Capo bar.
        var capo = resolved?.EffectiveCapo ?? this.configuration.Capo;
        if (capo > 0 && capo <= MaxDiagramFrets)
        {
            var capoX = nutX + ((capo - 0.5f) * fretStep);
            drawList.AddRectFilled(
                new Vector2(capoX - 3f, topY - 4f),
                new Vector2(capoX + 3f, bottomY + 4f),
                ImGui.GetColorU32(new Vector4(0.95f, 0.72f, 0.20f, 0.85f)),
                2f);
        }

        // Strings (ordered consistently with FlipStringOrder).
        for (var displayRow = 0; displayRow < PitchConstants.StringCount; displayRow++)
        {
            var stringIdx = this.GetStringIndexForDisplayRow(displayRow);
            var y = topY + (displayRow * rowStep);
            var thickness = 1.0f + ((PitchConstants.StringCount - 1 - stringIdx) * 0.25f);
            drawList.AddLine(new Vector2(nutX, y), new Vector2(nutX + fretSpanW, y), ImGui.GetColorU32(new Vector4(0.74f, 0.76f, 0.80f, 0.70f)), thickness);
        }

        // Fretted dots, open markers, muted X, root highlight, hammer-on markers.
        if (resolved is not null)
        {
            var rootIdx = -1;
            for (var i = 0; i < PitchConstants.StringCount; i++)
            {
                if (!resolved.Strings[i].IsMuted)
                {
                    rootIdx = i;
                    break;
                }
            }

            for (var displayRow = 0; displayRow < PitchConstants.StringCount; displayRow++)
            {
                var stringIdx = this.GetStringIndexForDisplayRow(displayRow);
                var rs = resolved.Strings[stringIdx];
                var y = topY + (displayRow * rowStep);

                if (rs.IsMuted)
                {
                    drawList.AddText(new Vector2(pos.X + 10f, y - 7f), ImGui.GetColorU32(StringMutedColor), "x");
                    continue;
                }

                var absFret = capo > 0 ? rs.Fret + capo : rs.Fret;
                var isRoot = stringIdx == rootIdx;
                if (absFret <= 0)
                {
                    var openCol = ImGui.GetColorU32(rs.IsHammerOn ? UiPalette.HammerOn : (isRoot ? MagentaActiveBorder : UiPalette.PluckBadge));
                    drawList.AddCircle(new Vector2(pos.X + 14f, y), 5f, openCol, 16, 1.8f);
                }
                else
                {
                    var clampedFret = Math.Clamp(absFret, 1, MaxDiagramFrets);
                    var dotX = nutX + ((clampedFret - 0.5f) * fretStep);
                    var fillVec = rs.IsHammerOn
                        ? UiPalette.HammerOn
                        : (isRoot ? MagentaActiveFill : new Vector4(0.24f, 0.68f, 0.96f, 0.95f));
                    drawList.AddCircleFilled(new Vector2(dotX, y), 6.5f, ImGui.GetColorU32(fillVec), 16);
                    if (isRoot)
                        drawList.AddCircle(new Vector2(dotX, y), 8.2f, ImGui.GetColorU32(UiPalette.Warn), 16, 1.4f);

                    var fretLabel = rs.Fret.ToString(CultureInfo.InvariantCulture);
                    var fSize = ImGui.CalcTextSize(fretLabel);
                    drawList.AddText(new Vector2(dotX - (fSize.X * 0.5f), y - (fSize.Y * 0.5f)), ImGui.GetColorU32(new Vector4(0.05f, 0.05f, 0.07f, 1f)), fretLabel);
                }
            }
        }

        ImGui.Dummy(new Vector2(availWidth, boardHeight));
    }

    private static string FormatFretsCompact(int[] frets)
    {
        var parts = new string[PitchConstants.StringCount];
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            var f = i < frets.Length ? frets[i] : -1;
            parts[i] = f < 0 ? "x" : f.ToString(CultureInfo.InvariantCulture);
        }

        return string.Join(" ", parts);
    }
}
