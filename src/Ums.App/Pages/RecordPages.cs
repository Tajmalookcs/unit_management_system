using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>Taxpayers of one unit (shared by Record and Tax Liability): add, edit, search, import from Excel.</summary>
public class TaxpayersPage : BasePage
{
    private readonly Guid _unitId;
    private string _search = "";

    public TaxpayersPage(Guid unitId) : base("Taxpayers")
    {
        _unitId = unitId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Taxpayers";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Taxpayers"));
            Add(Ui.Small("This unit is not available to you."));
            return;
        }
        Add(Ui.H1($"Taxpayers · {unit.Name}"));
        Add(Ui.Small("One list for this unit, used by Record and Tax Liability. A taxpayer has one NTN and can have several businesses, each with its own STRN."));
        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Add taxpayer", async (_, _) => await Go(TaxpayerForms.Form(_unitId, null))));
        Button? import = null;
        import = Ui.Pill("Import from Excel", async (_, _) => await Import(import!), primary: false);
        buttons.Add(import);
        buttons.Add(Ui.Pill("Download template", async (_, _) => await Template(), primary: false));
        Add(buttons);

        // Nothing is listed until a search is made: type and press Enter, only the matching taxpayers are shown.
        var search = Ui.Input("Type a name, business, CNIC, NTN, STRN or address, then press Enter");
        search.Text = _search;
        search.Completed += async (_, _) =>
        {
            _search = (search.Text ?? "").Trim();
            _count.Set("Searching…", true);
            await Task.Delay(30); // let "Searching…" show
            FillList();
        };
        Add(Ui.SearchBox(search));

        _count = new BusyLine();
        Add(_count);
        _rows = new VerticalStackLayout { Spacing = 0 };
        _rowsCard = Ui.Card(_rows, null, new Thickness(8, 4));
        Add(_rowsCard);
        _more = Ui.Pill("Show more", (_, _) => ShowMore(), primary: false);
        Add(_more);
        FillList();
        if (_search.Length == 0) Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () => search.Focus());
    }

    private const int PageSize = 100;
    private RecordService.TaxpayerSearch? _all;
    private List<Taxpayer> _found = new();
    private int _shown;
    private BusyLine _count = new();
    private VerticalStackLayout _rows = new();
    private View _rowsCard = new ContentView();
    private Button _more = new();

    /// <summary>Shows the taxpayers matching the search (100 at a time). An empty search shows none.</summary>
    private void FillList()
    {
        _rows.Children.Clear();
        _shown = 0;
        if (_search.Length == 0)
        {
            _found = new();
            _count.Set($"{RecordService.TaxpayerCount(_unitId):N0} taxpayers. Type a name, CNIC, NTN, STRN or address and press Enter.");
        }
        else
        {
            _all ??= RecordService.LoadSearch(_unitId); // loaded on the first search only
            _found = _all.Find(_search);
        }
        ShowMore();
    }

    private void ShowMore()
    {
        foreach (var t in _found.Skip(_shown).Take(PageSize))
        {
            var id = t.Id;
            var sub = string.Join(" · ", new[] { t.BusinessName, t.Numbers }.Where(x => x.Length > 0));
            if (_rows.Children.Count > 0) _rows.Add(Ui.Separator());
            _rows.Add(Ui.Row(new RowData(t.Name, sub, "", t.Status.Length > 0 ? t.Status : null) { Line2 = _all?.AddressLine(id) },
                () => Go(new TaxpayerPage(_unitId, id))));
        }
        _shown = Math.Min(_shown + PageSize, _found.Count);
        _rowsCard.IsVisible = _shown > 0;
        _more.IsVisible = _shown < _found.Count;
        _more.Text = $"Show more ({_found.Count - _shown:N0} left)";
        if (_search.Length > 0)
            _count.Set(_found.Count == 0 ? "No taxpayer matches."
                : _shown < _found.Count ? $"{_found.Count:N0} found, {_shown:N0} shown" : $"{_found.Count:N0} found");
    }

    private async Task Template()
    {
        try
        {
            var path = TaxpayerImport.SaveTemplate();
            await DisplayAlert("Download template", $"The template is saved in {path}. It will open now: fill the Taxpayers sheet, save it, then use Import from Excel.", "OK");
            await ReportService.Open(path);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Download template", $"Could not save the template: {ex.Message}", "OK");
        }
    }

    private async Task Import(Button button)
    {
        try
        {
            var types = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                { DevicePlatform.WinUI, new[] { ".xlsx" } }
            });
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose the filled taxpayers sheet", FileTypes = types });
            if (picked == null) return;
            // Reading and checking a big sheet takes a few seconds: the button says "Please wait…" meanwhile.
            TaxpayerImportCore.Plan? plan = null;
            await Ui.WhileBusy(button, () => { plan = TaxpayerImport.Check(_unitId, picked.FullPath); return Task.CompletedTask; });
            if (plan != null) await Go(new TaxpayerImportPage(_unitId, plan));
        }
        catch (Exception ex)
        {
            await DisplayAlert("Import from Excel", ex.Message, "OK");
        }
    }
}

