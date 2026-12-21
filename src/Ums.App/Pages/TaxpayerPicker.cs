using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>
/// Search screen to choose a taxpayer of the unit: type a name, business, CNIC, NTN, STRN or address and tap the taxpayer.
/// Used instead of a long drop-down list once a unit has many taxpayers.
/// </summary>
public class TaxpayerPickerPage : BasePage
{
    private const int MaxShown = 25;
    private readonly Guid _unitId;
    private readonly TaskCompletionSource<Taxpayer?> _result = new();
    private readonly ContentView _results = new();
    private Entry? _search;
    private Taxpayer? _top;

    public TaxpayerPickerPage(Guid unitId) : base("Choose taxpayer")
    {
        _unitId = unitId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Choose taxpayer";

    /// <summary>Opens the search screen and returns the chosen taxpayer (null if the user went back).</summary>
    public static async Task<Taxpayer?> Choose(INavigation nav, Guid unitId)
    {
        var page = new TaxpayerPickerPage(unitId);
        await nav.PushAsync(page);
        return await page._result.Task;
    }

    private bool _built;

    protected override void Build()
    {
        Add(Ui.H1("Choose taxpayer"));
        _all ??= RecordService.LoadSearch(_unitId); // loaded once; each search is then done in memory
        _search = Ui.Input("Type a name, business, CNIC, NTN, STRN or address");
        // Search once typing pauses, not on every letter.
        _search.TextChanged += (_, _) =>
        {
            var mine = ++_typing;
            _status.Set("Searching…", true);
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () => { if (mine == _typing) Show(); });
        };
        // Enter picks the top match (searching first if typing has not paused yet).
        _search.Completed += async (_, _) =>
        {
            if (_shownFor != (_search.Text ?? "")) { ++_typing; Show(); }
            if (_top != null) await Pick(_top);
        };
        Add(Ui.SearchBox(_search, true));
        _status = new BusyLine();
        Add(_status);
        Add(_results);
        Show();
        if (!_built)
        {
            _built = true;
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () => _search?.Focus());
        }
    }

    private RecordService.TaxpayerSearch? _all;
    private int _typing;
    private string? _shownFor;
    private BusyLine _status = new();

    private void Show()
    {
        var text = _search?.Text ?? "";
        _shownFor = text;
        var list = (_all ??= RecordService.LoadSearch(_unitId)).Find(text);
        _status.Set(list.Count == 0 ? "No taxpayer matches." :
            list.Count > MaxShown ? $"{list.Count:N0} found, first {MaxShown} shown. Type more to narrow down." : $"{list.Count:N0} found");
        var rows = new List<View>();
        _top = list.FirstOrDefault();
        foreach (var t in list.Take(MaxShown))
        {
            var tp = t;
            var sub = string.Join(" · ", new[] { t.BusinessName, t.Numbers }.Where(x => x.Length > 0));
            // The top match is marked: pressing Enter in the search box picks it.
            var data = tp == _top ? new RowData(t.Name, sub, "", "Enter ↵") { BadgeBg = Ui.AccentSoft, BadgeInk = Ui.OnAccent } : new RowData(t.Name, sub, "");
            data = data with { Line2 = _all.AddressLine(tp.Id) };
            rows.Add(Ui.Row(data, () => Pick(tp)));
        }
        _results.Content = rows.Count > 0 ? Ui.Group(rows) : null;
    }

    private async Task Pick(Taxpayer t)
    {
        _result.TrySetResult(t);
        await Navigation.PopAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // Back without choosing: nothing chosen. (Does nothing if a taxpayer was already picked.)
        if (!Navigation.NavigationStack.Contains(this)) _result.TrySetResult(null);
    }
}

/// <summary>
/// A "Taxpayer" box in a form: shows the chosen taxpayer with Choose (search screen) and Clear.
/// Optionally followed by a "Business (STRN)" choice filled with the chosen taxpayer's businesses.
/// </summary>
public class TaxpayerField
{
    private const string WholeTaxpayer = "— Taxpayer as a whole (no single STRN) —";
    private readonly Guid _unitId;
    private readonly Label _shown = new() { FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation };
    private FormPage? _form;
    private string? _businessKey;
    private List<Business> _businesses = new();

    public Guid? TaxpayerId { get; private set; }
    public Taxpayer? Taxpayer { get; private set; }

    /// <summary>Runs when another taxpayer is chosen (or cleared).</summary>
    public event Action<Taxpayer?>? Changed;

    public TaxpayerField(Guid unitId, Guid? current)
    {
        _unitId = unitId;
        if (current is Guid id && RecordService.FindTaxpayer(id) is Taxpayer t && t.UnitId == unitId)
        {
            TaxpayerId = id;
            Taxpayer = t;
        }
    }

    private static string Describe(Taxpayer? t, string empty) =>
        t == null ? empty : (t.Numbers.Length > 0 ? $"{t.Name} · {t.Numbers}" : t.Name);

    /// <summary>Adds the box to the form. <paramref name="businessKey"/>: also add a Business (STRN) choice under it.</summary>
    public void AddTo(FormPage f, string label, string emptyText = "— None —", bool canClear = true,
        string? businessKey = null, Guid? currentBusiness = null)
    {
        _form = f;
        _businessKey = businessKey;
        _shown.Text = Describe(Taxpayer, emptyText);
        _shown.TextColor = Taxpayer == null ? Ui.Muted : Ui.Ink;

        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        row.Add(_shown, 0, 0);
        row.Add(Ui.Pill("Choose", async (_, _) =>
        {
            var picked = await TaxpayerPickerPage.Choose(f.Navigation, _unitId);
            if (picked == null) return;
            Set(picked, emptyText);
        }, primary: false), 1, 0);
        if (canClear)
            row.Add(Ui.Pill("Clear", (_, _) => Set(null, emptyText), primary: false), 2, 0);
        f.AddField("taxpayer", Ui.Field(label, row));

        if (businessKey != null)
        {
            f.Choice(businessKey, "Business (STRN)", new[] { WholeTaxpayer });
            FillBusinesses(currentBusiness);
        }
    }

    private void Set(Taxpayer? t, string emptyText)
    {
        Taxpayer = t;
        TaxpayerId = t?.Id;
        _shown.Text = Describe(t, emptyText);
        _shown.TextColor = t == null ? Ui.Muted : Ui.Ink;
        FillBusinesses(null);
        _form?.MarkChanged();
        Changed?.Invoke(t);
    }

    private void FillBusinesses(Guid? selected)
    {
        if (_form == null || _businessKey == null) return;
        _businesses = TaxpayerId is Guid id ? RecordService.BusinessesOf(id) : new List<Business>();
        var items = new List<string> { WholeTaxpayer };
        items.AddRange(_businesses.Select(b => b.Label));
        int index = selected is Guid bid ? _businesses.FindIndex(b => b.Id == bid) + 1 : (_businesses.Count == 1 ? 1 : 0);
        _form.SetChoices(_businessKey, items, Math.Max(0, index));
    }

    /// <summary>The business chosen in the Business (STRN) box (null = taxpayer as a whole).</summary>
    public Guid? BusinessId
    {
        get
        {
            if (_form == null || _businessKey == null) return null;
            var i = _form.Index(_businessKey);
            return i > 0 && i - 1 < _businesses.Count ? _businesses[i - 1].Id : null;
        }
    }
}
