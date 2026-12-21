using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>The Tax Liability app of one unit (or of one taxpayer): liabilities with totals, search and filters.</summary>
public class TaxLiabilityPage : BasePage
{
    private readonly Guid _unitId;
    private readonly Guid? _taxpayerId;
    private string _search = "";
    private string _show = TaxService.Filters.All;
    private string _year = TaxService.Filters.AnyYear;
    private string _type = TaxService.Filters.AnyType;
    private string _stage = TaxService.Filters.AnyStage;

    /// <param name="taxpayerId">Show only this taxpayer's liabilities (opened from the taxpayer).</param>
    public TaxLiabilityPage(Guid unitId, Guid? taxpayerId = null) : base(UnitApps.TaxLiability)
    {
        _unitId = unitId;
        _taxpayerId = taxpayerId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Tax Liability";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit) || !UnitApps.Of(unit).Contains(UnitApps.TaxLiability))
        {
            Add(Ui.H1("Tax Liability"));
            Add(Ui.Small("This app is not available to you in this unit."));
            return;
        }
        var taxpayer = _taxpayerId is Guid tid ? RecordService.FindTaxpayer(tid) : null;

        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(AppShell.AppIcon(UnitApps.TaxLiability), 26, Ui.AppBlue));
        head.Add(Ui.H1(taxpayer != null ? $"Liabilities · {taxpayer.Name}" : $"Tax Liability · {unit.Name}"));
        Add(head);
        if (taxpayer != null && taxpayer.Numbers.Length > 0) Add(Ui.Small(taxpayer.Numbers));

        var rows = TaxService.Rows(_unitId, new TaxService.Query(_search, _show, _year, _type, _stage, _taxpayerId));
        var all = TaxService.TotalsOf(TaxService.Rows(_unitId, new TaxService.Query(TaxpayerId: _taxpayerId)));
        Add(Ui.Tiles(
            Ui.Stat("Total demand", TaxService.Money(all.Demand)),
            Ui.Stat("Paid", TaxService.Money(all.Paid)),
            Ui.Stat("Balance", TaxService.Money(all.Balance)),
            Ui.Stat("Outstanding", $"{all.Outstanding} of {all.Count}")));

        // Wraps onto a second line in a narrow window.
        var buttons = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        buttons.Add(Ui.Pill("+ Liability", async (_, _) => await Go(TaxForms.Liability(_unitId, null, _taxpayerId))));
        if (taxpayer == null)
        {
            buttons.Add(Ui.Pill($"Taxpayers ({RecordService.TaxpayerCount(_unitId)})", async (_, _) => await Go(new TaxpayersPage(_unitId)), primary: false));
            buttons.Add(Ui.Pill("Import arrear list", async (_, _) => await ImportArrears(), primary: false));
            buttons.Add(Ui.Pill("Arrear template", async (_, _) => await ArrearTemplate(), primary: false));
        }
        else
            buttons.Add(Ui.Pill("Taxpayer details", async (_, _) => await Go(new TaxpayerPage(_unitId, taxpayer.Id)), primary: false));
        foreach (var b in buttons.Children.OfType<View>()) b.Margin = new Thickness(0, 0, 10, 8);
        Add(buttons);

        // Search and filters.
        if (taxpayer == null)
        {
            var search = Ui.Input("Search by name, business, CNIC, NTN, STRN, order no. or section");
            search.Text = _search;
            search.Completed += (_, _) => { _search = search.Text ?? ""; Redraw(); };
            Add(Ui.SearchBox(search));
        }
        var years = new List<string> { TaxService.Filters.AnyYear };
        years.AddRange(TaxService.Years(_unitId).Select(y => y.ToString()));
        Add(Ui.Columns(Ui.IsDesktop ? 4 : 2, new[]
        {
            Filter("Show", TaxService.Filters.List, _show, v => _show = v),
            Filter("Tax year", years, _year, v => _year = v),
            Filter("Tax type", new[] { TaxService.Filters.AnyType }.Concat(TaxTypes.All), _type, v => _type = v),
            Filter("Stage", new[] { TaxService.Filters.AnyStage }.Concat(RecoveryStages.All), _stage, v => _stage = v)
        }));