/// <summary>One taxpayer: details, businesses (STRNs), and links to liabilities.</summary>
public class TaxpayerPage : BasePage
{
    private readonly Guid _unitId;
    private readonly Guid _id;

    public TaxpayerPage(Guid unitId, Guid id) : base("Taxpayer")
    {
        _unitId = unitId;
        _id = id;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Taxpayer";

    protected override void Build()
    {
        var t = RecordService.FindTaxpayer(_id);
        var unit = OfficeService.FindUnit(_unitId);
        if (t == null || unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("Taxpayer"));
            Add(Ui.Small(t == null ? "This taxpayer was deleted." : "This taxpayer is not available to you."));
            return;
        }

        Add(Ui.H1(t.Name));
        var details = new VerticalStackLayout { Spacing = 4 };
        var ids = string.Join(" · ", new[]
        {
            t.Category, t.Cnic.Length > 0 ? "CNIC " + t.Cnic : "", t.Ntn.Length > 0 ? "NTN " + t.Ntn : ""
        }.Where(x => x.Length > 0));
        if (ids.Length > 0) details.Add(Ui.Body(ids));
        if (t.CellNo.Length > 0) details.Add(Ui.Small($"Cell no: {t.CellNo}"));
        if (t.Address.Length > 0) details.Add(Ui.Small(t.Address));
        if (t.Status.Length > 0) details.Add(Ui.Small($"Taxpayer status: {t.Status}"));
        details.Add(Ui.Small($"Added by {t.CreatedBy} on {t.CreatedAt.ToLocalTime():d MMM yyyy}"));
        Add(Ui.Card(details));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Add business", async (_, _) => await Go(TaxpayerForms.BusinessForm(_id, null))));
        buttons.Add(Ui.Pill(Auth.CanEdit(t) ? "Edit taxpayer" : "View details", async (_, _) => await Go(TaxpayerForms.Form(_unitId, t)), primary: false));
        if (UnitApps.Of(unit).Contains(UnitApps.TaxLiability))
        {
            var count = TaxService.Rows(_unitId, new TaxService.Query(TaxpayerId: _id)).Count;
            buttons.Add(Ui.Pill($"Liabilities ({count})", async (_, _) => await Go(new TaxLiabilityPage(_unitId, _id)), primary: false));
        }
        if (UnitApps.Of(unit).Contains(UnitApps.Dak))
        {
            var notices = DakService.Notices(_unitId, taxpayerId: _id);
            var overdue = notices.Count(n => n.Overdue);
            buttons.Add(Ui.Pill($"Notices ({notices.Count(n => n.IsNotice)}{(overdue > 0 ? $", {overdue} overdue" : "")})",
                async (_, _) => await Go(new NoticesPage(_unitId, _id)), primary: false));
        }
        var papers = PaperService.OfTaxpayer(_unitId, _id).Count;
        if (papers > 0)
            buttons.Add(Ui.Pill($"Papers ({papers})", async (_, _) => await Go(PapersPage.OfTaxpayer(_unitId, t)), primary: false));
        Add(buttons);

        var businesses = RecordService.BusinessesOf(_id);
        Add(Ui.H2($"Businesses ({businesses.Count})"));
        if (businesses.Count == 0) Add(Ui.Small("No business (STRN) yet."));
        foreach (var b in businesses)
        {
            var biz = b;
            var sub = string.Join(" · ", new[]
            {
                "STRN " + b.Strn, b.PrincipalActivity, b.RegisteredOn is DateTime d ? $"registered {d:d MMM yyyy}" : "", b.Address
            }.Where(x => x.Length > 0));
            Add(Ui.Row(new RowData(b.BusinessName.Length > 0 ? b.BusinessName : "STRN " + b.Strn, sub, ""), () => Go(TaxpayerForms.BusinessForm(_id, biz))));
        }
    }
}

