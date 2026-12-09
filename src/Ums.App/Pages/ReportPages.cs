using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>
/// Reports menu. With a unit: the reports of that unit's apps. Without (Admin): office summary and a list of units.
/// Admin and Officers only.
/// </summary>
public class ReportsPage : BasePage
{
    private readonly Guid? _unitId;

    public ReportsPage(Guid? unitId) : base("Reports")
    {
        _unitId = unitId;
    }

    protected override string BarTitle => _unitId is Guid id ? $"{OfficeService.FindUnit(id)?.Name} › Reports" : "Reports";

    protected override void Build()
    {
        if (!Auth.CanSeeReports)
        {
            Add(Ui.H1("Reports"));
            Add(Ui.Small("Reports are for the Admin and Officers."));
            return;
        }

        if (_unitId is not Guid unitId)
        {
            Add(Ui.H1("Reports"));
            Add(Ui.Small($"Choose a report, set the options, then Save PDF or Save Excel. Files are saved in: {ReportService.ReportFolder}"));
            if (Auth.IsAdmin)
            {
                var def = ReportService.OfficeSummaryDef;
                Add(Ui.Row(new RowData(def.Name, def.Description, "›"), () => Go(new ReportPage(def, null))));
            }
            Add(Ui.H2("Unit reports"));
            var units = OfficeService.VisibleUnits();
            if (units.Count == 0) Add(Ui.Small("No units yet."));
            foreach (var u in units)
            {
                var id = u.Id;
                var apps = UnitApps.Of(u);
                Add(Ui.Row(new RowData(u.Name, apps.Count > 0 ? string.Join(", ", apps) : "no apps", "›"), () => Go(new ReportsPage(id))));
            }
            return;
        }

        var unit = OfficeService.FindUnit(unitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Reports"));
            Add(Ui.Small("This unit is not available to you."));
            return;
        }
        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(Ui.Glyph.Chart, 26, Ui.AppBlue));
        head.Add(Ui.H1($"Reports · {unit.Name}"));
        Add(head);
        Add(Ui.Small($"Choose a report, set the options, then Save PDF or Save Excel. Files are saved in: {ReportService.ReportFolder}"));

        var apps2 = UnitApps.Of(unit);
        if (apps2.Count == 0) Add(Ui.Small("This unit has no apps ticked, so there are no reports."));
        foreach (var app in apps2)
        {
            Add(Ui.H2(app));
            foreach (var def in ReportService.All.Where(r => r.App == app))
            {
                var d = def;
                Add(Ui.Row(new RowData(d.Name, d.Description, "›"), () => Go(new ReportPage(d, unitId))));
            }
        }
    }
}

/// <summary>One report: options, on-screen preview, Save PDF / Save Excel.</summary>
public class ReportPage : BasePage
{
    private const int PreviewRows = 300;

    private readonly ReportDef _def;
    private readonly Guid? _unitId;
    private DateTime _from;
    private DateTime _to = DateTime.Today;
    private string _fileType = ReportService.FileTypeChoices.All;
    private string _year = TaxService.Filters.AnyYear;
    private string _taxType = TaxService.Filters.AnyType;
    private string _stage = TaxService.Filters.AnyStage;
    private Report? _report;

    public ReportPage(ReportDef def, Guid? unitId) : base(def.Name)
    {
        _def = def;
        _unitId = unitId;
        // Registers: this month; office summary: this year.
        _from = unitId == null ? new DateTime(DateTime.Today.Year, 1, 1) : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    }

    protected override string BarTitle => _unitId is Guid id ? $"{OfficeService.FindUnit(id)?.Name} › {_def.Name}" : _def.Name;

    private ReportOptions Options => new(_from, _to, _fileType, _year, _taxType, _stage);

