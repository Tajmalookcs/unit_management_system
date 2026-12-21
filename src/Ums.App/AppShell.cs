using Microsoft.Maui.Controls.Shapes;
using Ums.App.Data;
using Ums.App.Pages;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App;

/// <summary>App shell with a side menu: office name, the units the user may open, and the System pages.</summary>
public class AppShell : Shell
{
    /// <summary>A menu item. AdminOnly: hidden from officers and clerks.</summary>
    private record MenuEntry(string? Head, string Route, string Title, Func<Page>? Make, bool AdminOnly = false, string Icon = "");

    private static string _current = "dashboard";

    /// <summary>Set when units or users change, so the menu is rebuilt when the list screen shows again.</summary>
    public static bool MenuChanged { get; set; }
    private static List<MenuEntry> _menu = new();

    /// <summary>
    /// The menu. Admin: office Dashboard, every unit, then System.
    /// Officer / Clerk: only the unit they chose after login (its dashboard; registers come in later phases).
    /// </summary>
    private static List<MenuEntry> BuildEntries()
    {
        if (!Auth.IsAdmin)
        {
            var unit = Auth.ActiveUnitId is Guid active ? OfficeService.FindUnit(active) : null;
            var own = new List<MenuEntry>();
            if (unit != null && Auth.CanSee(unit))
            {
                var id = unit.Id;
                own.Add(new(unit.Name, "", "", null));
                own.Add(new(null, UnitRoute(unit), "Unit Dashboard", () => new UnitPage(id), Icon: Ui.Glyph.Home));
                foreach (var app in UnitApps.Of(unit))
                {
                    var a = app;
                    own.Add(new(null, AppRoute(unit, a), a, () => AppPage.Make(id, a), Icon: AppIcon(a)));
                }
                // Taxpayers: in every unit (DAK, Record and Tax Liability all use them).
                own.Add(new(null, TaxpayersRoute(unit), "Taxpayers", () => new TaxpayersPage(id), Icon: Ui.Glyph.Users));
                if (Auth.CanSeeReports)
                    own.Add(new(null, "reports-" + unit.Id.ToString("N"), "Reports", () => new ReportsPage(id), Icon: Ui.Glyph.Chart));
            }
            return own;
        }

        var list = new List<MenuEntry>
        {
            new("Office", "", "", null),
            new(null, "dashboard", "Dashboard", () => new DashboardPage(), Icon: Ui.Glyph.Home),
            new(null, "reports", "Reports", () => new ReportsPage(null), Icon: Ui.Glyph.Chart),
            new("Units", "", "", null)
        };
        foreach (var unit in OfficeService.VisibleUnits())
        {
            var id = unit.Id;
            list.Add(new(null, UnitRoute(unit), unit.Name, () => new UnitPage(id), Icon: Ui.Glyph.Store));
        }
        list.AddRange(new MenuEntry[]
        {
            new("System", "", "", null),
            new(null, "units", "Manage Units", () => new UnitsPage(), AdminOnly: true, Icon: Ui.Glyph.Badge),
            new(null, "users", "Users", () => new UsersPage(), AdminOnly: true, Icon: Ui.Glyph.UserCog),
            new(null, "audit", "Audit Log", () => new AuditLogPage(), AdminOnly: true, Icon: Ui.Glyph.Notebook),
            new(null, "settings", "Office Settings", () => new SettingsPage(), AdminOnly: true, Icon: Ui.Glyph.Settings),
            new(null, "backup", "Backup", () => new BackupPage(), AdminOnly: true, Icon: Ui.Glyph.Cloud),
        });
        return list;
    }

    public static string UnitRoute(Unit unit) => "unit-" + unit.Id.ToString("N");

    public static string TaxpayersRoute(Unit unit) => "taxpayers-" + unit.Id.ToString("N");

    public static string AppRoute(Unit unit, string app) => $"app-{app.Replace(" ", "").ToLowerInvariant()}-{unit.Id:N}";