/// <summary>Add / edit forms for a taxpayer and for a business (used from Taxpayers and from a Taxpayer file).</summary>
public static class TaxpayerForms
{
    private const string NoCategory = "—";

    public static void Fields(FormPage f, Taxpayer? t, string prefix = "")
    {
        f.Text(prefix + "cnic", "CNIC", "13 digits, e.g. 17301-1234567-1", Keyboard.Numeric, t?.Cnic);
        f.Text(prefix + "ntn", "NTN", "7 to 9 characters", value: t?.Ntn);
        f.Text(prefix + "name", "Name", "Taxpayer's name", value: t?.Name);
        var categories = new List<string> { NoCategory };
        categories.AddRange(TaxpayerCategories.All);
        if (t != null && t.Category.Length > 0 && !categories.Contains(t.Category)) categories.Add(t.Category);
        f.Choice(prefix + "category", "Category", categories, t != null && t.Category.Length > 0 ? t.Category : NoCategory);
        f.Text(prefix + "cell", "Cell no", "Optional", Keyboard.Telephone, t?.CellNo);
        f.Text(prefix + "address", "Address", "Optional", value: t?.Address);
    }

    public static RecordService.TaxpayerInput Read(FormPage f, string status, string prefix = "")
    {
        var category = f.Get(prefix + "category");
        return new(f.Get(prefix + "cnic"), f.Get(prefix + "ntn"), f.Get(prefix + "name"),
            category == NoCategory ? "" : category, f.Get(prefix + "cell"), f.Get(prefix + "address"), status);
    }

    public static Page Form(Guid unitId, Taxpayer? t)
    {
        bool canEdit = t == null || Auth.CanEdit(t);

        // Liabilities of this taxpayer (when the unit uses Tax Liability).
        var unit = OfficeService.FindUnit(unitId);
        bool hasTax = t != null && unit != null && UnitApps.Of(unit).Contains(UnitApps.TaxLiability);
        var totals = hasTax ? TaxService.TotalsOf(TaxService.Rows(unitId, new TaxService.Query(TaxpayerId: t!.Id))) : null;

        return new FormPage(t == null ? "Add taxpayer" : t.Name, f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this taxpayer.");
            Fields(f, t);
            f.Text("status", "Taxpayer status", "e.g. Active, Inactive, Non-filer", value: t?.Status);
            if (t == null) f.Note("After saving, open the taxpayer to add its businesses (STRNs).");
            if (t != null && totals != null && totals.Count > 0)
                f.Note($"Tax Liability: {totals.Count} liabilities, {totals.Outstanding} outstanding, balance {TaxService.Money(totals.Balance)}.");
            if (t != null) f.Note($"Added by {t.CreatedBy} on {t.CreatedAt.ToLocalTime():d MMM yyyy}.");
        }, t == null ? "Save taxpayer" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            RecordService.SaveTaxpayer(unitId, t?.Id, Read(f, f.Get("status")), f.Confirmed);
            return null;
        }, t == null || !canEdit ? null : () => RecordService.DeleteTaxpayer(t.Id));
    }

    public static Page BusinessForm(Guid taxpayerId, Business? b)
    {
        bool canEdit = b == null || Auth.CanEdit(b);
        return new FormPage(b == null ? "Add business" : b.Label, f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made. You can view this business.");
            f.Text("strn", "STRN", "13 digits", Keyboard.Numeric, b?.Strn);
            f.Text("name", "Business name", "e.g. M/S Rehman Enterprises", value: b?.BusinessName);
            f.Text("address", "Business address", "Optional", value: b?.Address);
            f.Text("activity", "Principal activity", "Optional, e.g. Manufacturing/...", value: b?.PrincipalActivity);
            f.Switch("hasdate", "Registration date known", b == null || b.RegisteredOn != null);
            f.Date("regon", "Registered on", b?.RegisteredOn);
            if (b != null) f.Note($"Added by {b.CreatedBy} on {b.CreatedAt.ToLocalTime():d MMM yyyy}.");
        }, b == null ? "Save business" : "Save changes", f =>
        {
            if (!canEdit) return "A Clerk can change only the entries they made.";
            RecordService.SaveBusiness(taxpayerId, b?.Id, new RecordService.BusinessInput(
                f.Get("strn"), f.Get("name"), f.Get("address"), f.Get("activity"),
                f.Get("hasdate") == "Yes" ? f.GetDate("regon") : null));
            return null;
        }, b == null || !canEdit ? null : () => RecordService.DeleteBusiness(b.Id));
    }
}

