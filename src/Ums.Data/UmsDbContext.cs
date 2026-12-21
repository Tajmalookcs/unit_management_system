using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.Data;

public class UmsDbContext : DbContext
{
    private readonly string _deviceId;
    private readonly string _userName;

    public UmsDbContext(DbContextOptions<UmsDbContext> options, string deviceId = "", string userName = "") : base(options)
    {
        _deviceId = deviceId;
        _userName = userName;
    }

    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserUnit> UserUnits => Set<UserUnit>();
    public DbSet<Taxpayer> Taxpayers => Set<Taxpayer>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<OfficeFile> Files => Set<OfficeFile>();
    public DbSet<FileMovement> FileMovements => Set<FileMovement>();
    public DbSet<DakReceipt> Receipts => Set<DakReceipt>();
    public DbSet<DakDespatch> Despatches => Set<DakDespatch>();
    public DbSet<PaperMove> PaperMoves => Set<PaperMove>();
    public DbSet<Liability> Liabilities => Set<Liability>();
    public DbSet<LiabilityPayment> Payments => Set<LiabilityPayment>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<Setting> Settings => Set<Setting>();

    /// <summary>
    /// Creates a context for a local SQLite file (phase 1: one PC).
    /// Later, for the LAN, only this provider changes (SQL Server Express on the main PC).
    /// </summary>
    public static UmsDbContext CreateSqlite(string dbPath, string deviceId, string userName)
    {
        var options = new DbContextOptionsBuilder<UmsDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;
        return new UmsDbContext(options, deviceId, userName);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQLite has no decimal type; store as REAL so totals can be summed in the database
        // (tax amounts in later phases).
        builder.Properties<decimal>().HaveConversion<double>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Soft-deleted rows are hidden from normal queries.
        b.Entity<Unit>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<User>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<Taxpayer>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<OfficeFile>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<FileMovement>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<Taxpayer>().Ignore(t => t.Numbers);
        b.Entity<Taxpayer>().HasIndex(t => t.UnitId);
        b.Entity<Business>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<Business>().Ignore(x => x.Label);
        b.Entity<Business>().HasIndex(x => x.UnitId);
        b.Entity<Business>().HasIndex(x => x.TaxpayerId);
        b.Entity<OfficeFile>().HasIndex(f => f.UnitId);
        b.Entity<OfficeFile>().HasIndex(f => f.TaxpayerId);
        b.Entity<FileMovement>().HasIndex(m => m.FileId);
        b.Entity<DakReceipt>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<DakDespatch>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<DakReceipt>().HasIndex(r => new { r.UnitId, r.Year });
        b.Entity<DakDespatch>().HasIndex(d => new { d.UnitId, d.Year });
        b.Entity<DakDespatch>().HasIndex(d => d.ReceiptId);
        b.Entity<DakDespatch>().HasIndex(d => d.TaxpayerId);
        b.Entity<DakDespatch>().HasIndex(d => d.NoticeId);
        b.Entity<DakReceipt>().HasIndex(r => r.FileId);
        b.Entity<DakDespatch>().HasIndex(d => d.FileId);
        b.Entity<PaperMove>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<PaperMove>().HasIndex(m => m.PaperId);
        b.Entity<Liability>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<LiabilityPayment>().HasQueryFilter(e => !e.IsDeleted);
        b.Entity<Liability>().HasIndex(l => l.UnitId);
        b.Entity<Liability>().HasIndex(l => l.TaxpayerId);
        b.Entity<LiabilityPayment>().HasIndex(p => p.LiabilityId);

        b.Entity<Unit>().HasIndex(u => u.Code);
        b.Entity<User>().HasIndex(u => u.Username);
        b.Entity<AuditEntry>().HasIndex(a => a.At);
        b.Entity<UserUnit>().HasIndex(x => x.UserId);
        b.Entity<UserUnit>().HasIndex(x => x.UnitId);
        b.Entity<Setting>().HasKey(s => s.Key);
    }

    /// <summary>Stamps time / device fields, turns deletes into soft deletes and writes the audit log.</summary>
    private void BeforeSave()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<Setting>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified).ToList())
            entry.Entity.UpdatedAt = now;

        var changed = ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in changed)
        {
            string action = entry.State switch
            {
                EntityState.Added => "Added",
                EntityState.Deleted => "Deleted",
                _ => "Changed"
            };
            if (entry.State == EntityState.Deleted)
            {
                // Never hard-delete office records; mark them instead.
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
            }
            else if (entry.State == EntityState.Modified && entry.Entity.IsDeleted)
            {
                action = "Deleted";
            }

            entry.Entity.UpdatedAt = now;
            if (entry.State == EntityState.Added && string.IsNullOrEmpty(entry.Entity.DeviceId))
                entry.Entity.DeviceId = _deviceId;
            if (entry.State == EntityState.Added && string.IsNullOrEmpty(entry.Entity.CreatedBy))
                entry.Entity.CreatedBy = _userName;

            // Login stamps alone ("last login", "remember me") are not worth an audit line.
            if (action == "Changed" && entry.Entity is User && OnlyLoginFieldsChanged(entry)) continue;

            AuditLog.Add(new AuditEntry
            {
                At = DateTime.Now,
                UserName = _userName,
                Action = action,
                Entity = entry.Entity.GetType().Name,
                EntityId = entry.Entity.Id,
                Details = Describe(entry.Entity)
            });
        }
    }

    private static readonly HashSet<string> LoginFields = new()
    {
        nameof(User.LastLogin), nameof(User.RememberTokenHash), nameof(BaseEntity.UpdatedAt)
    };

    private static bool OnlyLoginFieldsChanged(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) =>
        entry.Properties.Where(p => p.IsModified).All(p => LoginFields.Contains(p.Metadata.Name));

    /// <summary>A short readable name for the audit log (never a password).</summary>
    private static string Describe(BaseEntity e) => e switch
    {
        Unit u => $"{u.Name} ({u.Code})",
        User u => $"{u.DisplayName} (@{u.Username}, {u.Role})",
        Taxpayer t => $"{t.Name} ({t.Numbers})",
        Business x => $"{x.Label}",
        OfficeFile f => $"File {f.FileNo} ({f.FileType})",
        DakReceipt r => $"Receipt {r.DiaryNo}: {r.Subject} ({r.Status})",
        DakDespatch d => DespatchKinds.IsNotice(d.Kind)
            ? $"Despatch {d.DespatchNo}: {d.Kind} ({d.Subject})" : $"Despatch {d.DespatchNo}: {d.Subject}",
        Liability l => $"Liability {l.TaxType} {l.TaxYear}, order {l.OrderNo}, Rs {l.Amount:N0} ({l.Stage})",
        LiabilityPayment p => $"Payment CPR {p.CprNo}, Rs {p.Amount:N0} on {p.PaidOn:d MMM yyyy}",
        PaperMove p => p.ToFileId == null ? $"{p.PaperType} taken out of its file" : $"{p.PaperType} put in a file",
        FileMovement m => m.ReturnedOn == null ? $"File given to {m.TakenBy}" : $"File returned by {m.TakenBy}",
        _ => e.Id.ToString()
    };

    /// <summary>Adds a free-form line to the audit log (e.g. login, backup). Saved with the next SaveChanges.</summary>
    public void Audit(string action, string entity, string details)
    {
        AuditLog.Add(new AuditEntry { At = DateTime.Now, UserName = _userName, Action = action, Entity = entity, Details = details });
    }

    public override int SaveChanges()
    {
        BeforeSave();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        BeforeSave();
        return base.SaveChangesAsync(cancellationToken);
    }
}
