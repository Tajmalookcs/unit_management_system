using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>The DAK app of one unit: receipt and despatch registers with search and filters.</summary>
public class DakPage : BasePage
{
    private const string ReceiptsView = "Receipt register";
    private const string DespatchesView = "Despatch register";

    private readonly Guid _unitId;
    private string _view = ReceiptsView;
    private string _search = "";
    private string _receiptFilter = DakService.ReceiptFilters.All;
    private string _despatchFilter = DakService.DespatchFilters.All;

    public DakPage(Guid unitId) : base(UnitApps.Dak)
    {
        _unitId = unitId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › DAK";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit) || !UnitApps.Of(unit).Contains(UnitApps.Dak))
        {
            Add(Ui.H1("DAK"));
            Add(Ui.Small("This app is not available to you in this unit."));
            return;
        }

        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(AppShell.AppIcon(UnitApps.Dak), 26, Ui.AppBlue));
        head.Add(Ui.H1($"DAK · {unit.Name}"));
        Add(head);

        var c = DakService.Counts(_unitId);
        Add(Ui.Tiles(
            Ui.Stat("Received today", c.ReceivedToday.ToString()),
            Ui.Stat("Pending", c.Pending.ToString()),
            Ui.Stat("Sent today", c.SentToday.ToString()),
            Ui.Stat($"Received in {DateTime.Today.Year}", c.ReceivedThisYear.ToString())));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Receipt", async (_, _) => await Go(DakForms.Receipt(_unitId, null))));
        buttons.Add(Ui.Pill("+ Despatch", async (_, _) => await Go(DakForms.Despatch(_unitId, null, null))));
        buttons.Add(Ui.Pill("Despatch list", async (_, _) => await Go(new DespatchListPage(_unitId)), primary: false));
        Add(buttons);

        // Register, search and filter.
        var register = Ui.Picker("Register");
        register.Items.Add(ReceiptsView);
        register.Items.Add(DespatchesView);
        register.SelectedItem = _view;
        register.SelectedIndexChanged += (_, _) =>
        {
            if (register.SelectedItem is string chosen && chosen != _view) { _view = chosen; Redraw(); }
        };

        bool receipts = _view == ReceiptsView;
        var search = Ui.Input(receipts ? "Search by diary no., subject, from, letter no., marked to or taxpayer" : "Search by despatch no., subject, to, mode or taxpayer");
        search.Text = _search;
        search.Completed += (_, _) => { _search = search.Text ?? ""; Redraw(); };

        var filter = Ui.Picker("Show");
        foreach (var x in receipts ? DakService.ReceiptFilters.List : DakService.DespatchFilters.List) filter.Items.Add(x);
        filter.SelectedItem = receipts ? _receiptFilter : _despatchFilter;
        filter.SelectedIndexChanged += (_, _) =>
        {
            if (filter.SelectedItem is not string chosen) return;
            if (receipts && chosen != _receiptFilter) { _receiptFilter = chosen; Redraw(); }
            else if (!receipts && chosen != _despatchFilter) { _despatchFilter = chosen; Redraw(); }
        };