        if (rows.Count == 0)
        {
            Add(Ui.Small(all.Count == 0 ? "No liabilities yet. Tap + Liability." : "No liabilities match."));
            return;
        }
        var shown = TaxService.TotalsOf(rows);
        Add(Ui.Small($"{rows.Count} shown · demand {TaxService.Money(shown.Demand)} · paid {TaxService.Money(shown.Paid)} · balance {TaxService.Money(shown.Balance)}"));
        foreach (var r in rows)
        {
            var id = r.Liability.Id;
            var l = r.Liability;
            var title = taxpayer == null ? $"{r.TaxpayerName} · {l.TaxType} {l.TaxYear}" : $"{l.TaxType} {l.TaxYear}";
            var sub = new List<string>();
            if (l.OrderNo.Length > 0) sub.Add($"Order {l.OrderNo}");
            if (l.Section.Length > 0) sub.Add($"u/s {l.Section}");
            sub.Add($"Demand {TaxService.Money(l.Amount)}");
            sub.Add(l.Stage);
            Add(Ui.Row(new RowData(title, string.Join(" · ", sub), "",
                r.FullyPaid ? "Fully paid" : $"Balance {TaxService.Money(r.Balance)}", !r.FullyPaid),
                () => Go(new LiabilityPage(id))));
        }
    }

    private async Task ArrearTemplate()
    {
        try
        {
            var path = ArrearImport.SaveTemplate();
            await DisplayAlert("Arrear template", $"The template is saved in {path}. It will open now: fill the Arrears sheet, save it, then use Import arrear list. A unit arrear list with the same columns can also be imported as it is.", "OK");
            await ReportService.Open(path);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Arrear template", $"Could not save the template: {ex.Message}", "OK");
        }
    }

    private async Task ImportArrears()
    {
        try
        {
            var types = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                { DevicePlatform.WinUI, new[] { ".xlsx" } }
            });
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose the arrear list", FileTypes = types });
            if (picked == null) return;
            var plan = ArrearImport.Check(_unitId, picked.FullPath);
            await Go(new ArrearImportPage(_unitId, plan));
        }
        catch (Exception ex)
        {
            await DisplayAlert("Import arrear list", ex.Message, "OK");
        }
    }

    private View Filter(string title, IEnumerable<string> items, string current, Action<string> set)
    {
        var p = Ui.Picker(title);
        foreach (var i in items) p.Items.Add(i);
        p.SelectedItem = p.Items.Contains(current) ? current : p.Items[0];
        p.SelectedIndexChanged += (_, _) =>
        {
            if (p.SelectedItem is string chosen && chosen != current) { set(chosen); Redraw(); }
        };
        return Ui.Well(p);
    }
}

/// <summary>One liability: details, payments and the balance.</summary>
public class LiabilityPage : BasePage
{
    private readonly Guid _id;

    public LiabilityPage(Guid id) : base("Liability")
    {
        _id = id;
    }

