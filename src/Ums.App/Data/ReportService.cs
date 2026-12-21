using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

public enum ColKind { Text, Number, Money, Date }

/// <param name="Width">Width in centimetres on the PDF (scaled to fit the page).</param>
public record ReportColumn(string Header, double Width, ColKind Kind = ColKind.Text);

/// <summary>A finished report: title, columns, rows and an optional total row. Shown on screen, saved as PDF or Excel.</summary>
public class Report
{
    public string Title { get; init; } = "";
    public string UnitName { get; init; } = "";
    public string Period { get; init; } = "";
    public List<ReportColumn> Columns { get; init; } = new();
    public List<object?[]> Rows { get; } = new();
    public object?[]? Total { get; set; }
    public List<string> Summary { get; } = new();
    public DateTime MadeAt { get; } = DateTime.Now;
    public string MadeBy { get; } = Auth.CurrentName;

    public static string Format(object? value, ColKind kind) => value switch
    {
        null => "",
        DateTime d => d.ToString("dd-MM-yyyy"),
        decimal m => kind == ColKind.Money ? m.ToString("N0") : m.ToString("0.##"),
        int i => i.ToString(),
        _ => value.ToString() ?? ""
    };
}

/// <summary>The options a report can ask for.</summary>
public record ReportOptions(DateTime From, DateTime To, string FileType, string Year, string TaxType, string Stage);

/// <summary>One report the user can choose.</summary>
public record ReportDef(string Id, string Name, string Description, string? App,
    bool NeedsDates, bool NeedsFileType, bool NeedsTaxFilters, Func<Guid?, ReportOptions, Report> Build);

/// <summary>Builds the reports from the registers (step 5).</summary>
public static class ReportService
{
    // ---------------------------------------------------------------- the list of reports

    public static readonly ReportDef[] All =
    {
        new("dak-receipts", "Receipt register", "Letters received in a date range.", UnitApps.Dak, true, false, false, (u, o) => Receipts(u!.Value, o)),
        new("dak-pending", "Pending letters", "Letters not yet disposed of, with days pending.", UnitApps.Dak, false, false, false, (u, o) => Pending(u!.Value)),
        new("dak-despatches", "Despatch register", "Letters sent in a date range.", UnitApps.Dak, true, false, false, (u, o) => Despatches(u!.Value, o)),
        new("rec-files", "Files register", "All files, or only Misc. / Taxpayer files.", UnitApps.Record, false, true, false, (u, o) => Files(u!.Value, o)),
        new("rec-out", "Files out now", "Files given out and not returned yet.", UnitApps.Record, false, false, false, (u, o) => FilesOut(u!.Value)),
        new("tax-liabilities", "Liability register", "Demand, paid and balance by tax year, type and stage.", UnitApps.TaxLiability, false, false, true, (u, o) => Liabilities(u!.Value, o)),
        new("tax-arrears", "Arrear list", "Outstanding demands laid out like the unit arrear lists (S.No, Name, NTN/STRN, ONO, demand, recovered, balance, remarks).", UnitApps.TaxLiability, false, false, true, (u, o) => Arrears(u!.Value, o)),
        new("tax-outstanding", "Outstanding by taxpayer", "Balance still due from each taxpayer.", UnitApps.TaxLiability, false, false, false, (u, o) => Outstanding(u!.Value)),
        new("tax-payments", "Payments received", "Payments (CPR) in a date range.", UnitApps.TaxLiability, true, false, false, (u, o) => Payments(u!.Value, o)),
    };

    /// <summary>Admin only: one line per unit.</summary>
    public static readonly ReportDef OfficeSummaryDef =
        new("office-summary", "Office summary", "One line per unit: letters, files, demand and balance.", null, true, false, false, (u, o) => OfficeSummary(o));

    public static ReportDef? Find(string id) => id == OfficeSummaryDef.Id ? OfficeSummaryDef : All.FirstOrDefault(r => r.Id == id);