        var bar = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(new GridLength(200)), new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(180)) },
            ColumnSpacing = 10
        };
        bar.Add(Ui.Well(register), 0, 0);
        bar.Add(Ui.SearchBox(search), 1, 0);
        bar.Add(Ui.Well(filter), 2, 0);
        Add(bar);

        if (receipts) ReceiptRows();
        else DespatchRows();
    }

    private void ReceiptRows()
    {
        var rows = DakService.Receipts(_unitId, _search, _receiptFilter);
        if (rows.Count == 0) Add(Ui.Small(_search.Length > 0 || _receiptFilter != DakService.ReceiptFilters.All ? "No receipts match." : "No letters received yet. Tap + Receipt."));
        else Add(Ui.Small($"{rows.Count} receipts"));
        foreach (var r in rows)
        {
            var id = r.Id;
            var sub = new List<string> { r.Subject };
            if (r.MarkedTo.Length > 0) sub.Add($"Marked to {r.MarkedTo}");
            if (r.ScanFile.Length > 0) sub.Add("Scan attached");
            Add(Ui.Row(new RowData(DakService.Line(r.DiaryNo, r.ReceivedOn, r.From), string.Join(" · ", sub), "", r.Status, r.Status == DakStatus.Pending),
                () => Go(new ReceiptPage(id))));
        }
    }

    private void DespatchRows()
    {
        var rows = DakService.Despatches(_unitId, _search, _despatchFilter);
        if (rows.Count == 0) Add(Ui.Small(_search.Length > 0 || _despatchFilter != DakService.DespatchFilters.All ? "No despatches match." : "No letters sent yet. Tap + Despatch."));
        else Add(Ui.Small($"{rows.Count} despatches"));
        var receiptNos = DakService.Receipts(_unitId).ToDictionary(r => r.Id, r => r.DiaryNo);
        foreach (var d in rows)
        {
            var row = d;
            var sub = new List<string> { d.Subject };
            if (d.ReceiptId is Guid rid && receiptNos.TryGetValue(rid, out var dn)) sub.Add($"Reply to {dn}");
            if (d.ScanFile.Length > 0) sub.Add("Scan attached");
            Add(Ui.Row(new RowData(DakService.Line(d.DespatchNo, d.SentOn, d.To), string.Join(" · ", sub), "", d.Mode),
                () => Go(DakForms.Despatch(_unitId, row, null))));
        }
    }
}

/// <summary>One received letter: details, scanned copy, and the replies sent for it.</summary>
public class ReceiptPage : BasePage
{
    private readonly Guid _receiptId;

    public ReceiptPage(Guid receiptId) : base("Receipt")
    {
        _receiptId = receiptId;
    }