/// <summary>The Record app of one unit: files register with search, filter and file movement.</summary>
public class RecordPage : BasePage
{
    private readonly Guid _unitId;
    private string _search = "";
    private string _filter = RecordService.Filters.All;

    public RecordPage(Guid unitId) : base(UnitApps.Record)
    {
        _unitId = unitId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Record";

    protected override void Build()
    {
        var unit = OfficeService.FindUnit(_unitId);
        if (unit == null || !Auth.CanSee(unit) || !UnitApps.Of(unit).Contains(UnitApps.Record))
        {
            Add(Ui.H1("Record"));
            Add(Ui.Small("This app is not available to you in this unit."));
            return;
        }

        var head = new HorizontalStackLayout { Spacing = 12 };
        head.Add(Ui.Icon(AppShell.AppIcon(UnitApps.Record), 26, Ui.AppBlue));
        head.Add(Ui.H1($"Record · {unit.Name}"));
        Add(head);

        var c = RecordService.Counts(_unitId);
        Add(Ui.Tiles(
            Ui.Stat("Files", c.Files.ToString()),
            Ui.Stat("Out now", c.Out.ToString()),
            Ui.Stat("In office", (c.Files - c.Out).ToString()),
            Ui.Stat("Taxpayers", RecordService.TaxpayerCount(_unitId).ToString())));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill("+ Taxpayer file", async (_, _) => await Go(FileForms.TaxpayerFile(_unitId, null))));
        buttons.Add(Ui.Pill("+ Misc. file", async (_, _) => await Go(FileForms.MiscFile(_unitId, null))));
        buttons.Add(Ui.Pill("Taxpayers", async (_, _) => await Go(new TaxpayersPage(_unitId)), primary: false));
        Add(buttons);

        var search = Ui.Input("Search by file no., title, name, CNIC or NTN");
        search.Text = _search;
        search.Completed += (_, _) => { _search = search.Text ?? ""; Redraw(); };
        var filter = Ui.Picker("Show");
        foreach (var x in RecordService.Filters.List) filter.Items.Add(x);
        filter.SelectedItem = _filter;
        filter.SelectedIndexChanged += (_, _) =>
        {
            if (filter.SelectedItem is string chosen && chosen != _filter) { _filter = chosen; Redraw(); }
        };
        var bar = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(200)) }, ColumnSpacing = 10 };
        bar.Add(Ui.SearchBox(search), 0, 0);
        bar.Add(Ui.Well(filter), 1, 0);
        Add(bar);

        var rows = RecordService.Files(_unitId, _search, _filter);
        if (rows.Count == 0) Add(Ui.Small(c.Files == 0 ? "No files yet. Add a Taxpayer file or a Misc. file." : "No files match."));
        foreach (var r in rows)
        {
            var row = r;
            var sub = new List<string> { r.File.FileType };
            if (r.Taxpayer != null && r.Taxpayer.Numbers.Length > 0) sub.Add(r.Taxpayer.Numbers);
            if (r.File.Status.Length > 0) sub.Add(r.File.Status);
            var badge = r.IsOut ? $"Out: {r.OpenMovement!.TakenBy}" : null;
            Add(Ui.Row(new RowData($"{r.File.FileNo} · {r.Heading}", string.Join(" · ", sub), "", badge, r.IsOut),
                () => Go(new FilePage(row.File.Id))));
        }
    }
}

/// <summary>Add / edit forms for files.</summary>
public static class FileForms
{

