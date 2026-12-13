using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Events;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Polyphonic.Core;

namespace Polyphonic.Native;

/// <summary>
/// Safe native FFXIV Performance bridge:
/// - Resolves PerfMgr singleton &amp; functions via SigScanner (graceful degradation on mismatch).
/// - Hooks PerfMgr_PlayNote to suppress ONLY local player audio (isLocal != 0) when Mode B suppression is active.
/// - Hooks InputData.IsInputIdPressed/Down/Held &amp; IAddonLifecycle PreReceiveEvent to block native Performance keybinds (568..639) when armed.
/// - Enumerates Lumina Perform EXD rows with sustain flag (Perform.Unknown1) and PerformGroup tone indices.
/// </summary>
public sealed unsafe class NativePerformanceBridge : INativePerformanceBridge
{
    private delegate byte EnqueueNoteDelegate(nint perfMgr, int note);
    private delegate void SetToneDelegate(nint perfMgr, int toneIdx);
    private delegate void PlayNoteDelegate(nint perfMgr, nint chara, nint* handlePtr, int note, uint toneIdx, byte isLocal);
    private delegate byte IsInputIdDelegate(InputData* self, InputId inputId);

    private static readonly string[] VanillaPerformanceAddons =
    [
        PerformanceSignatures.AddonPerformanceMode,
        PerformanceSignatures.AddonPerformanceModeWide,
        "PerformanceToneChange",
        "PerformanceGamepadGuide",
    ];

    private readonly List<SignatureStatusEntry> signatureStatuses = [];
    private readonly List<PerformInstrumentInfo> instruments = [];
    private readonly Dictionary<uint, PerformInstrumentInfo> instrumentByRowId = [];
    private readonly HashSet<string> hiddenVanillaAddons = new(StringComparer.Ordinal);

    private nint perfMgrAddress;
    private int perfMgrFifoCountOffset = -1;
    private EnqueueNoteDelegate? enqueueNoteFunc;
    private SetToneDelegate? setToneFunc;

    private Hook<PlayNoteDelegate>? playNoteHook;
    private Hook<IsInputIdDelegate>? isInputIdPressedHook;
    private Hook<IsInputIdDelegate>? isInputIdDownHook;
    private Hook<IsInputIdDelegate>? isInputIdHeldHook;

    private bool addonListenersRegistered;
    private volatile bool suppressLocalNativeAudio;
    private volatile bool blockNativePerfInput;
    private bool disposed;

    public NativePerformanceBridge()
    {
        ResolveSignaturesAndHooks();
        RegisterAddonListeners();
        RefreshInstruments();
    }

    public bool IsReady => !this.disposed && this.perfMgrAddress != 0 && this.enqueueNoteFunc != null;
    public bool IsVanillaUiHidden => this.hiddenVanillaAddons.Count > 0;

    public bool IsPerforming
    {
        get
        {
            if (this.disposed)
                return false;

            try
            {
                if (PluginServices.Condition != null && PluginServices.Condition[ConditionFlag.Performing])
                    return true;

                var localPlayer = PluginServices.ObjectTable?.LocalPlayer;
                if (localPlayer != null && localPlayer.Address != 0)
                {
                    var chara = (Character*)localPlayer.Address;
                    return chara->Mode == CharacterModes.Performance;
                }
            }
            catch
            {
                // Ignore transient framework/zone-transition read issues.
            }

            return false;
        }
    }

    public bool IsTextInputActive
    {
        get
        {
            if (this.disposed)
                return false;

            try
            {
                var io = ImGui.GetIO();
                if (!io.IsNull && io.WantTextInput)
                    return true;

                var atk = RaptureAtkModule.Instance();
                if (atk != null && atk->IsTextInputActive())
                    return true;
            }
            catch
            {
                // Fall back to safe false when UI/ImGui is not initialized.
            }

            return false;
        }
    }

    public IReadOnlyList<PerformInstrumentInfo> Instruments => this.instruments;

