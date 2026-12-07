using Ums.App.Data;

namespace Ums.App;

public class App : Application
{
    public App()
    {
        UserAppTheme = AppTheme.Light;
        // Inter is the default font everywhere (headings and numbers set Inter SemiBold themselves).
        var fonts = new (Type Type, BindableProperty Property)[]
        {
            (typeof(Label), Label.FontFamilyProperty), (typeof(Entry), Entry.FontFamilyProperty),
            (typeof(Button), Button.FontFamilyProperty), (typeof(Picker), Picker.FontFamilyProperty),
            (typeof(Editor), Editor.FontFamilyProperty), (typeof(DatePicker), DatePicker.FontFamilyProperty),
            (typeof(SearchBar), SearchBar.FontFamilyProperty)
        };
        foreach (var (type, property) in fonts)
        {
            var style = new Style(type) { ApplyToDerivedTypes = true };
            style.Setters.Add(new Setter { Property = property, Value = UI.Ui.Font });
            Resources.Add(style);
        }
        try
        {
            Db.Init();
        }
        catch (Exception ex)
        {
            Log.Error("Database start-up", ex);
            throw;
        }
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // "Remember me" logs straight in; otherwise show the login screen.
        Page start = Auth.TryAutoLogin() ? Pages.LoginPage.StartPage() : new Pages.LoginPage();
        return new Window(start) { Title = AppSettings.WindowTitle };
    }
}
