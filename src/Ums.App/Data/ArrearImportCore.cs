using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;
using Ums.Data;

namespace Ums.App.Data;

/// <summary>
/// Import of an arrear list (the unit's sales tax arrears sheet) from Excel: the template, reading and checking
/// the sheet, and saving it. One row = one liability (Sales Tax) of a taxpayer that is already in the unit,
/// found by the STRN (13 digits, a business of the taxpayer) or the NTN (7 to 9 digits).
/// No taxpayers are added: a row whose taxpayer is not in the unit is skipped and listed.
/// This part uses no screens, so it can be tested on its own; <see cref="ArrearImport"/> calls it.
/// </summary>
public static class ArrearImportCore
{
    // Column headers, as in the unit arrear lists.
    public const string ColSNo = "S.No";
    public const string ColName = "Name";
    public const string ColNumber = "NTN/STRN";
    public const string ColOrder = "Tax Year/ONO (date)";
    public const string ColDemand = "Demand Created";
    public const string ColAppellate = "Appellate Status";
    public const string ColStayed = "Whether Stayed or not";
    public const string ColRecovered = "Amount Recovered";
    public const string ColOutstanding = "Outstanding Balance";
    public const string ColRemarks = "Remarks";
    public const string ColZone = "Zone";
    public const string ColUnit = "Unit";
    public const string ColRecoverability = "Recoverable / Disputed / Irrecoverable";

    /// <summary>All columns, in the order of the template.</summary>
    public static readonly string[] Columns =
    {
        ColSNo, ColName, ColNumber, ColOrder, ColDemand, ColAppellate, ColStayed, ColRecovered, ColOutstanding,
        ColRemarks, ColZone, ColUnit, ColRecoverability
    };

    /// <summary>Columns every sheet must have.</summary>
    public static readonly string[] Required = { ColName, ColNumber, ColOrder, ColDemand };

    public const string SheetName = "Arrears";
    public const string TaxType = "Sales Tax";
    /// <summary>CPR no. given to an amount recovered that comes from an arrear list (the real CPR is not in the list).</summary>
    public const string CprPrefix = "Arrear list";

    /// <summary>What each column holds, for the template's instructions sheet: column, needed?, what to write, example.</summary>
    public static readonly string[][] Help =
    {
        new[] { ColSNo, "Optional", "Serial number. Not saved.", "1" },
        new[] { ColName, "Yes", "Name of the taxpayer / business. Used only to check against the name in the app.", "M/s Amir Ali Cement Dealer" },
        new[] { ColNumber, "Yes", "13-digit STRN of the business, or the 7 to 9 digit NTN. The taxpayer must already be in the unit. A 12-digit number gets its lost leading 0 back.", "3277787626785" },
        new[] { ColOrder, "Yes", "Order no. / year, then the order date if known. The year is saved as the tax year.", "194/2022 17-May-22" },
        new[] { ColDemand, "Yes", "Amount of the demand (Rs).", "14260360" },
        new[] { ColAppellate, "Optional", "Appellate status, e.g. Appeal pending before CIR(A). \"-\" means none.", "-" },
        new[] { ColStayed, "Optional", "Yes / Stayed, or No / 0.", "0" },
        new[] { ColRecovered, "Optional", "Amount already recovered (Rs). Saved as one payment.", "0" },
        new[] { ColOutstanding, "Optional", "Not saved: the app works out the balance. Checked against Demand − Recovered.", "14260360" },
        new[] { ColRemarks, "Optional", "Recovery action, e.g. STR-17 issued on 28.07.2025. The recovery stage is worked out from it.", "Bank Attached on 29.05.2024" },
        new[] { ColZone, "Not read", "May be left in the sheet; not used.", "2" },
        new[] { ColUnit, "Not read", "May be left in the sheet; not used. Rows go into the unit you import from.", "5" },
        new[] { ColRecoverability, "Optional", "Recoverable, Disputed or Irrecoverable.", "Recoverable" },
    };

    // ---------------------------------------------------------------- template