    /// <param name="onSaved">For a new file made while choosing a DAK paper's file: runs with the new file after saving.</param>
    public static Page MiscFile(Guid unitId, OfficeFile? file, Func<Guid, Task>? onSaved = null)
    {
        bool canEdit = file == null || Auth.CanEdit(file);
        Guid savedId = Guid.Empty;
        return new FormPage(file == null ? "Add Misc. file" : $"File {file.FileNo}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made.");
            f.Text("fileno", "File number", "e.g. REC/05/123", value: file?.FileNo);
            f.Text("title", "Title / subject", "What the file is about", value: file?.Title);
            f.Text("status", "Status", "e.g. Active, Closed", value: file?.Status);
        }, file == null ? "Save file" : "Save changes", f =>
        {
            savedId = RecordService.SaveMiscFile(unitId, file?.Id, f.Get("fileno"), f.Get("title"), f.Get("status"));
            return null;
        }, file == null || !canEdit ? null : () => RecordService.DeleteFile(file.Id))
        {
            AfterSave = onSaved == null ? null : async f =>
            {
                await f.Navigation.PopAsync();
                await onSaved(savedId);
            }
        };
    }

    /// <param name="taxpayerId">For a new file: the taxpayer to fill in.</param>
    /// <param name="onSaved">For a new file made while choosing a DAK paper's file: runs with the new file after saving.</param>
    public static Page TaxpayerFile(Guid unitId, OfficeFile? file, Guid? taxpayerId = null, Func<Guid, Task>? onSaved = null)
    {
        bool canEdit = file == null || Auth.CanEdit(file);
        var taxpayer = new TaxpayerField(unitId, file?.TaxpayerId ?? taxpayerId);
        Guid savedId = Guid.Empty;
        return new FormPage(file == null ? "Add Taxpayer file" : $"File {file.FileNo}", f =>
        {
            if (!canEdit) f.Note("A Clerk can change only the entries they made.");
            f.Text("fileno", "File number", "e.g. REC/05/123", value: file?.FileNo);
            taxpayer.AddTo(f, "Taxpayer", file == null ? "— New taxpayer (fill in below) —" : "— Choose the taxpayer —", canClear: file == null);
            f.Text("status", "Short file status", "e.g. Under audit, Closed", value: file?.Status);
            if (file == null)
            {
                f.Section("New taxpayer (only when no taxpayer is chosen above)");
                TaxpayerForms.Fields(f, null, "tp_");
                f.Text("tp_status", "Taxpayer status", "e.g. Active, Inactive, Non-filer");
            }
        }, file == null ? "Save file" : "Save changes", f =>
        {
            if (RecordService.FileNoProblem(unitId, file?.Id, f.Get("fileno")) is string problem) return problem;

            Guid tpId;
            if (taxpayer.TaxpayerId is Guid chosen) tpId = chosen;
            else if (file == null)
                tpId = RecordService.SaveTaxpayer(unitId, null, TaxpayerForms.Read(f, f.Get("tp_status"), "tp_"), f.Confirmed);
            else return "Please choose the taxpayer (Choose button).";

            savedId = RecordService.SaveTaxpayerFile(unitId, file?.Id, f.Get("fileno"), tpId, f.Get("status"));
            return null;
        }, file == null || !canEdit ? null : () => RecordService.DeleteFile(file.Id))
        {
            AfterSave = onSaved == null ? null : async f =>
            {
                await f.Navigation.PopAsync();
                await onSaved(savedId);
            }
        };
    }
}

/// <summary>One file: details, where it is now, give / return, and its movement history.</summary>
public class FilePage : BasePage
{
    private readonly Guid _fileId;

    public FilePage(Guid fileId) : base("File")
    {
        _fileId = fileId;
    }

