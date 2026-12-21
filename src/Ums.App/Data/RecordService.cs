using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>Reads and writes for taxpayers (one list per unit) and the Record app (files and file movement).</summary>
public static class RecordService
{
    // ---------------------------------------------------------------- checks

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    private static bool Has(string text, string search) =>
        text.Contains(search, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks an action is allowed: the user must see the unit, and a Clerk may change only their own entries.</summary>
    private static void Guard(Guid unitId, BaseEntity? existing)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
        if (existing != null && !Auth.CanEdit(existing))
            throw new InvalidOperationException("A Clerk can change only the entries they made. Ask the unit's Officer.");
    }

    // ---------------------------------------------------------------- taxpayers

    public static List<Taxpayer> Taxpayers(Guid unitId, string search = "") => LoadSearch(unitId).Find(search);

    /// <summary>The unit's taxpayers loaded once, to search in memory as the user types.</summary>
    public static TaxpayerSearch LoadSearch(Guid unitId)
    {
        using var db = Db.Open();
        var list = db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).OrderBy(t => t.Name).ToList();
        var addresses = db.Businesses.AsNoTracking().Where(b => b.UnitId == unitId && b.Address != "")
            .Select(b => new { b.TaxpayerId, b.Address }).ToList()
            .GroupBy(b => b.TaxpayerId).ToDictionary(g => g.Key, g => string.Join(" | ", g.Select(b => b.Address)));
        return new TaxpayerSearch(list.Select(t =>
        {
            var bizAddresses = addresses.GetValueOrDefault(t.Id, "");
            return new TaxpayerSearch.Entry(t,
                string.Join(" | ", t.Name, t.BusinessName, t.Ntn, t.Address, bizAddresses).ToLowerInvariant(),
                string.Join(" | ", t.Cnic, t.Strn, Digits(t.Ntn)),
                t.Address.Length > 0 ? t.Address : bizAddresses.Split(" | ")[0]);
        }).ToList());
    }

    /// <summary>
    /// Search over name, business name, NTN, CNIC, STRN and addresses (the taxpayer's and their businesses').
    /// Every word typed must match, in any order: "chak 228" finds "CHAK NO 228, RB".
    /// </summary>
    public sealed class TaxpayerSearch
    {
        /// <param name="Address">Shown under the taxpayer: their own address, else their first business's.</param>
        public record Entry(Taxpayer Taxpayer, string Text, string Numbers, string Address);

        private readonly List<Entry> _all;
        private readonly Dictionary<Guid, string> _address;

        public TaxpayerSearch(List<Entry> all)
        {
            _all = all;
            _address = all.ToDictionary(e => e.Taxpayer.Id, e => e.Address);
        }

        /// <summary>The address to show under a taxpayer ("" when none).</summary>
        public string AddressOf(Guid taxpayerId) => _address.GetValueOrDefault(taxpayerId, "");

        /// <summary>"Address: …" for a row's second line, or null when there is none.</summary>
        public string? AddressLine(Guid taxpayerId) => AddressOf(taxpayerId) is { Length: > 0 } a ? "Address: " + a : null;

        public int Count => _all.Count;

        public List<Taxpayer> Find(string search)
        {
            var words = search.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return _all.Select(e => e.Taxpayer).ToList();
            var digits = words.Select(Digits).ToArray();
            return _all.Where(e =>
            {
                for (int i = 0; i < words.Length; i++)
                    if (!e.Text.Contains(words[i]) && !(digits[i].Length > 0 && e.Numbers.Contains(digits[i]))) return false;
                return true;
            }).Select(e => e.Taxpayer).ToList();
        }
    }

    public static Taxpayer? FindTaxpayer(Guid id)
    {
        using var db = Db.Open();
        return db.Taxpayers.AsNoTracking().FirstOrDefault(t => t.Id == id);
    }

    public static int TaxpayerCount(Guid unitId)
    {
        using var db = Db.Open();
        return db.Taxpayers.Count(t => t.UnitId == unitId);
    }

    /// <summary>Businesses (STRNs) of the unit's taxpayers.</summary>
    public static int BusinessCount(Guid unitId)
    {
        using var db = Db.Open();
        return db.Businesses.Count(b => b.UnitId == unitId);
    }

    public record TaxpayerInput(string Cnic, string Ntn, string Name, string Category, string CellNo, string Address, string Status);

    /// <summary>Checks an NTN (7 to 9 letters, digits or a dash). Returns it cleaned, or throws.</summary>
    public static string CleanNtn(string text)
    {
        var ntn = text.Trim().ToUpperInvariant();
        if (ntn.Length > 0 && (ntn.Length is < 7 or > 9 || !ntn.All(c => char.IsLetterOrDigit(c) || c == '-')))
            throw new InvalidOperationException("NTN must be 7 to 9 characters (letters, digits or a dash).");
        return ntn;
    }

    /// <summary>
    /// Checks a taxpayer's fields and returns them cleaned (CNIC digits only).
    /// Throws with a message the user can act on.
    /// </summary>
    private static TaxpayerInput Clean(TaxpayerInput t)
    {
        var cnic = Digits(t.Cnic);
        var ntn = CleanNtn(t.Ntn);
        if (cnic.Length == 0 && ntn.Length == 0)
            throw new InvalidOperationException("Please enter the CNIC or the NTN.");
        if (t.Cnic.Trim().Length > 0 && cnic.Length != 13) throw new InvalidOperationException("CNIC must be 13 digits (dashes are fine).");
        if (t.Name.Trim().Length == 0) throw new InvalidOperationException("Please enter the taxpayer's name.");
        return new TaxpayerInput(cnic, ntn, t.Name.Trim(), t.Category.Trim(), t.CellNo.Trim(), t.Address.Trim(), t.Status.Trim());
    }

    /// <summary>
    /// Another taxpayer in the unit with the same CNIC or NTN (null if none).
    /// </summary>
    private static string? Duplicate(Ums.Data.UmsDbContext db, Guid unitId, Guid? id, TaxpayerInput t)
    {
        var others = db.Taxpayers.AsNoTracking().Where(x => x.UnitId == unitId && x.Id != id).ToList();
        var same = others.FirstOrDefault(x =>
            (t.Cnic.Length > 0 && x.Cnic == t.Cnic) || (t.Ntn.Length > 0 && x.Ntn == t.Ntn));
        return same == null ? null : $"{same.Name} ({same.Numbers})";
    }

    /// <summary>
    /// Adds (id = null) or changes a taxpayer. A duplicate CNIC / NTN throws <see cref="Pages.NeedsConfirmation"/>
    /// unless <paramref name="confirmed"/>. Returns the taxpayer's id.
    /// </summary>
    public static Guid SaveTaxpayer(Guid unitId, Guid? id, TaxpayerInput input, bool confirmed)
    {
        var t = Clean(input);
        using var db = Db.Open();
        Taxpayer? row = id is Guid existing ? db.Taxpayers.Find(existing) ?? throw new InvalidOperationException("Taxpayer not found.") : null;
        Guard(unitId, row);
        if (!confirmed && Duplicate(db, unitId, id, t) is string dup)
            throw new Pages.NeedsConfirmation($"This unit already has a taxpayer with the same CNIC or NTN: {dup}. Save anyway?");

        if (row == null)
        {
            row = new Taxpayer { UnitId = unitId };
            db.Taxpayers.Add(row);
        }
        row.Cnic = t.Cnic;
        row.Ntn = t.Ntn;
        row.Name = t.Name;
        row.Category = t.Category;
        row.CellNo = t.CellNo;
        row.Address = t.Address;
        row.Status = t.Status;
        db.SaveChanges();
        return row.Id;
    }

    /// <summary>Deletes a taxpayer that has no files, liabilities or businesses. Returns an error message or null.</summary>
    public static string? DeleteTaxpayer(Guid id)
    {
        using var db = Db.Open();
        var row = db.Taxpayers.Find(id);
        if (row == null) return "Taxpayer not found.";
        Guard(row.UnitId, row);
        if (db.Files.Any(f => f.TaxpayerId == id))
            return "This taxpayer has a file in Record. Delete or change that file first.";
        if (db.Liabilities.Any(l => l.TaxpayerId == id))
            return "This taxpayer has liabilities in Tax Liability. Delete those first.";
        if (db.Businesses.Any(x => x.TaxpayerId == id))
            return "This taxpayer has businesses (STRNs). Delete those first.";
        db.Taxpayers.Remove(row); // soft delete
        db.SaveChanges();
        return null;
    }

    // ---------------------------------------------------------------- businesses (one STRN each)

    public static List<Business> BusinessesOf(Guid taxpayerId)
    {
        using var db = Db.Open();
        return db.Businesses.AsNoTracking().Where(x => x.TaxpayerId == taxpayerId).ToList()
            .OrderBy(x => x.BusinessName).ThenBy(x => x.Strn).ToList();
    }

    /// <summary>All businesses of the unit (for pickers), by business name.</summary>
    public static List<Business> Businesses(Guid unitId)
    {
        using var db = Db.Open();
        return db.Businesses.AsNoTracking().Where(x => x.UnitId == unitId).ToList()
            .OrderBy(x => x.BusinessName).ThenBy(x => x.Strn).ToList();
    }

    public static Business? FindBusiness(Guid id)
    {
        using var db = Db.Open();
        return db.Businesses.AsNoTracking().FirstOrDefault(x => x.Id == id);
    }

    public record BusinessInput(string Strn, string BusinessName, string Address, string PrincipalActivity, DateTime? RegisteredOn);

    /// <summary>Adds (id = null) or changes a business of a taxpayer. The STRN must be 13 digits and not used by another business of the unit.</summary>
    public static Guid SaveBusiness(Guid taxpayerId, Guid? id, BusinessInput input)
    {
        var strn = Digits(input.Strn);
        if (strn.Length != 13) throw new InvalidOperationException("STRN must be 13 digits.");
        using var db = Db.Open();
        var taxpayer = db.Taxpayers.Find(taxpayerId) ?? throw new InvalidOperationException("Taxpayer not found.");
        Business? row = id is Guid existing ? db.Businesses.Find(existing) ?? throw new InvalidOperationException("Business not found.") : null;
        Guard(taxpayer.UnitId, row);
        var same = db.Businesses.AsNoTracking().FirstOrDefault(x => x.UnitId == taxpayer.UnitId && x.Strn == strn && x.Id != id);
        if (same != null)
        {
            var owner = db.Taxpayers.AsNoTracking().FirstOrDefault(x => x.Id == same.TaxpayerId);
            throw new InvalidOperationException($"STRN {strn} is already used by {same.Label}" + (owner != null ? $" of {owner.Name}." : "."));
        }

        if (row == null)
        {
            row = new Business { UnitId = taxpayer.UnitId, TaxpayerId = taxpayerId };
            db.Businesses.Add(row);
        }
        row.Strn = strn;
        row.BusinessName = input.BusinessName.Trim();
        row.Address = input.Address.Trim();
        row.PrincipalActivity = input.PrincipalActivity.Trim();
        row.RegisteredOn = input.RegisteredOn?.Date;

        var others = db.Businesses.AsNoTracking().Where(x => x.TaxpayerId == taxpayerId && x.Id != row.Id).ToList();
        taxpayer.SetSummary(others.Append(row));
        db.SaveChanges();
        return row.Id;
    }

    /// <summary>Deletes a business that has no liabilities. Returns an error message or null.</summary>
    public static string? DeleteBusiness(Guid id)
    {
        using var db = Db.Open();
        var row = db.Businesses.Find(id);
        if (row == null) return "Business not found.";
        Guard(row.UnitId, row);
        if (db.Liabilities.Any(l => l.BusinessId == id))
            return "This business has liabilities in Tax Liability. Delete or change those first.";
        db.Businesses.Remove(row); // soft delete
        if (db.Taxpayers.Find(row.TaxpayerId) is Taxpayer taxpayer)
            taxpayer.SetSummary(db.Businesses.AsNoTracking().Where(x => x.TaxpayerId == row.TaxpayerId && x.Id != id).ToList());
        db.SaveChanges();
        return null;
    }

    /// <summary>
    /// Runs once on start: taxpayers from before businesses existed kept one STRN / business name on the taxpayer.
    /// Each such taxpayer gets one business with that STRN, business name and address.
    /// </summary>
    public static void MoveOldBusinesses(Ums.Data.UmsDbContext db)
    {
        const string done = "BusinessesMoved";
        if (db.Settings.Any(s => s.Key == done)) return;
        var withBusiness = db.Businesses.IgnoreQueryFilters().Select(x => x.TaxpayerId).Distinct().ToHashSet();
        foreach (var t in db.Taxpayers.Where(t => t.Strn != "" || t.BusinessName != "").ToList())
        {
            if (withBusiness.Contains(t.Id)) continue;
            db.Businesses.Add(new Business
            {
                UnitId = t.UnitId, TaxpayerId = t.Id, Strn = Digits(t.Strn), BusinessName = t.BusinessName,
                Address = t.Address, CreatedBy = t.CreatedBy, DeviceId = t.DeviceId
            });
        }
        db.Settings.Add(new Setting { Key = done, Value = "1" });
        db.SaveChanges();
    }

    // ---------------------------------------------------------------- files

    /// <summary>A file with its taxpayer (if any) and whether it is out of the office now.</summary>
    public record FileRow(OfficeFile File, Taxpayer? Taxpayer, FileMovement? OpenMovement)
    {
        public bool IsOut => OpenMovement != null;
        public string Heading => File.FileType == FileTypes.Taxpayer && Taxpayer != null ? Taxpayer.Name : File.Title;
    }

    public static class Filters
    {
        public const string All = "All files";
        public const string Misc = "Misc. files";
        public const string Taxpayer = "Taxpayer files";
        public const string Out = "Files out now";
        public static readonly string[] List = { All, Misc, Taxpayer, Out };
    }

    public static List<FileRow> Files(Guid unitId, string search = "", string filter = Filters.All)
    {
        using var db = Db.Open();
        var files = db.Files.AsNoTracking().Where(f => f.UnitId == unitId).ToList();
        var ids = files.Select(f => f.Id).ToList();
        var taxpayers = db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).ToDictionary(t => t.Id);
        var open = db.FileMovements.AsNoTracking().Where(m => ids.Contains(m.FileId) && m.ReturnedOn == null).ToList()
            .GroupBy(m => m.FileId).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.TakenOn).First());

        var rows = files.Select(f => new FileRow(f,
            f.TaxpayerId is Guid tid && taxpayers.TryGetValue(tid, out var tp) ? tp : null,
            open.TryGetValue(f.Id, out var m) ? m : null)).ToList();

        rows = filter switch
        {
            Filters.Misc => rows.Where(r => r.File.FileType == FileTypes.Misc).ToList(),
            Filters.Taxpayer => rows.Where(r => r.File.FileType == FileTypes.Taxpayer).ToList(),
            Filters.Out => rows.Where(r => r.IsOut).ToList(),
            _ => rows
        };

        search = search.Trim();
        if (search.Length > 0)
        {
            var digits = Digits(search);
            rows = rows.Where(r => Has(r.File.FileNo, search) || Has(r.File.Title, search) || Has(r.File.Status, search)
                || (r.Taxpayer != null && (Has(r.Taxpayer.Name, search) || Has(r.Taxpayer.BusinessName, search) || Has(r.Taxpayer.Ntn, search)
                    || (digits.Length > 0 && (r.Taxpayer.Cnic.Contains(digits) || r.Taxpayer.Strn.Contains(digits)))))).ToList();
        }
        return rows.OrderBy(r => r.File.FileNo, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static FileRow? FindFile(Guid id)
    {
        using var db = Db.Open();
        var f = db.Files.AsNoTracking().FirstOrDefault(x => x.Id == id);
        if (f == null) return null;
        var tp = f.TaxpayerId is Guid tid ? db.Taxpayers.AsNoTracking().FirstOrDefault(t => t.Id == tid) : null;
        var open = db.FileMovements.AsNoTracking().Where(m => m.FileId == id && m.ReturnedOn == null)
            .OrderByDescending(m => m.TakenOn).FirstOrDefault();
        return new FileRow(f, tp, open);
    }

    public record FileCounts(int Files, int Out);

    public static FileCounts Counts(Guid unitId)
    {
        using var db = Db.Open();
        var ids = db.Files.Where(f => f.UnitId == unitId).Select(f => f.Id).ToList();
        var outCount = db.FileMovements.Where(m => ids.Contains(m.FileId) && m.ReturnedOn == null).Select(m => m.FileId).Distinct().Count();
        return new FileCounts(ids.Count, outCount);
    }

    /// <summary>Adds (id = null) or changes a Misc. file.</summary>
    public static Guid SaveMiscFile(Guid unitId, Guid? id, string fileNo, string title, string status)
    {
        if (title.Trim().Length == 0) throw new InvalidOperationException("Please enter the file's title / subject.");
        return SaveFile(unitId, id, fileNo, f =>
        {
            f.FileType = FileTypes.Misc;
            f.Title = title.Trim();
            f.TaxpayerId = null;
            f.Status = status.Trim();
        });
    }

    /// <summary>Adds (id = null) or changes a Taxpayer file.</summary>
    public static Guid SaveTaxpayerFile(Guid unitId, Guid? id, string fileNo, Guid taxpayerId, string status)
    {
        return SaveFile(unitId, id, fileNo, f =>
        {
            f.FileType = FileTypes.Taxpayer;
            f.Title = "";
            f.TaxpayerId = taxpayerId;
            f.Status = status.Trim();
        });
    }

    /// <summary>Why this file number can't be used (empty, or already used in the unit), or null if it is fine.</summary>
    public static string? FileNoProblem(Guid unitId, Guid? id, string fileNo)
    {
        fileNo = fileNo.Trim();
        if (fileNo.Length == 0) return "Please enter the file number.";
        using var db = Db.Open();
        var lower = fileNo.ToLowerInvariant();
        return db.Files.Where(f => f.UnitId == unitId && f.Id != id).AsEnumerable().Any(f => f.FileNo.ToLowerInvariant() == lower)
            ? $"File number {fileNo} is already used in this unit." : null;
    }

    private static Guid SaveFile(Guid unitId, Guid? id, string fileNo, Action<OfficeFile> fill)
    {
        if (FileNoProblem(unitId, id, fileNo) is string problem) throw new InvalidOperationException(problem);
        fileNo = fileNo.Trim();
        using var db = Db.Open();
        OfficeFile? row = id is Guid existing ? db.Files.Find(existing) ?? throw new InvalidOperationException("File not found.") : null;
        Guard(unitId, row);
        if (row == null)
        {
            row = new OfficeFile { UnitId = unitId };
            db.Files.Add(row);
        }
        row.FileNo = fileNo;
        fill(row);
        db.SaveChanges();
        return row.Id;
    }

    /// <summary>Deletes a file (soft delete; it stays in the database and the audit log). Returns an error or null.</summary>
    public static string? DeleteFile(Guid id)
    {
        using var db = Db.Open();
        var row = db.Files.Find(id);
        if (row == null) return "File not found.";
        Guard(row.UnitId, row);
        var papers = db.Receipts.Count(r => r.FileId == id) + db.Despatches.Count(d => d.FileId == id);
        if (papers > 0) return $"This file has {papers} DAK paper(s). Move them to another file first (Papers in file).";
        db.Files.Remove(row);
        db.SaveChanges();
        return null;
    }

    // ---------------------------------------------------------------- file movement

    public static List<FileMovement> History(Guid fileId)
    {
        using var db = Db.Open();
        return db.FileMovements.AsNoTracking().Where(m => m.FileId == fileId).ToList()
            .OrderByDescending(m => m.TakenOn).ThenByDescending(m => m.CreatedAt).ToList();
    }

    /// <summary>Records that a file was given to someone.</summary>
    public static void GiveFile(Guid fileId, string takenBy, DateTime on, string remarks)
    {
        if (takenBy.Trim().Length == 0) throw new InvalidOperationException("Please enter who took the file.");
        using var db = Db.Open();
        var file = db.Files.Find(fileId) ?? throw new InvalidOperationException("File not found.");
        Guard(file.UnitId, null);
        if (db.FileMovements.Any(m => m.FileId == fileId && m.ReturnedOn == null))
            throw new InvalidOperationException("This file is already out. Record its return first.");
        db.FileMovements.Add(new FileMovement { FileId = fileId, TakenBy = takenBy.Trim(), TakenOn = on.Date, Remarks = remarks.Trim() });
        db.SaveChanges();
    }

    /// <summary>Records that a file came back.</summary>
    public static void ReturnFile(Guid fileId, DateTime on, string remarks)
    {
        using var db = Db.Open();
        var file = db.Files.Find(fileId) ?? throw new InvalidOperationException("File not found.");
        Guard(file.UnitId, null);
        var open = db.FileMovements.Where(m => m.FileId == fileId && m.ReturnedOn == null).ToList()
            .OrderByDescending(m => m.TakenOn).FirstOrDefault()
            ?? throw new InvalidOperationException("This file is in the office (not given to anyone).");
        if (on.Date < open.TakenOn.Date) throw new InvalidOperationException("The return date can't be before the date the file was given.");
        open.ReturnedOn = on.Date;
        open.ReturnRemarks = remarks.Trim();
        db.SaveChanges();
    }
}
