using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>Home screen: office name, counts and a tile for each unit the user may open.</summary>
public class DashboardPage : BasePage
{
    public DashboardPage() : base("Dashboard") { }

    protected override void Build()
    {
        Add(Ui.H1($"Welcome, {Auth.CurrentName}"));
        var line = string.Join(" · ", new[] { AppSettings.OfficeName, AppSettings.Department, DateTime.Today.ToString("dddd, d MMMM yyyy") }
            .Where(x => x.Trim().Length > 0));
        Add(Ui.Small(line));

        if (Auth.IsAdmin)
        {
            var c = OfficeService.Counts();
            Add(Ui.Tiles(
                Ui.Stat("Active units", c.Units.ToString()),
                Ui.Stat("Active users", c.ActiveUsers.ToString()),
                Ui.Stat("Logins today", c.LoginsToday.ToString()),
                Ui.Stat("Changes today", c.ChangesToday.ToString())));
        }

        Add(Ui.H2("Units"));
        var units = OfficeService.VisibleUnits();
        if (units.Count == 0)
        {
            Add(Ui.Small(Auth.IsAdmin ? "No active units. Add one in Manage Units." : "No unit is assigned to you yet. Ask the Admin."));
            return;
        }
        foreach (var u in units)
        {
            var unit = u;
            Add(Ui.Row(new RowData(u.Name, u.Description, "›", u.Code),
                async () => await ((AppShell)Shell.Current).OpenAsync(AppShell.UnitRoute(unit))));
        }
    }
}

/// <summary>
/// A unit's dashboard: its details, a tile for each app it uses (DAK, Record, Tax Liability) and its staff.
/// </summary>
public class UnitPage : BasePage
{
    private readonly Guid _unitId;

    public UnitPage(Guid unitId) : base(OfficeService.FindUnit(unitId)?.Name ?? "Unit")
    {
        _unitId = unitId;
    }

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Unit"));
            Add(Ui.Small("This unit is not available to you."));
            return;
        }

        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(Ui.Glyph.Store, 26, Ui.Ink));
        head.Add(Ui.H1(unit.Name));
        Add(head);
        var info = new List<string> { $"Code {unit.Code}" };
        if (unit.InCharge.Length > 0) info.Add($"In charge: {unit.InCharge}");
        if (unit.Description.Length > 0) info.Add(unit.Description);
        Add(Ui.Small(string.Join(" · ", info)));

        Add(Ui.H2("Apps"));
        var apps = UnitApps.Of(unit);
        if (apps.Count == 0)
        {
            Add(Ui.Small(Auth.IsAdmin ? "No apps are ticked for this unit. Tick them in Manage Units." : "No apps are switched on for this unit yet. Ask the Admin."));
        }
        else
        {
            var tiles = apps.Select(app => AppTile(unit, app)).ToArray();
            Add(Ui.Columns(Ui.IsDesktop ? 3 : 1, tiles));
        }

        Add(Ui.H2("Staff"));
        var staff = OfficeService.UnitStaff(unit.Id);
        if (staff.Count == 0) Add(Ui.Small(Auth.IsAdmin ? "No users in this unit yet. Tick this unit for them in Users." : "No users in this unit yet."));
        foreach (var s in staff)
            Add(Ui.Row(new RowData(s.DisplayName, s.Designation.Length > 0 ? s.Designation : "@" + s.Username, "",
                s.IsActive ? s.Role : "Switched off", !s.IsActive)));
    }

    /// <summary>A tile that opens one of the unit's apps.</summary>
    private View AppTile(Unit unit, string app)
    {
        var box = new VerticalStackLayout { Spacing = 6 };
        var top = new HorizontalStackLayout { Spacing = 10 };
        top.Add(Ui.Icon(AppShell.AppIcon(app), 22, Ui.AppBlue));
        top.Add(new Label { Text = app, FontSize = 17, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center });
        box.Add(top);
        box.Add(Ui.Small(UnitApps.Describe(app)));
        var counts = app switch
        {
            UnitApps.Record => RecordService.Counts(unit.Id) is var c ? $"{c.Files} files · {c.Out} out · {RecordService.TaxpayerCount(unit.Id)} taxpayers" : "",
            UnitApps.TaxLiability => $"{RecordService.TaxpayerCount(unit.Id)} taxpayers",
            _ => ""
        };
        if (counts.Length > 0) box.Add(new Label { Text = counts, FontSize = 13, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        var card = Ui.Card(box, null, 16);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            // Officers and clerks have the app in their side menu; the Admin opens it on top of the unit.
            if (!Auth.IsAdmin && Shell.Current is AppShell shell) await shell.OpenAsync(AppShell.AppRoute(unit, app));
            else await Go(AppPage.Make(unit.Id, app));
        };
        card.GestureRecognizers.Add(tap);
        return card;
    }
}

/// <summary>
/// One app of one unit (DAK, Record or Tax Liability). Step 1 shows what the app will hold;
/// its registers are built in the next steps.
/// </summary>
public class AppPage : BasePage
{
    private readonly Guid _unitId;
    private readonly string _app;

    public AppPage(Guid unitId, string app) : base(app)
    {
        _unitId = unitId;
        _app = app;
    }

