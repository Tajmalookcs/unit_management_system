using ClosedXML.Excel;
using PdfSharp.Fonts;
using Md = MigraDoc.DocumentObjectModel;
using MdTables = MigraDoc.DocumentObjectModel.Tables;
using MdRender = MigraDoc.Rendering;

namespace Ums.App.Data;

/// <summary>Writes a <see cref="Report"/> as a PDF (MigraDoc) or an Excel file (ClosedXML).</summary>
public static class ReportExport
{
    private const string FontName = "Inter";

    // ---------------------------------------------------------------- PDF

    /// <summary>Gives PDFsharp the app's own Inter font (shipped next to the app), with Arial as a fallback.</summary>
    private sealed class FontResolver : IFontResolver
    {
        private static string? FindFile(bool bold)
        {
            var own = Path.Combine(AppContext.BaseDirectory, bold ? "Inter-SemiBold.ttf" : "Inter-Regular.ttf");
            if (File.Exists(own)) return own;
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var arial = Path.Combine(windows, bold ? "arialbd.ttf" : "arial.ttf");
            return File.Exists(arial) ? arial : null;
        }

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            new(isBold ? "ums-bold" : "ums-regular");

        public byte[]? GetFont(string faceName)
        {
            var file = FindFile(faceName == "ums-bold");
            return file == null ? null : File.ReadAllBytes(file);
        }
    }

    private static bool _fontsReady;

    private static void PrepareFonts()
    {
        if (_fontsReady) return;
        GlobalFontSettings.FontResolver = new FontResolver();
        _fontsReady = true;
    }

    public static void Pdf(Report rep, string path)
    {
        PrepareFonts();
        var doc = new Md.Document();
        doc.Info.Title = rep.Title;
        doc.Info.Author = rep.MadeBy;
        var normal = doc.Styles[Md.StyleNames.Normal]!;
        normal.Font.Name = FontName;
        normal.Font.Size = 8;

        double totalWidth = rep.Columns.Sum(c => c.Width);
        bool landscape = totalWidth > 18;
        double usable = landscape ? 26.7 : 18; // A4 less 1.5 cm margins
        double scale = usable / totalWidth; // columns fill the page width

        var section = doc.AddSection();
        var setup = section.PageSetup;
        setup.PageFormat = Md.PageFormat.A4;
        setup.Orientation = landscape ? Md.Orientation.Landscape : Md.Orientation.Portrait;
        setup.LeftMargin = setup.RightMargin = Md.Unit.FromCentimeter(1.5);
        setup.TopMargin = Md.Unit.FromCentimeter(2.2);
        setup.BottomMargin = Md.Unit.FromCentimeter(1.6);
        setup.HeaderDistance = Md.Unit.FromCentimeter(0.8);
        setup.FooterDistance = Md.Unit.FromCentimeter(0.6);

        // Header on every page: office · unit.
        var head = section.Headers.Primary.AddParagraph();
        head.Format.Font.Size = 8;
        head.Format.Font.Color = Md.Colors.DimGray;
        head.AddText($"{AppSettings.OfficeName} · {rep.UnitName} · {rep.Title}");

        // Footer: printed by / when, page x of y.
        var foot = section.Footers.Primary.AddParagraph();
        foot.Format.Font.Size = 7;
        foot.Format.Font.Color = Md.Colors.DimGray;
        foot.AddText($"Printed by {rep.MadeBy} on {rep.MadeAt:dd-MM-yyyy h:mm tt}    ·    Page ");
        foot.AddPageField();
        foot.AddText(" of ");
        foot.AddNumPagesField();

        var title = section.AddParagraph(rep.Title);
        title.Format.Font.Size = 15;
        title.Format.Font.Bold = true;
        var sub = section.AddParagraph($"{AppSettings.OfficeName} · {rep.UnitName}");
        sub.Format.Font.Size = 10;
        var period = section.AddParagraph(rep.Period);
        period.Format.Font.Size = 9;
        period.Format.SpaceAfter = Md.Unit.FromPoint(4);
        foreach (var line in rep.Summary)
        {
            var p = section.AddParagraph(line);
            p.Format.Font.Size = 9;
        }
        section.AddParagraph().Format.SpaceAfter = Md.Unit.FromPoint(4);

        var table = section.AddTable();
        table.Borders.Width = 0.4;
        table.Borders.Color = Md.Colors.Gray;
        table.Format.Font.Size = 8;
        table.TopPadding = table.BottomPadding = Md.Unit.FromPoint(2);
        table.LeftPadding = table.RightPadding = Md.Unit.FromPoint(3);
        foreach (var c in rep.Columns)
        {
            var col = table.AddColumn(Md.Unit.FromCentimeter(c.Width * scale));
            col.Format.Alignment = c.Kind is ColKind.Money or ColKind.Number ? Md.ParagraphAlignment.Right : Md.ParagraphAlignment.Left;
        }

        var header = table.AddRow();
        header.HeadingFormat = true; // repeats on every page
        header.Shading.Color = Md.Color.FromRgb(0xDC, 0xE3, 0xF0);
        header.Format.Font.Bold = true;
        for (int i = 0; i < rep.Columns.Count; i++) header.Cells[i].AddParagraph(rep.Columns[i].Header);

        if (rep.Rows.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = rep.Columns.Count - 1;
            empty.Cells[0].AddParagraph("Nothing to show.");
        }
        foreach (var row in rep.Rows) AddRow(table, rep, row, false);
        if (rep.Total != null) AddRow(table, rep, rep.Total, true);

        var renderer = new MdRender.PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(path);
    }

