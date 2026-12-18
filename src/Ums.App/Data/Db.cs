using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;
using Ums.Data;

namespace Ums.App.Data;

/// <summary>Opens the local SQLite database (phase 1: one PC, one file in the app's data folder).</summary>
public static class Db
{
    public static string FilePath => Path.Combine(FileSystem.AppDataDirectory, "ums.db");

    /// <summary>Unique id of this PC, stamped on every record it creates.</summary>
    public static string DeviceId { get; private set; } = "";

    /// <summary>Opens the database. Changes are written to the audit log under the logged-in user's name.</summary>
    public static UmsDbContext Open() => UmsDbContext.CreateSqlite(FilePath, DeviceId, Auth.Current?.Username ?? "system");

    /// <summary>Creates the database on first run and loads settings. Call once at start-up.</summary>
    public static void Init()
    {
        DeviceId = Preferences.Default.Get("device_id", "");
        if (DeviceId.Length == 0)
        {
            DeviceId = Guid.NewGuid().ToString("N");
            Preferences.Default.Set("device_id", DeviceId);
        }

        using var db = Open();
        db.Database.EnsureCreated();
        // Add any tables/columns that a newer app version needs, keeping existing data.
        SchemaUpgrade.Upgrade(db);
        // DAK numbers are plain numbers now ("12", not "Unit-05-12").
        DakService.PlainNumbers(db);
        // Taxpayers from before businesses existed: move their single STRN into a Business (once).
        RecordService.MoveOldBusinesses(db);

        // Units are created by the Admin (Manage Units); nothing is made automatically.
        // Users from the first build kept one unit in User.UnitId: move it to the UserUnits table.
        foreach (var u in db.Users.IgnoreQueryFilters().Where(u => u.UnitId != null).ToList())
        {
            if (!db.UserUnits.Any(x => x.UserId == u.Id && x.UnitId == u.UnitId))
                db.UserUnits.Add(new UserUnit { UserId = u.Id, UnitId = u.UnitId!.Value });
            u.UnitId = null;
        }
        db.SaveChanges();

        AppSettings.Load(db);
    }
}