    public static class FileTypeChoices
    {
        public const string All = "All files";
        public static readonly string[] List = { All, RecordService.Filters.Misc, RecordService.Filters.Taxpayer };
    }

    private static string UnitName(Guid unitId) => OfficeService.FindUnit(unitId)?.Name ?? "";
    private static string Range(ReportOptions o) => $"{o.From:dd-MM-yyyy} to {o.To:dd-MM-yyyy}";
    private static bool InRange(DateTime d, ReportOptions o) => d.Date >= o.From.Date && d.Date <= o.To.Date;
    private static string Of(Dictionary<Guid, Taxpayer> map, Guid? id) => id is Guid g && map.TryGetValue(g, out var t) ? t.Name : "";

    private static Dictionary<Guid, Taxpayer> TaxpayerMap(Guid unitId) => RecordService.Taxpayers(unitId).ToDictionary(t => t.Id);

    // ---------------------------------------------------------------- DAK

    public static Report Receipts(Guid unitId, ReportOptions o)
    {
        var tp = TaxpayerMap(unitId);
        var list = DakService.Receipts(unitId).Where(r => InRange(r.ReceivedOn, o)).OrderBy(r => r.ReceivedOn).ThenBy(r => r.Seq).ToList();
        var rep = new Report
        {
            Title = "Receipt register", UnitName = UnitName(unitId), Period = Range(o),
            Columns =
            {
                new("Diary no.", 2.6), new("Received", 2.1, ColKind.Date), new("From", 4), new("Letter no.", 2.6),
                new("Letter date", 2.1, ColKind.Date), new("Subject", 6), new("Taxpayer", 3.2), new("Marked to", 3), new("Status", 1.9)
            }
        };
        foreach (var r in list)
            rep.Rows.Add(new object?[] { r.DiaryNo, r.ReceivedOn, r.From, r.LetterNo, r.LetterDate, r.Subject, Of(tp, r.TaxpayerId), r.MarkedTo, r.Status });
        rep.Summary.Add($"{list.Count} received · {list.Count(r => r.Status == DakStatus.Pending)} pending · {list.Count(r => r.Status == DakStatus.Disposed)} disposed");
        return rep;
    }

    public static Report Pending(Guid unitId)
    {
        var tp = TaxpayerMap(unitId);
        var today = DateTime.Today;
        var list = DakService.Receipts(unitId, "", DakService.ReceiptFilters.Pending).OrderBy(r => r.ReceivedOn).ThenBy(r => r.Seq).ToList();
        var rep = new Report
        {
            Title = "Pending letters", UnitName = UnitName(unitId), Period = $"As on {today:dd-MM-yyyy}",
            Columns =
            {
                new("Diary no.", 2.6), new("Received", 2.1, ColKind.Date), new("Days pending", 1.8, ColKind.Number), new("From", 4),
                new("Letter no.", 2.6), new("Subject", 6.5), new("Taxpayer", 3.2), new("Marked to", 3.2)
            }
        };
        foreach (var r in list)
            rep.Rows.Add(new object?[] { r.DiaryNo, r.ReceivedOn, (today - r.ReceivedOn.Date).Days, r.From, r.LetterNo, r.Subject, Of(tp, r.TaxpayerId), r.MarkedTo });
        rep.Summary.Add($"{list.Count} letters pending");
        if (list.Count > 0) rep.Summary.Add($"{list.Count(r => (today - r.ReceivedOn.Date).Days > 30)} pending for more than 30 days");
        return rep;
    }