    public PerformInstrumentInfo? GetInstrument(uint rowId)
        => this.instrumentByRowId.TryGetValue(rowId, out var info) ? info : null;

    public bool EnqueueNativeNote(byte wireNote)
    {
        if (this.disposed || this.perfMgrAddress == 0 || this.enqueueNoteFunc == null)
            return false;

        if (!this.IsPerforming)
            return false;

        // PerfMgr_EnqueueNote expects 0 for NoteOff, or 24..60 for NoteOn.
        // Map WireNoteOff (254) cleanly to 0 if a caller passes the wire constant directly.
        int arg = wireNote == PitchConstants.WireNoteOff ? 0 : wireNote;
        if (arg != 0 && !PerformanceSignatures.IsValidWireNote(arg))
            return false;

        try
        {
            return this.enqueueNoteFunc(this.perfMgrAddress, arg) != 0;
        }
        catch (Exception ex)
        {
            PluginServices.Log.Error(ex, "PerfMgr_EnqueueNote failed for arg {Arg}", arg);
            return false;
        }
    }

    public bool SetNativeTone(int toneIndex)
    {
        if (this.disposed || this.perfMgrAddress == 0 || this.setToneFunc == null)
            return false;

        if (toneIndex is < 0 or > 4)
            return false;

        try
        {
            this.setToneFunc(this.perfMgrAddress, toneIndex);
            return true;
        }
        catch (Exception ex)
        {
            PluginServices.Log.Error(ex, "PerfMgr_SetTone failed for toneIndex {ToneIndex}", toneIndex);
            return false;
        }
    }

    public void SetSuppressLocalNativeAudio(bool suppress)
        => this.suppressLocalNativeAudio = suppress;

    public void SetBlockNativePerformanceInput(bool block)
        => this.blockNativePerfInput = block;

    public void SetHideVanillaPerformanceUi(bool hide)
    {
        var gameGui = PluginServices.GameGui;
        if (gameGui == null)
        {
            if (!hide)
                this.hiddenVanillaAddons.Clear();
            return;
        }

        try
        {
            if (hide)
            {
                for (var i = 0; i < VanillaPerformanceAddons.Length; i++)
                {
                    var name = VanillaPerformanceAddons[i];
                    var ptr = (nint)gameGui.GetAddonByName(name, 1);
                    if (ptr == 0)
                        continue;

                    var addon = (AtkUnitBase*)ptr;
                    if (addon->RootNode != null && addon->RootNode->IsVisible())
                    {
                        addon->RootNode->ToggleVisibility(false);
                        this.hiddenVanillaAddons.Add(name);
                    }
                }
            }
            else if (this.hiddenVanillaAddons.Count > 0)
            {
                foreach (var name in this.hiddenVanillaAddons)
                {
                    var ptr = (nint)gameGui.GetAddonByName(name, 1);
                    if (ptr == 0)
                        continue;

                    var addon = (AtkUnitBase*)ptr;
                    if (addon->RootNode != null && !addon->RootNode->IsVisible())
                        addon->RootNode->ToggleVisibility(true);
                }

                this.hiddenVanillaAddons.Clear();
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "Failed toggling vanilla Performance addon visibility (hide={Hide}).", hide);
            if (!hide)
                this.hiddenVanillaAddons.Clear();
        }
    }

    public IReadOnlyList<SignatureStatusEntry> GetSignatureStatuses()
        => this.signatureStatuses;

    public int GetLiveFifoDepth()
    {
        if (this.disposed || this.perfMgrAddress == 0 || this.perfMgrFifoCountOffset <= 0 || !this.IsPerforming)
            return -1;

        try
        {
            var depth = *(byte*)(this.perfMgrAddress + this.perfMgrFifoCountOffset);
            return Math.Clamp((int)depth, 0, StrumScheduler.MaxNetworkFifoSlots);
        }
        catch
        {
            return -1;
        }
    }

