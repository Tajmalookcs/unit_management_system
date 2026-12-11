using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>DAK app: receipt and despatch registers of one unit, numbering and scanned copies.</summary>
public static class DakService
{
    // ---------------------------------------------------------------- numbering

    /// <summary>The running number of a diary / despatch no.: "332" gives 332. Old numbers like "Unit-05-12" give 12 (0 if there is none).</summary>
    private static int SeqOf(string number)
    {
        var dash = number.LastIndexOf('-');
        var tail = dash >= 0 ? number[(dash + 1)..] : number;
        return int.TryParse(tail.Trim(), out var n) ? n : 0;
    }

    /// <summary>Checks a number typed by the user: digits only, e.g. 332. Returns it without spaces or leading zeros.</summary>
    private static string CleanNo(string number, string what)
    {
        var no = number.Trim();
        if (no.Length == 0) throw new InvalidOperationException($"Please enter the {what}.");
        if (!no.All(char.IsAsciiDigit) || !int.TryParse(no, out var n) || n <= 0)
            throw new InvalidOperationException($"The {what} must be a number only, e.g. 332.");
        return n.ToString();
    }

    /// <summary>Next diary no. for the unit in the year of <paramref name="on"/> (counting from 1 every 1 January), e.g. "332".</summary>
    public static string NextReceiptNo(Guid unitId, DateTime on)
    {
        using var db = Db.Open();
        var max = db.Receipts.Where(r => r.UnitId == unitId && r.Year == on.Year).Max(r => (int?)r.Seq) ?? 0;
        return (max + 1).ToString();
    }

    public static string NextDespatchNo(Guid unitId, DateTime on)
    {
        using var db = Db.Open();
        var max = db.Despatches.Where(d => d.UnitId == unitId && d.Year == on.Year).Max(d => (int?)d.Seq) ?? 0;
        return (max + 1).ToString();
    }

    /// <summary>
    /// Once at start-up: turns old numbers like "Unit-05-12" into plain "12", using the stored running number.
    /// A number is left as it is if the plain one is already used in the same unit and year.
    /// </summary>
    public static void PlainNumbers(Ums.Data.UmsDbContext db)
    {
        var receipts = db.Receipts.IgnoreQueryFilters().ToList();
        foreach (var r in receipts.Where(r => r.Seq > 0 && r.DiaryNo != r.Seq.ToString()))
        {
            var plain = r.Seq.ToString();
            if (!receipts.Any(x => x.Id != r.Id && x.UnitId == r.UnitId && x.Year == r.Year && x.DiaryNo == plain)) r.DiaryNo = plain;
        }
        var despatches = db.Despatches.IgnoreQueryFilters().ToList();
        foreach (var d in despatches.Where(d => d.Seq > 0 && d.DespatchNo != d.Seq.ToString()))
        {
            var plain = d.Seq.ToString();
            if (!despatches.Any(x => x.Id != d.Id && x.UnitId == d.UnitId && x.Year == d.Year && x.DespatchNo == plain)) d.DespatchNo = plain;
        }
        db.SaveChanges();
    }

    /// <summary>A register line: "332 - 11-Nov-26, M/S Hajvery".</summary>
    public static string Line(string number, DateTime on, string party) =>
        $"{number} - {on.ToString("dd-MMM-yy", System.Globalization.CultureInfo.InvariantCulture)}, {party}";

    // ---------------------------------------------------------------- checks