    protected override void Build()
    {
        var r = DakService.FindReceipt(_receiptId);
        if (r == null)
        {
            Add(Ui.H1("Receipt"));
            Add(Ui.Small("This receipt was deleted."));
            return;
        }
        var unit = OfficeService.FindUnit(r.UnitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Receipt"));
            Add(Ui.Small("This receipt is not available to you."));
            return;
        }

        Add(Ui.H1($"Diary no. {r.DiaryNo}"));

        var details = new VerticalStackLayout { Spacing = 4 };
        details.Add(new Label { Text = r.Subject, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        details.Add(Ui.Small($"Received {r.ReceivedOn:d MMM yyyy} from {r.From}"));
        var letter = r.LetterNo.Length > 0 ? $"Letter no. {r.LetterNo}" : "Letter no. —";
        if (r.LetterDate is DateTime ld) letter += $" dated {ld:d MMM yyyy}";
        details.Add(Ui.Small(letter));
        if (r.TaxpayerId is Guid tid && RecordService.FindTaxpayer(tid) is Taxpayer tp)
            details.Add(Ui.Small($"Taxpayer: {tp.Name}" + (tp.Numbers.Length > 0 ? $" · {tp.Numbers}" : "")));
        details.Add(Ui.Small($"Marked to: {(r.MarkedTo.Length > 0 ? r.MarkedTo : "—")}"));
        if (r.Remarks.Length > 0) details.Add(Ui.Small($"Remarks: {r.Remarks}"));
        details.Add(Ui.Small($"Entered by {r.CreatedBy} on {r.CreatedAt.ToLocalTime():d MMM yyyy}"));
        Add(Ui.Card(details));

        bool pending = r.Status == DakStatus.Pending;
        Add(Ui.Card(new Label { Text = pending ? "Pending" : "Disposed", FontSize = 14, FontFamily = Ui.FontStrong, TextColor = pending ? Ui.WarnInk : Ui.Good },
            pending ? Ui.WarnBg : null, new Thickness(16, 10)));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Reply (despatch)", async (_, _) => await Go(DakForms.Despatch(r.UnitId, null, r))));
        if (r.ScanFile.Length > 0)
            buttons.Add(Ui.Pill("Open scanned copy", async (_, _) =>
            {
                try { await DakService.OpenScan(r.ScanFile); }
                catch (Exception ex) { await Info(ex.Message); }
            }, primary: false));
        buttons.Add(Ui.Pill(Auth.CanEdit(r) ? "Edit receipt" : "View details", async (_, _) => await Go(DakForms.Receipt(r.UnitId, r)), primary: false));
        Add(buttons);

        Add(Ui.H2("Replies sent"));
        var replies = DakService.Replies(_receiptId);
        if (replies.Count == 0) Add(Ui.Small("No reply sent for this letter yet."));
        foreach (var d in replies)
        {
            var row = d;
            Add(Ui.Row(new RowData(DakService.Line(d.DespatchNo, d.SentOn, d.To), d.Subject, "", d.Mode),
                () => Go(DakForms.Despatch(r.UnitId, row, null))));
        }
    }
}

/// <summary>Add / edit forms for receipts and despatches.</summary>
public static class DakForms
{
    private const string NoTaxpayer = "— None —";
    private const string TypeBelow = "— Not listed (type below) —";
    private const string NotAReply = "— Not a reply —";

    private static (List<string> Items, List<Taxpayer> List, int Selected) TaxpayerChoice(Guid unitId, Guid? current)
    {
        var list = RecordService.Taxpayers(unitId);
        var items = new List<string> { NoTaxpayer };
        items.AddRange(list.Select(t => t.Numbers.Length > 0 ? $"{t.Name} · {t.Numbers}" : t.Name));
        int selected = current is Guid id ? list.FindIndex(t => t.Id == id) + 1 : 0;
        return (items, list, Math.Max(0, selected));
    }

    private static Guid? ChosenTaxpayer(FormPage f, List<Taxpayer> list)
    {
        var i = f.Index("taxpayer");
        return i > 0 && i - 1 < list.Count ? list[i - 1].Id : null;
    }

    public static Page Receipt(Guid unitId, DakReceipt? r)
    {
        bool canEdit = r == null || Auth.CanEdit(r);
        var (tpItems, tpList, tpSelected) = TaxpayerChoice(unitId, r?.TaxpayerId);
        var staff = OfficeService.UnitStaff(unitId).Where(u => u.IsActive).Select(u => u.DisplayName).Distinct().ToList();
        var markItems = new List<string> { TypeBelow };
        markItems.AddRange(staff);
        int markSelected = r != null ? Math.Max(0, markItems.IndexOf(r.MarkedTo)) : 0;
        string? markTyped = r != null && markSelected == 0 ? r.MarkedTo : null;
        Guid savedId = Guid.Empty;

        return new FormPage(r == null ? "Add receipt" : $"Receipt {r.DiaryNo}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this receipt.");
            f.Text("no", "Diary no.", "Number only, e.g. 332", value: r?.DiaryNo ?? DakService.NextReceiptNo(unitId, DateTime.Today));
            if (r == null) f.Note("Filled in with the next number for this year. Numbers start again from 1 every 1 January.");
            f.Date("received", "Date received", r?.ReceivedOn);
            f.Text("from", "From", "Office or person the letter came from", value: r?.From);
            f.Text("letterno", "Letter no.", "Optional", value: r?.LetterNo);
            f.Switch("hasdate", "Letter has a date", r == null || r.LetterDate != null);
            f.Date("letterdate", "Letter date", r?.LetterDate);
            f.Text("subject", "Subject", "What the letter is about", value: r?.Subject);
            f.Choice("taxpayer", "Taxpayer (optional)", tpItems, tpSelected);
            f.Choice("marked", "Marked to", markItems, markSelected);
            f.Text("markedtyped", "Marked to (if not in the list)", "Name / designation / section", value: markTyped);
            f.Choice("status", "Status", DakStatus.All, r?.Status ?? DakStatus.Pending);
            f.Text("remarks", "Remarks", "Optional, e.g. how it was disposed of", value: r?.Remarks);
            f.Attach("scan", "Scanned copy (PDF or picture)", r?.ScanFile);
            if (r != null) f.Note($"Entered by {r.CreatedBy} on {r.CreatedAt.ToLocalTime():d MMM yyyy}.");
        }, r == null ? "Save receipt" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            var marked = f.Get("markedtyped");
            if (marked.Length == 0 && f.Index("marked") > 0) marked = f.Get("marked");
            var received = f.GetDate("received");
            if (r == null && received.Year != DateTime.Today.Year && f.Get("no") == DakService.NextReceiptNo(unitId, DateTime.Today))
                return $"The date is in {received.Year}. Please check the diary no. for that year: {DakService.NextReceiptNo(unitId, received)}.";
            savedId = DakService.SaveReceipt(unitId, r?.Id, new DakService.ReceiptInput(
                f.Get("no"), received, f.Get("from"), f.Get("letterno"),
                f.Get("hasdate") == "Yes" ? f.GetDate("letterdate") : null,
                f.Get("subject"), ChosenTaxpayer(f, tpList), marked, f.Get("status"), f.Get("remarks"), f.GetFile("scan")));
            return null;
        }, r == null || !canEdit ? null : () => DakService.DeleteReceipt(r.Id))
        {
            FocusKey = r == null ? "from" : null,
            EnterSaves = true,
            AfterSave = r == null ? f => DakSavedPage.Show(f, unitId, true, savedId) : null
        };
    }

    /// <param name="replyTo">When opened from a receipt: the letter this despatch answers.</param>
    public static Page Despatch(Guid unitId, DakDespatch? d, DakReceipt? replyTo)
    {
        bool canEdit = d == null || Auth.CanEdit(d);
        var (tpItems, tpList, tpSelected) = TaxpayerChoice(unitId, d?.TaxpayerId ?? replyTo?.TaxpayerId);

        // Receipts it can answer: pending ones, plus the one it already answers.
        var linkedId = d?.ReceiptId ?? replyTo?.Id;
        var receipts = DakService.Receipts(unitId).Where(x => x.Status == DakStatus.Pending || x.Id == linkedId).ToList();
        var replyItems = new List<string> { NotAReply };
        replyItems.AddRange(receipts.Select(x => $"{x.DiaryNo} · {x.Subject}"));
        int replySelected = linkedId is Guid lid ? Math.Max(0, receipts.FindIndex(x => x.Id == lid) + 1) : 0;

        (string Text, Func<Task> Run)? openScan = null;
        if (d != null && d.ScanFile.Length > 0) openScan = ("Open scanned copy", () => DakService.OpenScan(d.ScanFile));
        Guid savedId = Guid.Empty;

        return new FormPage(d == null ? (replyTo == null ? "Add despatch" : $"Reply to {replyTo.DiaryNo}") : $"Despatch {d.DespatchNo}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this despatch.");
            f.Text("no", "Despatch no.", "Number only, e.g. 332", value: d?.DespatchNo ?? DakService.NextDespatchNo(unitId, DateTime.Today));
            if (d == null) f.Note("Filled in with the next number for this year. Numbers start again from 1 every 1 January.");
            f.Date("sent", "Date sent", d?.SentOn);
            f.Text("to", "To", "Office or person the letter is sent to", value: d?.To ?? replyTo?.From);
            f.Text("subject", "Subject", "What the letter is about", value: d?.Subject ?? (replyTo != null ? $"Reply: {replyTo.Subject}" : null));
            f.Choice("mode", "Mode", DakModes.All, d?.Mode ?? DakModes.Courier);
            f.Choice("taxpayer", "Taxpayer (optional)", tpItems, tpSelected);
            f.Choice("reply", "Reply to receipt (optional)", replyItems, replySelected);
            f.Switch("dispose", "Mark that receipt as Disposed", d == null);
            f.Text("remarks", "Remarks", "Optional", value: d?.Remarks);
            f.Attach("scan", "Scanned copy (PDF or picture)", d?.ScanFile);
            if (d != null)
            {
                if (d.ScanFile.Length > 0) f.Note("Use \"Open scanned copy\" below the Save button to see the attached copy.");
                f.Note($"Entered by {d.CreatedBy} on {d.CreatedAt.ToLocalTime():d MMM yyyy}.");
            }
        }, d == null ? "Save despatch" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            var sent = f.GetDate("sent");
            if (d == null && sent.Year != DateTime.Today.Year && f.Get("no") == DakService.NextDespatchNo(unitId, DateTime.Today))
                return $"The date is in {sent.Year}. Please check the despatch no. for that year: {DakService.NextDespatchNo(unitId, sent)}.";
            var ri = f.Index("reply");
            Guid? receiptId = ri > 0 && ri - 1 < receipts.Count ? receipts[ri - 1].Id : null;
            savedId = DakService.SaveDespatch(unitId, d?.Id, new DakService.DespatchInput(
                f.Get("no"), sent, f.Get("to"), f.Get("subject"), f.Get("mode"),
                ChosenTaxpayer(f, tpList), receiptId, f.Get("dispose") == "Yes", f.Get("remarks"), f.GetFile("scan")));
            return null;
        }, d == null || !canEdit ? null : () => DakService.DeleteDespatch(d.Id), openScan)
        {
            FocusKey = d == null ? "to" : null,
            EnterSaves = true,
            AfterSave = d == null ? f => DakSavedPage.Show(f, unitId, false, savedId) : null
        };
    }
}