    public void RefreshInstruments()
    {
        this.instruments.Clear();
        this.instrumentByRowId.Clear();

        try
        {
            var sheet = PluginServices.DataManager?.GetExcelSheet<Perform>();
            if (sheet != null)
            {
                var groupToneCounters = new Dictionary<byte, int>();
                foreach (var row in sheet)
                {
                    if (row.RowId == 0)
                        continue;

                    var scdStem = row.Name.ExtractText();
                    var displayName = row.Instrument.ExtractText();
                    if (string.IsNullOrWhiteSpace(scdStem) && string.IsNullOrWhiteSpace(displayName))
                        continue;

                    if (string.IsNullOrWhiteSpace(displayName))
                        displayName = scdStem;

                    var group = (byte)row.PerformGroup.RowId;
                    var toneIdx = 0;
                    if (group != 0)
                    {
                        groupToneCounters.TryGetValue(group, out toneIdx);
                        groupToneCounters[group] = toneIdx + 1;
                    }

                    var info = new PerformInstrumentInfo(
                        RowId: row.RowId,
                        Name: displayName,
                        ScdPath: PerformanceSignatures.BuildScdPath(scdStem),
                        PerformGroup: group,
                        ToneIndex: toneIdx,
                        IsSustained: row.Unknown1);

                    this.instruments.Add(info);
                    this.instrumentByRowId[info.RowId] = info;
                }
            }
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "Failed to enumerate Lumina Perform EXD sheet; falling back to built-in instrument table.");
        }

