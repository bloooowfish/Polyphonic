using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Polls Dalamud IKeyState on the framework thread and translates left-hand chord designation,
/// quality modifiers, hammer-on shifts, and right-hand string plucks/strums into IDispatchController actions.
/// Guards strictly against chat/ImGui text input focus and non-performing state.
/// </summary>
public sealed class InputCaptureService
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly Dictionary<VirtualKey, bool> previousKeyState = new();
    private readonly ConsumedKeyTracker consumedKeys = new();
    private readonly int[] activeKeyboardKeyMidis = new int[PitchConstants.NoteCount];

    private bool wasPerformingAndArmed;
    private bool wasAnyChordHeld;
    private PlayMode? lastPolledPlayMode;

    public InputCaptureService(Configuration configuration, IDispatchController controller)
    {
        this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        this.controller = controller ?? throw new ArgumentNullException(nameof(controller));
        Array.Fill(this.activeKeyboardKeyMidis, -1);
    }

    public void ResetTracking()
    {
        this.previousKeyState.Clear();
        this.consumedKeys.Clear();
        ReleaseAllHeldKeyboardKeys();
        this.wasPerformingAndArmed = false;
        this.wasAnyChordHeld = false;
        this.lastPolledPlayMode = null;
    }

    public void Update()
    {
        var keyState = PluginServices.KeyState;
        if (keyState == null)
            return;

        if (PluginServices.ClientState is { IsLoggedIn: false })
        {
            ResetTracking();
            return;
        }

        this.consumedKeys.PruneReleased(IsPhysicalKeyDown);

        var bridge = this.controller.NativeBridge;
        if (bridge.IsTextInputActive)
        {
            if (this.wasPerformingAndArmed)
            {
                if (this.controller.RuntimeState.ActiveModifiers != ChordQualityModifier.None)
                    this.controller.SetModifiers(ChordQualityModifier.None);
                if (this.controller.RuntimeState.HammerOnSemitones != 0)
                    this.controller.SetHammerOn(0);
            }

            ResetTracking();
            return;
        }

        var keys = this.configuration.Keybinds;
        var isPerforming = bridge.IsPerforming;
        var canCapture = isPerforming || this.configuration.AllowLocalPlayOutsidePerform;

        // Allow ArmToggle while performing or when local play outside Perform mode is enabled.
        if (canCapture && IsJustPressed(keys.ArmToggle))
            this.controller.ToggleArmed();
        else if (!canCapture)
            TrackKey(keys.ArmToggle);

        var isPerformingAndArmed = canCapture && this.controller.RuntimeState.IsArmed;
        if (!isPerformingAndArmed)
        {
            if (this.wasPerformingAndArmed)
            {
                if (this.controller.RuntimeState.ActiveModifiers != ChordQualityModifier.None)
                    this.controller.SetModifiers(ChordQualityModifier.None);
                if (this.controller.RuntimeState.HammerOnSemitones != 0)
                    this.controller.SetHammerOn(0);
            }

            this.wasPerformingAndArmed = false;
            this.wasAnyChordHeld = false;
            this.lastPolledPlayMode = null;
            ReleaseAllHeldKeyboardKeys();
            SnapshotInactiveKeys(keys);
            return;
        }

        this.wasPerformingAndArmed = true;

        if (IsJustPressed(keys.ModeToggle))
            this.controller.TogglePlayMode();

        if (this.lastPolledPlayMode != this.configuration.PlayMode)
        {
            ReleaseAllHeldKeyboardKeys();
            this.wasAnyChordHeld = false;
            this.lastPolledPlayMode = this.configuration.PlayMode;
        }

        if (this.configuration.PlayMode == PlayMode.Keyboard)
        {
            UpdateKeyboardMode(keys);
            return;
        }

        // Page navigation
        if (IsJustPressed(keys.PagePrev))
            this.controller.SelectPage(this.controller.RuntimeState.ActivePageIndex - 1);
        if (IsJustPressed(keys.PageNext))
            this.controller.SelectPage(this.controller.RuntimeState.ActivePageIndex + 1);

        // Capo adjustments
        if (IsJustPressed(keys.CapoDown))
            this.controller.AdjustCapo(-1);
        if (IsJustPressed(keys.CapoUp))
            this.controller.AdjustCapo(1);

        // Left-hand chord designation (Latch vs Hold)
        var anyChordHeld = false;
        if (this.configuration.LatchChords)
        {
            anyChordHeld = true;
            for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
            {
                if (IsJustPressed(keys.GetChordSlotKey(i)))
                    this.controller.SelectChordSlot(i);
            }
        }
        else
        {
            var justPressedSlot = -1;
            var firstHeldSlot = -1;
            for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
            {
                var vk = keys.GetChordSlotKey(i);
                var down = IsKeyDownAndTrack(vk, out var justPressed);
                if (down)
                {
                    anyChordHeld = true;
                    if (firstHeldSlot < 0)
                        firstHeldSlot = i;
                    if (justPressed)
                        justPressedSlot = i;
                }
            }

            if (justPressedSlot >= 0)
                this.controller.SelectChordSlot(justPressedSlot);
            else if (firstHeldSlot >= 0 && !IsKeyDownOnly(keys.GetChordSlotKey(this.controller.RuntimeState.ActiveSlotIndex)))
                this.controller.SelectChordSlot(firstHeldSlot);
        }

        if (!this.configuration.LatchChords && this.wasAnyChordHeld && !anyChordHeld && this.configuration.ChordTransition != ChordTransitionMode.Seamless)
            this.controller.TriggerSoftDamp();

        this.wasAnyChordHeld = anyChordHeld;

        // Held quality modifiers
        var modifiers = ChordQualityModifier.None;
        if (IsKeyDownOnly(keys.ModMinor)) modifiers |= ChordQualityModifier.Minor;
        if (IsKeyDownOnly(keys.ModDom7)) modifiers |= ChordQualityModifier.Dom7;
        if (IsKeyDownOnly(keys.ModMaj7)) modifiers |= ChordQualityModifier.Maj7;
        if (IsKeyDownOnly(keys.ModSus4)) modifiers |= ChordQualityModifier.Sus4;
        if (IsKeyDownOnly(keys.ModAdd9)) modifiers |= ChordQualityModifier.Add9;
        if (IsKeyDownOnly(keys.ModPower5)) modifiers |= ChordQualityModifier.Power5;

        if (modifiers != this.controller.RuntimeState.ActiveModifiers)
            this.controller.SetModifiers(modifiers);

        // Held hammer-on (+1, +2, or +3 when both held)
        var hammerOn = 0;
        if (IsKeyDownOnly(keys.HammerOn1)) hammerOn += 1;
        if (IsKeyDownOnly(keys.HammerOn2)) hammerOn += 2;
        if (hammerOn != this.controller.RuntimeState.HammerOnSemitones)
            this.controller.SetHammerOn(hammerOn);

        // Right-hand string plucks & strumming (track releases even if chord grip was released)
        for (var s = 0; s < PitchConstants.StringCount; s++)
        {
            IsKeyDownAndTrack(keys.GetStringKey(s), out var pressed, out var released);
            if (anyChordHeld && pressed)
                this.controller.TriggerPluck(s, holdControlled: true);
            else if (released)
                this.controller.ReleasePluck(s);
        }

        var downHeld = IsKeyDownAndTrack(keys.DownStrum, out var downPressed, out var downReleased);
        var upHeld = IsKeyDownAndTrack(keys.UpStrum, out var upPressed, out var upReleased);

        var mouseCaptured = IsMouseCapturedByImGui();
        bool lmbHeld = false, lmbPressed = false, lmbReleased = false;
        bool rmbHeld = false, rmbPressed = false, rmbReleased = false;
        if (this.configuration.CaptureMouseStrums && !mouseCaptured)
        {
            lmbHeld = IsKeyDownAndTrack(VirtualKey.LBUTTON, out lmbPressed, out lmbReleased);
            rmbHeld = IsKeyDownAndTrack(VirtualKey.RBUTTON, out rmbPressed, out rmbReleased);
        }
        else
        {
            IsKeyDownAndTrack(VirtualKey.LBUTTON, out _, out lmbReleased);
            IsKeyDownAndTrack(VirtualKey.RBUTTON, out _, out rmbReleased);
        }

        if (anyChordHeld)
        {
            if (downPressed)
                this.controller.TriggerStrum(StrumDirection.Down, holdControlled: true);
            if (upPressed)
                this.controller.TriggerStrum(StrumDirection.Up, holdControlled: true);
            if (lmbPressed)
                this.controller.TriggerStrum(StrumDirection.Down, holdControlled: true);
            if (rmbPressed)
                this.controller.TriggerStrum(StrumDirection.Up, holdControlled: true);
        }

        var anyStrumStillHeld = downHeld || upHeld || lmbHeld || rmbHeld;
        if ((downReleased || upReleased || lmbReleased || rmbReleased) && !anyStrumStillHeld)
            this.controller.ReleaseStrum();

        if (IsJustPressed(keys.PalmMute))
            this.controller.TriggerPalmMute();

        this.ConsumeFretModeKeys(keys);
    }

    private void SnapshotInactiveKeys(KeybindConfig keys)
    {
        for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
            TrackKey(keys.GetChordSlotKey(i));
        for (var s = 0; s < PitchConstants.StringCount; s++)
            TrackKey(keys.GetStringKey(s));

        TrackKey(keys.PagePrev);
        TrackKey(keys.PageNext);
        TrackKey(keys.CapoDown);
        TrackKey(keys.CapoUp);
        TrackKey(keys.DownStrum);
        TrackKey(keys.UpStrum);
        TrackKey(keys.PalmMute);
        TrackKey(keys.ModeToggle);
        TrackKey(VirtualKey.LBUTTON);
        TrackKey(VirtualKey.RBUTTON);
        var kbKeys = KeyboardKeyMap.Keys;
        for (var i = 0; i < kbKeys.Length; i++)
            TrackKey(kbKeys[i]);
    }

    private void UpdateKeyboardMode(KeybindConfig keys)
    {
        var minOct = this.configuration.UnlockExtendedLocalRange ? -3 : -1;
        var maxOct = this.configuration.UnlockExtendedLocalRange ? 3 : 1;
        var minMidi = this.configuration.UnlockExtendedLocalRange ? 0 : PitchConstants.MinMidi;
        var maxMidi = this.configuration.UnlockExtendedLocalRange ? PitchConstants.MidiNoteCount - 1 : PitchConstants.MaxMidi;

        if (IsJustPressed(keys.CapoDown))
        {
            this.configuration.KeyboardOctaveShift = Math.Clamp(this.configuration.KeyboardOctaveShift - 1, minOct, maxOct);
            this.configuration.Save();
        }

        if (IsJustPressed(keys.CapoUp))
        {
            this.configuration.KeyboardOctaveShift = Math.Clamp(this.configuration.KeyboardOctaveShift + 1, minOct, maxOct);
            this.configuration.Save();
        }

        var kbKeys = KeyboardKeyMap.Keys;
        for (var offset = 0; offset < kbKeys.Length; offset++)
        {
            var vk = kbKeys[offset];
            IsKeyDownAndTrack(vk, out var pressed, out var released);
            if (pressed)
            {
                var midi = Math.Clamp(
                    PitchConstants.MinMidi + offset + (this.configuration.KeyboardOctaveShift * 12),
                    minMidi,
                    maxMidi);
                this.activeKeyboardKeyMidis[offset] = midi;
                this.controller.TriggerKeyboardNote(midi, holdControlled: true);
            }
            else if (released && this.activeKeyboardKeyMidis[offset] >= 0)
            {
                var prevMidi = this.activeKeyboardKeyMidis[offset];
                this.activeKeyboardKeyMidis[offset] = -1;
                this.controller.ReleaseKeyboardNote(prevMidi);
            }
        }

        if (IsJustPressed(keys.PalmMute))
            this.controller.TriggerPalmMute();

        if (this.configuration.ConsumePluginKeybindsWhenArmed)
        {
            this.ConsumeBoundKeyIfDown(keys.ModeToggle);
            this.ConsumeBoundKeyIfDown(keys.CapoDown);
            this.ConsumeBoundKeyIfDown(keys.CapoUp);
            this.ConsumeBoundKeyIfDown(keys.PalmMute);
            for (var i = 0; i < kbKeys.Length; i++)
                this.ConsumeBoundKeyIfDown(kbKeys[i]);
        }
    }

    private void ConsumeFretModeKeys(KeybindConfig keys)
    {
        if (!this.configuration.ConsumePluginKeybindsWhenArmed)
            return;

        for (var i = 0; i < PitchConstants.SlotsPerPage; i++)
            this.ConsumeBoundKeyIfDown(keys.GetChordSlotKey(i));
        for (var s = 0; s < PitchConstants.StringCount; s++)
            this.ConsumeBoundKeyIfDown(keys.GetStringKey(s));

        this.ConsumeBoundKeyIfDown(keys.PagePrev);
        this.ConsumeBoundKeyIfDown(keys.PageNext);
        this.ConsumeBoundKeyIfDown(keys.ModMinor);
        this.ConsumeBoundKeyIfDown(keys.ModDom7);
        this.ConsumeBoundKeyIfDown(keys.ModMaj7);
        this.ConsumeBoundKeyIfDown(keys.ModSus4);
        this.ConsumeBoundKeyIfDown(keys.ModAdd9);
        this.ConsumeBoundKeyIfDown(keys.ModPower5);
        this.ConsumeBoundKeyIfDown(keys.HammerOn1);
        this.ConsumeBoundKeyIfDown(keys.HammerOn2);
        this.ConsumeBoundKeyIfDown(keys.CapoDown);
        this.ConsumeBoundKeyIfDown(keys.CapoUp);
        this.ConsumeBoundKeyIfDown(keys.DownStrum);
        this.ConsumeBoundKeyIfDown(keys.UpStrum);
        this.ConsumeBoundKeyIfDown(keys.PalmMute);
        this.ConsumeBoundKeyIfDown(keys.ModeToggle);
    }

    private void ConsumeBoundKeyIfDown(VirtualKey vk)
    {
        if (!this.configuration.ConsumePluginKeybindsWhenArmed ||
            vk is VirtualKey.NO_KEY or VirtualKey.LBUTTON or VirtualKey.RBUTTON or VirtualKey.ESCAPE or VirtualKey.RETURN)
        {
            return;
        }

        if (vk == this.configuration.Keybinds.ArmToggle)
            return;

        if (this.IsRawDalamudKeyDown(vk))
        {
            try
            {
                PluginServices.KeyState?.SetRawValue(vk, 0);
                this.consumedKeys.MarkConsumed(vk);
            }
            catch
            {
                // Ignore invalid/unmapped VK during raw clear.
            }
        }
    }

    private void ReleaseAllHeldKeyboardKeys()
    {
        for (var i = 0; i < this.activeKeyboardKeyMidis.Length; i++)
        {
            var prevMidi = this.activeKeyboardKeyMidis[i];
            if (prevMidi >= 0)
            {
                this.activeKeyboardKeyMidis[i] = -1;
                this.controller.ReleaseKeyboardNote(prevMidi);
            }
        }
    }

    private static bool IsMouseCapturedByImGui()
    {
        try
        {
            var io = ImGui.GetIO();
            return io.IsNull || io.WantCaptureMouse;
        }
        catch
        {
            return true;
        }
    }

    private void TrackKey(VirtualKey vk)
    {
        if (vk == VirtualKey.NO_KEY)
            return;

        this.previousKeyState[vk] = IsKeyDownOnly(vk);
    }

    private bool IsJustPressed(VirtualKey vk)
    {
        IsKeyDownAndTrack(vk, out var justPressed);
        return justPressed;
    }

    private bool IsKeyDownAndTrack(VirtualKey vk, out bool justPressed)
        => IsKeyDownAndTrack(vk, out justPressed, out _);

    private bool IsKeyDownAndTrack(VirtualKey vk, out bool justPressed, out bool justReleased)
    {
        justPressed = false;
        justReleased = false;
        if (vk == VirtualKey.NO_KEY)
            return false;

        var isDown = IsKeyDownOnly(vk);
        this.previousKeyState.TryGetValue(vk, out var wasDown);
        this.previousKeyState[vk] = isDown;

        justPressed = isDown && !wasDown;
        justReleased = !isDown && wasDown;
        return isDown;
    }

    private bool IsKeyDownOnly(VirtualKey vk)
        => this.consumedKeys.IsDown(vk, this.IsRawDalamudKeyDown(vk), IsPhysicalKeyDown);

    private bool IsRawDalamudKeyDown(VirtualKey vk)
    {
        if (vk == VirtualKey.NO_KEY)
            return false;

        var keyState = PluginServices.KeyState;
        if (keyState == null)
            return false;

        try
        {
            return keyState.IsVirtualKeyValid(vk) && keyState[vk];
        }
        catch
        {
            return false;
        }
    }

    private static bool IsPhysicalKeyDown(VirtualKey vk)
    {
        if (vk == VirtualKey.NO_KEY || !OperatingSystem.IsWindows())
            return false;

        var hwnd = GetForegroundWindow();
        if (hwnd == 0)
            return false;

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        if (pid != (uint)Environment.ProcessId)
            return false;

        return (GetAsyncKeyState((int)vk) & 0x8000) != 0;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);
}