/// <summary>Shown after a new receipt or despatch is saved: its number in large type, then New / Close.</summary>
public class DakSavedPage : BasePage
{
    private readonly Guid _unitId;
    private readonly bool _receipt;
    private readonly Guid _id;

    public DakSavedPage(Guid unitId, bool receipt, Guid id) : base(receipt ? "Receipt saved" : "Despatch saved")
    {
        _unitId = unitId;
        _receipt = receipt;
        _id = id;
    }

    /// <summary>Replaces the form with this page, so Close goes back to where the form was opened from.</summary>
    public static async Task Show(Page form, Guid unitId, bool receipt, Guid id)
    {
        var page = new DakSavedPage(unitId, receipt, id);
        form.Navigation.InsertPageBefore(page, form);
        await form.Navigation.PopAsync();
    }

    protected override void Build()
    {
        string number, line, subject;
        if (_receipt)
        {
            var r = DakService.FindReceipt(_id);
            if (r == null) { Add(Ui.H1(Title)); Add(Ui.Small("This receipt was deleted.")); return; }
            (number, line, subject) = (r.DiaryNo, DakService.Line(r.DiaryNo, r.ReceivedOn, r.From), r.Subject);
        }
        else
        {
            var d = DakService.FindDespatch(_id);
            if (d == null) { Add(Ui.H1(Title)); Add(Ui.Small("This despatch was deleted.")); return; }
            (number, line, subject) = (d.DespatchNo, DakService.Line(d.DespatchNo, d.SentOn, d.To), d.Subject);
        }

        Add(Ui.H1(Title));
        var box = new VerticalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center };
        box.Add(new Label { Text = _receipt ? "Diary no." : "Despatch no.", FontSize = 14, TextColor = Ui.Muted, HorizontalOptions = LayoutOptions.Center });
        box.Add(new Label { Text = number, FontSize = 72, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, HorizontalOptions = LayoutOptions.Center });
        box.Add(new Label { Text = line, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, HorizontalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center });
        box.Add(new Label { Text = subject, FontSize = 14, TextColor = Ui.Muted, HorizontalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center });
        Add(Ui.Card(box, null, new Thickness(16, 20)));

