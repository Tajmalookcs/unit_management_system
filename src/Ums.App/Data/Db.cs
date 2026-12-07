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

        // First run: the three units agreed in phase 1. More can be added in Units.
        if (!db.Units.IgnoreQueryFilters().Any())
        {
            db.Units.Add(new Unit { Name = "DAK (Receipt / Despatch)", Code = "DAK", Kind = UnitKinds.Dak, SortOrder = 1,
                Description = "Letters received and sent by the office." });
            db.Units.Add(new Unit { Name = "Record (Files)", Code = "REC", Kind = UnitKinds.Record, SortOrder = 2,
                Description = "Office files: where each file is and who has it." });
            db.Units.Add(new Unit { Name = "Tax Liability", Code = "TAX", Kind = UnitKinds.TaxLiability, SortOrder = 3,
                Description = "Tax liabilities of taxpayers of this formation, payments and recovery." });
            db.SaveChanges();
        }

        AppSettings.Load(db);
    }
}
