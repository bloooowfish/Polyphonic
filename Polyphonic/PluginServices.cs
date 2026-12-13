using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Polyphonic;

internal static class PluginServices
{
    public static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    public static ICommandManager CommandManager { get; private set; } = null!;

    public static IChatGui ChatGui { get; private set; } = null!;

    public static IPluginLog Log { get; private set; } = null!;

    public static IFramework Framework { get; private set; } = null!;

    public static IGameInteropProvider GameInteropProvider { get; private set; } = null!;

    public static ISigScanner SigScanner { get; private set; } = null!;

    public static IKeyState KeyState { get; private set; } = null!;

    public static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    public static IGameGui GameGui { get; private set; } = null!;

    public static ICondition Condition { get; private set; } = null!;

    public static IClientState ClientState { get; private set; } = null!;

    public static IDataManager DataManager { get; private set; } = null!;

    public static IObjectTable ObjectTable { get; private set; } = null!;

    public static void Initialize(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IChatGui chatGui,
        IPluginLog log,
        IFramework framework,
        IGameInteropProvider gameInteropProvider,
        ISigScanner sigScanner,
        IKeyState keyState,
        IAddonLifecycle addonLifecycle,
        IGameGui gameGui,
        ICondition condition,
        IClientState clientState,
        IDataManager dataManager,
        IObjectTable objectTable)
    {
        PluginInterface = pluginInterface;
        CommandManager = commandManager;
        ChatGui = chatGui;
        Log = log;
        Framework = framework;
        GameInteropProvider = gameInteropProvider;
        SigScanner = sigScanner;
        KeyState = keyState;
        AddonLifecycle = addonLifecycle;
        GameGui = gameGui;
        Condition = condition;
        ClientState = clientState;
        DataManager = dataManager;
        ObjectTable = objectTable;
    }
}
