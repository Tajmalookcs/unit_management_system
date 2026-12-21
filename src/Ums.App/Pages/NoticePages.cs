using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>Show cause notices and reminders of a unit (or of one taxpayer): search, filters, overdue.</summary>
public class NoticesPage : BasePage
{
    private readonly Guid _unitId;
    private readonly Guid? _taxpayerId;
    private string _search = "";
    private string _filter = DakService.NoticeFilters.All;

    public NoticesPage(Guid unitId, Guid? taxpayerId) : base("Show cause notices")
    {
        _unitId = unitId;
        _taxpayerId = taxpayerId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Show cause notices";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Show cause notices"));
            Add(Ui.Small("This unit is not available to you."));
            return;
        }
        var taxpayer = _taxpayerId is Guid tid ? RecordService.FindTaxpayer(tid) : null;
        Add(Ui.H1(taxpayer != null ? $"Notices · {taxpayer.Name}" : $"Show cause notices · {unit.Name}"));
        Add(Ui.Small("Notices and reminders are entered in DAK despatch (Type: Show cause notice / Reminder). Overdue = Open and the compliance date has passed."));

        var all = DakService.Notices(_unitId, taxpayerId: _taxpayerId);
        Add(Ui.Tiles(
            Ui.Stat("Notices", all.Count(r => r.IsNotice).ToString()),
            Ui.Stat("Reminders", all.Count(r => !r.IsNotice).ToString()),
            Ui.Stat("Open", all.Count(r => r.IsNotice && r.Status == NoticeStatuses.Open).ToString()),
            Ui.Stat("Overdue", all.Count(r => r.Overdue).ToString())));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Show cause notice", async (_, _) =>
        {
            var page = DakForms.Despatch(_unitId, null, null, DespatchKinds.Notice);
            await Go(page);
        }));
        Add(buttons);

        var search = Ui.Input("Search by notice no., taxpayer, CNIC, NTN, STRN, section or tax period");
        search.Text = _search;
        search.Completed += (_, _) => { _search = search.Text ?? ""; Redraw(); };
        var filter = Ui.Picker("Show");
        foreach (var x in DakService.NoticeFilters.List) filter.Items.Add(x);
        filter.SelectedItem = _filter;
        filter.SelectedIndexChanged += (_, _) =>
        {
            if (filter.SelectedItem is string chosen && chosen != _filter) { _filter = chosen; Redraw(); }
        };
        var bar = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(200)) },
            ColumnSpacing = 10
        };
        bar.Add(Ui.SearchBox(search), 0, 0);
        bar.Add(Ui.Well(filter), 1, 0);
        Add(bar);

        var rows = DakService.Notices(_unitId, _search, _filter, _taxpayerId);
        Add(Ui.Small(rows.Count == 0 ? "No notices match." : $"{rows.Count} found"));
        foreach (var r in rows)
        {
            var id = r.Despatch.Id;
            Add(Ui.Row(NoticeRowData(r), () => Go(new NoticePage(id))));
        }
    }

    public static RowData NoticeRowData(DakService.NoticeRow r)
    {
        var d = r.Despatch;
        var title = (r.IsNotice ? "SCN " : "Reminder ") + $"{d.DespatchNo} - {d.SentOn:dd-MMM-yy}, {d.To}";
        var sub = new List<string>();
        if (r.Business != null) sub.Add("STRN " + r.Business.Strn);
        var where = DakService.SectionText(d.Section, d.Law, of: false);
        if (where.Length > 0) sub.Add(where);
        if (d.TaxPeriod.Length > 0) sub.Add(d.TaxPeriod);
        var reply = r.IsNotice ? r.LastComplianceDate : d.ComplianceDate;
        if (reply is DateTime c) sub.Add($"reply by {c:dd-MMM-yy}");
        if (r.IsNotice && r.Reminders.Count > 0) sub.Add($"{r.Reminders.Count} reminder(s)");
        if (!r.IsNotice && r.Notice != null) sub.Add($"of SCN {r.Notice.DespatchNo} ({r.Notice.SentOn:dd-MMM-yy})");
        var badge = r.Overdue ? "Overdue" : (r.IsNotice ? r.Status : "Reminder");
        return new RowData(title, string.Join(" · ", sub), d.Amount > 0 ? TaxService.Money(d.Amount) : "", badge, r.Overdue);
    }
}

/// <summary>One show cause notice (or reminder): details, status, reminders, and "+ Reminder".</summary>
public class NoticePage : BasePage
{
    private readonly Guid _id;

    public NoticePage(Guid id) : base("Show cause notice")
    {
        _id = id;
    }

