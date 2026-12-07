using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>Admin only: add users, tick their units, set their role, switch off, set a new password.</summary>
public class UsersPage : BasePage
{
    public UsersPage() : base("Users") { }

    protected override void Build()
    {
        Add(Ui.H1("Users"));
        if (!Auth.IsAdmin)
        {
            Add(Ui.Small("Only the Admin can manage users."));
            return;
        }
        Add(Ui.Small("Admin: sees and manages everything. Officer and Clerk: see only the units ticked for them (one person can have several units)."));
        Add(Ui.Primary("+ Add User", async (_, _) => await Go(UserForm(null))));

        var unitNames = OfficeService.UnitNames();
        var userUnits = Auth.AllUserUnits();
        foreach (var u in Auth.Users())
        {
            var user = u;
            var names = userUnits[u.Id].Where(unitNames.ContainsKey).Select(id => unitNames[id]).ToList();
            var unit = u.Role == Roles.Admin ? "All units" : names.Count > 0 ? string.Join(", ", names) : "No unit";
            var parts = new List<string> { "@" + u.Username };
            if (u.Designation.Length > 0) parts.Add(u.Designation);
            parts.Add(unit);
            parts.Add(u.LastLogin is DateTime t ? $"last login {t:d MMM, h:mm tt}" : "never logged in");
            var badge = u.IsActive ? u.Role : "Switched off";
            Add(Ui.Row(new RowData(u.DisplayName, string.Join(" · ", parts), "", badge, !u.IsActive), () => Go(UserForm(user))));
        }
    }

    private static Page UserForm(User? u)
    {
        var units = OfficeService.Units();
        var unitLabels = units.Select(x => x.IsActive ? x.Name : x.Name + " (switched off)").ToList();
        var mine = u == null ? new List<Guid>() : Auth.UnitIdsOf(u.Id);
        var ticked = Enumerable.Range(0, units.Count).Where(i => mine.Contains(units[i].Id)).ToHashSet();
        if (u == null && units.Count == 1) ticked.Add(0);

        List<Guid> ChosenUnits(FormPage f) => f.Checked("units").Select(i => units[i].Id).ToList();

        const string unitsLabel = "Units (tick every unit this person works in; not needed for an Admin)";

        if (u == null)
        {
            return new FormPage("Add User", f =>
            {
                f.Text("name", "Name", "e.g. Muhammad Ali");
                f.Text("designation", "Designation", "e.g. Inspector, UDC");
                f.Text("username", "Username (for login)", "e.g. ali");
                f.Choice("role", "Role", Roles.All, Roles.Clerk);
                f.Checks("units", unitsLabel, unitLabels, ticked);
                if (units.Count == 0) f.Note("No units yet: add them in Manage Units first.");
                f.Password("password", "Password");
                f.Password("confirm", "Confirm password");
            }, "Save user", f =>
            {
                if (f.Get("password") != f.Get("confirm")) return "The passwords don't match.";
                Auth.CreateUser(f.Get("username"), f.Get("name"), f.Get("role"), f.Get("password"), f.Get("designation"), ChosenUnits(f));
                return null;
            });
        }

        return new FormPage($"Edit {u.DisplayName}", f =>
        {
            f.Note($"Username: {u.Username}");
            f.Text("name", "Name", value: u.DisplayName);
            f.Text("designation", "Designation", value: u.Designation);
            f.Choice("role", "Role", Roles.All, u.Role);
            f.Checks("units", unitsLabel, unitLabels, ticked);
            f.Switch("active", "Can log in", u.IsActive);
            f.Section("Set a new password (leave empty to keep the current one)");
            f.Password("password", "New password");
            f.Password("confirm", "Confirm new password");
        }, "Save", f =>
        {
            if (f.Get("password").Length > 0 && f.Get("password") != f.Get("confirm")) return "The new passwords don't match.";
            Auth.UpdateUser(u.Id, f.Get("name"), f.Get("designation"), f.Get("role"), ChosenUnits(f), f.Get("active") == "Yes");
            if (f.Get("password").Length > 0) Auth.ResetPassword(u.Id, f.Get("password"));
            return null;
        });
    }
}
