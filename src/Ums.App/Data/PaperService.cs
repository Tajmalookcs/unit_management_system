using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>
/// Every DAK paper (receipt, letter, show cause notice, reminder) is put in a file of the Record app:
/// a Taxpayer file or a Misc. (department) file. A general file may hold papers of many taxpayers.
/// Papers can be moved to another file; each move is kept as the paper's file history.
/// </summary>
public static class PaperService
{
    /// <summary>One DAK paper, as listed in a file, for a taxpayer or in "Pending to file".</summary>
    public record Paper(string PaperType, Guid Id, Guid UnitId, string Kind, string No, DateTime Date, string Party, string Subject,
        Guid? TaxpayerId, Guid? FileId)
    {
        public bool IsReceipt => PaperType == PaperTypes.Receipt;
        /// <summary>"Receipt 332", "Show cause notice 304-A", "Letter 51".</summary>
        public string Heading => (IsReceipt ? "Receipt" : Kind.Length > 0 ? Kind : DespatchKinds.Letter) + " " + No;
    }

    private static Paper Of(DakReceipt r) => new(PaperTypes.Receipt, r.Id, r.UnitId, "Receipt", r.DiaryNo, r.ReceivedOn,
        "From " + r.From, r.Subject, r.TaxpayerId, r.FileId);

    private static Paper Of(DakDespatch d) => new(PaperTypes.Despatch, d.Id, d.UnitId, d.Kind.Length > 0 ? d.Kind : DespatchKinds.Letter,
        d.DespatchNo, d.SentOn, "To " + d.To, d.Subject, d.TaxpayerId, d.FileId);

    private static List<Paper> Load(Func<IQueryable<DakReceipt>, IQueryable<DakReceipt>> receipts,
        Func<IQueryable<DakDespatch>, IQueryable<DakDespatch>> despatches)
    {
        using var db = Db.Open();
        var list = receipts(db.Receipts.AsNoTracking()).ToList().Select(Of)
            .Concat(despatches(db.Despatches.AsNoTracking()).ToList().Select(Of)).ToList();
        return list.OrderByDescending(p => p.Date).ThenByDescending(p => p.No, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The papers in a file, newest first.</summary>
    public static List<Paper> InFile(Guid fileId) =>
        Load(q => q.Where(r => r.FileId == fileId), q => q.Where(d => d.FileId == fileId));

    /// <summary>A taxpayer's papers, wherever they are filed.</summary>
    public static List<Paper> OfTaxpayer(Guid unitId, Guid taxpayerId) =>
        Load(q => q.Where(r => r.UnitId == unitId && r.TaxpayerId == taxpayerId),
            q => q.Where(d => d.UnitId == unitId && d.TaxpayerId == taxpayerId));

    /// <summary>Papers not put in any file yet.</summary>
    public static List<Paper> Pending(Guid unitId) =>
        Load(q => q.Where(r => r.UnitId == unitId && r.FileId == null), q => q.Where(d => d.UnitId == unitId && d.FileId == null));

    public static int PendingCount(Guid unitId)
    {
        using var db = Db.Open();
        return db.Receipts.Count(r => r.UnitId == unitId && r.FileId == null)
            + db.Despatches.Count(d => d.UnitId == unitId && d.FileId == null);
    }

    public static int CountInFile(Guid fileId)
    {
        using var db = Db.Open();
        return db.Receipts.Count(r => r.FileId == fileId) + db.Despatches.Count(d => d.FileId == fileId);
    }

    // ---------------------------------------------------------------- file names

    /// <summary>"12/2026 – M/S TARIQ TRADERS" (taxpayer file) or "SCN/2026 – Show cause notices 2026" (misc. file).</summary>
    public static string FileLabel(Guid? fileId)
    {
        if (fileId is not Guid id) return "";
        var row = RecordService.FindFile(id);
        return row == null ? "(deleted file)" : FileLabel(row);
    }

    public static string FileLabel(RecordService.FileRow row) => $"{row.File.FileNo} – {row.Heading}";

    // ---------------------------------------------------------------- putting in / moving

    /// <summary>
    /// Puts a paper in <paramref name="toFile"/> (null = take it out of its file) inside a save that is going on,
    /// and keeps the move in its file history. Does nothing when the file does not change.
    /// </summary>
    public static void SetFile(Ums.Data.UmsDbContext db, Guid unitId, string paperType, Guid paperId, Guid? currentFile, Guid? toFile,
        Action<Guid?> set)
    {
        if (currentFile == toFile) return;
        if (toFile is Guid f)
        {
            var file = db.Files.AsNoTracking().FirstOrDefault(x => x.Id == f) ?? throw new InvalidOperationException("That file was not found (deleted?).");
            if (file.UnitId != unitId) throw new InvalidOperationException("That file belongs to another unit.");
        }
        set(toFile);
        db.PaperMoves.Add(new PaperMove { UnitId = unitId, PaperType = paperType, PaperId = paperId, FromFileId = currentFile, ToFileId = toFile, MovedOn = DateTime.Today });
    }

    /// <summary>Moves papers to a file (null = take them out of their files). Returns how many changed.</summary>
    public static int Move(IEnumerable<Paper> papers, Guid? toFile)
    {
        using var db = Db.Open();
        int moved = 0;
        foreach (var p in papers)
        {
            if (p.IsReceipt)
            {
                var r = db.Receipts.Find(p.Id) ?? throw new InvalidOperationException($"Receipt {p.No} was not found.");
                Guard(r.UnitId);
                if (r.FileId == toFile) continue;
                SetFile(db, r.UnitId, PaperTypes.Receipt, r.Id, r.FileId, toFile, v => r.FileId = v);
            }
            else
            {
                var d = db.Despatches.Find(p.Id) ?? throw new InvalidOperationException($"Despatch {p.No} was not found.");
                Guard(d.UnitId);
                if (d.FileId == toFile) continue;
                SetFile(db, d.UnitId, PaperTypes.Despatch, d.Id, d.FileId, toFile, v => d.FileId = v);
            }
            moved++;
        }
        db.SaveChanges();
        return moved;
    }

    /// <summary>Moving a paper between files is filing work: anyone who can see the unit may do it (not only who made it).</summary>
    private static void Guard(Guid unitId)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
    }

    /// <summary>The paper's file history, oldest first: "18-Dec-2026: put in SCN/2026 – Show cause notices 2026 (by alamgir)".</summary>
    public static List<string> History(Guid paperId)
    {
        using var db = Db.Open();
        var moves = db.PaperMoves.AsNoTracking().Where(m => m.PaperId == paperId).ToList().OrderBy(m => m.CreatedAt).ToList();
        var names = new Dictionary<Guid, string>();
        string Name(Guid? id)
        {
            if (id is not Guid g) return "";
            if (!names.TryGetValue(g, out var n)) names[g] = n = FileLabel(g);
            return n;
        }
        return moves.Select(m =>
        {
            var when = m.MovedOn.ToString("dd-MMM-yyyy", System.Globalization.CultureInfo.InvariantCulture);
            var what = m.FromFileId == null ? $"put in {Name(m.ToFileId)}"
                : m.ToFileId == null ? $"taken out of {Name(m.FromFileId)}"
                : $"moved from {Name(m.FromFileId)} to {Name(m.ToFileId)}";
            return $"{when}: {what} (by {m.CreatedBy})";
        }).ToList();
    }
}