        Add(Ui.Primary(_receipt ? "New receipt" : "New despatch", async (_, _) =>
        {
            Page form = _receipt ? DakForms.Receipt(_unitId, null) : DakForms.Despatch(_unitId, null, null);
            Navigation.InsertPageBefore(form, this);
            await Navigation.PopAsync();
        }));
        Add(Ui.Secondary("Close", async (_, _) => await Navigation.PopAsync()));
    }
}

/// <summary>Despatch list for the courier / dak despatcher: tick the letters of a day, save as Excel or PDF.</summary>
public class DespatchListPage : BasePage
{
    private readonly Guid _unitId;
    private DateTime _date = DateTime.Today;
    private bool _courierOnly;
    private readonly HashSet<Guid> _unticked = new();

    public DespatchListPage(Guid unitId) : base("Despatch list")
    {
        _unitId = unitId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › DAK › Despatch list";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Despatch list"));
            Add(Ui.Small("This unit is not available to you."));
            return;
        }
        Add(Ui.H1("Despatch list"));
        Add(Ui.Small("Tick the letters to give to the courier / dak despatcher, then save the list as Excel or PDF."));

        var date = new DatePicker { Format = "dd MMM yyyy", TextColor = Ui.Ink, FontSize = 14, BackgroundColor = Colors.Transparent, Date = _date };
        date.DateSelected += (_, e) =>
        {
            object? picked = e.NewDate; // works whether the platform's date is nullable or not
            if (picked is DateTime d && d.Date != _date) { _date = d.Date; _unticked.Clear(); Redraw(); }
        };
        var which = Ui.Picker("Show");
        which.Items.Add("All modes");
        which.Items.Add("Courier only");
        which.SelectedIndex = _courierOnly ? 1 : 0;
        which.SelectedIndexChanged += (_, _) =>
        {
            var courier = which.SelectedIndex == 1;
            if (courier != _courierOnly) { _courierOnly = courier; Redraw(); }
        };
        Add(Ui.TwoCol(Ui.Field("Date sent", date), Ui.Field("Letters", which)));

        var rows = DakService.DespatchesOn(_unitId, _date);
        if (_courierOnly) rows = rows.Where(d => d.Mode == DakModes.Courier).ToList();
        if (rows.Count == 0)
        {
            Add(Ui.Small($"No letters sent on {_date:d MMM yyyy}{(_courierOnly ? " by courier" : "")}."));
            return;
        }

        var count = Ui.Small("");
        void ShowCount() => count.Text = $"{rows.Count(d => !_unticked.Contains(d.Id))} of {rows.Count} letters ticked";
        ShowCount();
        Add(count);

        var list = new VerticalStackLayout { Spacing = 2 };
        foreach (var d in rows)
        {
            var id = d.Id;
            var box = new CheckBox { Color = Ui.Brand, IsChecked = !_unticked.Contains(id), VerticalOptions = LayoutOptions.Center };
            box.CheckedChanged += (_, e) =>
            {
                if (e.Value) _unticked.Remove(id); else _unticked.Add(id);
                ShowCount();
            };
            var text = new Label
            {
                Text = $"{d.DespatchNo} - {d.To}   ({d.Mode} · {d.Subject})",
                FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => box.IsChecked = !box.IsChecked;
            text.GestureRecognizers.Add(tap);
            var row = new HorizontalStackLayout { Spacing = 6 };
            row.Add(box);
            row.Add(text);
            list.Add(row);
        }
        Add(Ui.Card(list));

        async Task Save(string kind)
        {
            var chosen = rows.Where(d => !_unticked.Contains(d.Id)).ToList();
            if (chosen.Count == 0) { await Info("Please tick at least one letter."); return; }
            var lines = chosen.Select((d, i) => new ReportExport.DespatchLine(i + 1, d.DespatchNo, d.To)).ToList();
            try
            {
                var path = ReportService.SaveDespatchList(unit, _date, lines, kind);
                await ReportService.Open(path);
            }
            catch (Exception ex) { await Info($"Could not save the list: {ex.Message}"); }
        }

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("Save Excel", async (_, _) => await Save("xlsx")));
        buttons.Add(Ui.Pill("Save PDF", async (_, _) => await Save("pdf"), primary: false));
        Add(buttons);
        Add(Ui.Small($"Saved in {ReportService.ReportFolder}"));
    }
}
