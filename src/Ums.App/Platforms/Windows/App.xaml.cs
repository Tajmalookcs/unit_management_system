using Microsoft.UI.Xaml;

namespace Ums.App.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        // Already running? Show that window and close this copy before anything else starts.
        if (!SingleInstance.Claim())
        {
            Environment.Exit(0);
            return;
        }

        this.InitializeComponent();

        // Keep the app open when a screen hits an error; write it to the log instead of closing.
        this.UnhandledException += (_, e) =>
        {
            Ums.App.Data.Log.Error("Windows UI", e.Exception);
            e.Handled = true;
        };
    }

    protected override MauiApp CreateMauiApp() => Ums.App.MauiProgram.CreateMauiApp();
}