    /// <summary>The screen for an app of a unit: Record is built (step 2); the others show what they will hold.</summary>
    public static Page Make(Guid unitId, string app) => app == UnitApps.Record ? new RecordPage(unitId) : new AppPage(unitId, app);

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › {_app}";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit) || !UnitApps.Of(unit).Contains(_app))
        {
            Add(Ui.H1(_app));
            Add(Ui.Small("This app is not available to you in this unit."));
            return;
        }

        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(AppShell.AppIcon(_app), 26, Ui.AppBlue));
        head.Add(Ui.H1($"{_app} · {unit.Name}"));
        Add(head);
        Add(Ui.Small(UnitApps.Describe(_app)));

        var (step, parts) = _app switch
        {
            UnitApps.Record => ("step 2", new[]
            {
                "Taxpayers of this unit: CNIC, NTN, STRN (one is required), name, business name, address, taxpayer status.",
                "Files register: file number; Misc. file (title, status) or Taxpayer file (linked taxpayer, short file status).",
                "File movement: who took a file and when it came back."
            }),
            UnitApps.TaxLiability => ("step 3", new[]
            {
                "Taxpayers: ready now (the same list as Record).",
                "Liabilities: tax year, tax type, order no. and date, section, amount, recovery stage, remarks.",
                "Payments: CPR no., date, amount. The balance is worked out automatically."
            }),
            UnitApps.Dak => ("step 4", new[]
            {
                "Receipt register: diary no., date, from, letter no. and date, subject, taxpayer (optional), marked to, status, scanned copy.",
                "Despatch register: despatch no., date, to, subject, mode, linked receipt."
            }),
            _ => ("a later step", Array.Empty<string>())
        };

        if (_app == UnitApps.TaxLiability)
        {
            // The taxpayer list is ready (step 2) and shared with Record.
            Add(Ui.Pill($"Taxpayers ({RecordService.TaxpayerCount(_unitId)})", async (_, _) => await Go(new TaxpayersPage(_unitId))));
        }

        var box = new VerticalStackLayout { Spacing = 6 };
        box.Add(new Label { Text = "What this app will hold", FontSize = 15, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        foreach (var p in parts) box.Add(Ui.Small("• " + p));
        box.Add(Ui.Badge($"Coming in {step}", true));
        Add(Ui.Card(box));

        var rights = Auth.IsAdmin ? "Admin: you can do everything here."
            : Auth.Current?.Role == Roles.Officer ? "Officer: you can add entries, edit or delete anyone's entries in this unit, and see reports."
            : "Clerk: you can add entries and edit your own entries.";
        Add(Ui.Small(rights));
    }
}

/// <summary>Admin only: add, change, switch off or delete units, and tick the apps each unit uses.</summary>
public class UnitsPage : BasePage
{
    public UnitsPage() : base("Manage Units") { }

    protected override void Build()
    {
        if (AppShell.MenuChanged)
        {
            // A unit was added / changed: start the menu again so it shows the change.
            AppShell.MenuChanged = false;
            Dispatcher.Dispatch(() => AppShell.Reload("units"));
        }
        Add(Ui.H1("Manage Units"));
        if (!Auth.IsAdmin)
        {
            Add(Ui.Small("Only the Admin can manage units."));
            return;
        }
        Add(Ui.Small("Units are the office's units, e.g. Unit-05. Tick the apps each unit uses. Tick a user's units in Users: they see only those units; the Admin sees all."));
        Add(Ui.Primary("+ Add Unit", async (_, _) => await Go(UnitForm(null))));

        var units = OfficeService.Units();
        if (units.Count == 0) Add(Ui.Small("No units yet."));
        foreach (var u in units)
        {
            var unit = u;
            var apps = UnitApps.Of(u);
            var sub = new List<string> { u.Code, apps.Count > 0 ? string.Join(", ", apps) : "no apps" };
            if (u.InCharge.Length > 0) sub.Add(u.InCharge);
            Add(Ui.Row(new RowData(u.Name, string.Join(" · ", sub), "",
                u.IsActive ? "Active" : "Switched off", !u.IsActive), () => Go(UnitForm(unit))));
        }
    }

    private static Page UnitForm(Unit? u)
    {
        var current = u == null ? UnitApps.All.ToList() : UnitApps.Of(u);
        var ticked = Enumerable.Range(0, UnitApps.All.Length).Where(i => current.Contains(UnitApps.All[i])).ToHashSet();
        return new FormPage(u == null ? "Add Unit" : $"Edit {u.Name}", f =>
        {
            f.Text("name", "Unit name", "e.g. Unit-05", value: u?.Name);
            f.Text("code", "Short code", "e.g. U05", value: u?.Code);
            f.Text("incharge", "Officer in charge", "Optional", value: u?.InCharge);
            f.Text("description", "Description", "Optional", value: u?.Description);
            f.Checks("apps", "Apps this unit uses", UnitApps.All, ticked);
            f.Switch("active", "Active", u?.IsActive ?? true);
        }, "Save unit", f =>
        {
            var apps = f.Checked("apps").Select(i => UnitApps.All[i]);
            var error = OfficeService.SaveUnit(u?.Id, f.Get("name"), f.Get("code"), apps, f.Get("incharge"), f.Get("description"), f.Get("active") == "Yes");
            if (error == null) AppShell.MenuChanged = true;
            return error;
        }, u == null ? null : () =>
        {
            var error = OfficeService.DeleteUnit(u.Id);
            if (error == null) AppShell.MenuChanged = true;
            return error;
        });
    }
}
