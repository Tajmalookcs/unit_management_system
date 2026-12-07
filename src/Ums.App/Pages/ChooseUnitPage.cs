using Ums.App.Data;
using Ums.App.UI;

namespace Ums.App.Pages;

/// <summary>
/// After login, for a user who works in several units: pick the unit to work in now.
/// A user with no unit sees a note to ask the Admin. "Switch unit" in the menu comes back here.
/// </summary>
public class ChooseUnitPage : ContentPage
{
    public ChooseUnitPage()
    {
        BackgroundColor = Ui.Bg;
        Shell.SetNavBarIsVisible(this, false);
        Build();
    }

    private void Build()
    {
        var stack = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(24), MaximumWidthRequest = 520 };

        var logo = Ui.Logo(56, onDark: false);
        logo.HorizontalOptions = LayoutOptions.Center;
        stack.Add(logo);
        stack.Add(new Label { Text = AppSettings.OfficeName, FontSize = 22, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, HorizontalTextAlignment = TextAlignment.Center });

        var units = OfficeService.VisibleUnits();
        if (units.Count == 0)
        {
            stack.Add(new Label
            {
                Text = $"Welcome, {Auth.CurrentName}. No unit has been given to you yet. Please ask the Admin to tick your unit in Users.",
                FontSize = 14, TextColor = Ui.Muted, HorizontalTextAlignment = TextAlignment.Center
            });
        }
        else
        {
            stack.Add(new Label
            {
                Text = $"Welcome, {Auth.CurrentName}. Choose the unit you want to work in.",
                FontSize = 14, TextColor = Ui.Muted, HorizontalTextAlignment = TextAlignment.Center
            });
            var rows = new List<View>();
            foreach (var u in units)
            {
                var unit = u;
                rows.Add(Ui.Row(new RowData(u.Name, u.Description, "›", u.Code), () =>
                {
                    Auth.ActiveUnitId = unit.Id;
                    var window = Application.Current?.Windows.FirstOrDefault();
                    if (window != null) window.Page = new AppShell();
                }));
            }
            stack.Add(Ui.Group(rows));
        }

        stack.Add(Ui.Secondary("Log out", (_, _) => LoginPage.LogoutToLogin()));

        var area = new Grid { Background = Ui.Glow() };
        area.Add(new ScrollView { Content = stack, VerticalOptions = LayoutOptions.Center });
        Content = area;
    }
}