    protected override void Build()
    {
        var r = DakService.FindNotice(_id);
        if (r == null)
        {
            Add(Ui.H1("Show cause notice"));
            Add(Ui.Small("This notice was deleted or is now an ordinary letter."));
            return;
        }
        var d = r.Despatch;
        var unit = OfficeService.FindUnit(d.UnitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Show cause notice"));
            Add(Ui.Small("This notice is not available to you."));
            return;
        }

        Add(Ui.H1((r.IsNotice ? "Show cause notice no. " : "Reminder no. ") + d.DespatchNo));
        var details = new VerticalStackLayout { Spacing = 4 };
        details.Add(new Label { Text = r.TaxpayerName, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        if (r.Taxpayer != null && r.Taxpayer.Numbers.Length > 0) details.Add(Ui.Small(r.Taxpayer.Numbers));
        if (r.Business != null) details.Add(Ui.Small($"Business: {r.Business.Label}"));
        details.Add(Ui.Small(d.Subject));
        details.Add(Ui.Small($"Sent {d.SentOn:d MMM yyyy} by {d.Mode} to {d.To}"));
        if (d.Section.Length > 0 || d.Law.Length > 0) details.Add(Ui.Small($"Section: {DakService.SectionText(d.Section, d.Law)}"));
        if (d.TaxPeriod.Length > 0) details.Add(Ui.Small($"Tax period: {d.TaxPeriod}"));
        if (d.ComplianceDate is DateTime c) details.Add(Ui.Small($"Compliance date: {c:d MMM yyyy}"));
        if (d.Amount > 0) details.Add(Ui.Small($"Amount involved: {TaxService.Money(d.Amount)}"));
        if (!r.IsNotice && r.Notice != null) details.Add(Ui.Small($"Reminder of notice no. {r.Notice.DespatchNo} dated {r.Notice.SentOn:d MMM yyyy}"));
        if (d.Remarks.Length > 0) details.Add(Ui.Small($"Remarks: {d.Remarks}"));
        details.Add(Ui.Small(d.FileId != null ? $"In file: {PaperService.FileLabel(d.FileId)}" : "Not in a file yet (pending to file)"));
        details.Add(Ui.Small($"Entered by {d.CreatedBy} on {d.CreatedAt.ToLocalTime():d MMM yyyy}"));
        Add(Ui.Card(details));

        if (r.IsNotice)
        {
            var text = r.Overdue ? $"Overdue: reply was due by {r.LastComplianceDate:d MMM yyyy}" : $"Status: {r.Status}";
            Add(Ui.Card(new Label { Text = text, FontSize = 14, FontFamily = Ui.FontStrong, TextColor = r.Overdue ? Ui.WarnInk : Ui.Good },
                r.Overdue ? Ui.WarnBg : null, new Thickness(16, 10)));
        }

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        if (r.IsNotice)
        {
            buttons.Add(Ui.Pill("+ Reminder", async (_, _) => await Go(DakForms.Despatch(d.UnitId, null, null, DespatchKinds.Reminder, d))));
            if (Auth.CanEdit(d))
                buttons.Add(Ui.Pill("Change status", async (_, _) =>
                {
                    var pick = await DisplayActionSheet("Notice status", "Cancel", null, NoticeStatuses.All);
                    if (pick == null || pick == "Cancel" || pick == r.Status) return;
                    try { DakService.SetNoticeStatus(d.Id, pick); Redraw(); }
                    catch (Exception ex) { await Info(ex.Message); }
                }, primary: false));
        }
        else if (r.Notice != null)
        {
            var noticeId = r.Notice.Id;
            buttons.Add(Ui.Pill("Open notice", async (_, _) => await Go(new NoticePage(noticeId)), primary: false));
        }
        buttons.Add(Ui.Pill(Auth.CanEdit(d) ? "Edit" : "View details", async (_, _) => await Go(DakForms.Despatch(d.UnitId, d, null)), primary: false));
        if (d.ScanFile.Length > 0)
            buttons.Add(Ui.Pill("Open scanned copy", async (_, _) =>
            {
                try { await DakService.OpenScan(d.ScanFile); }
                catch (Exception ex) { await Info(ex.Message); }
            }, primary: false));
        if (r.Taxpayer is Taxpayer tp)
            buttons.Add(Ui.Pill("Taxpayer", async (_, _) => await Go(new TaxpayerPage(d.UnitId, tp.Id)), primary: false));
        buttons.Add(Ui.Pill(d.FileId == null ? "Put in file" : "Move to another file", async (_, _) =>
            await PaperMoves.MoveOne(this, d.UnitId, PaperTypes.Despatch, d.Id, d.DespatchNo, d.TaxpayerId, Redraw), primary: false));
        Add(buttons);
        foreach (var line in PaperService.History(d.Id)) Add(Ui.Small("File history: " + line));

        if (r.IsNotice)
        {
            Add(Ui.H2($"Reminders ({r.Reminders.Count})"));
            if (r.Reminders.Count == 0) Add(Ui.Small("No reminder issued yet."));
            foreach (var x in r.Reminders)
            {
                var rid = x.Id;
                var sub = x.Mode + (x.ComplianceDate is DateTime rc ? $" · reply by {rc:dd-MMM-yy}" : "");
                Add(Ui.Row(new RowData($"Reminder {x.DespatchNo} - {x.SentOn:dd-MMM-yy}", sub, ""), () => Go(new NoticePage(rid))));
            }
        }
    }
}