    public static Report Despatches(Guid unitId, ReportOptions o)
    {
        var tp = TaxpayerMap(unitId);
        var receiptNos = DakService.Receipts(unitId).ToDictionary(r => r.Id, r => r.DiaryNo);
        var list = DakService.Despatches(unitId).Where(d => InRange(d.SentOn, o)).OrderBy(d => d.SentOn).ThenBy(d => d.Seq).ToList();
        var rep = new Report
        {
            Title = "Despatch register", UnitName = UnitName(unitId), Period = Range(o),
            Columns =
            {
                new("Despatch no.", 2.6), new("Date", 2.1, ColKind.Date), new("To", 4.5), new("Subject", 7),
                new("Mode", 2), new("Reply to", 2.6), new("Taxpayer", 3.5), new("Remarks", 3.5)
            }
        };
        foreach (var d in list)
            rep.Rows.Add(new object?[] { d.DespatchNo, d.SentOn, d.To, d.Subject, d.Mode,
                d.ReceiptId is Guid rid && receiptNos.TryGetValue(rid, out var no) ? no : "", Of(tp, d.TaxpayerId), d.Remarks });
        rep.Summary.Add($"{list.Count} letters sent");
        return rep;
    }

    // ---------------------------------------------------------------- Record

    public static Report Files(Guid unitId, ReportOptions o)
    {
        var filter = FileTypeChoices.List.Contains(o.FileType) ? o.FileType : FileTypeChoices.All;
        var list = RecordService.Files(unitId, "", filter == FileTypeChoices.All ? RecordService.Filters.All : filter)
            .OrderBy(f => f.File.FileNo).ToList();
        var rep = new Report
        {
            Title = "Files register", UnitName = UnitName(unitId), Period = $"{filter} · as on {DateTime.Today:dd-MM-yyyy}",
            Columns =
            {
                new("File no.", 2.8), new("Type", 2.2), new("Title / taxpayer", 6), new("CNIC / NTN / STRN", 5),
                new("Status", 3.5), new("Where", 5)
            }
        };
        foreach (var f in list)
            rep.Rows.Add(new object?[] { f.File.FileNo, f.File.FileType, f.Heading, f.Taxpayer?.Numbers ?? "", f.File.Status,
                f.IsOut ? $"With {f.OpenMovement!.TakenBy} since {f.OpenMovement.TakenOn:dd-MM-yyyy}" : "In office" });
        rep.Summary.Add($"{list.Count} files · {list.Count(f => f.IsOut)} out · {list.Count(f => !f.IsOut)} in office");
        return rep;
    }

    public static Report FilesOut(Guid unitId)
    {
        var today = DateTime.Today;
        var list = RecordService.Files(unitId, "", RecordService.Filters.Out).OrderBy(f => f.OpenMovement!.TakenOn).ToList();
        var rep = new Report
        {
            Title = "Files out now", UnitName = UnitName(unitId), Period = $"As on {today:dd-MM-yyyy}",
            Columns =
            {
                new("File no.", 2.8), new("Title / taxpayer", 6), new("With", 4.5), new("Since", 2.2, ColKind.Date),
                new("Days out", 1.6, ColKind.Number), new("Remarks", 4.5)
            }
        };
        foreach (var f in list)
        {
            var m = f.OpenMovement!;
            rep.Rows.Add(new object?[] { f.File.FileNo, f.Heading, m.TakenBy, m.TakenOn, (today - m.TakenOn.Date).Days, m.Remarks });
        }
        rep.Summary.Add($"{list.Count} files out");
        return rep;
    }

    // ---------------------------------------------------------------- Tax Liability

    public static Report Liabilities(Guid unitId, ReportOptions o)
    {
        var rows = TaxService.Rows(unitId, new TaxService.Query("", TaxService.Filters.All, o.Year, o.TaxType, o.Stage))
            .OrderBy(r => r.TaxpayerName).ThenBy(r => r.Liability.TaxYear).ToList();
        var filters = new[] { o.Year, o.TaxType, o.Stage }.Where(x => !x.StartsWith("All ")).ToList();
        var rep = new Report
        {
            Title = "Liability register", UnitName = UnitName(unitId),
            Period = (filters.Count > 0 ? string.Join(" · ", filters) + " · " : "") + $"as on {DateTime.Today:dd-MM-yyyy}",
            Columns =
            {
                new("Taxpayer", 4.2), new("CNIC / NTN / STRN", 4), new("Tax year", 1.4, ColKind.Number), new("Tax type", 2.2),
                new("Order no.", 2.4), new("Order date", 2.1, ColKind.Date), new("Section", 1.8), new("Stage", 2.6),
                new("Demand", 2.4, ColKind.Money), new("Paid", 2.4, ColKind.Money), new("Balance", 2.4, ColKind.Money)
            }
        };
        foreach (var r in rows)
        {
            var l = r.Liability;
            rep.Rows.Add(new object?[] { r.TaxpayerName, r.Taxpayer?.Numbers ?? "", l.TaxYear, l.TaxType, l.OrderNo, l.OrderDate, l.Section, l.Stage, l.Amount, r.Paid, r.Balance });
        }
        var t = TaxService.TotalsOf(rows);
        rep.Total = new object?[] { "Total", "", null, null, null, null, null, null, t.Demand, t.Paid, t.Balance };
        rep.Summary.Add($"{t.Count} liabilities · {t.Outstanding} outstanding");
        return rep;
    }

