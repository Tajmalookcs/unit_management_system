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
/// A unit's own screen. Phase 1 shows the unit's details and staff; the module screens
/// (DAK registers, file records, tax liabilities) are added here in the next phases.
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
        head.Add(Ui.Icon(AppShell.UnitIcon(unit.Kind), 26, Ui.Ink));
        head.Add(Ui.H1(unit.Name));
        Add(head);
        if (unit.Description.Length > 0) Add(Ui.Small(unit.Description));
        Add(Ui.Small($"Code {unit.Code}" + (unit.InCharge.Length > 0 ? $" · In charge: {unit.InCharge}" : "")));

        Add(Ui.H2("Work of this unit"));
        var (title, next) = unit.Kind switch
        {
            UnitKinds.Dak => ("DAK registers", "Receipt register (diary no., date, from, subject, marked to) and despatch register, linked to each other, with scanned copies."),
            UnitKinds.Record => ("File records", "Files register (file no., title, category, rack / location, open or closed) with each file's movement history."),
            UnitKinds.TaxLiability => ("Tax liabilities", "Taxpayers (NTN / CNIC) and liabilities per tax year, with payments, balance and recovery status."),
            _ => ("Unit work", "Screens for this unit will be agreed and added in a later phase.")
        };
        var soon = new VerticalStackLayout { Spacing = 4 };
        soon.Add(new Label { Text = title, FontSize = 15, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        soon.Add(Ui.Small(next));
        soon.Add(Ui.Badge("Coming in the next phase", true));
        Add(Ui.Card(soon));

        Add(Ui.H2("Staff"));
        var staff = OfficeService.UnitStaff(unit.Id);
        if (staff.Count == 0) Add(Ui.Small(Auth.IsAdmin ? "No users in this unit yet. Tick this unit for them in Users." : "No users in this unit yet."));
        foreach (var s in staff)
            Add(Ui.Row(new RowData(s.DisplayName, s.Designation.Length > 0 ? s.Designation : "@" + s.Username, "",
                s.IsActive ? s.Role : "Switched off", !s.IsActive)));
    }
}

/// <summary>Admin only: add, change, switch off or delete units.</summary>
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
        Add(Ui.Small("Only the Admin creates units. Tick a user's units in Users: they see only those units; the Admin sees all."));
        Add(Ui.Primary("+ Add Unit", async (_, _) => await Go(UnitForm(null))));

        foreach (var u in OfficeService.Units())
        {
            var unit = u;
            Add(Ui.Row(new RowData(u.Name, $"{u.Code} · {u.Kind}" + (u.InCharge.Length > 0 ? $" · {u.InCharge}" : ""), "",
                u.IsActive ? "Active" : "Switched off", !u.IsActive), () => Go(UnitForm(unit))));
        }
    }

    private static Page UnitForm(Unit? u) => new FormPage(u == null ? "Add Unit" : $"Edit {u.Name}", f =>
    {
        f.Text("name", "Unit name", "e.g. DAK (Receipt / Despatch)", value: u?.Name);
        f.Text("code", "Short code", "e.g. DAK", value: u?.Code);
        f.Choice("kind", "Type of work", UnitKinds.All, u?.Kind ?? UnitKinds.Other);
        f.Text("incharge", "Officer in charge", "Optional", value: u?.InCharge);
        f.Text("description", "Description", "Optional", value: u?.Description);
        f.Switch("active", "Active", u?.IsActive ?? true);
    }, "Save unit", f =>
    {
        var error = OfficeService.SaveUnit(u?.Id, f.Get("name"), f.Get("code"), f.Get("kind"), f.Get("incharge"), f.Get("description"), f.Get("active") == "Yes");
        if (error == null) AppShell.MenuChanged = true;
        return error;
    }, u == null ? null : () =>
    {
        var error = OfficeService.DeleteUnit(u.Id);
        if (error == null) AppShell.MenuChanged = true;
        return error;
    });
}
