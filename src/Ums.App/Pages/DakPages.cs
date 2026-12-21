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
        buttons.Add(Ui.Pill("+ Show cause notice", async (_, _) => await Go(DakForms.Despatch(_unitId, null, null, DespatchKinds.Notice))));
        buttons.Add(Ui.Pill("Despatch list", async (_, _) => await Go(new DespatchListPage(_unitId)), primary: false));
        var overdue = DakService.OverdueCount(_unitId);
        buttons.Add(Ui.Pill(overdue > 0 ? $"Notices ({overdue} overdue)" : "Notices", async (_, _) => await Go(new NoticesPage(_unitId, null)), primary: false));
        var unfiled = PaperService.PendingCount(_unitId);
        buttons.Add(Ui.Pill($"Pending to file ({unfiled:N0})", async (_, _) => await Go(PapersPage.Pending(_unitId)), primary: false));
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
            var sub = new List<string>();
            bool notice = DespatchKinds.IsNotice(d.Kind);
            if (notice) sub.Add(d.Kind == DespatchKinds.Notice ? "Show cause notice" : "Reminder");
            sub.Add(d.Subject);
            if (d.ReceiptId is Guid rid && receiptNos.TryGetValue(rid, out var dn)) sub.Add($"Reply to {dn}");
            if (d.ScanFile.Length > 0) sub.Add("Scan attached");
            Add(Ui.Row(new RowData(DakService.Line(d.DespatchNo, d.SentOn, d.To), string.Join(" · ", sub), "", d.Mode),
                () => Go(notice ? new NoticePage(row.Id) : DakForms.Despatch(_unitId, row, null))));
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
        details.Add(Ui.Small(r.FileId != null ? $"In file: {PaperService.FileLabel(r.FileId)}" : "Not in a file yet (pending to file)"));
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
        buttons.Add(Ui.Pill(r.FileId == null ? "Put in file" : "Move to another file", async (_, _) =>
            await PaperMoves.MoveOne(this, r.UnitId, PaperTypes.Receipt, r.Id, r.DiaryNo, r.TaxpayerId, Redraw), primary: false));
        Add(buttons);
        foreach (var line in PaperService.History(r.Id)) Add(Ui.Small("File history: " + line));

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
    private const string TypeBelow = "— Not listed (type below) —";
    private const string NotAReply = "— Not a reply —";

    /// <summary>"Jul-2023 to Jun-2024" from the two month boxes (one month alone if both are the same). Throws if a box can't be read.</summary>
    private static string? Period(string from, string to)
    {
        string One(string text, string name)
        {
            if (text.Trim().Length == 0) return "";
            if (!DateText.TryParseMonth(text, out var m))
                throw new InvalidOperationException($"{name} is not a month. Type it month/year, e.g. 07/2025.");
            return DateText.ShowMonth(m);
        }
        var f = One(from, "Period from");
        var t = One(to, "Period to");
        if (f.Length > 0 && t.Length > 0 && f != t) return $"{f} to {t}";
        return f.Length > 0 ? f : t;
    }

    /// <summary>The two month boxes' values from a stored period ("Jul-2023 to Jun-2024").</summary>
    private static (string From, string To) SplitPeriod(string? period)
    {
        var parts = (period ?? "").Split(" to ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => ("", ""),
            1 => (parts[0], parts[0]),
            _ => (parts[0], parts[1])
        };
    }

    public static Page Receipt(Guid unitId, DakReceipt? r)
    {
        bool canEdit = r == null || Auth.CanEdit(r);
        var taxpayer = new TaxpayerField(unitId, r?.TaxpayerId);
        var file = new FileField(unitId, r?.FileId, () => taxpayer.TaxpayerId);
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
            f.Date("received", "Date received", r?.ReceivedOn);
            f.SameLine("no", "received");
            f.Text("from", "From", "Office or person the letter came from", value: r?.From);
            f.Text("letterno", "Letter no.", "Optional", value: r?.LetterNo);
            f.Switch("hasdate", "Letter has a date", r == null || r.LetterDate != null);
            f.Date("letterdate", "Letter date", r?.LetterDate);
            f.Text("subject", "Subject", "What the letter is about", value: r?.Subject);
            taxpayer.AddTo(f, "Taxpayer (optional)");
            file.AddTo(f);
            f.Choice("marked", "Marked to", markItems, markSelected);
            f.Text("markedtyped", "Marked to (if not in the list)", "Name / designation / section", value: markTyped);
            f.Choice("status", "Status", DakStatus.All, r?.Status ?? DakStatus.Pending);
            f.Text("remarks", "Remarks", "Optional, e.g. how it was disposed of", value: r?.Remarks);
            f.Attach("scan", "Scanned copy (PDF or picture)", r?.ScanFile);
            if (r != null)
            {
                foreach (var line in PaperService.History(r.Id)) f.Note("File history: " + line);
                f.Note($"Entered by {r.CreatedBy} on {r.CreatedAt.ToLocalTime():d MMM yyyy}.");
            }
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
                f.Get("subject"), taxpayer.TaxpayerId, marked, f.Get("status"), f.Get("remarks"), f.GetFile("scan"))
                { FileId = file.FileId });
            return null;
        }, r == null || !canEdit ? null : () => DakService.DeleteReceipt(r.Id))
        {
            FocusKey = r == null ? "from" : null,
            EnterSaves = true,
            AfterSave = r == null ? f => DakSavedPage.Show(f, unitId, true, savedId) : null
        };
    }

    /// <param name="replyTo">When opened from a receipt: the letter this despatch answers.</param>
    /// <param name="kind">For a new despatch: Letter, Show cause notice or Reminder (default Letter).</param>
    /// <param name="remindOf">For a new reminder: the show cause notice it reminds.</param>
    /// <param name="date">For a new despatch: the date to show (e.g. the date of the notice saved just before).</param>
    /// <param name="presetNo">For a new despatch: the number to show instead of the next one ("" = empty, cursor in it).</param>
    /// <param name="sameNo">The number typed in a new form is saved already: shows the saved one (d) locked.</param>
    public static Page Despatch(Guid unitId, DakDespatch? d, DakReceipt? replyTo, string? kind = null, DakDespatch? remindOf = null, DateTime? date = null, DateTime? compliance = null,
        string? presetNo = null, SameNo? sameNo = null, Guid? fileId = null)
    {
        bool canEdit = d == null || Auth.CanEdit(d);
        var currentKind = d != null ? (d.Kind.Length > 0 ? d.Kind : DespatchKinds.Letter) : (kind ?? DespatchKinds.Letter);
        var taxpayer = new TaxpayerField(unitId, d?.TaxpayerId ?? remindOf?.TaxpayerId ?? replyTo?.TaxpayerId);
        // A new paper goes in the file given (the last notice's), else the reminded notice's or the answered letter's file.
        var file = new FileField(unitId, d != null ? d.FileId : fileId ?? remindOf?.FileId ?? replyTo?.FileId, () => taxpayer.TaxpayerId);

        // Receipts it can answer: pending ones, plus the one it already answers.
        var linkedId = d?.ReceiptId ?? replyTo?.Id;
        var receipts = DakService.Receipts(unitId).Where(x => x.Status == DakStatus.Pending || x.Id == linkedId).ToList();
        var replyItems = new List<string> { NotAReply };
        replyItems.AddRange(receipts.Select(x => $"{x.DiaryNo} · {x.Subject}"));
        int replySelected = linkedId is Guid lid ? Math.Max(0, receipts.FindIndex(x => x.Id == lid) + 1) : 0;

        // A reminder's notice: chosen among the taxpayer's notices (refilled when the taxpayer changes).
        var notices = new List<DakDespatch>();
        var noticeOf = d?.NoticeId ?? remindOf?.Id;
        List<string> NoticeItems()
        {
            notices = taxpayer.TaxpayerId is Guid t ? DakService.NoticesOf(unitId, t).Where(x => x.Id != d?.Id).ToList() : new List<DakDespatch>();
            var items = new List<string> { notices.Count == 0 ? "— This taxpayer has no show cause notice —" : "— Choose the notice —" };
            items.AddRange(notices.Select(x => $"No. {x.DespatchNo} dated {x.SentOn:dd-MMM-yy} · {x.Subject}"));
            return items;
        }

        (string Text, Func<Task> Run)? openScan = null;
        if (d != null && d.ScanFile.Length > 0) openScan = ("Open scanned copy", () => DakService.OpenScan(d.ScanFile));
        Guid savedId = Guid.Empty;

        string title = sameNo != null && d != null ? $"Despatch {d.DespatchNo} is already saved"
            : d != null ? $"Despatch {d.DespatchNo}"
            : replyTo != null ? $"Reply to {replyTo.DiaryNo}"
            : currentKind == DespatchKinds.Notice ? "Issue show cause notice"
            : currentKind == DespatchKinds.Reminder ? "Issue reminder" : "Add despatch";
        string[] noticeKeys = { "biz", "section", "law", "pfrom", "pto", "compliance", "amount" };
        string savedKind = currentKind;
        DateTime savedDate = DateTime.Today;
        string savedNo = "";
        DateTime savedCompliance = DateTime.Today;
        Guid? savedFile = null;

        return new FormPage(title, f =>
        {
            if (sameNo != null) f.AddView(SameNoNote(f, unitId, sameNo));
            else if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this despatch.");
            f.Text("no", "Despatch no. (= notice no.)", "e.g. 332 (or 332-A)",
                value: d?.DespatchNo ?? presetNo ?? DakService.NextDespatchNo(unitId, date ?? DateTime.Today));
            f.Date("sent", "Date sent", d?.SentOn ?? date);
            f.Choice("kind", "Type", DespatchKinds.All, currentKind);
            f.SameLine("no", "sent", "kind");
            if (d == null)
            {
                // Leaving the number box: if that number is saved already this year, show the saved one (locked) instead.
                var noBox = f.EntryFor("no")!;
                bool jumped = false;
                noBox.Unfocused += async (_, _) =>
                {
                    if (jumped || f.Navigation.NavigationStack.LastOrDefault() != f) return;
                    DateTime day;
                    try { day = f.GetDate("sent"); } catch (InvalidOperationException) { day = date ?? DateTime.Today; }
                    var saved = DakService.SameNumber(unitId, day.Year, noBox.Text ?? "");
                    if (saved.Count == 0) return;
                    jumped = true;
                    DateTime? comp = null;
                    try { comp = f.GetDate("compliance"); } catch (InvalidOperationException) { }
                    await Replace(f, Despatch(unitId, saved[0], null, sameNo: new SameNo(saved, f.Get("kind"), day, comp)));
                };
            }

            taxpayer.AddTo(f, "Taxpayer (needed for a notice or reminder)", businessKey: "biz", currentBusiness: d?.BusinessId);
            var items = NoticeItems();
            f.Choice("notice", "Reminder of notice", items, noticeOf is Guid nid ? Math.Max(0, notices.FindIndex(x => x.Id == nid) + 1) : 0);
            file.AddTo(f);
            taxpayer.Changed += t =>
            {
                f.SetChoices("notice", NoticeItems());
                // Back from the taxpayer search: carry on typing in Section.
                if (t != null && DespatchKinds.IsNotice(f.Get("kind")))
                    f.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400), () => f.EntryFor("section")?.Focus());
            };

            f.Text("to", "To", "Office or person the letter is sent to", value: d?.To ?? replyTo?.From);
            f.Text("subject", "Subject", "What the letter is about", value: d?.Subject ?? (replyTo != null ? $"Reply: {replyTo.Subject}" : null));
            f.Choice("reply", "Reply to receipt (optional)", replyItems, replySelected);
            f.Switch("dispose", "Mark that receipt as Disposed", d == null);

            f.Text("section", "Section", "e.g. 22 (empty = the notice's, for a reminder)", value: d?.Section);
            f.Choice("law", "Law", NoticeLaws.All, d != null && d.Law.Length > 0 ? d.Law : remindOf != null && remindOf.Law.Length > 0 ? remindOf.Law : NoticeLaws.SalesTax);
            var (from, to) = SplitPeriod(d?.TaxPeriod);
            f.Text("pfrom", "Period from", "e.g. 07/2025", value: from);
            f.Text("pto", "Period to", "e.g. 06/2026", value: to);
            // Month boxes: shown as Jul-2025 once left; From fills To with the June that ends that tax year.
            var pfrom = f.EntryFor("pfrom")!;
            var pto = f.EntryFor("pto")!;
            pfrom.Unfocused += (_, _) =>
            {
                if (!DateText.TryParseMonth(pfrom.Text, out var m)) return;
                pfrom.Text = DateText.ShowMonth(m);
                pto.Text = DateText.ShowMonth(new DateTime(m.Month >= 7 ? m.Year + 1 : m.Year, 6, 1));
            };
            pto.Unfocused += (_, _) =>
            {
                if (DateText.TryParseMonth(pto.Text, out var m)) pto.Text = DateText.ShowMonth(m);
            };
            f.SameLine("section", "law", "pfrom", "pto");
            f.Date("compliance", "Compliance date", d?.ComplianceDate ?? compliance ?? DateTime.Today.AddDays(15));
            f.Text("amount", "Amount involved (Rs)", "Optional, e.g. 250000", Keyboard.Numeric, d != null && d.Amount > 0 ? d.Amount.ToString("0.##") : null);

            f.Choice("status", "Notice status", NoticeStatuses.All, d != null && d.NoticeStatus.Length > 0 ? d.NoticeStatus : NoticeStatuses.Open);
            f.Choice("mode", "Mode", DakModes.All, d?.Mode ?? DakModes.Courier);
            f.SameLine("compliance", "amount", "status", "mode");
            f.Text("remarks", "Remarks", "Optional", value: d?.Remarks);
            f.Attach("scan", "Scanned copy", d?.ScanFile);
            f.SameLine("remarks", "scan");
            if (d != null && sameNo == null)
            {
                foreach (var line in PaperService.History(d.Id)) f.Note("File history: " + line);
                if (d.ScanFile.Length > 0) f.Note("Use \"Open scanned copy\" below the Save button to see the attached copy.");
                f.Note($"Entered by {d.CreatedBy} on {d.CreatedAt.ToLocalTime():d MMM yyyy}.");
            }

            f.ShowWhen("kind", DespatchKinds.IsNotice, noticeKeys);
            f.ShowWhen("kind", k => k == DespatchKinds.Reminder, "notice");
            f.ShowWhen("kind", k => k == DespatchKinds.Notice, "status");
            f.ShowWhen("kind", k => !DespatchKinds.IsNotice(k), "reply", "dispose", "to", "subject");
        }, d == null ? "Save despatch" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            var sent = f.GetDate("sent");
            if (d == null && sent.Year != DateTime.Today.Year && f.Get("no") == DakService.NextDespatchNo(unitId, DateTime.Today))
                return $"The date is in {sent.Year}. Please check the despatch no. for that year: {DakService.NextDespatchNo(unitId, sent)}.";
            var k = f.Get("kind");
            bool isNotice = DespatchKinds.IsNotice(k);
            var ri = f.Index("reply");
            Guid? receiptId = !isNotice && ri > 0 && ri - 1 < receipts.Count ? receipts[ri - 1].Id : (isNotice ? d?.ReceiptId : null);
            var ni = f.Index("notice");
            DakService.NoticeInput? notice = isNotice
                ? new DakService.NoticeInput(k, "", taxpayer.BusinessId, f.Get("section"), Period(f.Get("pfrom"), f.Get("pto")) ?? "",
                    f.GetDate("compliance"), f.Get("amount"), ni > 0 && ni - 1 < notices.Count ? notices[ni - 1].Id : null, f.Get("status")) { Law = f.Get("law") }
                : null;
            savedId = DakService.SaveDespatch(unitId, d?.Id, new DakService.DespatchInput(
                f.Get("no"), sent, f.Get("to"), f.Get("subject"), f.Get("mode"),
                taxpayer.TaxpayerId, receiptId, !isNotice && f.Get("dispose") == "Yes", f.Get("remarks"), f.GetFile("scan"))
                { Notice = notice, UseNextLetter = f.Confirmed, FileId = file.FileId });
            savedFile = file.FileId;
            (savedKind, savedDate, savedNo) = (k, sent, DakService.FindDespatch(savedId)?.DespatchNo ?? f.Get("no"));
            if (isNotice) savedCompliance = f.GetDate("compliance");
            return null;
        }, d == null || !canEdit ? null : () => DakService.DeleteDespatch(d.Id), openScan)
        {
            Locked = sameNo != null,
            FocusKey = d == null ? "no" : null,
            EnterSaves = true,
            AfterSave = d == null ? async f =>
            {
                if (!DespatchKinds.IsNotice(savedKind)) { await DakSavedPage.Show(f, unitId, false, savedId); return; }
                // Notice / reminder: stay on a fresh form (same type and date) for the next one.
                await f.DisplayAlert(f.Title, $"Saved as despatch no. {savedNo}.", "OK");
                var next = Despatch(unitId, null, null, savedKind, null, savedDate, savedCompliance, fileId: savedFile);
                f.Navigation.InsertPageBefore(next, f);
                await f.Navigation.PopAsync();
            } : null
        };
    }
    /// <summary>A number typed in a new despatch form that is saved already: the saved ones, and the new form's type and dates.</summary>
    public record SameNo(List<DakDespatch> Saved, string Kind, DateTime Date, DateTime? Compliance);

    /// <summary>Yellow note above a saved despatch shown locked: what is saved, then Edit / New as 304-A / Change number.</summary>
    private static View SameNoNote(FormPage f, Guid unitId, SameNo same)
    {
        var first = same.Saved[0];
        string Line(DakDespatch x) => $"No. {x.DespatchNo} · {DateText.Show(x.SentOn)} · To: {x.To} ({(x.Kind.Length > 0 ? x.Kind : DespatchKinds.Letter)})";
        var box = new VerticalStackLayout { Spacing = 6 };
        box.Add(new Label
        {
            Text = same.Saved.Count == 1
                ? $"Despatch no. {first.DespatchNo} is already saved in {same.Date.Year}. It is shown below; nothing can be changed here."
                : $"Despatch no. {first.DespatchNo.Split('-')[0]} is already saved {same.Saved.Count} times in {same.Date.Year}. No. {first.DespatchNo} is shown below; nothing can be changed here.",
            FontFamily = Ui.FontStrong, FontSize = 14, TextColor = Ui.WarnInk
        });
        foreach (var x in same.Saved) box.Add(new Label { Text = Line(x), FontSize = 13, TextColor = Ui.WarnInk });

        string next;
        try { next = DakService.NextDespatchLetter(unitId, same.Date.Year, first.DespatchNo); }
        catch (InvalidOperationException) { next = ""; }
        var buttons = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        void Button(string text, bool primary, Func<Page> make)
        {
            var b = Ui.Pill(text, async (_, _) => await Replace(f, make()), primary);
            b.Margin = new Thickness(0, 0, 8, 6);
            buttons.Add(b);
        }
        Button("Edit this one", true, () => Despatch(unitId, first, null));
        if (next.Length > 0)
            Button($"New as {next}", false, () => Despatch(unitId, null, null, same.Kind, null, same.Date, same.Compliance, presetNo: next));
        Button("Change number", false, () => Despatch(unitId, null, null, same.Kind, null, same.Date, same.Compliance, presetNo: ""));
        box.Add(buttons);
        return Ui.Card(box, Ui.WarnBg);
    }

    /// <summary>Puts <paramref name="next"/> in place of the form <paramref name="f"/> (Back still goes where it went before).</summary>
    private static async Task Replace(Page f, Page next)
    {
        f.Navigation.InsertPageBefore(next, f);
        await f.Navigation.PopAsync();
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