    /// <summary>Outstanding liabilities in the layout of the unit arrear lists, largest balance first.</summary>
    public static Report Arrears(Guid unitId, ReportOptions o)
    {
        var rows = TaxService.Rows(unitId, new TaxService.Query("", TaxService.Filters.Outstanding, o.Year, o.TaxType, o.Stage))
            .OrderByDescending(r => r.Balance).ThenBy(r => r.TaxpayerName).ToList();
        var businesses = RecordService.Businesses(unitId).ToDictionary(b => b.Id);
        var filters = new[] { o.Year, o.TaxType, o.Stage }.Where(x => !x.StartsWith("All ")).ToList();
        var rep = new Report
        {
            Title = "Arrear list", UnitName = UnitName(unitId),
            Period = (filters.Count > 0 ? string.Join(" · ", filters) + " · " : "") + $"as on {DateTime.Today:dd-MM-yyyy}",
            Columns =
            {
                new("S.No", 1, ColKind.Number), new("Name", 4.6), new("NTN/STRN", 2.8), new("Tax Year/ONO (date)", 2.8),
                new("Demand Created", 2.4, ColKind.Money), new("Appellate Status", 2.4), new("Stayed", 1.2),
                new("Amount Recovered", 2.4, ColKind.Money), new("Outstanding Balance", 2.4, ColKind.Money),
                new("Remarks", 4.6), new("Recoverable / Disputed / Irrecoverable", 2.4)
            }
        };
        int n = 0;
        foreach (var r in rows)
        {
            var l = r.Liability;
            var biz = l.BusinessId is Guid bid ? businesses.GetValueOrDefault(bid) : null;
            var name = biz != null && biz.BusinessName.Length > 0 ? biz.BusinessName : r.TaxpayerName;
            var number = biz?.Strn ?? (r.Taxpayer is Taxpayer t ? (t.Ntn.Length > 0 ? t.Ntn : t.Strn.Length > 0 ? t.Strn : t.Cnic) : "");
            var order = l.OrderNo.Length > 0 ? l.OrderNo : l.TaxYear.ToString();
            if (l.OrderDate is DateTime od) order += " " + od.ToString("dd-MMM-yy", System.Globalization.CultureInfo.InvariantCulture);
            rep.Rows.Add(new object?[] { ++n, name, number, order, l.Amount, l.AppellateStatus.Length > 0 ? l.AppellateStatus : "-",
                l.Stayed ? "Yes" : "No", r.Paid, r.Balance, l.Remarks, l.Recoverability });
        }
        var tot = TaxService.TotalsOf(rows);
        rep.Total = new object?[] { null, "Total", null, null, tot.Demand, null, null, tot.Paid, tot.Balance, null, null };
        rep.Summary.Add($"{tot.Count} outstanding demands · balance {TaxService.Money(tot.Balance)}");
        return rep;
    }

