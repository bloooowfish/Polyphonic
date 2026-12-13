using System.Diagnostics;
using System.Globalization;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Polyphonic.Core;
using Polyphonic.Native;
using Polyphonic.Windows;

namespace Polyphonic;

public sealed class Plugin : IDalamudPlugin
{
    private const string PrimaryCommand = "/polyphonic";
    private const string AliasCommand = "/poly";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IChatGui ChatGui { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    [PluginService]
    internal static IFramework Framework { get; private set; } = null!;

    [PluginService]
    internal static IGameInteropProvider GameInteropProvider { get; private set; } = null!;

    [PluginService]
    internal static ISigScanner SigScanner { get; private set; } = null!;

    [PluginService]
    internal static IKeyState KeyState { get; private set; } = null!;

    [PluginService]
    internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    [PluginService]
    internal static IGameGui GameGui { get; private set; } = null!;

    [PluginService]
    internal static ICondition Condition { get; private set; } = null!;

    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    internal static IDataManager DataManager { get; private set; } = null!;

    [PluginService]
    internal static IObjectTable ObjectTable { get; private set; } = null!;

    private readonly Configuration configuration;
    private readonly DispatchCoordinator dispatchCoordinator;
    private readonly WindowSystem windowSystem = new("Polyphonic");
    private readonly HudWindow hudWindow;
    private readonly KeyboardWindow keyboardWindow;
    private readonly ConfigWindow configWindow;

    public Plugin()
    {
        PluginServices.Initialize(
            PluginInterface,
            CommandManager,
            ChatGui,
            Log,
            Framework,
            GameInteropProvider,
            SigScanner,
            KeyState,
            AddonLifecycle,
            GameGui,
            Condition,
            ClientState,
            DataManager,
            ObjectTable);

        this.configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.configuration.Sanitize();

        PolyTheme.SetAccent(this.configuration.AccentPreset);
        Loc.Apply(
            this.configuration.Language,
            PluginInterface.UiLanguage,
            ClientState.ClientLanguage.ToString());
        PluginInterface.LanguageChanged += this.OnDalamudLanguageChanged;

        Log.Information(
            "Polyphonic initializing: Version={Version}, ConfigDirectory={ConfigDirectory}",
            PluginInterface.Manifest.AssemblyVersion,
            PluginInterface.ConfigDirectory.FullName);

        this.dispatchCoordinator = new DispatchCoordinator(this.configuration);
        this.dispatchCoordinator.PerformingChanged += this.OnPerformingChanged;
        this.dispatchCoordinator.PlayModeChanged += this.OnPlayModeChanged;

        this.configWindow = new ConfigWindow(this.configuration, this.dispatchCoordinator);
        this.hudWindow = new HudWindow(
            this.configuration,
            this.dispatchCoordinator,
            this.OpenConfigUi,
            this.OpenMidiTab);
        this.keyboardWindow = new KeyboardWindow(
            this.configuration,
            this.dispatchCoordinator,
            this.OpenConfigUi,
            this.OpenMidiTab);

        this.windowSystem.AddWindow(this.hudWindow);
        this.windowSystem.AddWindow(this.keyboardWindow);
        this.windowSystem.AddWindow(this.configWindow);

        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += this.ToggleConfigUi;
        Framework.Update += this.OnFrameworkUpdate;

        var cmdInfo = new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Toggle Polyphonic HUD. Use /poly help for subcommands.",
        };
        CommandManager.AddHandler(PrimaryCommand, cmdInfo);
        CommandManager.AddHandler(AliasCommand, cmdInfo);

        Log.Information("Polyphonic initialized and commands registered ({Primary}, {Alias}).", PrimaryCommand, AliasCommand);
    }

    public void Dispose()
    {
        Log.Information("Polyphonic disposing.");

        CommandManager.RemoveHandler(AliasCommand);
        CommandManager.RemoveHandler(PrimaryCommand);

        Framework.Update -= this.OnFrameworkUpdate;
        this.dispatchCoordinator.PlayModeChanged -= this.OnPlayModeChanged;
        this.dispatchCoordinator.PerformingChanged -= this.OnPerformingChanged;

        PluginInterface.UiBuilder.OpenConfigUi -= this.ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleMainUi;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        PluginInterface.LanguageChanged -= this.OnDalamudLanguageChanged;

        this.windowSystem.RemoveAllWindows();
        this.configWindow.Dispose();
        this.keyboardWindow.Dispose();
        this.hudWindow.Dispose();
        this.dispatchCoordinator.Dispose();

        Log.Information("Polyphonic disposed.");
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        var nowMs = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
        this.dispatchCoordinator.Update(nowMs);
    }

    private void OnPerformingChanged(bool isPerforming)
    {
        if (isPerforming && this.configuration.AutoOpenHudOnPerform)
        {
            if (this.configuration.PlayMode == PlayMode.Keyboard)
            {
                this.hudWindow.IsOpen = false;
                this.keyboardWindow.IsOpen = true;
            }
            else
            {
                this.keyboardWindow.IsOpen = false;
                this.hudWindow.IsOpen = true;
            }
        }
    }

