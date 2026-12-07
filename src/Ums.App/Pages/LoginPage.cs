using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>
/// Shown when the app opens. First run (no users yet): enter the office details and create the Admin account.
/// After that: username, password and "Remember me".
/// </summary>
public class LoginPage : ContentPage
{
    public LoginPage()
    {
        BackgroundColor = Ui.Bg;
        Shell.SetNavBarIsVisible(this, false);
        Build();
    }

    /// <summary>Opens the main app after a successful login.</summary>
    public static void EnterApp()
    {
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window != null) window.Page = StartPage();
    }

    /// <summary>
    /// Where a user lands after login. Admin: the office dashboard (all units).
    /// One unit: straight to that unit's dashboard. Several units: choose one first. No unit: a note to ask the Admin.
    /// </summary>
    public static Page StartPage()
    {
        if (Auth.IsAdmin) return new AppShell();
        var units = OfficeService.VisibleUnits();
        if (units.Count == 1)
        {
            Auth.ActiveUnitId = units[0].Id;
            return new AppShell();
        }
        return new ChooseUnitPage();
    }

    /// <summary>Logs out and returns to the login screen.</summary>
    public static void LogoutToLogin()
    {
        Auth.Logout();
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window != null) window.Page = new LoginPage();
    }

    private void Build()
    {
        bool firstRun = !Auth.AnyUsers();
        var stack = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(24), MaximumWidthRequest = 440 };

        var logo = Ui.Logo(64, onDark: false);
        logo.HorizontalOptions = LayoutOptions.Center;
        stack.Add(logo);
        stack.Add(new Label
        {
            Text = firstRun ? "Unit Management System" : AppSettings.OfficeName,
            FontSize = 24, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, HorizontalTextAlignment = TextAlignment.Center
        });
        stack.Add(new Label
        {
            Text = firstRun ? "Welcome! Enter your office details and create the Admin login." : "Please log in",
            FontSize = 14, TextColor = Ui.Muted, HorizontalTextAlignment = TextAlignment.Center
        });

        var error = new Label { TextColor = Ui.WarnInk, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center, IsVisible = false };

        var username = Ui.Input("Username");
        username.Text = firstRun ? "admin" : Auth.LastUsername;
        var password = Ui.Input("Password");
        password.IsPassword = true;

        if (firstRun)
        {
            var office = Ui.Input("e.g. Regional Tax Office, Peshawar");
            var department = Ui.Input("e.g. Federal Board of Revenue");
            var formation = Ui.Input("e.g. Zone-I (optional)");
            var head = Ui.Input("e.g. Commissioner Inland Revenue (optional)");
            var address = Ui.Input("Office address");
            var city = Ui.Input("City");
            var phone = Ui.Input("Office phone (optional)", Keyboard.Telephone);
            var adminName = Ui.Input("Your name");
            var adminDesignation = Ui.Input("e.g. Assistant Commissioner");
            var confirm = Ui.Input("Type the password again");
            confirm.IsPassword = true;

            stack.Add(Ui.H2("Office details"));
            stack.Add(Ui.Small("These can be changed later in Office Settings."));
            stack.Add(Ui.Field("Office name", office));
            stack.Add(Ui.Field("Department", department));
            stack.Add(Ui.Field("Formation / zone", formation));
            stack.Add(Ui.Field("Head of office", head));
            stack.Add(Ui.Field("Address", address));
            stack.Add(Ui.Field("City", city));
            stack.Add(Ui.Field("Phone", phone));
            stack.Add(Ui.H2("Admin login"));
            stack.Add(Ui.Field("Name", adminName));
            stack.Add(Ui.Field("Designation", adminDesignation));
            stack.Add(Ui.Field("Username", username));
            stack.Add(Ui.Field("Password", password));
            stack.Add(Ui.Field("Confirm password", confirm));
            stack.Add(error);
            stack.Add(Ui.Primary("Finish setup", (_, _) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(office.Text)) throw new InvalidOperationException("Please enter the office name.");
                    if (string.IsNullOrWhiteSpace(adminName.Text)) throw new InvalidOperationException("Please enter your name.");
                    if ((password.Text ?? "") != (confirm.Text ?? "")) throw new InvalidOperationException("The passwords don't match.");

                    Auth.CreateUser(username.Text ?? "", adminName.Text ?? "", Roles.Admin, password.Text ?? "", adminDesignation.Text ?? "");
                    AppSettings.Save(new Dictionary<string, string>
                    {
                        ["OfficeName"] = office.Text!.Trim(),
                        ["Department"] = department.Text?.Trim() ?? "",
                        ["Formation"] = formation.Text?.Trim() ?? "",
                        ["HeadOfOffice"] = head.Text?.Trim() ?? "",
                        ["Address"] = address.Text?.Trim() ?? "",
                        ["City"] = city.Text?.Trim() ?? "",
                        ["Phone"] = phone.Text?.Trim() ?? ""
                    });
                    AppSettings.UpdateWindowTitle();
                    var fail = Auth.Login(username.Text ?? "", password.Text ?? "", remember: false);
                    if (fail != null) throw new InvalidOperationException(fail);
                    EnterApp();
                }
                catch (Exception ex)
                {
                    error.Text = ex.Message;
                    error.IsVisible = true;
                }
            }));
        }
        else
        {
            stack.Add(Ui.Field("Username", username));
            var remember = new CheckBox { Color = Ui.Brand, VerticalOptions = LayoutOptions.Center };
            var rememberRow = new HorizontalStackLayout { Spacing = 6 };
            rememberRow.Add(remember);
            var rememberLabel = new Label { Text = "Remember me on this PC", FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => remember.IsChecked = !remember.IsChecked;
            rememberLabel.GestureRecognizers.Add(tap);
            rememberRow.Add(rememberLabel);

            void DoLogin()
            {
                var fail = Auth.Login(username.Text ?? "", password.Text ?? "", remember.IsChecked);
                if (fail != null)
                {
                    error.Text = fail;
                    error.IsVisible = true;
                    password.Text = "";
                    return;
                }
                EnterApp();
            }

            password.Completed += (_, _) => DoLogin();
            stack.Add(Ui.Field("Password", password));
            stack.Add(rememberRow);
            stack.Add(error);
            stack.Add(Ui.Primary("Log in", (_, _) => DoLogin()));
            stack.Add(Ui.Small("Forgot your password? Ask the Admin to set a new one in Users."));
        }

        var card = Ui.Card(stack, null, new Thickness(8));
        card.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 28 };
        card.MaximumWidthRequest = 460;
        card.HorizontalOptions = LayoutOptions.Center;
        card.VerticalOptions = LayoutOptions.Center;
        card.Margin = new Thickness(16, 40);

        var area = new Grid { Background = Ui.Glow() };
        area.Add(new ScrollView { Content = card });
        Content = area;
    }
}

/// <summary>Any logged-in user changes their own password.</summary>
public static class AccountForms
{
    public static Page ChangePassword() => new FormPage("Change password", f =>
    {
        f.Note($"Logged in as {Auth.CurrentName} ({Auth.Current?.Role}).");
        f.Password("current", "Current password");
        f.Password("new", "New password");
        f.Password("confirm", "Confirm new password");
    }, "Change password", f => Auth.ChangePassword(f.Get("current"), f.Get("new"), f.Get("confirm")));
}