    public static Report Outstanding(Guid unitId)
    {
        var groups = TaxService.Rows(unitId).Where(r => !r.FullyPaid).GroupBy(r => r.Liability.TaxpayerId)
            .Select(g => (Row: g.First(), Count: g.Count(), Demand: g.Sum(r => r.Liability.Amount), Paid: g.Sum(r => r.Paid)))
            .OrderByDescending(g => g.Demand - g.Paid).ToList();
        var rep = new Report
        {
            Title = "Outstanding by taxpayer", UnitName = UnitName(unitId), Period = $"As on {DateTime.Today:dd-MM-yyyy}",
            Columns =
            {
                new("Taxpayer", 5), new("Business", 4), new("CNIC / NTN / STRN", 4.5), new("Liabilities", 1.8, ColKind.Number),
                new("Demand", 2.6, ColKind.Money), new("Paid", 2.6, ColKind.Money), new("Balance", 2.6, ColKind.Money)
            }
        };
        foreach (var g in groups)
            rep.Rows.Add(new object?[] { g.Row.TaxpayerName, g.Row.Taxpayer?.BusinessName ?? "", g.Row.Taxpayer?.Numbers ?? "", g.Count, g.Demand, g.Paid, g.Demand - g.Paid });
        decimal demand = groups.Sum(g => g.Demand), paid = groups.Sum(g => g.Paid);
        rep.Total = new object?[] { "Total", "", "", groups.Sum(g => g.Count), demand, paid, demand - paid };
        rep.Summary.Add($"{groups.Count} taxpayers with a balance due");
        return rep;
    }

    public static Report Payments(Guid unitId, ReportOptions o)
    {
        var rows = TaxService.Rows(unitId).ToDictionary(r => r.Liability.Id);
        List<LiabilityPayment> payments;
        using (var db = Db.Open())
        {
            var ids = rows.Keys.ToList();
            payments = db.Payments.AsNoTracking().Where(p => ids.Contains(p.LiabilityId)).ToList()
                .Where(p => InRange(p.PaidOn, o)).OrderBy(p => p.PaidOn).ThenBy(p => p.CprNo).ToList();
        }
        var rep = new Report
        {
            Title = "Payments received", UnitName = UnitName(unitId), Period = Range(o),
            Columns =
            {
                new("Date", 2.1, ColKind.Date), new("CPR no.", 3.2), new("Taxpayer", 5), new("CNIC / NTN / STRN", 4),
                new("Tax type / year", 3), new("Order no.", 2.6), new("Amount", 2.6, ColKind.Money), new("Remarks", 3.5)
            }
        };
        foreach (var p in payments)
        {
            var r = rows[p.LiabilityId];
            rep.Rows.Add(new object?[] { p.PaidOn, p.CprNo, r.TaxpayerName, r.Taxpayer?.Numbers ?? "",
                $"{r.Liability.TaxType} {r.Liability.TaxYear}", r.Liability.OrderNo, p.Amount, p.Remarks });
        }
        rep.Total = new object?[] { "Total", null, null, null, null, null, payments.Sum(p => p.Amount), null };
        rep.Summary.Add($"{payments.Count} payments");
        return rep;
    }

    // ---------------------------------------------------------------- office