    public static string AppIcon(string app) => app switch
    {
        UnitApps.Dak => Ui.Glyph.Truck,
        UnitApps.Record => Ui.Glyph.Stack,
        UnitApps.TaxLiability => Ui.Glyph.Coins,
        _ => Ui.Glyph.Package
    };

    private static bool Visible(MenuEntry m) => !m.AdminOnly || Auth.IsAdmin;

    /// <summary>First screen: the office Dashboard for the Admin, the unit's dashboard for everyone else.</summary>
    private static string HomeRoute => _menu.FirstOrDefault(m => m.Make != null)?.Route ?? "dashboard";

    /// <summary>True when the user works in more than one unit (then the menu offers "Switch unit").</summary>
    public static bool CanSwitchUnit => !Auth.IsAdmin && OfficeService.VisibleUnits().Count > 1;

    public AppShell()
    {
        // Desktop: each page shows the side menu itself (BasePage), so it never collapses.
        FlyoutBehavior = Ui.IsDesktop ? FlyoutBehavior.Disabled : FlyoutBehavior.Flyout;
        FlyoutBackgroundColor = Ui.Bg;
        Shell.SetBackgroundColor(this, Ui.Bg);
        Shell.SetForegroundColor(this, Ui.Ink);
        Shell.SetTitleColor(this, Ui.Ink);

        _menu = BuildEntries();
        _current = HomeRoute;
        foreach (var m in _menu.Where(m => m.Make != null && Visible(m)))
        {
            var make = m.Make!;
            Items.Add(new ShellContent
            {
                Title = m.Title,
                Route = m.Route,
                ContentTemplate = new DataTemplate(() => make())
            });
        }

        BuildMenu();
    }