        if (this.instruments.Count == 0)
        {
            PerformInstrumentInfo[] fallback =
            [
                new(1, "Harp", PerformanceSignatures.BuildScdPath("047harp"), 0, 0, false),
                new(3, "Lute", PerformanceSignatures.BuildScdPath("026steelguitar"), 0, 0, false),
                new(4, "Fiddle", PerformanceSignatures.BuildScdPath("046pizzicato"), 0, 0, false),
                new(24, "Electric Guitar: Overdriven", PerformanceSignatures.BuildScdPath("030driveguitar"), 1, 0, true),
                new(25, "Electric Guitar: Clean", PerformanceSignatures.BuildScdPath("028cleanguitar"), 1, 1, true),
                new(26, "Electric Guitar: Muted", PerformanceSignatures.BuildScdPath("029muteguitar"), 1, 2, false),
                new(27, "Electric Guitar: Power Chords", PerformanceSignatures.BuildScdPath("031powerguitar"), 1, 3, true),
                new(28, "Electric Guitar: Special", PerformanceSignatures.BuildScdPath("032FXguitar"), 1, 4, false),
            ];

            foreach (var info in fallback)
            {
                this.instruments.Add(info);
                this.instrumentByRowId[info.RowId] = info;
            }
        }
    }

    public void Dispose()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        this.suppressLocalNativeAudio = false;
        this.blockNativePerfInput = false;
        SetHideVanillaPerformanceUi(false);

        if (this.addonListenersRegistered)
        {
            try
            {
                PluginServices.AddonLifecycle?.UnregisterListener(this.OnPerformanceAddonPreReceiveEvent);
            }
            catch (Exception ex)
            {
                PluginServices.Log.Warning(ex, "Failed unregistering AddonLifecycle listener.");
            }

            this.addonListenersRegistered = false;
        }

        DisposeHook(ref this.playNoteHook, PerformanceSignatures.PerfMgrPlayNoteName);
        DisposeHook(ref this.isInputIdPressedHook, PerformanceSignatures.InputIdPressedName);
        DisposeHook(ref this.isInputIdDownHook, PerformanceSignatures.InputIdDownName);
        DisposeHook(ref this.isInputIdHeldHook, PerformanceSignatures.InputIdHeldName);

        this.enqueueNoteFunc = null;
        this.setToneFunc = null;
        this.perfMgrAddress = 0;
    }

    private void ResolveSignaturesAndHooks()
    {
        var scanner = PluginServices.SigScanner;
        var interop = PluginServices.GameInteropProvider;

        // 1. PerfMgr static singleton
        try
        {
            if (scanner != null && scanner.TryGetStaticAddressFromSig(PerformanceSignatures.PerfMgrStaticSig, out var staticAddr) && staticAddr != 0)
            {
                this.perfMgrAddress = staticAddr;
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrStaticName,
                    true,
                    $"0x{staticAddr:X}",
                    "Static singleton resolved"));
            }
            else
            {
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrStaticName,
                    false,
                    "0x0",
                    "Signature not found"));
            }
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(
                PerformanceSignatures.PerfMgrStaticName,
                false,
                "0x0",
                $"Error: {ex.Message}"));
            PluginServices.Log.Error(ex, "Failed resolving PerfMgr static singleton.");
        }

        // 2. PerfMgr_EnqueueNote + dynamic FIFO count offset AOB
        nint resolvedEnqueueAddr = 0;
        try
        {
            if (scanner != null && scanner.TryScanText(PerformanceSignatures.PerfMgrEnqueueNoteSig, out var enqueueAddr) && enqueueAddr != 0)
            {
                resolvedEnqueueAddr = enqueueAddr;
                this.enqueueNoteFunc = Marshal.GetDelegateForFunctionPointer<EnqueueNoteDelegate>(enqueueAddr);
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrEnqueueNoteName,
                    true,
                    $"0x{enqueueAddr:X}",
                    "Ready"));
            }
            else
            {
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrEnqueueNoteName,
                    false,
                    "0x0",
                    "Signature not found"));
            }
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(
                PerformanceSignatures.PerfMgrEnqueueNoteName,
                false,
                "0x0",
                $"Error: {ex.Message}"));
            PluginServices.Log.Error(ex, "Failed resolving PerfMgr_EnqueueNote.");
        }

        // 2b. PerfMgr.FifoCountOffset extracted dynamically from AOB bytes (fallback to full text AOB scan)
        try
        {
            if (resolvedEnqueueAddr != 0 &&
                PerformanceSignatures.TryExtractFifoCountOffset(new ReadOnlySpan<byte>((void*)resolvedEnqueueAddr, 160), out var enqueueOffset))
            {
                this.perfMgrFifoCountOffset = enqueueOffset;
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrFifoCountOffsetName,
                    true,
                    $"0x{enqueueOffset:X} ({enqueueOffset})",
                    "Extracted from PerfMgr_EnqueueNote"));
            }
            else if (scanner != null && scanner.TryScanText(PerformanceSignatures.PerfMgrFifoCountAobSig, out var aobAddr) && aobAddr != 0)
            {
                var scannedOffset = *(int*)(aobAddr + 3);
                if (scannedOffset is > 0 and < 0x100000)
                {
                    this.perfMgrFifoCountOffset = scannedOffset;
                    this.signatureStatuses.Add(new SignatureStatusEntry(
                        PerformanceSignatures.PerfMgrFifoCountOffsetName,
                        true,
                        $"0x{scannedOffset:X} ({scannedOffset})",
                        "Resolved via AOB text scan"));
                }
                else
                {
                    this.signatureStatuses.Add(new SignatureStatusEntry(
                        PerformanceSignatures.PerfMgrFifoCountOffsetName,
                        false,
                        "N/A",
                        "Invalid offset value; using scheduler estimate"));
                }
            }
            else
            {
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrFifoCountOffsetName,
                    false,
                    "N/A",
                    "AOB not found; using scheduler estimate"));
            }
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(
                PerformanceSignatures.PerfMgrFifoCountOffsetName,
                false,
                "N/A",
                $"Error: {ex.Message}"));
            PluginServices.Log.Warning(ex, "Failed resolving dynamic PerfMgr FIFO offset AOB.");
        }

        // 3. PerfMgr_SetTone
        try
        {
            if (scanner != null && scanner.TryScanText(PerformanceSignatures.PerfMgrSetToneSig, out var setToneAddr) && setToneAddr != 0)
            {
                this.setToneFunc = Marshal.GetDelegateForFunctionPointer<SetToneDelegate>(setToneAddr);
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrSetToneName,
                    true,
                    $"0x{setToneAddr:X}",
                    "Ready"));
            }
            else
            {
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrSetToneName,
                    false,
                    "0x0",
                    "Signature not found"));
            }
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(
                PerformanceSignatures.PerfMgrSetToneName,
                false,
                "0x0",
                $"Error: {ex.Message}"));
            PluginServices.Log.Error(ex, "Failed resolving PerfMgr_SetTone.");
        }

        // 4. PerfMgr_PlayNote hook (suppresses local native playback in Mode B ONLY when isLocal != 0)
        try
        {
            if (scanner != null && interop != null &&
                scanner.TryScanText(PerformanceSignatures.PerfMgrPlayNoteSig, out var playNoteAddr) && playNoteAddr != 0)
            {
                this.playNoteHook = interop.HookFromAddress<PlayNoteDelegate>(playNoteAddr, this.PlayNoteDetour);
                this.playNoteHook.Enable();
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrPlayNoteName,
                    true,
                    $"0x{playNoteAddr:X}",
                    "Hook enabled (local-only suppress)"));
            }
            else
            {
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    PerformanceSignatures.PerfMgrPlayNoteName,
                    false,
                    "0x0",
                    "Signature not found"));
            }
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(
                PerformanceSignatures.PerfMgrPlayNoteName,
                false,
                "0x0",
                $"Hook error: {ex.Message}"));
            PluginServices.Log.Error(ex, "Failed hooking PerfMgr_PlayNote.");
        }

        // 5-7. InputData IsInputIdPressed / IsInputIdDown / IsInputIdHeld hooks
        this.isInputIdPressedHook = CreateInputHook(
            PerformanceSignatures.InputIdPressedName,
            InputData.Addresses.IsInputIdPressed.Value,
            PerformanceSignatures.InputIdPressedSig,
            this.IsInputIdPressedDetour);

        this.isInputIdDownHook = CreateInputHook(
            PerformanceSignatures.InputIdDownName,
            InputData.Addresses.IsInputIdDown.Value,
            PerformanceSignatures.InputIdDownSig,
            this.IsInputIdDownDetour);

        this.isInputIdHeldHook = CreateInputHook(
            PerformanceSignatures.InputIdHeldName,
            InputData.Addresses.IsInputIdHeld.Value,
            PerformanceSignatures.InputIdHeldSig,
            this.IsInputIdHeldDetour);
    }

    private Hook<IsInputIdDelegate>? CreateInputHook(
        string name,
        nint clientStructsAddr,
        string fallbackSig,
        IsInputIdDelegate detour)
    {
        var interop = PluginServices.GameInteropProvider;
        if (interop == null)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(name, false, "0x0", "GameInteropProvider unavailable"));
            return null;
        }

        try
        {
            Hook<IsInputIdDelegate>? hook = null;
            if (clientStructsAddr != 0)
                hook = interop.HookFromAddress<IsInputIdDelegate>(clientStructsAddr, detour);
            else
                hook = interop.HookFromSignature<IsInputIdDelegate>(fallbackSig, detour);

            if (hook != null && hook.Address != 0)
            {
                hook.Enable();
                this.signatureStatuses.Add(new SignatureStatusEntry(
                    name,
                    true,
                    $"0x{hook.Address:X}",
                    clientStructsAddr != 0 ? "Hook enabled (FFXIVClientStructs)" : "Hook enabled (SigScanner)"));
                return hook;
            }

            hook?.Dispose();
            this.signatureStatuses.Add(new SignatureStatusEntry(name, false, "0x0", "Address resolved to 0"));
        }
        catch (Exception ex)
        {
            this.signatureStatuses.Add(new SignatureStatusEntry(name, false, "0x0", $"Hook error: {ex.Message}"));
            PluginServices.Log.Warning(ex, "Failed hooking {Name}. Native keybind suppression for this query will be inactive.", name);
        }

        return null;
    }

    private void RegisterAddonListeners()
    {
        if (PluginServices.AddonLifecycle == null)
            return;

        try
        {
            PluginServices.AddonLifecycle.RegisterListener(
                AddonEvent.PreReceiveEvent,
                PerformanceSignatures.AddonPerformanceMode,
                this.OnPerformanceAddonPreReceiveEvent);

            PluginServices.AddonLifecycle.RegisterListener(
                AddonEvent.PreReceiveEvent,
                PerformanceSignatures.AddonPerformanceModeWide,
                this.OnPerformanceAddonPreReceiveEvent);

            this.addonListenersRegistered = true;
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "Failed registering PerformanceMode AddonLifecycle listeners.");
        }
    }

    private void OnPerformanceAddonPreReceiveEvent(AddonEvent eventType, AddonArgs args)
    {
        if (this.disposed || !this.blockNativePerfInput || !this.IsPerforming || this.IsTextInputActive)
            return;

        if (args is AddonReceiveEventArgs receiveArgs)
        {
            if (receiveArgs.AtkEventType is AddonEventType.ButtonPress
                or AddonEventType.ButtonRelease
                or AddonEventType.ButtonClick
                or AddonEventType.InputReceived
                or AddonEventType.InputBaseInputReceived
                or AddonEventType.RawInputData)
            {
                args.PreventOriginal();
            }
        }
    }

    private void PlayNoteDetour(nint perfMgr, nint chara, nint* handlePtr, int note, uint toneIdx, byte isLocal)
    {
        // CRITICAL SAFETY: Suppress ONLY local player NoteOn audio when Mode B suppression is active.
        // Never suppress remote performers (isLocal == 0), and allow NoteOff (note == 0) through
        // if a stale native SoundData* handle still needs to stop cleanly.
        if (!this.disposed && this.suppressLocalNativeAudio && isLocal != 0)
        {
            if (note != 0 || handlePtr == null || *handlePtr == 0)
                return;
        }

        this.playNoteHook?.Original(perfMgr, chara, handlePtr, note, toneIdx, isLocal);
    }

    private byte IsInputIdPressedDetour(InputData* self, InputId inputId)
    {
        if (ShouldBlockInputId(inputId))
            return 0;

        return this.isInputIdPressedHook != null ? this.isInputIdPressedHook.Original(self, inputId) : (byte)0;
    }

    private byte IsInputIdDownDetour(InputData* self, InputId inputId)
    {
        if (ShouldBlockInputId(inputId))
            return 0;

        return this.isInputIdDownHook != null ? this.isInputIdDownHook.Original(self, inputId) : (byte)0;
    }

    private byte IsInputIdHeldDetour(InputData* self, InputId inputId)
    {
        if (ShouldBlockInputId(inputId))
            return 0;

        return this.isInputIdHeldHook != null ? this.isInputIdHeldHook.Original(self, inputId) : (byte)0;
    }

    private bool ShouldBlockInputId(InputId inputId)
    {
        if (this.disposed || !this.blockNativePerfInput)
            return false;

        var id = (int)inputId;
        if (id is < PitchConstants.MinNativeInputId or > PitchConstants.MaxNativeInputId)
            return false;

        if (!this.IsPerforming || this.IsTextInputActive)
            return false;

        return true;
    }

    private static void DisposeHook<T>(ref Hook<T>? hook, string name) where T : Delegate
    {
        if (hook == null)
            return;

        try
        {
            hook.Disable();
            hook.Dispose();
        }
        catch (Exception ex)
        {
            PluginServices.Log.Warning(ex, "Failed disposing hook {Name}.", name);
        }
        finally
        {
            hook = null;
        }
    }
}
