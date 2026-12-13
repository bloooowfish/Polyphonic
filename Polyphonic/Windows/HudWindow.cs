using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Windowing;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow : Window, IDisposable
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly Action openConfigAction;
    private readonly Action openMidiTabAction;
    private readonly Stopwatch animWatch = Stopwatch.StartNew();
    private readonly PickSwipeEngine pickSwipe = new();
    private readonly float[] stringWaveSign = [1f, 1f, 1f, 1f, 1f, 1f];
    private double lastDrawMs;
    private bool swipingOnCompact;

    public HudWindow(
        Configuration configuration,
        IDispatchController controller,
        Action openConfigAction,
        Action openMidiTabAction)
        : base("Polyphonic — Guitar###PolyphonicHud", ImGuiWindowFlags.None, forceMainWindow: true)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.openConfigAction = openConfigAction;
        this.openMidiTabAction = openMidiTabAction;

        this.Size = new Vector2(520f, 670f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(360f, 190f),
            MaximumSize = new Vector2(1200f, 1200f),
        };
    }

    public override void PreDraw()
    {
        this.WindowName = $"{Loc.T("win.hud")}###PolyphonicHud";
        PolyTheme.PushForWindow();
    }

    public override void PostDraw() => PolyTheme.PopForWindow();

    public void Dispose()
        => this.pickSwipe.Reset();

    public override void OnClose()
        => this.pickSwipe.Reset();

    public override void Draw()
    {
        PolyTheme.TitleBarAccent();
        using var content = PolyTheme.WindowContent();

        var state = this.controller.RuntimeState;
        var preset = this.controller.ActivePreset;
        var resolved = state.LastResolvedChord;
        var nowMs = this.animWatch.Elapsed.TotalMilliseconds;
        var frameDtMs = this.lastDrawMs > 0 ? Math.Max(0.0, nowMs - this.lastDrawMs) : 16.0;
        this.lastDrawMs = nowMs;

        this.DrawQuickToolbar(state, preset);
        ImGui.Separator();

        this.DrawPageBar(state, preset, resolved);
        ImGui.Spacing();

        if (this.configuration.CompactHudMode)
            this.DrawCompactStrip(state, preset, resolved, nowMs, frameDtMs);
        else
            this.DrawRadialWheelWithInnerStrings(state, preset, resolved, nowMs, frameDtMs);

        ImGui.Spacing();
        this.DrawStrumActionBar(resolved);

        if (!this.configuration.CompactHudMode)
        {
            ImGui.Spacing();
            this.DrawCollapsibleFretboard(resolved);
        }

        if (this.controller.MidiSequencer.LoadedSong != null)
        {
            ImGui.Spacing();
            ImGui.Separator();
            MidiMiniTransportBar.Draw(
                this.controller,
                this.openMidiTabAction,
                "HudMidi",
                showWhenNoSong: false,
                seekWidth: 130f,
                showSpeedSlider: false);
        }

        if (!string.IsNullOrWhiteSpace(state.LastError))
        {
            ImGui.Spacing();
            ImGui.TextColored(UiPalette.Error, state.LastError);
        }
    }

    private void DrawQuickToolbar(PerformanceRuntimeState state, SongPreset preset)
    {
        // Row 1: Input ON/OFF LED pill, Guitar/Keys mode switch, right-side view/order/config icons.
        var armKeyText = FormatVirtualKeyShort(this.configuration.Keybinds.ArmToggle);
        var armLabel = state.IsArmed
            ? Loc.Tf("common.input_on_short", armKeyText)
            : Loc.Tf("common.input_off_short", armKeyText);
        var perfText = state.IsPerforming ? Loc.T("common.perf_active") : Loc.T("common.perf_inactive");
        if (PolyWidgets.StatusDotButton(
                "##HudArm",
                armLabel,
                state.IsArmed,
                PolyTheme.Success,
                0f,
                Loc.Tf("common.input_tip", perfText)))
        {
            this.controller.ToggleArmed();
        }

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        string[] playModeLabels = [Loc.T("mode.fret_short"), Loc.T("mode.keys_short")];
        var playModeIdx = this.configuration.PlayMode == PlayMode.Keyboard ? 1 : 0;
        var modeSegW = MathF.Min(PolyTheme.Px(132f), MathF.Max(PolyTheme.Px(96f), ImGui.GetContentRegionAvail().X * 0.34f));
        if (PolyWidgets.SegmentedControl("##HudPlayModeSeg", playModeLabels, ref playModeIdx, modeSegW))
        {
            this.controller.SetPlayMode(playModeIdx == 1 ? PlayMode.Keyboard : PlayMode.Fret);
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Tf("hud.tip.open_keys", FormatVirtualKeyShort(this.configuration.Keybinds.ModeToggle)));

        var iconBtnSize = new Vector2(ImGui.GetFrameHeight());
        var orderText = this.configuration.FlipStringOrder ? Loc.T("hud.order_6to1") : Loc.T("hud.order_1to6");
        var orderBtnW = ImGui.CalcTextSize(orderText).X + (ImGui.GetStyle().FramePadding.X * 2f);
        var rightTotalW = (iconBtnSize.X * 2f) + orderBtnW + PolyTheme.Px(10f);
        var availRight = ImGui.GetContentRegionAvail().X;
        if (availRight > rightTotalW)
            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - rightTotalW);
        else
            ImGui.SameLine();

        if (ImGuiComponents.IconButton(
                "HudViewToggle",
                this.configuration.CompactHudMode ? FontAwesomeIcon.DotCircle : FontAwesomeIcon.Bars,
                iconBtnSize))
        {
            this.configuration.CompactHudMode = !this.configuration.CompactHudMode;
            this.pickSwipe.Reset();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(this.configuration.CompactHudMode ? Loc.T("hud.tip.view_wheel") : Loc.T("hud.tip.view_compact"));

        ImGui.SameLine(0f, PolyTheme.Px(4f));
        if (ImGui.Button($"{orderText}##HudOrder"))
        {
            this.configuration.FlipStringOrder = !this.configuration.FlipStringOrder;
            this.pickSwipe.Reset();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(this.configuration.FlipStringOrder ? Loc.T("hud.tip.order_6to1") : Loc.T("hud.tip.order_1to6"));

        ImGui.SameLine(0f, PolyTheme.Px(4f));
        if (ImGuiComponents.IconButton("HudOpenConfig", FontAwesomeIcon.Cog, iconBtnSize))
            this.openConfigAction();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("common.open_config"));

        // Row 2: Unified Capo stepper, Sustain segmented control, and Poly/Vanilla toggle.
        var capoSign = this.configuration.Capo > 0 ? "+" : string.Empty;
        var capoDelta = PolyWidgets.Stepper(
            "##HudCapoStepper",
            Loc.Tf("hud.capo_lbl", capoSign, this.configuration.Capo),
            Loc.T("hud.tip.capo_down"),
            Loc.T("hud.tip.capo_up"));
        if (capoDelta != 0)
        {
            this.controller.AdjustCapo(capoDelta);
            this.configuration.Save();
        }

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        string[] sustainLabels =
        [
            Loc.T("mode.sustain.let_ring"),
            Loc.T("mode.sustain.hold"),
            Loc.T("mode.sustain.gate"),
        ];
        var sustainIdx = (int)this.configuration.SustainMode;
        var isHybrid = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid;
        var modeLabel = isHybrid ? Loc.T("mode.poly_short") : Loc.T("mode.vanilla_short");
        var modeBtnW = ImGui.CalcTextSize(modeLabel).X + (ImGui.GetStyle().FramePadding.X * 2f) + PolyTheme.Px(8f);
        var sustainSegW = Math.Clamp(ImGui.GetContentRegionAvail().X - modeBtnW, PolyTheme.Px(140f), PolyTheme.Px(240f));

        if (PolyWidgets.SegmentedControl("##HudSustainSeg", sustainLabels, ref sustainIdx, sustainSegW))
        {
            this.controller.SetSustainMode((SustainMode)sustainIdx);
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(this.configuration.SustainMode switch
            {
                SustainMode.LetRing => Loc.T("hud.tip.sustain_let_ring"),
                SustainMode.HoldToSustain => Loc.T("hud.tip.sustain_hold"),
                _ => Loc.Tf("hud.tip.sustain_gate", this.configuration.AutoReleaseGateMs),
            });
        }

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        ImGui.PushStyleColor(ImGuiCol.Button, isHybrid ? UiPalette.ModeHybridBg : UiPalette.ModeNativeBg);
        if (ImGui.Button($"{modeLabel}##HudMode"))
        {
            var next = isHybrid ? DispatchMode.VanillaNetwork : DispatchMode.LocalPolyphonicHybrid;
            this.controller.SetDispatchMode(next);
            this.configuration.Save();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("hud.tip.dispatch_toggle"));

        // Row 3: Categorized instrument switcher and live modifiers (if any held).
        var instruments = this.controller.NativeBridge.Instruments;
        if (instruments.Count > 0)
        {
            var pickerW = MathF.Min(PolyTheme.Px(240f), MathF.Max(PolyTheme.Px(140f), ImGui.GetContentRegionAvail().X * 0.65f));
            if (PolyWidgets.InstrumentPicker("##HudInstPicker", instruments, this.configuration.SelectedInstrumentRowId, out var nextRowId, pickerW))
            {
                this.controller.SetSelectedInstrument(nextRowId);
                this.configuration.Save();
            }
        }
        else
        {
            var instrumentInfo = this.controller.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
            var instName = instrumentInfo?.Name ?? $"{preset.Instrument} (#{this.configuration.SelectedInstrumentRowId})";
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(UiPalette.Muted, instName);
        }

        if (state.ActiveModifiers != ChordQualityModifier.None || state.HammerOnSemitones > 0)
        {
            ImGui.SameLine(0f, PolyTheme.Px(8f));
            var modText = string.Empty;
            if (state.ActiveModifiers != ChordQualityModifier.None)
                modText += $"{state.ActiveModifiers} ";
            if (state.HammerOnSemitones > 0)
                modText += $"HO+{state.HammerOnSemitones}";
            PolyWidgets.PillBadge(modText.Trim(), UiPalette.HammerOn);
        }
    }

    private void DrawPageBar(PerformanceRuntimeState state, SongPreset preset, ResolvedChord? resolved)
    {
        var pageCount = Math.Clamp(preset.Pages.Count, 1, PitchConstants.MaxPageCount);
        var activePage = Math.Clamp(state.ActivePageIndex, 0, pageCount - 1);

        if (ImGui.Button($"{Loc.T("hud.page.prev")}##HudPagePrev"))
        {
            var prev = (activePage - 1 + pageCount) % pageCount;
            this.controller.SelectPage(prev);
        }

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(PolyTheme.Px(6f), ImGui.GetStyle().FramePadding.Y));
        for (var i = 0; i < pageCount; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, PolyTheme.Px(3f));

            var isCurrent = i == activePage;
            ImGui.PushStyleColor(
                ImGuiCol.Text,
                isCurrent ? MagentaActiveBorder : UiPalette.Muted);
            if (ImGui.Button($"{(isCurrent ? "●" : "○")}##HudPageDot_{i}"))
                this.controller.SelectPage(i);
            ImGui.PopStyleColor();

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.Tf("hud.page.tip", i + 1, preset.Pages[i].Name));
        }
        ImGui.PopStyleVar();

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        if (ImGui.Button($"{Loc.T("hud.page.next")}##HudPageNext"))
        {
            var next = (activePage + 1) % pageCount;
            this.controller.SelectPage(next);
        }

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        ImGui.AlignTextToFramePadding();
        var chordName = resolved?.Label ?? "-";
        ImGui.TextUnformatted(Loc.Tf("hud.page.counter", activePage + 1, pageCount, preset.Pages[activePage].Name, chordName));
    }

    private void DrawStrumActionBar(ResolvedChord? resolved)
    {
        var downKey = FormatVirtualKeyShort(this.configuration.Keybinds.DownStrum);
        var upKey = FormatVirtualKeyShort(this.configuration.Keybinds.UpStrum);
        var muteKey = FormatVirtualKeyShort(this.configuration.Keybinds.PalmMute);

        if (ImGui.Button($"{Loc.Tf("hud.btn.down_strum", downKey)}##HudDownStrum"))
            this.controller.TriggerStrum(StrumDirection.Down);

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.Tf("hud.btn.up_strum", upKey)}##HudUpStrum"))
            this.controller.TriggerStrum(StrumDirection.Up);

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.Tf("hud.btn.mute", muteKey)}##HudPalmMute"))
            this.controller.TriggerPalmMute();

        if (resolved is { HasFoldedStrings: true })
        {
            ImGui.SameLine();
            ImGui.TextColored(UiPalette.Warn, Loc.T("hud.folded_badge"));
        }
    }

    internal static string FormatVirtualKeyShort(VirtualKey key)
    {
        if (key == VirtualKey.NO_KEY)
            return "-";

        var name = key.ToString();
        if (name.StartsWith("KEY_", StringComparison.Ordinal))
            return name[4..];
        return name switch
        {
            "SCROLL" => "ScrLk",
            "SPACE" => "Space",
            "BACK" => "Bksp",
            "OEM_MINUS" => "-",
            "OEM_PLUS" => "=",
            "OEM_4" => "[",
            "OEM_6" => "]",
            "OEM_3" => "`",
            _ => name,
        };
    }
}