    private void OnPlayModeChanged(PlayMode mode)
    {
        if (mode == PlayMode.Keyboard)
        {
            this.hudWindow.IsOpen = false;
            this.keyboardWindow.IsOpen = true;
        }
        else
        {
            this.keyboardWindow.IsOpen = false;
            this.hudWindow.IsOpen = true;
        }
    }

    private void ToggleMainUi()
    {
        if (this.configuration.PlayMode == PlayMode.Keyboard)
        {
            this.hudWindow.IsOpen = false;
            this.keyboardWindow.Toggle();
        }
        else
        {
            this.keyboardWindow.IsOpen = false;
            this.hudWindow.Toggle();
        }
    }

    private void ToggleConfigUi() => this.configWindow.Toggle();

    private void OnDalamudLanguageChanged(string langCode)
    {
        if (this.configuration.Language != UiLanguage.Auto)
            return;

        Loc.Apply(UiLanguage.Auto, langCode, ClientState.ClientLanguage.ToString());
        PolyWidgets.InvalidateCardHeights();
    }

    private void OpenConfigUi() => this.configWindow.IsOpen = true;

    private void OpenMidiTab() => this.configWindow.OpenToMidiTab();

    private void OnCommand(string command, string args)
    {
        var trimmed = args.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            this.ToggleMainUi();
            return;
        }

        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sub = parts[0].ToLowerInvariant();

        switch (sub)
        {
            case "toggle":
                this.ToggleMainUi();
                break;

            case "fret":
                this.dispatchCoordinator.SetPlayMode(PlayMode.Fret);
                this.configuration.Save();
                this.keyboardWindow.IsOpen = false;
                this.hudWindow.IsOpen = true;
                break;

            case "keys":
            case "keyboard":
                this.dispatchCoordinator.SetPlayMode(PlayMode.Keyboard);
                this.configuration.Save();
                this.hudWindow.IsOpen = false;
                this.keyboardWindow.IsOpen = true;
                break;

            case "midi":
                this.OpenMidiTab();
                break;

            case "config":
                this.configWindow.Toggle();
                break;

            case "arm":
                this.dispatchCoordinator.ToggleArmed();
                ChatGui.Print($"Polyphonic: {(this.dispatchCoordinator.RuntimeState.IsArmed ? "ARMED" : "DISARMED")}.");
                break;

            case "mode":
                this.HandleModeCommand(parts);
                break;

            case "capo":
                this.HandleCapoCommand(parts);
                break;

            case "help":
                this.PrintHelp();
                break;

            default:
                ChatGui.PrintError($"Unknown subcommand '{sub}'. Use /poly help.");
                break;
        }
    }

    private void HandleModeCommand(string[] parts)
    {
        if (parts.Length < 2)
        {
            ChatGui.PrintError("Usage: /poly mode <a|b>");
            return;
        }

        switch (parts[1].ToLowerInvariant())
        {
            case "a":
            case "native":
                this.dispatchCoordinator.SetDispatchMode(DispatchMode.VanillaNetwork);
                this.configuration.Save();
                ChatGui.Print("Polyphonic: Mode A (Vanilla Network) active.");
                break;

            case "b":
            case "hybrid":
                this.dispatchCoordinator.SetDispatchMode(DispatchMode.LocalPolyphonicHybrid);
                this.configuration.Save();
                ChatGui.Print("Polyphonic: Mode B (Local Polyphonic Hybrid) active.");
                break;

            default:
                ChatGui.PrintError("Usage: /poly mode <a|b>");
                break;
        }
    }

    private void HandleCapoCommand(string[] parts)
    {
        if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var capo))
        {
            ChatGui.PrintError("Usage: /poly capo <-12..24>");
            return;
        }

        this.configuration.Capo = Math.Clamp(capo, -12, 24);
        this.dispatchCoordinator.RefreshVoicing();
        this.configuration.Save();
        ChatGui.Print($"Polyphonic: Capo set to {(this.configuration.Capo > 0 ? "+" : string.Empty)}{this.configuration.Capo}.");
    }

    private void PrintHelp()
    {
        ChatGui.Print("Polyphonic commands (/polyphonic or /poly):");
        ChatGui.Print("  /poly [toggle]  - Toggle active Polyphonic HUD (Fret or Wide Keyboard)");
        ChatGui.Print("  /poly fret      - Switch to Fret Mode HUD (chord wheel + 6 strings)");
        ChatGui.Print("  /poly keys      - Switch to Wide Keyboard Mode window (37/61/88 keys)");
        ChatGui.Print("  /poly midi      - Open MIDI & Multi-Instrument Mixer tab");
        ChatGui.Print("  /poly config    - Toggle Configuration window");
        ChatGui.Print("  /poly arm       - Toggle input capture Arm/Disarm");
        ChatGui.Print("  /poly mode a|b  - Switch Mode A (Native) / Mode B (Hybrid Polyphonic)");
        ChatGui.Print("  /poly capo <n>  - Set Capo (-12 to +24)");
    }
}
