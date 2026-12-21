using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;
using Ums.Data;

namespace Ums.App.Data;

/// <summary>
/// Import of taxpayers from an Excel sheet: the template, reading and checking the sheet, and saving it.
/// One row = one business (STRN) of a taxpayer (NTN). Rows with the same NTN become one taxpayer with several businesses.
/// A row without an STRN adds only the taxpayer (for units that deal with income tax).
/// This part uses no screens, so it can be tested on its own; <see cref="TaxpayerImport"/> calls it.
/// </summary>
public static class TaxpayerImportCore
{
    // Column headers, in the order of the template (the same as the FBR taxpayer list export).
    public const string ColRegistrationNo = "Registration No";
    public const string ColNtn = "NTN";
    public const string ColStrn = "STRN";
    public const string ColCategory = "Category";
    public const string ColRegisteredOn = "Registered On";
    public const string ColName = "Name";
    public const string ColBusinessName = "Business Name";
    public const string ColCellNo = "Cell No";
    public const string ColActivity = "Principal Activity";
    public const string ColAddress = "Address";
    public const string ColZone = "Zone";
    public const string ColUnit = "Unit";

    /// <summary>Columns every sheet must have.</summary>
    public static readonly string[] Required =
        { ColRegistrationNo, ColNtn, ColStrn, ColCategory, ColRegisteredOn, ColName, ColBusinessName, ColCellNo, ColActivity, ColAddress };

    /// <summary>Columns that may be there but are not read (the unit is the one you import into).</summary>
    public static readonly string[] Ignored = { ColZone, ColUnit };

    public const string SheetName = "Taxpayers";

    /// <summary>What each column holds, for the template's instructions sheet: column, needed?, what to write, example.</summary>
    public static readonly string[][] Help =
    {
        new[] { ColRegistrationNo, "Optional", "For an individual: the 13-digit CNIC (saved as the CNIC). For an AOP / company: the same as the NTN (not used).", "3310089607335" },
        new[] { ColNtn, "Yes (or CNIC)", "7 to 9 letters or digits. Rows with the same NTN become one taxpayer.", "2082570" },
        new[] { ColStrn, "For sales tax", "Sales Tax Registration Number, 13 digits. One STRN = one business. Leave empty to add only the taxpayer.", "3277876380851" },
        new[] { ColCategory, "Optional", "Ind, AOP or Company.", "Ind" },
        new[] { ColRegisteredOn, "Optional", "Date of registration: an Excel date, or written as 14-Jun-2004 or 6/14/2004 (month/day/year).", "14-Jun-2004" },
        new[] { ColName, "Yes", "Name of the taxpayer (person, AOP or company).", "MUHAMMAD IQBAL" },
        new[] { ColBusinessName, "Optional", "Name of the business of this STRN.", "PEACE BUILDERS" },
        new[] { ColCellNo, "Optional", "Mobile number.", "00923018655816" },
        new[] { ColActivity, "Optional", "Principal activity of the business.", "Other service activities/SERVICES/CONTRACTOR" },
        new[] { ColAddress, "Optional", "Address of the business (also saved as the taxpayer's address when that is empty).", "H.NO.55, IDEAL TOWN, SARGODHA ROAD, Faisalabad" },
        new[] { ColZone, "Not read", "May be left in the sheet; not used.", "02" },
        new[] { ColUnit, "Not read", "May be left in the sheet; not used. Rows go into the unit you import from.", "05" },
    };

    // ---------------------------------------------------------------- template