    /// <summary>Starts the shell again (after units or the user's unit change, so the menu is up to date).</summary>
    public static void Reload(string? route = null)
    {
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window == null) return;
        var shell = new AppShell();
        window.Page = shell;
        if (route != null && route != HomeRoute) _ = shell.OpenAsync(route);
    }

    /// <summary>Rebuilds the side menu (called after settings change).</summary>
    public void BuildMenu()
    {
        if (Ui.IsDesktop)
        {
            (CurrentPage as BasePage)?.RefreshSideMenu();
            return;
        }
        FlyoutContent = SideMenu();
    }

    /// <summary>The side menu: app mark + office name (tap = Dashboard), the units and System.</summary>
    public static View SideMenu()
    {
        var stack = new VerticalStackLayout { Padding = new Thickness(10, 16, 10, 14), Spacing = 2 };

        var names = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
        names.Add(new Label { Text = AppSettings.OfficeName, FontSize = 15, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, LineBreakMode = LineBreakMode.WordWrap });
        var activeUnit = !Auth.IsAdmin && Auth.ActiveUnitId is Guid au ? OfficeService.FindUnit(au) : null;
        var subtitle = activeUnit != null ? activeUnit.Name : AppSettings.MenuSubtitle;
        if (subtitle.Length > 0)
            names.Add(new Label { Text = subtitle, FontSize = 11, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap });
        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            Padding = new Thickness(8)
        };
        var mark = Ui.AppMark(40);
        mark.VerticalOptions = LayoutOptions.Start;
        header.Add(mark, 0, 0);
        header.Add(names, 1, 0);
        var headerBox = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            BackgroundColor = Colors.Transparent,
            Margin = new Thickness(0, 0, 0, 8),
            Content = header
        };
        Ui.Clickable(headerBox, () => ((AppShell)Shell.Current).OpenAsync(HomeRoute));
        stack.Add(headerBox);

        for (int i = 0; i < _menu.Count; i++)
        {
            var m = _menu[i];
            if (m.Head != null)
            {
                // Group heading (only if something under it is visible).
                var any = _menu.Skip(i + 1).TakeWhile(x => x.Head == null).Any(Visible);
                if (!any)
                {
                    if (m.Head == "Units" && Auth.IsAdmin)
                        stack.Add(new Label { Text = "No units yet. Add them in Manage Units.", FontSize = 12, TextColor = Ui.Muted, Margin = new Thickness(14, 6) });
                    continue;
                }
                stack.Add(new Label
                {
                    Text = m.Head.ToUpperInvariant(), FontSize = 11, FontFamily = Ui.FontStrong, TextColor = Ui.Muted,
                    Margin = new Thickness(14, 10, 0, 4)
                });
                continue;
            }

            if (!Visible(m)) continue;
            bool active = m.Route == _current;
            var row = new HorizontalStackLayout { Spacing = 12, VerticalOptions = LayoutOptions.Center };
            row.Add(Ui.Icon(m.Icon, 18, active ? Ui.Ink : Ui.Muted));
            row.Add(new Label
            {
                Text = m.Title, FontSize = 14, VerticalOptions = LayoutOptions.Center,
                MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, TextColor = Ui.Ink,
                FontFamily = active ? Ui.FontStrong : Ui.Font
            });
            var item = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = Ui.MenuItemHeight / 2 },
                BackgroundColor = active ? Ui.SideActive : Colors.Transparent,
                Padding = new Thickness(14, 0),
                HeightRequest = Ui.MenuItemHeight,
                Content = row
            };
            var route = m.Route;
            Ui.Clickable(item, () => ((AppShell)Shell.Current).OpenAsync(route));
            stack.Add(item);
        }

        // Logged-in user, change password, log out
        stack.Add(new BoxView { HeightRequest = 1, Color = Ui.Line, Margin = new Thickness(14, 10, 14, 6) });
        var who = Auth.Current?.Designation is { Length: > 0 } d ? d : Auth.Current?.Role;
        stack.Add(new Label
        {
            Text = $"{Auth.CurrentName} · {who}", FontSize = 12, FontFamily = Ui.FontStrong,
            TextColor = Ui.Ink, Margin = new Thickness(14, 0, 0, 2)
        });
        if (CanSwitchUnit)
            stack.Add(SideLink(Ui.Glyph.Stack, "Switch unit", () =>
            {
                var window = Application.Current?.Windows.FirstOrDefault();
                if (window != null) window.Page = new ChooseUnitPage();
                return Task.CompletedTask;
            }));
        stack.Add(SideLink(Ui.Glyph.Key, "Change password", async () => await Shell.Current.Navigation.PushAsync(AccountForms.ChangePassword())));
        stack.Add(SideLink(Ui.Glyph.Logout, "Log out", async () =>
        {
            if (await Shell.Current.DisplayAlert("Log out", $"Log out {Auth.CurrentName}?", "Log out", "Cancel"))
                LoginPage.LogoutToLogin();
        }));

        return new ScrollView { Content = stack };
    }

    private static View SideLink(string glyph, string text, Func<Task> onTap)
    {
        var label = new HorizontalStackLayout { Spacing = 12, Padding = new Thickness(14, 7) };
        label.Add(Ui.Icon(glyph, 16, Ui.Muted));
        label.Add(new Label { Text = text, FontSize = 13, TextColor = Ui.Muted, VerticalOptions = LayoutOptions.Center });
        Ui.Clickable(label, async () =>
        {
            if (Shell.Current is AppShell shell) shell.FlyoutIsPresented = false;
            await onTap();
        });
        return label;
    }

    /// <summary>True when the open menu screen is the first screen (dashboard), so Back has nowhere to go.</summary>
    public static bool IsHome => _current == HomeRoute;

    /// <summary>Opens the first screen (dashboard).</summary>
    public Task OpenHomeAsync() => OpenAsync(HomeRoute);

    public async Task OpenAsync(string route)
    {
        _current = route;
        FlyoutIsPresented = false;
        BuildMenu();
        await GoToAsync("//" + route);
    }
}
