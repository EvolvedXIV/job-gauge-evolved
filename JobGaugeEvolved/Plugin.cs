using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using JobGaugeEvolved.Configuration;
using JobGaugeEvolved.Gauges;
using JobGaugeEvolved.Windows;

namespace JobGaugeEvolved;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/jge";
#if TESTING
    private const string Arguments = "config|debug|textures|design";

    /// <summary>Whether this is a testing build, with the testing tools compiled in.</summary>
    internal const bool IsTestingBuild = true;
#else
    private const string Arguments = "config|debug";
    internal const bool IsTestingBuild = false;
#endif

    private readonly WindowSystem windowSystem = new("JobGaugeEvolved");
    private readonly ConfigWindow configWindow;
    private readonly DebugWindow debugWindow;
#if TESTING
    private readonly TextureExplorerWindow textureWindow;
    private readonly DesignerWindow designerWindow;
#endif

    internal PluginConfiguration Configuration { get; }
    internal GaugeManager Gauges { get; }

#if TESTING
    internal void OpenTextures() => textureWindow.IsOpen = true;

    internal DesignerWindow Designer => designerWindow;
#endif

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Service>();

        Configuration = PluginConfiguration.Load();
        Gauges = new GaugeManager(Configuration);

        configWindow = new ConfigWindow(this);
        debugWindow = new DebugWindow(this);
        windowSystem.AddWindow(configWindow);
        windowSystem.AddWindow(debugWindow);
#if TESTING
        designerWindow = new DesignerWindow(this);
        textureWindow = new TextureExplorerWindow(this);
        windowSystem.AddWindow(textureWindow);
        windowSystem.AddWindow(designerWindow);
#endif

        // The gauges subscribed to Draw first, so these windows are drawn on top of them.
        pluginInterface.UiBuilder.Draw += windowSystem.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += configWindow.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += configWindow.Toggle;

        Service.CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the Job Gauge Evolved settings. \"/jge debug\" shows live gauge values." +
#if TESTING
                          " Testing build: \"/jge textures\" shows the game's gauge textures and their parts, " +
                          "\"/jge design\" composes a gauge from them." +
#endif
                          string.Empty,
        });
    }

    public void Dispose()
    {
        Service.CommandManager.RemoveHandler(Command);

        Service.PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        Service.PluginInterface.UiBuilder.OpenConfigUi -= configWindow.Toggle;
        Service.PluginInterface.UiBuilder.OpenMainUi -= configWindow.Toggle;
        windowSystem.RemoveAllWindows();

        configWindow.SaveIfNeeded(force: true);
        Gauges.Dispose();
    }

    private void OnCommand(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant()) {
            case "":
            case "config":
                configWindow.Toggle();
                break;

            case "debug":
                debugWindow.Toggle();
                break;

#if TESTING
            case "textures":
                textureWindow.Toggle();
                break;

            case "design":
                designerWindow.Toggle();
                break;
#endif

            default:
                Service.ChatGui.Print($"Unknown argument. Usage: {Command} [{Arguments}]", "Job Gauge Evolved");
                break;
        }
    }
}