    protected override void Build()
    {
        Add(Ui.H1(_def.Name));
        bool allowed = Auth.CanSeeReports && (_unitId is Guid uid ? OfficeService.FindUnit(uid) is Unit u && Auth.CanSee(u) : Auth.IsAdmin);
        if (!allowed)
        {
            Add(Ui.Small("This report is not available to you."));
            return;
        }
        Add(Ui.Small(_def.Description));

        // ---- options
        var options = new List<View>();
        if (_def.NeedsDates)
        {
            options.Add(Ui.Field("From", DateBox(_from, d => _from = d)));
            options.Add(Ui.Field("To", DateBox(_to, d => _to = d)));
        }
        if (_def.NeedsFileType)
            options.Add(Ui.Field("Files", Choice(ReportService.FileTypeChoices.List, _fileType, v => _fileType = v)));
        if (_def.NeedsTaxFilters && _unitId is Guid unitId)
        {
            var years = new List<string> { TaxService.Filters.AnyYear };
            years.AddRange(TaxService.Years(unitId).Select(y => y.ToString()));
            options.Add(Ui.Field("Tax year", Choice(years, _year, v => _year = v)));
            options.Add(Ui.Field("Tax type", Choice(new[] { TaxService.Filters.AnyType }.Concat(TaxTypes.All).ToList(), _taxType, v => _taxType = v)));
            options.Add(Ui.Field("Stage", Choice(new[] { TaxService.Filters.AnyStage }.Concat(RecoveryStages.All).ToList(), _stage, v => _stage = v)));
        }
        if (options.Count > 0) Add(Ui.Columns(Ui.IsDesktop ? 4 : 2, options.ToArray()));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("Show report", async (_, _) =>
        {
            if (_def.NeedsDates && _from > _to) { await Info("The From date is after the To date."); return; }
            try { _report = _def.Build(_unitId, Options); }
            catch (Exception ex) { Log.Error("Report", ex); await Info(ex.Message); return; }
            Redraw();
        }));
        if (_report != null)
        {
            buttons.Add(Ui.Pill("Save PDF", async (_, _) => await SaveAs("pdf"), primary: false));
            buttons.Add(Ui.Pill("Save Excel", async (_, _) => await SaveAs("xlsx"), primary: false));
        }
        Add(buttons);

        if (_report == null)
        {
            Add(Ui.Small("Set the options and tap Show report."));
            return;
        }
        Preview(_report);
    }

    private async Task SaveAs(string kind)
    {
        if (_report == null) return;
        try
        {
            var path = ReportService.Save(_report, kind);
            try { await ReportService.Open(path); }
            catch { await Info($"Saved:\n{path}"); }
        }
        catch (Exception ex)
        {
            Log.Error($"Saving report {kind}", ex);
            await Info($"Could not save the report: {ex.Message}");
        }
    }

    private void Preview(Report rep)
    {
        var info = new VerticalStackLayout { Spacing = 2 };
        info.Add(new Label { Text = $"{rep.Title} · {rep.UnitName}", FontSize = 15, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        info.Add(Ui.Small(rep.Period));
        foreach (var s in rep.Summary) info.Add(Ui.Small(s));
        Add(Ui.Card(info));

        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        foreach (var c in rep.Columns) grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(c.Width, GridUnitType.Star)));
        int r = 0;
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < rep.Columns.Count; i++) grid.Add(CellLabel(rep.Columns[i].Header, rep.Columns[i].Kind, true), i, r);
        r++;

        var rows = rep.Rows.Take(PreviewRows).ToList();
        if (rep.Total != null) rows.Add(rep.Total);
        foreach (var row in rows)
        {
            bool total = ReferenceEquals(row, rep.Total);
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int i = 0; i < rep.Columns.Count && i < row.Length; i++)
                grid.Add(CellLabel(Report.Format(row[i], rep.Columns[i].Kind), rep.Columns[i].Kind, total), i, r);
            r++;
        }
        Add(Ui.Card(grid));
        if (rep.Rows.Count == 0) Add(Ui.Small("Nothing to show for these options."));
        else if (rep.Rows.Count > PreviewRows) Add(Ui.Small($"Showing the first {PreviewRows} of {rep.Rows.Count} rows. The PDF and Excel files have all rows."));
        else Add(Ui.Small($"{rep.Rows.Count} rows."));
    }

    private static Label CellLabel(string text, ColKind kind, bool strong) => new()
    {
        Text = text,
        FontSize = 12,
        FontFamily = strong ? Ui.FontStrong : Ui.Font,
        TextColor = Ui.Ink,
        LineBreakMode = LineBreakMode.WordWrap,
        HorizontalTextAlignment = kind is ColKind.Money or ColKind.Number ? TextAlignment.End : TextAlignment.Start
    };

    private View DateBox(DateTime value, Action<DateTime> set)
    {
        var d = new DatePicker { Format = "dd MMM yyyy", TextColor = Ui.Ink, FontSize = 14, BackgroundColor = Colors.Transparent };
        d.Date = value;
        d.DateSelected += (_, e) =>
        {
            object? chosen = e.NewDate; // works whether the platform's date is nullable or not
            if (chosen is DateTime dt) set(dt.Date);
        };
        return d;
    }

    private static View Choice(IList<string> items, string current, Action<string> set)
    {
        var p = Ui.Picker("Choose");
        foreach (var i in items) p.Items.Add(i);
        p.SelectedItem = items.Contains(current) ? current : items.FirstOrDefault();
        p.SelectedIndexChanged += (_, _) => { if (p.SelectedItem is string v) set(v); };
        return p;
    }
}
