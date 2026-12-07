using Ums.App.Data;

namespace Ums.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Record every crash so we can see why the app stopped.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("Unhandled (app closing)", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Background task", e.Exception);
            e.SetObserved();
        };

        Log.Info($"App started. Version {AppInfo.Current.VersionString}, {DeviceInfo.Platform} {DeviceInfo.VersionString}");

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.ConfigureFonts(fonts =>
        {
            // Inter (SIL Open Font Licence) and Tabler Icons (MIT): see docs/licences.
            fonts.AddFont("Inter-Regular.ttf", UI.Ui.Font);
            fonts.AddFont("Inter-SemiBold.ttf", UI.Ui.FontStrong);
            fonts.AddFont("TablerIcons.ttf", UI.Ui.IconFont);
        });

        // Inputs sit inside rounded boxes, so remove the platform's own border.
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("SpatialNoBorder", (handler, view) =>
        {
#if WINDOWS
            // The focus / hover colours are set once for the whole app in Platforms/Windows/App.xaml.
            StyleSafely("Entry", () =>
            {
                handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                handler.PlatformView.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            });
#endif
        });
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("SpatialNoBorder", (handler, view) =>
        {
#if WINDOWS
            StyleSafely("Picker", () =>
            {
                handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                handler.PlatformView.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            });
#endif
        });
        return builder.Build();
    }

    static readonly HashSet<string> styleErrorsLogged = new();

    /// <summary>
    /// Look-only tweaks must never stop the app from opening: if the platform refuses one,
    /// write it to the log (once per kind) and carry on with the default look.
    /// </summary>
    static void StyleSafely(string what, Action apply)
    {
        try { apply(); }
        catch (Exception ex)
        {
            lock (styleErrorsLogged)
                if (styleErrorsLogged.Add(what))
                    Log.Error($"Style tweak skipped ({what})", ex);
        }
    }
}