    /// <summary>Writes the empty template (Taxpayers sheet with the headers, Instructions sheet with an example).</summary>
    public static void WriteTemplate(string path)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SheetName);
        var headers = Required.Concat(Ignored).ToArray();
        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE3F0");
            // Text format, so 13-digit numbers and leading zeros are kept as typed.
            ws.Range(2, c + 1, 5000, c + 1).Style.NumberFormat.Format = "@";
        }
        int[] widths = { 16, 12, 16, 10, 14, 30, 30, 16, 40, 50, 6, 6 };
        for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
        ws.SheetView.FreezeRows(1);

        var help = wb.Worksheets.Add("Instructions");
        help.Cell(1, 1).Value = "How to fill the Taxpayers sheet";
        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(1, 1).Style.Font.FontSize = 14;
        help.Cell(2, 1).Value = "Fill one row per business (STRN) on the Taxpayers sheet. Do not rename, remove or add columns: the import checks the headers.";
        help.Cell(3, 1).Value = "A taxpayer with several STRNs: one row for each STRN, with the same NTN, CNIC and name on each row.";
        help.Cell(4, 1).Value = "Before anything is saved, the app shows duplicates and problems and asks you to confirm.";
        string[] head = { "Column", "Needed?", "What to write", "Example" };
        for (int c = 0; c < head.Length; c++)
        {
            var cell = help.Cell(6, c + 1);
            cell.Value = head[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE3F0");
        }
        for (int r = 0; r < Help.Length; r++)
            for (int c = 0; c < 4; c++)
            {
                var cell = help.Cell(7 + r, c + 1);
                cell.Style.NumberFormat.Format = "@";
                cell.Value = Help[r][c];
            }
        help.Column(1).Width = 18;
        help.Column(2).Width = 14;
        help.Column(3).Width = 90;
        help.Column(4).Width = 45;
        wb.SaveAs(path);
    }

    // ---------------------------------------------------------------- reading the sheet

    /// <summary>One row of the sheet, cleaned.</summary>
    public record Line(int Row, string Cnic, string Ntn, string Strn, string Category, DateTime? RegisteredOn,
        string Name, string BusinessName, string CellNo, string Activity, string Address)
    {
        /// <summary>Which taxpayer the row belongs to: the NTN, or the CNIC when there is no NTN.</summary>
        public string Key => Ntn.Length > 0 ? "N:" + Ntn : "C:" + Cnic;
        public string Who => Ntn.Length > 0 ? $"NTN {Ntn}" : $"CNIC {Cnic}";
    }

    /// <summary>A row (or group of rows) to show in the preview.</summary>
    public record Issue(int Row, string Text);

    /// <summary>What the sheet holds and what the import will do, worked out before anything is saved.</summary>
    public class Plan
    {
        public string FileName { get; init; } = "";
        public int RowsInFile { get; set; }
        /// <summary>Rows that will be imported.</summary>
        public List<Line> Lines { get; } = new();
        /// <summary>Rows that can't be imported (missing / wrong values). Skipped.</summary>
        public List<Issue> Problems { get; } = new();
        /// <summary>STRNs that appear on more than one row of the file. All those rows are skipped.</summary>
        public List<Issue> DuplicateStrns { get; } = new();
        /// <summary>STRNs already in the unit: updated or skipped, as the user chooses.</summary>
        public List<Issue> ExistingStrns { get; } = new();
        /// <summary>NTNs with several STRNs (allowed; shown for information).</summary>
        public List<Issue> SharedNtns { get; } = new();
        /// <summary>Same NTN with a different name or CNIC (in the file or in the app). Imported; shown to check.</summary>
        public List<Issue> Differences { get; } = new();

        /// <summary>Rows of the file that will not be imported (problems, duplicate STRNs, STRN of another taxpayer).</summary>
        public int SkippedRows => RowsInFile - Lines.Count;
        public int NewTaxpayers { get; set; }
        public int ExistingTaxpayers { get; set; }
        public int NewBusinesses { get; set; }
        public int ExistingBusinesses { get; set; }
    }

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    /// <summary>A cell as text: whole numbers without ".0" or "E+12", dates as dd-MMM-yyyy.</summary>
    private static string Text(IXLCell cell)
    {
        if (cell.IsEmpty()) return "";
        var v = cell.Value;
        if (v.IsNumber)
        {
            var d = v.GetNumber();
            return Math.Abs(d % 1) < 1e-9 && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString(CultureInfo.InvariantCulture);
        }
        if (v.IsDateTime) return v.GetDateTime().ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
        return cell.GetFormattedString().Trim();
    }

    private static readonly string[] DateFormats =
    {
        "M/d/yyyy H:mm:ss", "M/d/yyyy h:mm:ss tt", "M/d/yyyy", "dd-MMM-yyyy", "d-MMM-yyyy", "dd MMM yyyy", "d MMM yyyy",
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "dd-MMM-yy"
    };

    private static bool TryDate(IXLCell cell, out DateTime? date)
    {
        date = null;
        if (cell.IsEmpty()) return true;
        var v = cell.Value;
        if (v.IsDateTime) { date = v.GetDateTime().Date; return true; }
        if (v.IsNumber)
        {
            var n = v.GetNumber();
            if (n > 1 && n < 80000) { date = DateTime.FromOADate(n).Date; return true; }
            return false;
        }
        var s = cell.GetFormattedString().Trim();
        if (s.Length == 0) return true;
        if (DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d))
        {
            date = d.Date;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Reads the sheet and checks every row. Throws with a clear message when the file or its headers are wrong
    /// (nothing is read then). Opens the file read-only, so it may still be open in Excel.
    /// </summary>
    public static Plan Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch (Exception ex) { throw new InvalidOperationException($"This file can't be read as an Excel workbook (.xlsx): {ex.Message}"); }
        using var _ = wb;

        var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name.Trim(), SheetName, StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheets.FirstOrDefault(w => !string.Equals(w.Name.Trim(), "Instructions", StringComparison.OrdinalIgnoreCase))
                 ?? throw new InvalidOperationException("The workbook has no sheet to read.");

        // Headers: every column must be known, every required column must be there, none twice.
        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var twice = new List<string>();
        for (int c = 1; c <= lastCol; c++)
        {
            var h = ws.Cell(1, c).GetFormattedString().Trim();
            if (h.Length == 0) continue;
            var known = Required.Concat(Ignored).FirstOrDefault(x => string.Equals(x, h, StringComparison.OrdinalIgnoreCase));
            if (known == null) { unknown.Add($"\"{h}\" (column {ColumnLetter(c)})"); continue; }
            if (cols.ContainsKey(known)) { twice.Add($"\"{h}\""); continue; }
            cols[known] = c;
        }
        var missing = Required.Where(x => !cols.ContainsKey(x)).ToList();
        if (missing.Count > 0 || unknown.Count > 0 || twice.Count > 0)
        {
            var msg = new List<string> { $"The headers in row 1 of sheet \"{ws.Name}\" don't match the template, so nothing was read." };
            if (missing.Count > 0) msg.Add("Missing: " + string.Join(", ", missing.Select(x => $"\"{x}\"")) + ".");
            if (unknown.Count > 0) msg.Add("Not known: " + string.Join(", ", unknown) + ".");
            if (twice.Count > 0) msg.Add("More than once: " + string.Join(", ", twice) + ".");
            msg.Add("Use Download template and copy your data under its headers.");
            throw new InvalidOperationException(string.Join("\n", msg));
        }

        var plan = new Plan { FileName = Path.GetFileName(path) };
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= lastRow; r++)
        {
            string Get(string col) => Text(ws.Cell(r, cols[col]));
            var all = Required.Select(Get).ToList();
            if (all.All(x => x.Length == 0)) continue; // empty row
            plan.RowsInFile++;

            var problems = new List<string>();
            var reg = Get(ColRegistrationNo);
            var regDigits = Digits(reg);
            var cnic = regDigits.Length == 13 ? regDigits : "";

            var ntn = Get(ColNtn).ToUpperInvariant();
            if (ntn.Length > 0 && (ntn.Length is < 7 or > 9 || !ntn.All(c => char.IsLetterOrDigit(c) || c == '-')))
                problems.Add($"NTN \"{ntn}\" must be 7 to 9 letters or digits");
            if (ntn.Length == 0 && cnic.Length == 0) problems.Add("no NTN (and no 13-digit CNIC in Registration No)");

            var strnText = Get(ColStrn);
            var strn = Digits(strnText);
            if (strnText.Length > 0 && strn.Length != 13) problems.Add($"STRN \"{strnText}\" must be 13 digits");

            var name = Get(ColName);
            if (name.Length == 0) problems.Add("no Name");

            var category = Get(ColCategory);
            var cat = TaxpayerCategories.All.FirstOrDefault(x => string.Equals(x, category, StringComparison.OrdinalIgnoreCase));
            if (cat != null) category = cat;

            if (!TryDate(ws.Cell(r, cols[ColRegisteredOn]), out var regOn))
                problems.Add($"Registered On \"{Get(ColRegisteredOn)}\" is not a date");

            if (problems.Count > 0)
            {
                plan.Problems.Add(new Issue(r, string.Join("; ", problems)));
                continue;
            }
            plan.Lines.Add(new Line(r, cnic, ntn, strn, category, regOn, name, Get(ColBusinessName), Get(ColCellNo),
                Get(ColActivity), Get(ColAddress)));
        }

        // The same STRN on several rows: skip all of them (which one is right is for the user to decide).
        foreach (var g in plan.Lines.Where(l => l.Strn.Length > 0).GroupBy(l => l.Strn).Where(g => g.Count() > 1).ToList())
        {
            plan.DuplicateStrns.Add(new Issue(g.First().Row, $"STRN {g.Key} is on rows {string.Join(", ", g.Select(l => l.Row))}"));
            foreach (var l in g) plan.Lines.Remove(l);
        }

        // One taxpayer, several rows: allowed (several businesses); show it, and any name / CNIC that differs.
        foreach (var g in plan.Lines.GroupBy(l => l.Key).Where(g => g.Count() > 1))
        {
            var first = g.First();
            var strns = g.Where(l => l.Strn.Length > 0).Select(l => l.Strn).ToList();
            plan.SharedNtns.Add(new Issue(first.Row, $"{first.Who} ({first.Name}): {strns.Count} STRNs, rows {string.Join(", ", g.Select(l => l.Row))}"));
            var names = g.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count > 1)
                plan.Differences.Add(new Issue(first.Row, $"{first.Who}: different names on rows {string.Join(", ", g.Select(l => l.Row))} ({string.Join(" / ", names)}). The name on row {first.Row} is used."));
            var cnics = g.Select(l => l.Cnic).Where(x => x.Length > 0).Distinct().ToList();
            if (cnics.Count > 1)
                plan.Differences.Add(new Issue(first.Row, $"{first.Who}: different CNICs on rows {string.Join(", ", g.Select(l => l.Row))} ({string.Join(" / ", cnics)}). The first CNIC is used."));
        }
        return plan;
    }

    private static string ColumnLetter(int c)
    {
        var s = "";
        while (c > 0) { var m = (c - 1) % 26; s = (char)('A' + m) + s; c = (c - 1) / 26; }
        return s;
    }

    // ---------------------------------------------------------------- comparing with the unit

    private static Taxpayer? Match(Dictionary<string, Taxpayer> byNtn, Dictionary<string, Taxpayer> byCnic, Line l) =>
        l.Ntn.Length > 0 ? byNtn.GetValueOrDefault(l.Ntn) : byCnic.GetValueOrDefault(l.Cnic);

    /// <summary>Compares the checked rows with the unit's taxpayers and businesses (nothing is saved).</summary>
    public static void Compare(UmsDbContext db, Guid unitId, Plan plan)
    {
        var taxpayers = db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).ToList();
        var byNtn = taxpayers.Where(t => t.Ntn.Length > 0).GroupBy(t => t.Ntn).ToDictionary(g => g.Key, g => g.First());
        var byCnic = taxpayers.Where(t => t.Cnic.Length > 0).GroupBy(t => t.Cnic).ToDictionary(g => g.Key, g => g.First());
        var byId = taxpayers.ToDictionary(t => t.Id);
        var businesses = db.Businesses.AsNoTracking().Where(b => b.UnitId == unitId).ToList()
            .GroupBy(b => b.Strn).ToDictionary(g => g.Key, g => g.First());

        foreach (var g in plan.Lines.GroupBy(l => l.Key).ToList())
        {
            var first = g.First();
            var existing = Match(byNtn, byCnic, first);

            foreach (var l in g.Where(l => l.Strn.Length > 0).ToList())
            {
                if (!businesses.TryGetValue(l.Strn, out var b))
                {
                    plan.NewBusinesses++;
                    continue;
                }
                if (existing == null || b.TaxpayerId != existing.Id)
                {
                    var owner = byId.GetValueOrDefault(b.TaxpayerId);
                    plan.Problems.Add(new Issue(l.Row, $"STRN {l.Strn} already belongs to {owner?.Name ?? "another taxpayer"}" +
                        (owner != null && owner.Ntn.Length > 0 ? $" (NTN {owner.Ntn})" : "") + " in the app, not to " + l.Who));
                    plan.Lines.Remove(l);
                    continue;
                }
                plan.ExistingBusinesses++;
                plan.ExistingStrns.Add(new Issue(l.Row, $"STRN {l.Strn} · {l.BusinessName} ({l.Name})"));
            }
            if (!plan.Lines.Any(l => l.Key == first.Key)) continue; // every row of this taxpayer was skipped

            if (existing == null)
            {
                plan.NewTaxpayers++;
                // Same CNIC already used by a taxpayer with another NTN.
                if (first.Cnic.Length > 0 && byCnic.TryGetValue(first.Cnic, out var other))
                    plan.Differences.Add(new Issue(first.Row, $"CNIC {first.Cnic} (row {first.Row}) is already used by {other.Name} ({other.Numbers}) in the app."));
            }
            else
            {
                plan.ExistingTaxpayers++;
                if (!string.Equals(existing.Name.Trim(), first.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                    plan.Differences.Add(new Issue(first.Row, $"{first.Who}: the file has \"{first.Name}\", the app has \"{existing.Name}\"."));
            }
        }
        plan.Problems.Sort((a, b) => a.Row.CompareTo(b.Row));
    }

    // ---------------------------------------------------------------- saving

    public record Result(int TaxpayersAdded, int TaxpayersUpdated, int BusinessesAdded, int BusinessesUpdated, int Skipped, int NotAllowed)
    {
        public override string ToString() =>
            $"{TaxpayersAdded} taxpayers added, {TaxpayersUpdated} updated; {BusinessesAdded} businesses (STRNs) added, {BusinessesUpdated} updated" +
            (Skipped > 0 ? $"; {Skipped} already in the unit skipped" : "") +
            (NotAllowed > 0 ? $"; {NotAllowed} not changed (a Clerk can change only their own entries)" : "");
    }

    private static void Fill(ref bool changed, Func<string> get, Action<string> set, string value)
    {
        if (value.Length == 0 || get() == value) return;
        set(value);
        changed = true;
    }

    /// <summary>
    /// Saves the plan's rows in one go. <paramref name="update"/>: existing taxpayers / businesses get the file's values
    /// (empty cells leave the old value); otherwise they are left as they are. <paramref name="canEdit"/> says whether the
    /// user may change an existing record.
    /// </summary>
    public static Result Apply(UmsDbContext db, Guid unitId, Plan plan, bool update, Func<BaseEntity, bool> canEdit)
    {
        var taxpayers = db.Taxpayers.Where(t => t.UnitId == unitId).ToList();
        var byNtn = taxpayers.Where(t => t.Ntn.Length > 0).GroupBy(t => t.Ntn).ToDictionary(g => g.Key, g => g.First());
        var byCnic = taxpayers.Where(t => t.Cnic.Length > 0).GroupBy(t => t.Cnic).ToDictionary(g => g.Key, g => g.First());
        var businesses = db.Businesses.Where(b => b.UnitId == unitId).ToList();
        var byStrn = businesses.GroupBy(b => b.Strn).ToDictionary(g => g.Key, g => g.First());

        int tAdded = 0, tUpdated = 0, bAdded = 0, bUpdated = 0, skipped = 0, notAllowed = 0;
        var touched = new HashSet<Taxpayer>();

        foreach (var g in plan.Lines.GroupBy(l => l.Key))
        {
            var first = g.First();
            // The taxpayer's address: the first address in their rows (each business keeps its own too).
            var address = g.Select(x => x.Address).FirstOrDefault(a => a.Length > 0) ?? "";
            var t = Match(byNtn, byCnic, first);
            if (t == null)
            {
                t = new Taxpayer
                {
                    UnitId = unitId, Ntn = first.Ntn, Cnic = first.Cnic, Name = first.Name, Category = first.Category,
                    CellNo = first.CellNo, Address = address
                };
                db.Taxpayers.Add(t);
                if (t.Ntn.Length > 0) byNtn[t.Ntn] = t;
                if (t.Cnic.Length > 0) byCnic.TryAdd(t.Cnic, t);
                tAdded++;
                touched.Add(t);
            }
            else if (update)
            {
                if (!canEdit(t)) notAllowed++;
                else
                {
                    bool changed = false;
                    var tp = t;
                    Fill(ref changed, () => tp.Name, v => tp.Name = v, first.Name);
                    Fill(ref changed, () => tp.Cnic, v => tp.Cnic = v, first.Cnic);
                    Fill(ref changed, () => tp.Category, v => tp.Category = v, first.Category);
                    Fill(ref changed, () => tp.CellNo, v => tp.CellNo = v, first.CellNo);
                    // Fill an empty address only: one typed in the app is kept.
                    if (tp.Address.Length == 0) Fill(ref changed, () => tp.Address, v => tp.Address = v, address);
                    if (changed) tUpdated++;
                }
            }

            foreach (var l in g.Where(l => l.Strn.Length > 0))
            {
                if (byStrn.TryGetValue(l.Strn, out var b))
                {
                    if (b.TaxpayerId != t.Id) { skipped++; continue; } // belongs to someone else (checked in the preview too)
                    if (!update) { skipped++; continue; }
                    if (!canEdit(b)) { notAllowed++; continue; }
                    bool changed = false;
                    var biz = b;
                    Fill(ref changed, () => biz.BusinessName, v => biz.BusinessName = v, l.BusinessName);
                    Fill(ref changed, () => biz.Address, v => biz.Address = v, l.Address);
                    Fill(ref changed, () => biz.PrincipalActivity, v => biz.PrincipalActivity = v, l.Activity);
                    if (l.RegisteredOn != null && biz.RegisteredOn != l.RegisteredOn) { biz.RegisteredOn = l.RegisteredOn; changed = true; }
                    if (changed) { bUpdated++; touched.Add(t); }
                    continue;
                }
                b = new Business
                {
                    UnitId = unitId, TaxpayerId = t.Id, Strn = l.Strn, BusinessName = l.BusinessName, Address = l.Address,
                    PrincipalActivity = l.Activity, RegisteredOn = l.RegisteredOn
                };
                db.Businesses.Add(b);
                businesses.Add(b);
                byStrn[b.Strn] = b;
                bAdded++;
                touched.Add(t);
            }
        }

        // STRN / business name summary on each taxpayer whose businesses changed.
        foreach (var t in touched)
            t.SetSummary(businesses.Where(b => b.TaxpayerId == t.Id && !b.IsDeleted));

        var result = new Result(tAdded, tUpdated, bAdded, bUpdated, skipped, notAllowed);
        db.Audit("Import", "Taxpayer", $"{plan.FileName}: {result}");
        db.SaveChanges();
        return result;
    }
}