    public static Report OfficeSummary(ReportOptions o)
    {
        if (!Auth.IsAdmin) throw new InvalidOperationException("Only the Admin can see the office summary.");
        var rep = new Report
        {
            Title = "Office summary", UnitName = "All units", Period = $"Letters: {Range(o)} · files and balances as on {DateTime.Today:dd-MM-yyyy}",
            Columns =
            {
                new("Unit", 3.2), new("Received", 2, ColKind.Number), new("Pending now", 2, ColKind.Number), new("Sent", 2, ColKind.Number),
                new("Files", 1.8, ColKind.Number), new("Files out", 1.8, ColKind.Number), new("Taxpayers", 2, ColKind.Number),
                new("Demand", 3, ColKind.Money), new("Paid", 3, ColKind.Money), new("Balance", 3, ColKind.Money)
            }
        };
        int rec = 0, pend = 0, sent = 0, files = 0, outNow = 0, tps = 0;
        decimal demand = 0, paid = 0;
        foreach (var u in OfficeService.Units())
        {
            var apps = UnitApps.Of(u);
            bool dak = apps.Contains(UnitApps.Dak), record = apps.Contains(UnitApps.Record), tax = apps.Contains(UnitApps.TaxLiability);
            var receipts = dak ? DakService.Receipts(u.Id) : new List<DakReceipt>();
            int r = receipts.Count(x => InRange(x.ReceivedOn, o));
            int p = receipts.Count(x => x.Status == DakStatus.Pending);
            int s = dak ? DakService.Despatches(u.Id).Count(x => InRange(x.SentOn, o)) : 0;
            var fc = record ? RecordService.Counts(u.Id) : new RecordService.FileCounts(0, 0);
            int t = RecordService.TaxpayerCount(u.Id);
            var tt = tax ? TaxService.UnitTotals(u.Id) : new TaxService.Totals(0, 0, 0, 0);
            rep.Rows.Add(new object?[]
            {
                u.Name + (u.IsActive ? "" : " (off)"),
                dak ? r : null, dak ? p : null, dak ? s : null,
                record ? fc.Files : null, record ? fc.Out : null, t,
                tax ? tt.Demand : null, tax ? tt.Paid : null, tax ? tt.Balance : null
            });
            rec += r; pend += p; sent += s; files += fc.Files; outNow += fc.Out; tps += t; demand += tt.Demand; paid += tt.Paid;
        }
        rep.Total = new object?[] { "Total", rec, pend, sent, files, outNow, tps, demand, paid, demand - paid };
        rep.Summary.Add("A blank cell means the unit does not use that app.");
        return rep;
    }

    // ---------------------------------------------------------------- saving

    /// <summary>Folder where reports are saved: Documents\UMS Reports.</summary>
    public static string ReportFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UMS Reports");

    /// <summary>Saves the report as "pdf" or "xlsx", writes it in the audit log, and returns the file path.</summary>
    public static string Save(Report rep, string kind)
    {
        Directory.CreateDirectory(ReportFolder);
        var name = $"{rep.Title} {rep.UnitName} {DateTime.Now:yyyy-MM-dd HHmmss}";
        var safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        var path = Path.Combine(ReportFolder, $"{safe}.{kind}");
        if (kind == "pdf") ReportExport.Pdf(rep, path);
        else ReportExport.Excel(rep, path);
        using (var db = Db.Open())
        {
            db.Audit("Report", rep.Title, $"{rep.UnitName} · {rep.Period} · {kind.ToUpperInvariant()} · {rep.Rows.Count} rows");
            db.SaveChanges();
        }
        Log.Info($"Report saved: {path}");
        return path;
    }

    public static Task Open(string path) =>
        Launcher.Default.OpenAsync(new OpenFileRequest(Path.GetFileName(path), new ReadOnlyFile(path)));

    /// <summary>Saves a despatch list for the courier as "pdf" or "xlsx", writes it in the audit log, and returns the file path.</summary>
    public static string SaveDespatchList(Unit unit, DateTime date, IReadOnlyList<ReportExport.DespatchLine> lines, string kind)
    {
        var formation = AppSettings.Formation.Trim();
        var heading = formation.Length > 0 ? $"{unit.Name}, {formation}" : unit.Name;
        var office = AppSettings.OfficeName;
        Directory.CreateDirectory(ReportFolder);
        var name = $"Despatch list {unit.Name} {date:yyyy-MM-dd} {DateTime.Now:HHmmss}";
        var safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        var path = Path.Combine(ReportFolder, $"{safe}.{kind}");
        if (kind == "pdf") ReportExport.DespatchListPdf(heading, office, lines, path);
        else ReportExport.DespatchListExcel(heading, office, lines, path);
        using (var db = Db.Open())
        {
            db.Audit("Report", "Despatch list", $"{unit.Name} · {date:dd-MM-yyyy} · {kind.ToUpperInvariant()} · {lines.Count} letters");
            db.SaveChanges();
        }
        Log.Info($"Despatch list saved: {path}");
        return path;
    }
}
