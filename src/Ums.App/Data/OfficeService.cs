using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>Reads and writes for units, the dashboard, the audit log and backups.</summary>
public static class OfficeService
{
    // ---------------------------------------------------------------- units

    public static List<Unit> Units(bool activeOnly = false)
    {
        using var db = Db.Open();
        var q = db.Units.AsNoTracking();
        if (activeOnly) q = q.Where(u => u.IsActive);
        return q.ToList().OrderBy(u => u.SortOrder).ThenBy(u => u.Name).ToList();
    }

    /// <summary>Active units the logged-in user may open.</summary>
    public static List<Unit> VisibleUnits() => Units(activeOnly: true).Where(Auth.CanSee).ToList();

    public static Unit? FindUnit(Guid id)
    {
        using var db = Db.Open();
        return db.Units.AsNoTracking().FirstOrDefault(u => u.Id == id);
    }

    /// <summary>Adds (id = null) or changes a unit. Returns an error message or null.</summary>
    public static string? SaveUnit(Guid? id, string name, string code, IEnumerable<string> apps, string inCharge, string description, bool active)
    {
        name = name.Trim();
        code = code.Trim().ToUpperInvariant();
        if (name.Length == 0) return "Please enter the unit's name.";
        if (code.Length == 0) return "Please enter a short code, e.g. U05.";
        if (code.Length > 8 || code.Any(char.IsWhiteSpace)) return "The code must be one word of up to 8 letters.";

        using var db = Db.Open();
        if (db.Units.Any(u => u.Code == code && u.Id != id)) return $"Another unit already uses the code {code}.";

        Unit unit;
        if (id is Guid existing)
        {
            unit = db.Units.Find(existing) ?? throw new InvalidOperationException("Unit not found.");
        }
        else
        {
            unit = new Unit { SortOrder = (db.Units.Max(u => (int?)u.SortOrder) ?? 0) + 1 };
            db.Units.Add(unit);
        }
        unit.Name = name;
        unit.Code = code;
        unit.Apps = UnitApps.Join(apps);
        unit.InCharge = inCharge.Trim();
        unit.Description = description.Trim();
        unit.IsActive = active;
        db.SaveChanges();
        return null;
    }

    /// <summary>Deletes a unit that has no users. Returns an error message or null.</summary>
    public static string? DeleteUnit(Guid id)
    {
        using var db = Db.Open();
        var staffIds = db.UserUnits.Where(x => x.UnitId == id).Select(x => x.UserId).ToList();
        if (db.Users.Any(u => staffIds.Contains(u.Id)))
            return "This unit still has users. Untick it for them in Users first, or switch the unit off instead.";
        var unit = db.Units.Find(id);
        if (unit == null) return "Unit not found.";
        db.Units.Remove(unit); // soft delete (kept in the database, hidden everywhere)
        db.SaveChanges();
        return null;
    }

    /// <summary>Users who work in a unit.</summary>
    public static List<User> UnitStaff(Guid unitId)
    {
        using var db = Db.Open();
        var ids = db.UserUnits.Where(x => x.UnitId == unitId).Select(x => x.UserId).ToList();
        return db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToList()
            .OrderBy(u => u.Role).ThenBy(u => u.DisplayName).ToList();
    }

    /// <summary>Unit names by id (for user lists).</summary>
    public static Dictionary<Guid, string> UnitNames() => Units().ToDictionary(u => u.Id, u => u.Name);

    // ---------------------------------------------------------------- dashboard

    public record DashboardCounts(int Units, int ActiveUsers, int LoginsToday, int ChangesToday);

    public static DashboardCounts Counts()
    {
        using var db = Db.Open();
        var today = DateTime.Today;
        return new DashboardCounts(
            db.Units.Count(u => u.IsActive),
            db.Users.Count(u => u.IsActive),
            db.AuditLog.Count(a => a.At >= today && a.Action == "Login"),
            db.AuditLog.Count(a => a.At >= today && a.Action != "Login" && a.Action != "Logout"));
    }

    // ---------------------------------------------------------------- audit log

    public static List<AuditEntry> Audit(int take = 300, string search = "")
    {
        using var db = Db.Open();
        var q = db.AuditLog.AsNoTracking();
        search = search.Trim();
        if (search.Length > 0)
            q = q.Where(a => a.UserName.Contains(search) || a.Details.Contains(search) || a.Entity.Contains(search) || a.Action.Contains(search));
        return q.OrderByDescending(a => a.Id).Take(take).ToList();
    }

    // ---------------------------------------------------------------- backup

    /// <summary>Folder where backups are saved: Documents\UMS Backups.</summary>
    public static string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UMS Backups");

    /// <summary>Saves a complete copy of the database. Returns the file path.</summary>
    public static string Backup()
    {
        Directory.CreateDirectory(BackupFolder);
        var file = Path.Combine(BackupFolder, $"ums-backup-{DateTime.Now:yyyy-MM-dd_HHmm}.db");
        using (var db = Db.Open())
        {
            // VACUUM INTO writes a clean, complete copy even while the app is open.
            var conn = db.Database.GetDbConnection();
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "VACUUM INTO $file";
            var p = cmd.CreateParameter();
            p.ParameterName = "$file";
            p.Value = file;
            cmd.Parameters.Add(p);
            cmd.ExecuteNonQuery();
        }
        var scans = BackupScans();
        using (var db = Db.Open())
        {
            db.Audit("Backup", "Database", scans > 0 ? $"{file} (+{scans} scanned copies)" : file);
            db.SaveChanges();
        }
        Preferences.Default.Set("last_backup", DateTime.Now.ToString("d MMM yyyy, h:mm tt"));
        Log.Info($"Backup saved: {file}");
        return file;
    }

    /// <summary>
    /// Copies DAK scanned copies to "UMS Backups\scans". Scan files never change (each has its own name),
    /// so only new ones are copied. Returns how many were copied.
    /// </summary>
    private static int BackupScans()
    {
        if (!Directory.Exists(DakService.ScanFolder)) return 0;
        var target = Path.Combine(BackupFolder, "scans");
        Directory.CreateDirectory(target);
        int copied = 0;
        foreach (var src in Directory.GetFiles(DakService.ScanFolder))
        {
            var dest = Path.Combine(target, Path.GetFileName(src));
            if (File.Exists(dest)) continue;
            File.Copy(src, dest);
            copied++;
        }
        return copied;
    }

    public static List<FileInfo> Backups() =>
        Directory.Exists(BackupFolder)
            ? new DirectoryInfo(BackupFolder).GetFiles("ums-backup-*.db").OrderByDescending(f => f.LastWriteTime).ToList()
            : new List<FileInfo>();

    public static string LastBackup => Preferences.Default.Get("last_backup", "never");
}
