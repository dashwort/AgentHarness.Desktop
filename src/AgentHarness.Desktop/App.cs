using AgentHarness.Desktop.Services;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop;

/// <summary>Starts the desktop application.</summary>
public partial class App : Microsoft.UI.Xaml.Application
{
    private Window? _window;

    /// <summary>Initializes application resources.</summary>
    public App()
    {
        StartupLog.Mark("App constructor");

        UnhandledException += (_, args) => StartupLog.Write(args.Exception);

        try
        {
            StartupLog.Mark("App InitializeComponent start");

            InitializeComponent();

            StartupLog.Mark("App InitializeComponent end");
        }
        catch (Exception error)
        {
            StartupLog.Write(error);

            throw;
        }
    }

    /// <summary>Opens the chat window.</summary>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            StartupLog.Mark("OnLaunched start");

            _window = new MainWindow();

            StartupLog.Mark("MainWindow constructed");

            _window.Activate();

            StartupLog.Mark("Window activated");
        }
        catch (Exception error)
        {
            StartupLog.Write(error);

            throw;
        }
    }
}