    /// <summary>Writes the empty template (Arrears sheet with the headers, Instructions sheet).</summary>
    public static void WriteTemplate(string path)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SheetName);
        for (int c = 0; c < Columns.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = Columns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE3F0");
        }
        // Text format for the number and order columns, so 13-digit numbers and leading zeros are kept as typed.
        ws.Range(2, 3, 5000, 4).Style.NumberFormat.Format = "@";
        int[] widths = { 6, 34, 16, 20, 14, 14, 10, 12, 14, 40, 6, 6, 16 };
        for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
        ws.SheetView.FreezeRows(1);

        var help = wb.Worksheets.Add("Instructions");
        help.Cell(1, 1).Value = "How to fill the Arrears sheet";
        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(1, 1).Style.Font.FontSize = 14;
        help.Cell(2, 1).Value = "One row per demand (order). Keep the headers in row 1. The first sheet of the workbook is read, so an existing unit arrear list (Sheet1) can be imported as it is.";
        help.Cell(3, 1).Value = "Each row is saved as a Sales Tax liability of a taxpayer already in the unit. Add missing taxpayers first (Taxpayers › Import from Excel), then import the arrear list.";
        help.Cell(4, 1).Value = "Rows without a name and number (such as a total row at the bottom) are not read. Before anything is saved, the app shows what it will do and asks you to confirm.";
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
        help.Column(1).Width = 30;
        help.Column(2).Width = 12;
        help.Column(3).Width = 90;
        help.Column(4).Width = 34;
        wb.SaveAs(path);
    }

    // ---------------------------------------------------------------- reading the sheet

    /// <summary>One row of the sheet, cleaned. <see cref="TaxpayerId"/> / <see cref="BusinessId"/> are set by <see cref="Compare"/>.</summary>
    public class Line
    {
        public int Row { get; init; }
        public string Name { get; init; } = "";
        /// <summary>The STRN (13 digits) or NTN as it will be matched.</summary>
        public string Number { get; init; } = "";
        public bool IsStrn => Number.Length == 13;
        public string OrderNo { get; init; } = "";
        public DateTime? OrderDate { get; init; }
        public int TaxYear { get; init; }
        public decimal Demand { get; init; }
        public decimal Recovered { get; init; }
        public string AppellateStatus { get; init; } = "";
        public bool Stayed { get; init; }
        public string Recoverability { get; init; } = "";
        public string Remarks { get; init; } = "";
        public string Stage { get; init; } = RecoveryStages.All[0];

        public Guid TaxpayerId { get; set; }
        public Guid? BusinessId { get; set; }
        /// <summary>The liability already in the unit with the same taxpayer and order no. (updated or skipped).</summary>
        public Guid? ExistingId { get; set; }

        public string Who => (IsStrn ? "STRN " : "NTN ") + Number;
    }

    /// <summary>A row to show in the preview.</summary>
    public record Issue(int Row, string Text);

    /// <summary>What the sheet holds and what the import will do, worked out before anything is saved.</summary>
    public class Plan
    {
        public string FileName { get; init; } = "";
        public string SheetName { get; init; } = "";
        public int RowsInFile { get; set; }
        /// <summary>Rows that will be imported (new or already in the unit).</summary>
        public List<Line> Lines { get; } = new();
        /// <summary>Rows that can't be imported (missing / wrong values). Skipped.</summary>
        public List<Issue> Problems { get; } = new();
        /// <summary>Rows whose STRN / NTN is not a taxpayer of the unit. Skipped.</summary>
        public List<Issue> NotFound { get; } = new();
        /// <summary>The same number and order no. on more than one row. All those rows are skipped.</summary>
        public List<Issue> Duplicates { get; } = new();
        /// <summary>Liabilities already in the unit (same taxpayer and order no.): updated or skipped, as the user chooses.</summary>
        public List<Issue> Existing { get; } = new();
        /// <summary>Imported, but worth a look: other name, balance in the file that doesn't add up, annulled orders...</summary>
        public List<Issue> Checks { get; } = new();
        /// <summary>Numbers that were corrected (lost leading zero).</summary>
        public List<Issue> Fixed { get; } = new();
        /// <summary>Header cells that are not known columns (not read).</summary>
        public List<string> UnknownColumns { get; } = new();

        public int SkippedRows => RowsInFile - Lines.Count;
        public int NewLiabilities => Lines.Count(l => l.ExistingId == null);
        public decimal TotalDemand => Lines.Sum(l => l.Demand);
        public decimal TotalRecovered => Lines.Sum(l => l.Recovered);
    }

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    /// <summary>Header text reduced to letters and digits, e.g. "Tax Year \n/ONO ( date )" → "taxyearonodate".</summary>
    private static string Key(string header) => new(header.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Known header spellings (as <see cref="Key"/>) for each column.</summary>
    private static readonly Dictionary<string, string> HeaderKeys = new()
    {
        ["sno"] = ColSNo, ["srno"] = ColSNo, ["serialno"] = ColSNo,
        ["name"] = ColName, ["nameoftaxpayer"] = ColName, ["taxpayername"] = ColName,
        ["ntnstrn"] = ColNumber, ["strnntn"] = ColNumber, ["strn"] = ColNumber, ["ntn"] = ColNumber,
        ["taxyearonodate"] = ColOrder, ["taxyearono"] = ColOrder, ["onodate"] = ColOrder, ["ono"] = ColOrder,
        ["demandcreated"] = ColDemand, ["demand"] = ColDemand,
        ["appellatestatus"] = ColAppellate,
        ["whetherstayedornot"] = ColStayed, ["stayed"] = ColStayed, ["whetherstayed"] = ColStayed,
        ["amountrecovered"] = ColRecovered, ["recovered"] = ColRecovered, ["recovery"] = ColRecovered,
        ["outstandingbalance"] = ColOutstanding, ["outstanding"] = ColOutstanding, ["balance"] = ColOutstanding,
        ["remarks"] = ColRemarks,
        ["zone"] = ColZone,
        ["unit"] = ColUnit,
        ["recoverabledisputedirrecoverable"] = ColRecoverability, ["recoverability"] = ColRecoverability,
    };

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

    /// <summary>An amount: a number cell, or text such as "14,260,360" or "Rs 5,000". Empty, "-" or "Nil" is 0.</summary>
    private static bool TryAmount(IXLCell cell, out decimal amount)
    {
        amount = 0;
        if (cell.IsEmpty()) return true;
        var v = cell.Value;
        if (v.IsNumber) { amount = Math.Round((decimal)v.GetNumber(), 2); return true; }
        var s = cell.GetFormattedString().Trim();
        if (s.Length == 0 || s == "-" || s.Equals("nil", StringComparison.OrdinalIgnoreCase)) return true;
        s = s.Replace("Rs.", "", StringComparison.OrdinalIgnoreCase).Replace("Rs", "", StringComparison.OrdinalIgnoreCase).Replace(",", "").Trim();
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private static readonly string[] DateFormats =
    {
        "dd-MMM-yy", "d-MMM-yy", "dd-MMM-yyyy", "d-MMM-yyyy", "dd MMM yy", "d MMM yy", "dd MMM yyyy", "d MMM yyyy",
        "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yy", "d.M.yy", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd"
    };

    private static readonly Regex OrderPattern = new(@"^\s*(\d+)\s*/\s*(\d{4})\b[\s,;:()-]*(.*?)[\s)]*$", RegexOptions.Compiled);

    /// <summary>
    /// Reads "194/2022 17-May-22" as order no. 194/2022, tax year 2022 and the date. The date may be missing ("19/2025").
    /// Returns an error text, or null. When only the date can't be read, <paramref name="orderNo"/> is still set.
    /// </summary>
    public static string? ParseOrder(string text, out string orderNo, out int year, out DateTime? date)
    {
        orderNo = "";
        year = 0;
        date = null;
        var m = OrderPattern.Match(text);
        if (!m.Success) return $"\"{text}\" is not an order no. / year such as 194/2022";
        year = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        if (year < 1980 || year > DateTime.Today.Year + 1) return $"year {year} in \"{text}\" is not a tax year";
        orderNo = $"{m.Groups[1].Value}/{m.Groups[2].Value}";
        var rest = m.Groups[3].Value.Trim().TrimStart('(').TrimEnd(')').Trim();
        if (rest.Length == 0) return null;
        if (DateTime.TryParseExact(rest, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d))
        {
            date = d.Date;
            return null;
        }
        return $"order date \"{rest}\" is not a date";
    }

    /// <summary>The recovery stage from the remarks, e.g. "Bank attached" → Attachment, "STR-17 issued" → Notice issued.</summary>
    public static string StageFrom(string remarks, bool stayed)
    {
        if (stayed) return "Stay granted";
        var t = new string(remarks.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (t.Length == 0) return RecoveryStages.All[0];
        if (t.Contains("recovered") || t.Contains("paid")) return "Recovered";
        if (t.Contains("attach") || t.Contains("sealing") || t.Contains("sealed") || t.Contains("arrest")) return "Attachment";
        if (t.Contains("stay")) return "Stay granted";
        if (t.Contains("appealpending") || t.Contains("pendingbefore") || t.Contains("remand")) return "Appeal pending";
        if (t.Contains("str16") || t.Contains("str17") || t.Contains("notice") || t.Contains("ono") || t.Contains("orderinoriginal"))
            return "Notice issued";
        return RecoveryStages.All[0];
    }

    /// <summary>Remarks that say the demand may be gone (annulled / void / deleted by an appellate forum).</summary>
    private static bool LooksAnnulled(string remarks)
    {
        var t = remarks.ToLowerInvariant();
        return t.Contains("annul") || t.Contains("void") || t.Contains("vacate") || t.Contains("set aside") || t.Contains("deleted");
    }

    private static bool TryStayed(string text, out bool stayed)
    {
        stayed = false;
        var t = text.Trim().ToLowerInvariant();
        if (t is "" or "-" or "0" or "no" or "n" or "not stayed" or "nil" or "false") return true;
        if (t is "1" or "yes" or "y" or "stayed" or "true" || t.StartsWith("stay")) { stayed = true; return true; }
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

        // The "Arrears" sheet of the template, otherwise the first sheet (Sheet1 of a unit arrear list).
        var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name.Trim(), SheetName, StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheets.FirstOrDefault(w => !string.Equals(w.Name.Trim(), "Instructions", StringComparison.OrdinalIgnoreCase))
                 ?? throw new InvalidOperationException("The workbook has no sheet to read.");

        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        var cols = new Dictionary<string, int>();
        var unknown = new List<string>();
        var twice = new List<string>();
        for (int c = 1; c <= lastCol; c++)
        {
            var h = ws.Cell(1, c).GetFormattedString().Trim();
            if (h.Length == 0) continue;
            if (!HeaderKeys.TryGetValue(Key(h), out var known)) { unknown.Add($"\"{h.ReplaceLineEndings(" ")}\" (column {ColumnLetter(c)})"); continue; }
            if (cols.ContainsKey(known)) { twice.Add($"\"{h.ReplaceLineEndings(" ")}\""); continue; }
            cols[known] = c;
        }
        var missing = Required.Where(x => !cols.ContainsKey(x)).ToList();
        if (missing.Count > 0 || twice.Count > 0)
        {
            var msg = new List<string> { $"The headers in row 1 of sheet \"{ws.Name}\" are not those of an arrear list, so nothing was read." };
            if (missing.Count > 0) msg.Add("Missing: " + string.Join(", ", missing.Select(x => $"\"{x}\"")) + ".");
            if (twice.Count > 0) msg.Add("More than once: " + string.Join(", ", twice) + ".");
            msg.Add("Use Arrear template and copy your data under its headers.");
            throw new InvalidOperationException(string.Join("\n", msg));
        }

        var plan = new Plan { FileName = Path.GetFileName(path), SheetName = ws.Name };
        plan.UnknownColumns.AddRange(unknown);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= lastRow; r++)
        {
            IXLCell Cell(string col) => ws.Cell(r, cols[col]);
            string Get(string col) => cols.ContainsKey(col) ? Text(Cell(col)) : "";

            var name = Get(ColName);
            var numberText = Get(ColNumber);
            var orderText = Get(ColOrder);
            // Empty rows and the total row at the bottom (only amounts) are not read.
            if (name.Length == 0 && numberText.Length == 0 && orderText.Length == 0) continue;
            plan.RowsInFile++;

            var problems = new List<string>();
            if (name.Length == 0) problems.Add("no Name");

            var number = Digits(numberText);
            if (numberText.Length == 0) problems.Add("no NTN/STRN");
            else if (number.Length == 12 || number.Length == 6)
            {
                // Stored as a number in Excel, so the leading zero was lost.
                plan.Fixed.Add(new Issue(r, $"{numberText} → 0{number}"));
                number = "0" + number;
            }
            if (numberText.Length > 0 && number.Length != 13 && number.Length is < 7 or > 9)
                problems.Add($"NTN/STRN \"{numberText}\" is neither a 13-digit STRN nor a 7 to 9 digit NTN");

            var orderError = ParseOrder(orderText, out var orderNo, out var year, out var orderDate);
            if (orderText.Length == 0) problems.Add("no Tax Year/ONO");
            else if (orderError != null && orderNo.Length == 0) problems.Add(orderError);
            else if (orderError != null) plan.Checks.Add(new Issue(r, $"{orderError}; imported without the date"));

            if (!TryAmount(Cell(ColDemand), out var demand)) problems.Add($"Demand Created \"{Get(ColDemand)}\" is not an amount");
            else if (demand <= 0) problems.Add("no Demand Created");

            decimal recovered = 0;
            if (cols.ContainsKey(ColRecovered) && !TryAmount(Cell(ColRecovered), out recovered))
                problems.Add($"Amount Recovered \"{Get(ColRecovered)}\" is not an amount");
            else if (recovered < 0) problems.Add("Amount Recovered is less than 0");
            else if (recovered > demand && demand > 0) problems.Add("Amount Recovered is more than the demand");

            var stayedText = Get(ColStayed);
            if (!TryStayed(stayedText, out var stayed)) problems.Add($"Whether Stayed or not \"{stayedText}\" should be Yes or No");

            var recoverability = Get(ColRecoverability);
            var known = RecoverabilityTypes.All.FirstOrDefault(x => recoverability.StartsWith(x, StringComparison.OrdinalIgnoreCase));
            if (recoverability.Length > 0 && known == null)
                plan.Checks.Add(new Issue(r, $"Recoverable / Disputed / Irrecoverable \"{recoverability}\" is not one of these; left empty"));

            var appellate = Get(ColAppellate);
            if (appellate is "-" or "--" or "0") appellate = "";
            var remarks = Get(ColRemarks);

            if (problems.Count > 0)
            {
                plan.Problems.Add(new Issue(r, string.Join("; ", problems)));
                continue;
            }

            if (cols.ContainsKey(ColOutstanding) && TryAmount(Cell(ColOutstanding), out var outstanding) && Get(ColOutstanding).Length > 0
                && Math.Abs(outstanding - (demand - recovered)) >= 1)
                plan.Checks.Add(new Issue(r, $"Outstanding Balance in the file is {outstanding:N0}, but Demand − Recovered is {demand - recovered:N0}; the app shows {demand - recovered:N0}"));
            if (LooksAnnulled(remarks))
                plan.Checks.Add(new Issue(r, $"Remarks say \"{remarks}\": check whether this demand is still due"));

            plan.Lines.Add(new Line
            {
                Row = r, Name = name, Number = number, OrderNo = orderNo, OrderDate = orderDate, TaxYear = year,
                Demand = demand, Recovered = recovered, AppellateStatus = appellate, Stayed = stayed,
                Recoverability = known ?? "", Remarks = remarks, Stage = StageFrom(remarks, stayed)
            });
        }

        // The same number and order no. on several rows: skip all of them (which one is right is for the user to decide).
        foreach (var g in plan.Lines.GroupBy(l => (l.Number, l.OrderNo.ToLowerInvariant())).Where(g => g.Count() > 1).ToList())
        {
            var first = g.First();
            plan.Duplicates.Add(new Issue(first.Row, $"{first.Who}, order {first.OrderNo} is on rows {string.Join(", ", g.Select(l => l.Row))}"));
            foreach (var l in g) plan.Lines.Remove(l);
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

    /// <summary>A name without "M/s", dots and spaces, for comparing.</summary>
    private static string Plain(string name)
    {
        var t = name.Trim().ToLowerInvariant();
        foreach (var p in new[] { "m/s.", "m/s", "ms." })
            if (t.StartsWith(p)) { t = t[p.Length..]; break; }
        return new string(t.Where(char.IsLetterOrDigit).ToArray());
    }

    private static bool SameName(string a, string b)
    {
        var x = Plain(a);
        var y = Plain(b);
        return x.Length > 0 && y.Length > 0 && (x.Contains(y) || y.Contains(x));
    }

    private class Lookup
    {
        public Dictionary<string, Business> ByStrn = new();
        public Dictionary<string, Taxpayer> ByNtn = new();
        public Dictionary<string, Taxpayer> ByCnic = new();
        public Dictionary<Guid, Taxpayer> ById = new();
        public List<Liability> Liabilities = new();
    }

    private static Lookup Load(UmsDbContext db, Guid unitId, bool tracking)
    {
        var taxpayers = (tracking ? db.Taxpayers : db.Taxpayers.AsNoTracking()).Where(t => t.UnitId == unitId).ToList();
        var lookup = new Lookup { ById = taxpayers.ToDictionary(t => t.Id) };
        lookup.ByNtn = taxpayers.Where(t => Digits(t.Ntn).Length > 0).GroupBy(t => Digits(t.Ntn)).ToDictionary(g => g.Key, g => g.First());
        lookup.ByCnic = taxpayers.Where(t => t.Cnic.Length > 0).GroupBy(t => t.Cnic).ToDictionary(g => g.Key, g => g.First());
        lookup.ByStrn = db.Businesses.AsNoTracking().Where(b => b.UnitId == unitId).ToList()
            .Where(b => lookup.ById.ContainsKey(b.TaxpayerId)).GroupBy(b => b.Strn).ToDictionary(g => g.Key, g => g.First());
        lookup.Liabilities = (tracking ? db.Liabilities : db.Liabilities.AsNoTracking()).Where(l => l.UnitId == unitId).ToList();
        return lookup;
    }

    /// <summary>Finds the row's taxpayer (and business). Returns false when the number is not in the unit.</summary>
    private static bool Match(Lookup x, Line l)
    {
        l.TaxpayerId = Guid.Empty;
        l.BusinessId = null;
        l.ExistingId = null;
        if (l.IsStrn)
        {
            if (x.ByStrn.TryGetValue(l.Number, out var b)) { l.TaxpayerId = b.TaxpayerId; l.BusinessId = b.Id; }
            else if (x.ByCnic.TryGetValue(l.Number, out var byCnic)) l.TaxpayerId = byCnic.Id; // a CNIC in the STRN column
            else return false;
        }
        else if (x.ByNtn.TryGetValue(l.Number, out var t)) l.TaxpayerId = t.Id;
        else return false;

        var existing = x.Liabilities.FirstOrDefault(e => e.TaxpayerId == l.TaxpayerId && e.TaxType == TaxType
            && string.Equals(e.OrderNo.Replace(" ", ""), l.OrderNo, StringComparison.OrdinalIgnoreCase));
        l.ExistingId = existing?.Id;
        return true;
    }

    /// <summary>Compares the checked rows with the unit's taxpayers and liabilities (nothing is saved).</summary>
    public static void Compare(UmsDbContext db, Guid unitId, Plan plan)
    {
        var x = Load(db, unitId, tracking: false);
        foreach (var l in plan.Lines.ToList())
        {
            if (!Match(x, l))
            {
                plan.NotFound.Add(new Issue(l.Row, $"{l.Who} · {l.Name}"));
                plan.Lines.Remove(l);
                continue;
            }
            var t = x.ById[l.TaxpayerId];
            var biz = l.BusinessId is Guid bid ? x.ByStrn[l.Number] : null;
            if (!SameName(l.Name, t.Name) && (biz == null || !SameName(l.Name, biz.BusinessName)))
                plan.Checks.Add(new Issue(l.Row, $"{l.Who}: the file has \"{l.Name}\", the app has \"{(biz != null && biz.BusinessName.Length > 0 ? biz.BusinessName : t.Name)}\""));
            if (l.ExistingId != null)
                plan.Existing.Add(new Issue(l.Row, $"{l.Who} · {l.Name} · order {l.OrderNo}"));
        }
        plan.Checks.Sort((a, b) => a.Row.CompareTo(b.Row));
    }

    // ---------------------------------------------------------------- saving

    public record Result(int Added, int Updated, int Skipped, int NotAllowed, int NotFound, int Payments)
    {
        public override string ToString() =>
            $"{Added} liabilities added, {Updated} updated" +
            (Payments > 0 ? $"; {Payments} recovered amounts saved as payments" : "") +
            (Skipped > 0 ? $"; {Skipped} already in the unit skipped" : "") +
            (NotFound > 0 ? $"; {NotFound} skipped (taxpayer no longer in the unit)" : "") +
            (NotAllowed > 0 ? $"; {NotAllowed} not changed (a Clerk can change only their own entries)" : "");
    }

    /// <summary>
    /// Saves the plan's rows in one go. <paramref name="update"/>: liabilities already in the unit get the file's values;
    /// otherwise they are left as they are. <paramref name="canEdit"/> says whether the user may change an existing record.
    /// </summary>
    public static Result Apply(UmsDbContext db, Guid unitId, Plan plan, bool update, Func<BaseEntity, bool> canEdit)
    {
        var x = Load(db, unitId, tracking: true);
        var paidById = new Dictionary<Guid, decimal>();
        var ids = x.Liabilities.Select(l => l.Id).ToList();
        foreach (var g in db.Payments.AsNoTracking().Where(p => ids.Contains(p.LiabilityId)).ToList().GroupBy(p => p.LiabilityId))
            paidById[g.Key] = g.Sum(p => p.Amount);

        int added = 0, updated = 0, skipped = 0, notAllowed = 0, notFound = 0, payments = 0;
        foreach (var l in plan.Lines)
        {
            if (!Match(x, l)) { notFound++; continue; }
            Liability row;
            if (l.ExistingId is Guid existingId)
            {
                row = x.Liabilities.First(e => e.Id == existingId);
                if (!update) { skipped++; continue; }
                if (!canEdit(row)) { notAllowed++; continue; }
                updated++;
            }
            else
            {
                row = new Liability { UnitId = unitId, TaxpayerId = l.TaxpayerId, TaxType = TaxType, OrderNo = l.OrderNo };
                db.Liabilities.Add(row);
                x.Liabilities.Add(row);
                added++;
            }
            row.BusinessId = l.BusinessId ?? row.BusinessId;
            row.TaxYear = l.TaxYear;
            row.OrderDate = l.OrderDate ?? row.OrderDate;
            row.Amount = l.Demand;
            row.AppellateStatus = l.AppellateStatus;
            row.Stayed = l.Stayed;
            if (l.Recoverability.Length > 0) row.Recoverability = l.Recoverability;
            if (l.Remarks.Length > 0) row.Remarks = l.Remarks;
            row.Stage = l.Stage;

            // Amount recovered: one payment for what the app does not have yet.
            var more = l.Recovered - paidById.GetValueOrDefault(row.Id);
            if (more > 0)
            {
                db.Payments.Add(new LiabilityPayment
                {
                    LiabilityId = row.Id, CprNo = $"{CprPrefix} {l.OrderNo}", PaidOn = DateTime.Today, Amount = more,
                    Remarks = $"Amount recovered as per arrear list {plan.FileName}"
                });
                paidById[row.Id] = l.Recovered;
                payments++;
            }
        }

        var result = new Result(added, updated, skipped, notAllowed, notFound, payments);
        db.Audit("Import", "Liability", $"{plan.FileName}: {result}");
        db.SaveChanges();
        return result;
    }
}