    protected override void Build()
    {
        var r = TaxService.Find(_id);
        if (r == null)
        {
            Add(Ui.H1("Liability"));
            Add(Ui.Small("This liability was deleted."));
            return;
        }
        var l = r.Liability;
        var unit = OfficeService.FindUnit(l.UnitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Liability"));
            Add(Ui.Small("This liability is not available to you."));
            return;
        }

        Add(Ui.H1($"{l.TaxType} · tax year {l.TaxYear}"));

        var details = new VerticalStackLayout { Spacing = 4 };
        details.Add(new Label { Text = r.TaxpayerName, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
        if (r.Taxpayer != null && r.Taxpayer.Numbers.Length > 0) details.Add(Ui.Small(r.Taxpayer.Numbers));
        if (l.BusinessId is Guid bid && RecordService.FindBusiness(bid) is Business biz) details.Add(Ui.Small($"Business: {biz.Label}"));
        var order = l.OrderNo.Length > 0 ? $"Order no. {l.OrderNo}" : "Order no. —";
        if (l.OrderDate is DateTime od) order += $" dated {od:d MMM yyyy}";
        details.Add(Ui.Small(order));
        details.Add(Ui.Small($"Section: {(l.Section.Length > 0 ? l.Section : "—")}"));
        details.Add(Ui.Small($"Recovery stage: {l.Stage}"));
        if (l.AppellateStatus.Length > 0) details.Add(Ui.Small($"Appellate status: {l.AppellateStatus}"));
        details.Add(Ui.Small($"Stayed: {(l.Stayed ? "Yes" : "No")}"));
        if (l.Recoverability.Length > 0) details.Add(Ui.Small($"Recoverable / disputed / irrecoverable: {l.Recoverability}"));
        if (l.Remarks.Length > 0) details.Add(Ui.Small($"Remarks: {l.Remarks}"));
        details.Add(Ui.Small($"Entered by {l.CreatedBy} on {l.CreatedAt.ToLocalTime():d MMM yyyy}"));
        Add(Ui.Card(details));

        Add(Ui.Tiles(
            Ui.Stat("Demand", TaxService.Money(l.Amount)),
            Ui.Stat("Paid", TaxService.Money(r.Paid)),
            Ui.Stat("Balance", TaxService.Money(r.Balance)),
            Ui.Stat("Status", r.FullyPaid ? "Fully paid" : "Outstanding")));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Payment", async (_, _) => await Go(TaxForms.Payment(_id, null, r.Balance))));
        buttons.Add(Ui.Pill(Auth.CanEdit(l) ? "Edit liability" : "View details", async (_, _) => await Go(TaxForms.Liability(l.UnitId, l, null)), primary: false));
        if (r.Taxpayer is Taxpayer tp)
            buttons.Add(Ui.Pill("Taxpayer", async (_, _) => await Go(new TaxpayerPage(l.UnitId, tp.Id)), primary: false));
        Add(buttons);

        Add(Ui.H2("Payments"));
        var payments = TaxService.PaymentsOf(_id);
        if (payments.Count == 0) Add(Ui.Small("No payment entered yet."));
        foreach (var p in payments)
        {
            var pay = p;
            var sub = p.PaidOn.ToString("d MMM yyyy") + (p.Remarks.Length > 0 ? $" · {p.Remarks}" : "");
            Add(Ui.Row(new RowData($"CPR {p.CprNo}", sub, TaxService.Money(p.Amount)), () => Go(TaxForms.Payment(_id, pay, r.Balance))));
        }
    }
}

/// <summary>Add / edit forms for liabilities and payments.</summary>
public static class TaxForms
{
    private const string NoBusiness = "— Taxpayer as a whole (no single STRN)";
    private const string NotDecided = "— Not decided";
    private static readonly string[] RecoverabilityChoices = new[] { NotDecided }.Concat(RecoverabilityTypes.All).ToArray();

    /// <param name="taxpayerId">Taxpayer to pick first (when added from a taxpayer's list).</param>
    public static Page Liability(Guid unitId, Liability? l, Guid? taxpayerId)
    {
        bool canEdit = l == null || Auth.CanEdit(l);
        var taxpayers = RecordService.Taxpayers(unitId);
        var items = taxpayers.Select(t => t.Numbers.Length > 0 ? $"{t.Name} · {t.Numbers}" : t.Name).ToList();
        var pick = l?.TaxpayerId ?? taxpayerId;
        int selected = pick is Guid id ? Math.Max(0, taxpayers.FindIndex(t => t.Id == id)) : 0;
        // Business (STRN): optional, e.g. for sales tax; income tax is for the taxpayer as a whole.
        var names = taxpayers.ToDictionary(t => t.Id, t => t.Name);
        var businesses = RecordService.Businesses(unitId).Where(b => names.ContainsKey(b.TaxpayerId))
            .OrderBy(b => names[b.TaxpayerId]).ThenBy(b => b.BusinessName).ToList();
        var bizItems = new List<string> { NoBusiness };
        bizItems.AddRange(businesses.Select(b => $"{b.Label} · {names[b.TaxpayerId]}"));
        int bizSelected = l?.BusinessId is Guid lb ? businesses.FindIndex(b => b.Id == lb) + 1 : 0;

        return new FormPage(l == null ? "Add liability" : $"Liability {l.TaxType} {l.TaxYear}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this liability.");
            if (taxpayers.Count == 0) f.Note("This unit has no taxpayers yet. Add the taxpayer first (Taxpayers button).");
            f.Choice("taxpayer", "Taxpayer", items, selected);
            if (businesses.Count > 0) f.Choice("business", "Business (STRN)", bizItems, Math.Max(0, bizSelected));
            f.Number("year", "Tax year", DateTime.Today.Year.ToString());
            f.EntryFor("year")!.Text = (l?.TaxYear ?? DateTime.Today.Year).ToString();
            f.Choice("type", "Tax type", TaxTypes.All, l?.TaxType ?? TaxTypes.All[0]);
            f.Text("orderno", "Order no.", "Optional", value: l?.OrderNo);
            f.Switch("hasdate", "Order has a date", l == null || l.OrderDate != null);
            f.Date("orderdate", "Order date", l?.OrderDate);
            f.Text("section", "Section", "e.g. 122(1), 161, 11(2)", value: l?.Section);
            f.Text("amount", "Amount of demand (Rs)", "e.g. 250000", Keyboard.Numeric, l != null ? l.Amount.ToString("0.##") : null);
            f.Choice("stage", "Recovery stage", RecoveryStages.All, l?.Stage ?? RecoveryStages.All[0]);
            f.Text("appellate", "Appellate status", "Optional, e.g. Appeal pending before CIR(A)", value: l?.AppellateStatus);
            f.Switch("stayed", "Recovery stayed", l?.Stayed ?? false);
            f.Choice("recoverability", "Recoverable / disputed / irrecoverable", RecoverabilityChoices,
                l != null && l.Recoverability.Length > 0 ? l.Recoverability : NotDecided);
            f.Text("remarks", "Remarks", "Optional", value: l?.Remarks);
            if (l != null) f.Note($"Entered by {l.CreatedBy} on {l.CreatedAt.ToLocalTime():d MMM yyyy}.");
        }, l == null ? "Save liability" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            var i = f.Index("taxpayer");
            if (i < 0 || i >= taxpayers.Count) return "Please add or choose the taxpayer first.";
            var bi = f.Index("business");
            Guid? businessId = bi > 0 && bi <= businesses.Count ? businesses[bi - 1].Id : null;
            TaxService.SaveLiability(unitId, l?.Id, new TaxService.LiabilityInput(
                taxpayers[i].Id, businessId, f.Get("year"), f.Get("type"), f.Get("orderno"),
                f.Get("hasdate") == "Yes" ? f.GetDate("orderdate") : null,
                f.Get("section"), f.Get("amount"), f.Get("stage"), f.Get("remarks"),
                f.Get("appellate"), f.Get("stayed") == "Yes", f.Get("recoverability")));
            return null;
        }, l == null || !canEdit ? null : () => TaxService.DeleteLiability(l.Id));
    }

    /// <param name="balance">Current balance, suggested as the amount of a new payment.</param>
    public static Page Payment(Guid liabilityId, LiabilityPayment? p, decimal balance)
    {
        bool canEdit = p == null || Auth.CanEdit(p);
        return new FormPage(p == null ? "Add payment" : $"Payment CPR {p.CprNo}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made.");
            f.Text("cpr", "CPR no.", "Computerised payment receipt no.", value: p?.CprNo);
            f.Date("on", "Date paid", p?.PaidOn);
            f.Text("amount", "Amount paid (Rs)", "e.g. 50000", Keyboard.Numeric, p != null ? p.Amount.ToString("0.##") : null);
            if (p == null && balance > 0) f.Note($"Balance now: {TaxService.Money(balance)}.");
            f.Text("remarks", "Remarks", "Optional", value: p?.Remarks);
            if (p != null) f.Note($"Entered by {p.CreatedBy} on {p.CreatedAt.ToLocalTime():d MMM yyyy}.");
        }, p == null ? "Save payment" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            TaxService.SavePayment(liabilityId, p?.Id, f.Get("cpr"), f.GetDate("on"), f.Get("amount"), f.Get("remarks"));
            return null;
        }, p == null || !canEdit ? null : () => TaxService.DeletePayment(p.Id));
    }
}
