using Ums.App.Data;
using Ums.App.UI;

namespace Ums.App.Pages;

/// <summary>Admin only: office name, department, address...</summary>
public class SettingsPage : BasePage
{
    public SettingsPage() : base("Office Settings") { }

    protected override void Build()
    {
        Add(Ui.H1("Office Settings"));
        if (!Auth.IsAdmin)
        {
            Add(Ui.Small("Only the Admin can change office settings."));
            return;
        }

        var fields = new (string Key, string Label, string Placeholder)[]
        {
            ("OfficeName", "Office name", "e.g. Regional Tax Office, Peshawar"),
            ("Department", "Department", "e.g. Federal Board of Revenue"),
            ("Formation", "Formation / zone", "e.g. Zone-I"),
            ("HeadOfOffice", "Head of office", "e.g. Commissioner Inland Revenue"),
            ("Address", "Address", ""),
            ("City", "City", ""),
            ("Phone", "Phone", ""),
            ("Email", "Email", "")
        };
        var inputs = new Dictionary<string, Entry>();
        var box = new VerticalStackLayout { Spacing = 10 };
        foreach (var (key, label, placeholder) in fields)
        {
            var e = Ui.Input(placeholder);
            e.Text = AppSettings.Get(key);
            inputs[key] = e;
            box.Add(Ui.Field(label, e));
        }
        box.Add(Ui.Primary("Save settings", async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(inputs["OfficeName"].Text))
            {
                await Info("Please enter the office name.");
                return;
            }
            AppSettings.Save(inputs.ToDictionary(kv => kv.Key, kv => kv.Value.Text?.Trim() ?? ""));
            AppSettings.UpdateWindowTitle();
            await Info("Saved.");
            Redraw();
        }));
        Add(Ui.Card(box, null, 16));

        Add(Ui.H2("About"));
        Add(Ui.Small($"Unit Management System {AppInfo.Current.VersionString} · database: {Db.FilePath}"));
        Add(Ui.Small($"Log file: {Log.FilePath}"));
    }
}

/// <summary>Admin only: who changed what and when (newest first).</summary>
public class AuditLogPage : BasePage
{
    private string _search = "";

    public AuditLogPage() : base("Audit Log") { }

    protected override void Build()
    {
        Add(Ui.H1("Audit Log"));
        if (!Auth.IsAdmin)
        {
            Add(Ui.Small("Only the Admin can see the audit log."));
            return;
        }
        Add(Ui.Small("Every login and every change to units, users and settings is recorded here. Entries can't be edited or deleted."));

        var search = Ui.Input("Search by user, action or record");
        search.Text = _search;
        search.Completed += (_, _) =>
        {
            _search = search.Text ?? "";
            Redraw();
        };
        Add(Ui.SearchBox(search));

        var rows = OfficeService.Audit(300, _search);
        if (rows.Count == 0) Add(Ui.Small("Nothing found."));
        foreach (var a in rows)
            Add(Ui.Row(new RowData($"{a.Action} · {a.Entity}", a.Details, $"{a.At:d MMM yyyy, h:mm tt}", a.UserName)));
        if (rows.Count == 300) Add(Ui.Small("Showing the newest 300 entries. Search to find older ones."));
    }
}

/// <summary>Admin only: save a full copy of the database and see earlier backups.</summary>
public class BackupPage : BasePage
{
    public BackupPage() : base("Backup") { }

    protected override void Build()
    {
        Add(Ui.H1("Backup"));
        if (!Auth.IsAdmin)
        {
            Add(Ui.Small("Only the Admin can make backups."));
            return;
        }
        Add(Ui.Small("A backup is a complete copy of all office data. Keep a copy on a USB drive or another PC as well."));
        Add(Ui.Tiles(Ui.Stat("Last backup", OfficeService.LastBackup)));
        Add(Ui.Pill("Back up now", async (_, _) =>
        {
            try
            {
                var file = OfficeService.Backup();
                await Info($"Backup saved:\n{file}");
            }
            catch (Exception ex)
            {
                Log.Error("Backup", ex);
                await Info($"Backup failed: {ex.Message}");
            }
            Redraw();
        }));
        Add(Ui.Small($"Backups are saved in: {OfficeService.BackupFolder}. DAK scanned copies are copied to its \"scans\" folder."));
        Add(Ui.Small($"Live database: {Db.FilePath}"));

        var files = OfficeService.Backups();
        if (files.Count > 0)
        {
            Add(Ui.H2("Earlier backups"));
            foreach (var f in files.Take(20))
                Add(Ui.Row(new RowData(f.Name, $"{f.LastWriteTime:d MMM yyyy, h:mm tt}", $"{f.Length / 1024.0:0} KB")));
        }
    }
}