    private static void AddRow(MdTables.Table table, Report rep, object?[] values, bool total)
    {
        var row = table.AddRow();
        if (total)
        {
            row.Format.Font.Bold = true;
            row.Shading.Color = Md.Color.FromRgb(0xEE, 0xF1, 0xF7);
        }
        for (int i = 0; i < rep.Columns.Count && i < values.Length; i++)
            row.Cells[i].AddParagraph(Report.Format(values[i], rep.Columns[i].Kind));
    }

    // ---------------------------------------------------------------- Excel

    public static void Excel(Report rep, string path)
    {
        using var wb = new XLWorkbook();
        var sheetName = new string(rep.Title.Where(c => !"[]:*?/\\".Contains(c)).ToArray());
        var ws = wb.Worksheets.Add(sheetName.Length > 31 ? sheetName[..31] : sheetName);

        ws.Cell(1, 1).Value = rep.Title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"{AppSettings.OfficeName} · {rep.UnitName}";
        ws.Cell(3, 1).Value = rep.Period;
        int r = 4;
        foreach (var line in rep.Summary) ws.Cell(r++, 1).Value = line;
        ws.Cell(r++, 1).Value = $"Printed by {rep.MadeBy} on {rep.MadeAt:dd-MM-yyyy h:mm tt}";
        r++;

        int headerRow = r;
        for (int c = 0; c < rep.Columns.Count; c++)
        {
            var cell = ws.Cell(r, c + 1);
            cell.Value = rep.Columns[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE3F0");
        }
        r++;
        foreach (var row in rep.Rows) WriteRow(ws, rep, row, r++, false);
        if (rep.Total != null) WriteRow(ws, rep, rep.Total, r++, true);

        var range = ws.Range(headerRow, 1, Math.Max(headerRow, r - 1), rep.Columns.Count);
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ws.SheetView.FreezeRows(headerRow);

        for (int c = 0; c < rep.Columns.Count; c++)
            ws.Column(c + 1).Width = Math.Max(10, rep.Columns[c].Width * 5);
        wb.SaveAs(path);
    }

    private static void WriteRow(IXLWorksheet ws, Report rep, object?[] values, int r, bool total)
    {
        for (int c = 0; c < rep.Columns.Count && c < values.Length; c++)
        {
            var cell = ws.Cell(r, c + 1);
            switch (values[c])
            {
                case null: break;
                case DateTime d:
                    cell.Value = d;
                    cell.Style.DateFormat.Format = "dd-mm-yyyy";
                    break;
                case decimal m:
                    cell.Value = (double)m;
                    cell.Style.NumberFormat.Format = rep.Columns[c].Kind == ColKind.Money ? "#,##0" : "0.##";
                    break;
                case int i:
                    cell.Value = i;
                    break;
                default:
                    cell.Value = values[c]!.ToString();
                    break;
            }
            if (total) cell.Style.Font.Bold = true;
        }
    }
}