    private static void Guard(Guid unitId, BaseEntity? existing)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
        if (existing != null && !Auth.CanEdit(existing))
            throw new InvalidOperationException("A Clerk can change only the entries they made. Ask the unit's Officer.");
    }

    private static bool Has(string text, string search) => text.Contains(search, StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- scanned copies

    /// <summary>Folder for scanned copies (inside the app's data folder, next to the database).</summary>
    public static string ScanFolder => Path.Combine(FileSystem.AppDataDirectory, "scans");

    /// <summary>Copies a chosen file into the scans folder and returns its new file name.</summary>
    private static string StoreScan(string sourcePath, string number)
    {
        Directory.CreateDirectory(ScanFolder);
        var safe = new string(number.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        var name = $"{safe}_{Guid.NewGuid():N}{Path.GetExtension(sourcePath)}";
        File.Copy(sourcePath, Path.Combine(ScanFolder, name));
        return name;
    }

    /// <summary>Keeps the old scan, or stores a newly chosen one (a path outside the scans folder).</summary>
    private static string ScanValue(string current, string chosen, string number)
    {
        if (string.IsNullOrWhiteSpace(chosen) || chosen == current) return current;
        if (!File.Exists(chosen)) throw new InvalidOperationException("The chosen scanned file can't be found.");
        return StoreScan(chosen, number);
    }

    public static string? ScanPath(string scanFile) =>
        string.IsNullOrEmpty(scanFile) ? null : Path.Combine(ScanFolder, scanFile);

    /// <summary>Opens a scanned copy with the PC's own viewer.</summary>
    public static async Task OpenScan(string scanFile)
    {
        var path = ScanPath(scanFile);
        if (path == null || !File.Exists(path)) throw new InvalidOperationException("The scanned copy is missing.");
        await Launcher.Default.OpenAsync(new OpenFileRequest("Scanned copy", new ReadOnlyFile(path)));
    }

    // ---------------------------------------------------------------- receipts

    public record ReceiptInput(string DiaryNo, DateTime ReceivedOn, string From, string LetterNo, DateTime? LetterDate,
        string Subject, Guid? TaxpayerId, string MarkedTo, string Status, string Remarks, string ScanPath);

    public static Guid SaveReceipt(Guid unitId, Guid? id, ReceiptInput r)
    {
        var no = CleanNo(r.DiaryNo, "diary no.");
        if (r.From.Trim().Length == 0) throw new InvalidOperationException("Please enter who the letter is from.");
        if (r.Subject.Trim().Length == 0) throw new InvalidOperationException("Please enter the subject.");
        using var db = Db.Open();
        DakReceipt? row = id is Guid existing ? db.Receipts.Find(existing) ?? throw new InvalidOperationException("Receipt not found.") : null;
        Guard(unitId, row);
        var year = r.ReceivedOn.Year;
        var lower = no.ToLowerInvariant();
        if (db.Receipts.Where(x => x.UnitId == unitId && x.Year == year && x.Id != id).AsEnumerable().Any(x => x.DiaryNo.ToLowerInvariant() == lower))
            throw new InvalidOperationException($"Diary no. {no} is already used in {year}.");

        if (row == null)
        {
            row = new DakReceipt { UnitId = unitId };
            db.Receipts.Add(row);
        }
        row.DiaryNo = no;
        row.Year = year;
        row.Seq = SeqOf(no);
        row.ReceivedOn = r.ReceivedOn.Date;
        row.From = r.From.Trim();
        row.LetterNo = r.LetterNo.Trim();
        row.LetterDate = r.LetterDate?.Date;
        row.Subject = r.Subject.Trim();
        row.TaxpayerId = r.TaxpayerId;
        row.MarkedTo = r.MarkedTo.Trim();
        row.Status = DakStatus.All.Contains(r.Status) ? r.Status : DakStatus.Pending;
        row.Remarks = r.Remarks.Trim();
        row.ScanFile = ScanValue(row.ScanFile, r.ScanPath, no);
        db.SaveChanges();
        return row.Id;
    }

    public static string? DeleteReceipt(Guid id)
    {
        using var db = Db.Open();
        var row = db.Receipts.Find(id);
        if (row == null) return "Receipt not found.";
        Guard(row.UnitId, row);
        db.Receipts.Remove(row); // soft delete
        foreach (var d in db.Despatches.Where(d => d.ReceiptId == id)) d.ReceiptId = null;
        db.SaveChanges();
        return null;
    }

    public static DakReceipt? FindReceipt(Guid id)
    {
        using var db = Db.Open();
        return db.Receipts.AsNoTracking().FirstOrDefault(r => r.Id == id);
    }

    public static DakDespatch? FindDespatch(Guid id)
    {
        using var db = Db.Open();
        return db.Despatches.AsNoTracking().FirstOrDefault(d => d.Id == id);
    }

    public static class ReceiptFilters
    {
        public const string All = "All receipts";
        public const string Pending = "Pending";
        public const string Disposed = "Disposed";
        public const string ThisMonth = "This month";
        public static readonly string[] List = { All, Pending, Disposed, ThisMonth };
    }

    public static List<DakReceipt> Receipts(Guid unitId, string search = "", string filter = ReceiptFilters.All)
    {
        using var db = Db.Open();
        var q = db.Receipts.AsNoTracking().Where(r => r.UnitId == unitId);
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        q = filter switch
        {
            ReceiptFilters.Pending => q.Where(r => r.Status == DakStatus.Pending),
            ReceiptFilters.Disposed => q.Where(r => r.Status == DakStatus.Disposed),
            ReceiptFilters.ThisMonth => q.Where(r => r.ReceivedOn >= monthStart),
            _ => q
        };
        var list = q.ToList();
        search = search.Trim();
        if (search.Length > 0)
        {
            var names = TaxpayerNames(db, unitId);
            list = list.Where(r => Has(r.DiaryNo, search) || Has(r.Subject, search) || Has(r.From, search) || Has(r.LetterNo, search)
                || Has(r.MarkedTo, search) || (r.TaxpayerId is Guid t && names.TryGetValue(t, out var n) && Has(n, search))).ToList();
        }
        return list.OrderByDescending(r => r.ReceivedOn).ThenByDescending(r => r.Year).ThenByDescending(r => r.Seq).ToList();
    }

    // ---------------------------------------------------------------- despatches

    public record DespatchInput(string DespatchNo, DateTime SentOn, string To, string Subject, string Mode,
        Guid? TaxpayerId, Guid? ReceiptId, bool DisposeReceipt, string Remarks, string ScanPath);

    public static Guid SaveDespatch(Guid unitId, Guid? id, DespatchInput d)
    {
        var no = CleanNo(d.DespatchNo, "despatch no.");
        if (d.To.Trim().Length == 0) throw new InvalidOperationException("Please enter who the letter is sent to.");
        if (d.Subject.Trim().Length == 0) throw new InvalidOperationException("Please enter the subject.");
        using var db = Db.Open();
        DakDespatch? row = id is Guid existing ? db.Despatches.Find(existing) ?? throw new InvalidOperationException("Despatch not found.") : null;
        Guard(unitId, row);
        var year = d.SentOn.Year;
        var lower = no.ToLowerInvariant();
        if (db.Despatches.Where(x => x.UnitId == unitId && x.Year == year && x.Id != id).AsEnumerable().Any(x => x.DespatchNo.ToLowerInvariant() == lower))
            throw new InvalidOperationException($"Despatch no. {no} is already used in {year}.");

        if (row == null)
        {
            row = new DakDespatch { UnitId = unitId };
            db.Despatches.Add(row);
        }
        row.DespatchNo = no;
        row.Year = year;
        row.Seq = SeqOf(no);
        row.SentOn = d.SentOn.Date;
        row.To = d.To.Trim();
        row.Subject = d.Subject.Trim();
        row.Mode = d.Mode;
        row.TaxpayerId = d.TaxpayerId;
        row.ReceiptId = d.ReceiptId;
        row.Remarks = d.Remarks.Trim();
        row.ScanFile = ScanValue(row.ScanFile, d.ScanPath, no);

        // A reply can close the letter it answers.
        if (d.ReceiptId is Guid rid && d.DisposeReceipt)
        {
            var receipt = db.Receipts.Find(rid);
            if (receipt != null && receipt.Status != DakStatus.Disposed)
            {
                receipt.Status = DakStatus.Disposed;
                if (receipt.Remarks.Length == 0) receipt.Remarks = $"Replied by despatch {no}";
            }
        }
        db.SaveChanges();
        return row.Id;
    }

    public static string? DeleteDespatch(Guid id)
    {
        using var db = Db.Open();
        var row = db.Despatches.Find(id);
        if (row == null) return "Despatch not found.";
        Guard(row.UnitId, row);
        db.Despatches.Remove(row); // soft delete
        db.SaveChanges();
        return null;
    }

    public static class DespatchFilters
    {
        public const string All = "All despatches";
        public const string ThisMonth = "This month";
        public static readonly string[] List = { All, ThisMonth };
    }

    public static List<DakDespatch> Despatches(Guid unitId, string search = "", string filter = DespatchFilters.All)
    {
        using var db = Db.Open();
        var q = db.Despatches.AsNoTracking().Where(d => d.UnitId == unitId);
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        if (filter == DespatchFilters.ThisMonth) q = q.Where(d => d.SentOn >= monthStart);
        var list = q.ToList();
        search = search.Trim();
        if (search.Length > 0)
        {
            var names = TaxpayerNames(db, unitId);
            list = list.Where(d => Has(d.DespatchNo, search) || Has(d.Subject, search) || Has(d.To, search) || Has(d.Mode, search)
                || (d.TaxpayerId is Guid t && names.TryGetValue(t, out var n) && Has(n, search))).ToList();
        }
        return list.OrderByDescending(d => d.SentOn).ThenByDescending(d => d.Year).ThenByDescending(d => d.Seq).ToList();
    }

    /// <summary>Despatches sent on one day, in number order (for the courier's despatch list).</summary>
    public static List<DakDespatch> DespatchesOn(Guid unitId, DateTime day)
    {
        using var db = Db.Open();
        var d0 = day.Date;
        var d1 = d0.AddDays(1);
        return db.Despatches.AsNoTracking().Where(d => d.UnitId == unitId && d.SentOn >= d0 && d.SentOn < d1)
            .ToList().OrderBy(d => d.Seq).ThenBy(d => d.DespatchNo).ToList();
    }

    /// <summary>Despatches that answer a receipt.</summary>
    public static List<DakDespatch> Replies(Guid receiptId)
    {
        using var db = Db.Open();
        return db.Despatches.AsNoTracking().Where(d => d.ReceiptId == receiptId).ToList().OrderBy(d => d.SentOn).ToList();
    }

    private static Dictionary<Guid, string> TaxpayerNames(Ums.Data.UmsDbContext db, Guid unitId) =>
        db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).ToDictionary(t => t.Id, t => t.Name);

    // ---------------------------------------------------------------- counts

    public record DakCounts(int ReceivedToday, int Pending, int SentToday, int ReceivedThisYear);

    public static DakCounts Counts(Guid unitId)
    {
        using var db = Db.Open();
        var today = DateTime.Today;
        return new DakCounts(
            db.Receipts.Count(r => r.UnitId == unitId && r.ReceivedOn == today),
            db.Receipts.Count(r => r.UnitId == unitId && r.Status == DakStatus.Pending),
            db.Despatches.Count(d => d.UnitId == unitId && d.SentOn == today),
            db.Receipts.Count(r => r.UnitId == unitId && r.Year == today.Year));
    }
}
