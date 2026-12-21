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
        // "304" or "304-A": the number part.
        var lead = new string(number.TakeWhile(char.IsAsciiDigit).ToArray());
        if (lead.Length > 0 && int.TryParse(lead, out var n0)) return n0;
        var dash = number.LastIndexOf('-');
        var tail = dash >= 0 ? number[(dash + 1)..] : number;
        return int.TryParse(tail.Trim(), out var n) ? n : 0;
    }

    /// <summary>Checks a number typed by the user: digits only, e.g. 332. Returns it without spaces or leading zeros.</summary>
    /// <summary>
    /// A despatch no. may carry a letter when the same number went to two parties: "304a", "304 A", "304-a" give "304-A".
    /// </summary>
    private static string CleanDespatchNo(string number)
    {
        var t = new string(number.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        var digits = new string(t.TakeWhile(char.IsAsciiDigit).ToArray());
        var rest = t[digits.Length..].TrimStart('-');
        if (digits.Length > 0 && rest.Length == 1 && rest[0] is >= 'A' and <= 'Z')
            return $"{CleanNo(digits, "despatch no.")}-{rest}";
        if (rest.Length > 0) throw new InvalidOperationException("The despatch no. must be a number, e.g. 332 (or 332-A for a second letter with the same number).");
        return CleanNo(digits, "despatch no.");
    }

    /// <summary>The first free "304-A", "304-B" … for a number already used in the unit and year.</summary>
    private static string NextLetter(Ums.Data.UmsDbContext db, Guid unitId, int year, string number, Guid? id)
    {
        var plain = number.Split('-')[0];
        var used = db.Despatches.Where(x => x.UnitId == unitId && x.Year == year && x.Id != id).Select(x => x.DespatchNo).ToList()
            .Select(x => x.ToUpperInvariant()).ToHashSet();
        for (var c = 'A'; c <= 'Z'; c++)
            if (!used.Contains($"{plain}-{c}")) return $"{plain}-{c}";
        throw new InvalidOperationException($"Despatch no. {plain} is used too many times in {year}.");
    }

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
        string Subject, Guid? TaxpayerId, string MarkedTo, string Status, string Remarks, string ScanPath)
    {
        /// <summary>The file the paper is put in (null = pending to file).</summary>
        public Guid? FileId { get; init; }
    }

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
        var saved = row;
        PaperService.SetFile(db, unitId, PaperTypes.Receipt, row.Id, row.FileId, r.FileId, v => saved.FileId = v);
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

    /// <summary>
    /// Saved despatches with the number typed (304, plus 304-A, 304-B … with the same digits) in the unit and year,
    /// the number typed first. Empty when the number typed is not saved yet or is not a valid number.
    /// </summary>
    public static List<DakDespatch> SameNumber(Guid unitId, int year, string number)
    {
        string no;
        try { no = CleanDespatchNo(number); }
        catch (InvalidOperationException) { return new List<DakDespatch>(); }
        var plain = no.Split('-')[0];
        using var db = Db.Open();
        var list = db.Despatches.AsNoTracking()
            .Where(x => x.UnitId == unitId && x.Year == year && (x.DespatchNo == plain || x.DespatchNo.StartsWith(plain + "-")))
            .ToList();
        bool Exact(DakDespatch x) => x.DespatchNo.Equals(no, StringComparison.OrdinalIgnoreCase);
        if (!list.Any(Exact)) return new List<DakDespatch>();
        return list.OrderBy(x => Exact(x) ? 0 : 1).ThenBy(x => x.DespatchNo).ToList();
    }

    /// <summary>The first free "304-A", "304-B" … for a number already used in the unit and year.</summary>
    public static string NextDespatchLetter(Guid unitId, int year, string number)
    {
        using var db = Db.Open();
        return NextLetter(db, unitId, year, CleanDespatchNo(number), null);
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
        Guid? TaxpayerId, Guid? ReceiptId, bool DisposeReceipt, string Remarks, string ScanPath)
    {
        /// <summary>Show cause notice / reminder details (null for an ordinary letter).</summary>
        public NoticeInput? Notice { get; init; }
        /// <summary>The user agreed to save under the next letter (304-A) because the number is already used.</summary>
        public bool UseNextLetter { get; init; }
        /// <summary>The file the paper is put in (null = pending to file).</summary>
        public Guid? FileId { get; init; }
    }

    /// <summary>
    /// Details of a show cause notice or reminder. <paramref name="Kind"/> is Show cause notice or Reminder;
    /// a reminder names its notice (<paramref name="NoticeId"/>).
    /// </summary>
    public record NoticeInput(string Kind, string NoticeNo, Guid? BusinessId, string Section, string TaxPeriod,
        DateTime? ComplianceDate, string Amount, Guid? NoticeId, string Status)
    {
        /// <summary>Sales Tax Act, 1990 or Income Tax Ordinance, 2001.</summary>
        public string Law { get; init; } = "";
    }

    /// <summary>"u/s 22 of the Sales Tax Act, 1990" (or only "u/s 22", or "under the Sales Tax Act, 1990").</summary>
    public static string SectionText(string section, string law, bool of = true) =>
        section.Length > 0 ? $"u/s {section}" + (law.Length > 0 ? (of ? $" of the {law}" : $", {law}") : "")
        : law.Length > 0 ? $"under the {law}" : "";

    public static Guid SaveDespatch(Guid unitId, Guid? id, DespatchInput d)
    {
        var no = CleanDespatchNo(d.DespatchNo);
        using var db = Db.Open();
        DakDespatch? row = id is Guid existing ? db.Despatches.Find(existing) ?? throw new InvalidOperationException("Despatch not found.") : null;
        Guard(unitId, row);

        // A show cause notice / reminder: checks, and To / Subject filled in when left empty.
        var n = d.Notice;
        Taxpayer? taxpayer = d.TaxpayerId is Guid tpid ? db.Taxpayers.AsNoTracking().FirstOrDefault(t => t.Id == tpid && t.UnitId == unitId) : null;
        DakDespatch? notice = null;
        decimal amount = 0;
        if (n != null && DespatchKinds.IsNotice(n.Kind))
        {
            if (taxpayer == null) throw new InvalidOperationException("Please choose the taxpayer the notice is issued to.");
            if (n.Kind == DespatchKinds.Reminder)
            {
                notice = n.NoticeId is Guid nid ? db.Despatches.FirstOrDefault(x => x.Id == nid && x.Kind == DespatchKinds.Notice) : null;
                if (notice == null) throw new InvalidOperationException("Please choose the show cause notice this reminder is for.");
                if (notice.TaxpayerId != taxpayer.Id) throw new InvalidOperationException("That notice was issued to another taxpayer.");
            }
            Business? business = null;
            if (n.BusinessId is Guid bid)
            {
                business = db.Businesses.AsNoTracking().FirstOrDefault(b => b.Id == bid && b.TaxpayerId == taxpayer.Id)
                    ?? throw new InvalidOperationException("The business (STRN) chosen belongs to another taxpayer.");
            }
            if (n.Amount.Trim().Length > 0 && (!TaxService.TryAmount(n.Amount, out amount) || amount < 0))
                throw new InvalidOperationException("Please enter the amount involved as a number, e.g. 250000 (or leave it empty).");
            if (n.ComplianceDate == null) throw new InvalidOperationException("Please enter the compliance date.");

            // To: the business (or the taxpayer's business name, or name). Subject: "Show Cause Notice u/s 22".
            var to = business != null && business.BusinessName.Length > 0 ? business.BusinessName
                : taxpayer.BusinessName.Length > 0 ? taxpayer.BusinessName : taxpayer.Name;
            var section = n.Section.Trim().Length > 0 ? n.Section.Trim() : notice?.Section ?? "";
            var law = NoticeLaws.All.Contains(n.Law) ? n.Law : notice?.Law ?? "";
            var where = SectionText(section, law);
            var subject = (n.Kind == DespatchKinds.Notice ? "Show Cause Notice" : "Reminder of Show Cause Notice")
                + (where.Length > 0 ? " " + where : "");
            d = d with { To = to, Subject = subject };
        }
        if (d.To.Trim().Length == 0) throw new InvalidOperationException("Please enter who the letter is sent to.");
        if (d.Subject.Trim().Length == 0) throw new InvalidOperationException("Please enter the subject.");
        var year = d.SentOn.Year;
        var lower = no.ToLowerInvariant();
        var same = db.Despatches.Where(x => x.UnitId == unitId && x.Year == year && x.Id != id).AsEnumerable()
            .FirstOrDefault(x => x.DespatchNo.ToLowerInvariant() == lower);
        if (same != null)
        {
            // The same number sent to another party (old practice): save it as 304-A, 304-B … after asking.
            var next = NextLetter(db, unitId, year, no, id);
            if (!d.UseNextLetter)
                throw new Pages.NeedsConfirmation($"Despatch no. {no} is already used in {year} for {same.To} ({same.SentOn:dd-MMM-yyyy}). Save this one as {next}?");
            no = next;
        }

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

        if (n != null && DespatchKinds.IsNotice(n.Kind))
        {
            row.Kind = n.Kind;
            row.NoticeNo = no; // the despatch no. is the notice / reminder no.
            row.BusinessId = n.BusinessId;
            row.Section = n.Kind == DespatchKinds.Reminder && n.Section.Trim().Length == 0 ? notice!.Section : n.Section.Trim();
            row.Law = NoticeLaws.All.Contains(n.Law) ? n.Law : notice?.Law ?? "";
            row.TaxPeriod = n.Kind == DespatchKinds.Reminder && n.TaxPeriod.Trim().Length == 0 ? notice!.TaxPeriod : n.TaxPeriod.Trim();
            row.ComplianceDate = n.ComplianceDate?.Date;
            row.Amount = amount;
            row.NoticeId = n.Kind == DespatchKinds.Reminder ? notice!.Id : null;
            row.NoticeStatus = n.Kind == DespatchKinds.Notice ? (NoticeStatuses.All.Contains(n.Status) ? n.Status : NoticeStatuses.Open) : "";
        }
        else
        {
            if (row.Kind == DespatchKinds.Notice && db.Despatches.Any(x => x.NoticeId == row.Id))
                throw new InvalidOperationException("This notice has reminders, so it can't be made an ordinary letter.");
            row.Kind = DespatchKinds.Letter;
            row.NoticeNo = row.Section = row.Law = row.TaxPeriod = row.NoticeStatus = "";
            row.BusinessId = row.NoticeId = null;
            row.ComplianceDate = null;
            row.Amount = 0;
        }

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
        var saved = row;
        PaperService.SetFile(db, unitId, PaperTypes.Despatch, row.Id, row.FileId, d.FileId, v => saved.FileId = v);
        db.SaveChanges();
        return row.Id;
    }

    public static string? DeleteDespatch(Guid id)
    {
        using var db = Db.Open();
        var row = db.Despatches.Find(id);
        if (row == null) return "Despatch not found.";
        Guard(row.UnitId, row);
        if (db.Despatches.Any(x => x.NoticeId == id))
            return "This show cause notice has reminders. Delete the reminders first.";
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
                || Has(d.NoticeNo, search) || Has(d.Kind, search)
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

    // ---------------------------------------------------------------- show cause notices and reminders

    /// <summary>A notice or reminder with its taxpayer, business, reminders (for a notice) and whether it is overdue.</summary>
    public record NoticeRow(DakDespatch Despatch, Taxpayer? Taxpayer, Business? Business, DakDespatch? Notice, List<DakDespatch> Reminders)
    {
        public bool IsNotice => Despatch.Kind == DespatchKinds.Notice;
        /// <summary>The notice's status (a reminder shows its notice's status).</summary>
        public string Status => (IsNotice ? Despatch.NoticeStatus : Notice?.NoticeStatus) is { Length: > 0 } s ? s : NoticeStatuses.Open;
        /// <summary>Latest compliance date: the notice's, or a later one given in a reminder.</summary>
        public DateTime? LastComplianceDate =>
            new[] { Despatch.ComplianceDate }.Concat(Reminders.Select(r => r.ComplianceDate)).Max();
        /// <summary>An open notice whose (latest) compliance date has passed.</summary>
        public bool Overdue => IsNotice && Status == NoticeStatuses.Open && LastComplianceDate is DateTime c && c < DateTime.Today;
        public string TaxpayerName => Taxpayer?.Name ?? Despatch.To;
    }

    public static class NoticeFilters
    {
        public const string All = "Notices and reminders";
        public const string Notices = "Notices only";
        public const string Reminders = "Reminders only";
        public const string Open = "Open notices";
        public const string Overdue = "Overdue notices";
        public static readonly string[] List = { All, Notices, Reminders, Open, Overdue };
    }

    /// <summary>Show cause notices and reminders of the unit (or of one taxpayer), newest first.</summary>
    public static List<NoticeRow> Notices(Guid unitId, string search = "", string filter = NoticeFilters.All, Guid? taxpayerId = null)
    {
        using var db = Db.Open();
        var q = db.Despatches.AsNoTracking().Where(d => d.UnitId == unitId && (d.Kind == DespatchKinds.Notice || d.Kind == DespatchKinds.Reminder));
        if (taxpayerId is Guid tid) q = q.Where(d => d.TaxpayerId == tid);
        var all = q.ToList();
        var taxpayers = db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).ToDictionary(t => t.Id);
        var businesses = db.Businesses.AsNoTracking().Where(b => b.UnitId == unitId).ToDictionary(b => b.Id);
        var byId = all.ToDictionary(d => d.Id);
        var reminders = all.Where(d => d.NoticeId != null).GroupBy(d => d.NoticeId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(r => r.SentOn).ToList());

        var rows = all.Select(d => new NoticeRow(d,
            d.TaxpayerId is Guid t ? taxpayers.GetValueOrDefault(t) : null,
            d.BusinessId is Guid b ? businesses.GetValueOrDefault(b) : null,
            d.NoticeId is Guid n ? byId.GetValueOrDefault(n) : null,
            reminders.GetValueOrDefault(d.Id) ?? new List<DakDespatch>())).ToList();

        rows = filter switch
        {
            NoticeFilters.Notices => rows.Where(r => r.IsNotice).ToList(),
            NoticeFilters.Reminders => rows.Where(r => !r.IsNotice).ToList(),
            NoticeFilters.Open => rows.Where(r => r.IsNotice && r.Status == NoticeStatuses.Open).ToList(),
            NoticeFilters.Overdue => rows.Where(r => r.Overdue).ToList(),
            _ => rows
        };

        search = search.Trim();
        if (search.Length > 0)
        {
            var digits = new string(search.Where(char.IsDigit).ToArray());
            rows = rows.Where(r => Has(r.Despatch.NoticeNo, search) || Has(r.Despatch.DespatchNo, search) || Has(r.Despatch.Section, search) || Has(r.Despatch.Law, search)
                || Has(r.Despatch.TaxPeriod, search) || Has(r.Despatch.Subject, search) || Has(r.TaxpayerName, search)
                || (r.Taxpayer != null && (Has(r.Taxpayer.BusinessName, search) || Has(r.Taxpayer.Ntn, search)
                    || (digits.Length > 0 && (r.Taxpayer.Cnic.Contains(digits) || r.Taxpayer.Strn.Contains(digits)))))
                || (r.Business != null && (Has(r.Business.BusinessName, search) || (digits.Length > 0 && r.Business.Strn.Contains(digits))))).ToList();
        }
        return rows.OrderByDescending(r => r.Despatch.SentOn).ThenByDescending(r => r.Despatch.Seq).ToList();
    }

    public static NoticeRow? FindNotice(Guid id)
    {
        var d = FindDespatch(id);
        if (d == null || !DespatchKinds.IsNotice(d.Kind)) return null;
        return Notices(d.UnitId, taxpayerId: d.TaxpayerId).FirstOrDefault(r => r.Despatch.Id == id);
    }

    /// <summary>Show cause notices of a taxpayer (for a reminder's "Notice" choice), newest first.</summary>
    public static List<DakDespatch> NoticesOf(Guid unitId, Guid taxpayerId)
    {
        using var db = Db.Open();
        return db.Despatches.AsNoTracking().Where(d => d.UnitId == unitId && d.TaxpayerId == taxpayerId && d.Kind == DespatchKinds.Notice)
            .ToList().OrderByDescending(d => d.SentOn).ToList();
    }

    /// <summary>Changes only the status of a show cause notice (Open, Replied, Order passed, Closed).</summary>
    public static void SetNoticeStatus(Guid id, string status)
    {
        if (!NoticeStatuses.All.Contains(status)) throw new InvalidOperationException("Unknown status.");
        using var db = Db.Open();
        var row = db.Despatches.Find(id) ?? throw new InvalidOperationException("Notice not found.");
        Guard(row.UnitId, row);
        if (row.Kind != DespatchKinds.Notice) throw new InvalidOperationException("Only a show cause notice has a status.");
        row.NoticeStatus = status;
        db.SaveChanges();
    }

    public static int OverdueCount(Guid unitId) => Notices(unitId, filter: NoticeFilters.Overdue).Count;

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