    protected override void Build()
    {
        var row = RecordService.FindFile(_fileId);
        if (row == null)
        {
            Add(Ui.H1("File"));
            Add(Ui.Small("This file was deleted."));
            return;
        }
        var f = row.File;
        var unit = OfficeService.FindUnit(f.UnitId);
        if (unit == null || !Auth.CanSee(unit))
        {
            Add(Ui.H1("File"));
            Add(Ui.Small("This file is not available to you."));
            return;
        }

        Add(Ui.H1($"File {f.FileNo}"));
        Add(Ui.Small($"{f.FileType} · {unit.Name} · added by {f.CreatedBy} on {f.CreatedAt.ToLocalTime():d MMM yyyy}"));

        var details = new VerticalStackLayout { Spacing = 4 };
        if (f.FileType == FileTypes.Taxpayer && row.Taxpayer is Taxpayer t)
        {
            details.Add(new Label { Text = t.Name, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
            if (t.BusinessName.Length > 0) details.Add(Ui.Body(t.BusinessName));
            if (t.Numbers.Length > 0) details.Add(Ui.Small(t.Numbers));
            if (t.Address.Length > 0) details.Add(Ui.Small(t.Address));
            if (t.Status.Length > 0) details.Add(Ui.Small($"Taxpayer status: {t.Status}"));
            details.Add(Ui.Small($"Short file status: {(f.Status.Length > 0 ? f.Status : "—")}"));
        }
        else
        {
            details.Add(new Label { Text = f.Title, FontSize = 16, FontFamily = Ui.FontStrong, TextColor = Ui.Ink });
            details.Add(Ui.Small($"Status: {(f.Status.Length > 0 ? f.Status : "—")}"));
        }
        Add(Ui.Card(details));

        // Where the file is now + give / return.
        var where = row.IsOut
            ? $"Out with {row.OpenMovement!.TakenBy} since {row.OpenMovement.TakenOn:d MMM yyyy}"
            : "In the office";
        Add(Ui.Card(new Label { Text = where, FontSize = 14, FontFamily = Ui.FontStrong, TextColor = row.IsOut ? Ui.WarnInk : Ui.Good },
            row.IsOut ? Ui.WarnBg : null, new Thickness(16, 10)));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        if (row.IsOut) buttons.Add(Ui.Pill("Return file", async (_, _) => await Go(ReturnForm())));
        else buttons.Add(Ui.Pill("Give file", async (_, _) => await Go(GiveForm())));
        buttons.Add(Ui.Pill(Auth.CanEdit(f) ? "Edit file" : "View details", async (_, _) =>
            await Go(f.FileType == FileTypes.Taxpayer ? FileForms.TaxpayerFile(f.UnitId, f) : FileForms.MiscFile(f.UnitId, f)), primary: false));
        if (row.Taxpayer is Taxpayer tp)
            buttons.Add(Ui.Pill("Taxpayer", async (_, _) => await Go(new TaxpayerPage(f.UnitId, tp.Id)), primary: false));
        buttons.Add(Ui.Pill($"Papers in file ({PaperService.CountInFile(f.Id)})", async (_, _) => await Go(PapersPage.OfFile(f.UnitId, f.Id)), primary: false));
        Add(buttons);

        Add(Ui.H2("Movement history"));
        var history = RecordService.History(_fileId);
        if (history.Count == 0) Add(Ui.Small("This file has not been given to anyone yet."));
        foreach (var m in history)
        {
            var sub = $"Given {m.TakenOn:d MMM yyyy}" + (m.Remarks.Length > 0 ? $" ({m.Remarks})" : "")
                + (m.ReturnedOn is DateTime r ? $" · returned {r:d MMM yyyy}" + (m.ReturnRemarks.Length > 0 ? $" ({m.ReturnRemarks})" : "") : "");
            Add(Ui.Row(new RowData(m.TakenBy, sub, "", m.ReturnedOn == null ? "Out" : "Returned", m.ReturnedOn == null)));
        }
    }

    private Page GiveForm() => new FormPage("Give file", f =>
    {
        f.Text("takenby", "Given to", "Name / designation / section");
        f.Date("on", "Date");
        f.Text("remarks", "Remarks", "Optional, e.g. for hearing");
    }, "Save", f =>
    {
        RecordService.GiveFile(_fileId, f.Get("takenby"), f.GetDate("on"), f.Get("remarks"));
        return null;
    });

    private Page ReturnForm() => new FormPage("Return file", f =>
    {
        f.Date("on", "Date returned");
        f.Text("remarks", "Remarks", "Optional");
    }, "Save", f =>
    {
        RecordService.ReturnFile(_fileId, f.GetDate("on"), f.Get("remarks"));
        return null;
    });
}
