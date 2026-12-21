using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>
/// Search screen to choose the file a DAK paper goes in: the paper's taxpayer's files first, then every other file
/// (taxpayer and Misc. / department files). "+ New file" makes a file right there and chooses it.
/// </summary>
public class FilePickerPage : BasePage
{
    private const int MaxShown = 25;
    private readonly Guid _unitId;
    private readonly Guid? _taxpayerId;
    private readonly TaskCompletionSource<Guid?> _result = new();
    private readonly ContentView _results = new();
    private Entry? _search;
    private BusyLine _status = new();
    private List<RecordService.FileRow>? _all;
    private RecordService.FileRow? _top;
    private int _typing;
    private string? _shownFor;
    private bool _built;

    public FilePickerPage(Guid unitId, Guid? taxpayerId) : base("Choose file")
    {
        _unitId = unitId;
        _taxpayerId = taxpayerId;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Choose file";

    /// <summary>Opens the search screen and returns the chosen file (null if the user went back).</summary>
    public static async Task<Guid?> Choose(INavigation nav, Guid unitId, Guid? taxpayerId)
    {
        var page = new FilePickerPage(unitId, taxpayerId);
        await nav.PushAsync(page);
        return await page._result.Task;
    }

    protected override void Build()
    {
        Add(Ui.H1("Choose file"));
        var taxpayer = _taxpayerId is Guid tid ? RecordService.FindTaxpayer(tid) : null;
        Add(Ui.Small(taxpayer != null
            ? $"Files of {taxpayer.Name} are shown first. A paper can also go in any Misc. (department) file."
            : "Taxpayer files and Misc. (department) files of this unit."));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        if (taxpayer != null)
            buttons.Add(Ui.Pill("+ New file for this taxpayer", async (_, _) =>
                await Go(FileForms.TaxpayerFile(_unitId, null, taxpayer.Id, id => Pick(id)))));
        buttons.Add(Ui.Pill("+ New Misc. (department) file", async (_, _) =>
            await Go(FileForms.MiscFile(_unitId, null, id => Pick(id))), primary: taxpayer == null));
        Add(buttons);

        _all = RecordService.Files(_unitId);
        _search = Ui.Input("Type a file no., title, taxpayer name, NTN or STRN");
        _search.TextChanged += (_, _) =>
        {
            var mine = ++_typing;
            _status.Set("Searching…", true);
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () => { if (mine == _typing) Show(); });
        };
        _search.Completed += async (_, _) =>
        {
            if (_shownFor != (_search.Text ?? "")) { ++_typing; Show(); }
            if (_top != null) await Pick(_top.File.Id);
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

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    private static bool Matches(RecordService.FileRow r, string[] words)
    {
        var t = r.Taxpayer;
        var text = string.Join(" | ", r.File.FileNo, r.File.Title, r.File.Status, t?.Name ?? "", t?.BusinessName ?? "", t?.Ntn ?? "").ToLowerInvariant();
        var numbers = t == null ? "" : string.Join(" | ", t.Cnic, t.Strn, Digits(t.Ntn));
        foreach (var w in words)
        {
            var d = Digits(w);
            if (!text.Contains(w) && !(d.Length > 0 && numbers.Contains(d))) return false;
        }
        return true;
    }

    private void Show()
    {
        var text = _search?.Text ?? "";
        _shownFor = text;
        var words = text.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var list = (_all ?? new()).Where(r => Matches(r, words))
            .OrderBy(r => r.File.TaxpayerId == _taxpayerId && _taxpayerId != null ? 0 : 1)
            .ThenBy(r => r.File.FileNo, StringComparer.OrdinalIgnoreCase).ToList();
        _status.Set(list.Count == 0 ? "No file matches. Use + New file above." :
            list.Count > MaxShown ? $"{list.Count:N0} files found, first {MaxShown} shown. Type more to narrow down." : $"{list.Count:N0} files found");
        _top = list.FirstOrDefault();
        var rows = new List<View>();
        foreach (var r in list.Take(MaxShown))
        {
            var row = r;
            var sub = row.File.FileType + (row.File.Status.Length > 0 ? " · " + row.File.Status : "");
            var own = _taxpayerId != null && row.File.TaxpayerId == _taxpayerId;
            var data = row == _top
                ? new RowData($"{row.File.FileNo} – {row.Heading}", sub, "", "Enter ↵") { BadgeBg = Ui.AccentSoft, BadgeInk = Ui.OnAccent }
                : new RowData($"{row.File.FileNo} – {row.Heading}", sub, "", own ? "This taxpayer" : null);
            rows.Add(Ui.Row(data, () => Pick(row.File.Id)));
        }
        _results.Content = rows.Count > 0 ? Ui.Group(rows) : null;
    }

    private async Task Pick(Guid fileId)
    {
        _result.TrySetResult(fileId);
        if (Navigation.NavigationStack.Contains(this)) await Navigation.RemovePageAsyncSafe(this);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // Back without choosing: nothing chosen. (Does nothing if a file was already picked.)
        if (!Navigation.NavigationStack.Contains(this)) _result.TrySetResult(null);
    }
}

internal static class NavigationExtensions
{
    /// <summary>Takes the page off the stack: pops it when it is on top, else removes it quietly.</summary>
    public static async Task RemovePageAsyncSafe(this INavigation nav, Page page)
    {
        if (nav.NavigationStack.LastOrDefault() == page) await nav.PopAsync();
        else nav.RemovePage(page);
    }
}

/// <summary>
/// A "Put in file" box in a DAK form: shows the file the paper is in, with Choose (search screen) and Clear.
/// The paper's taxpayer (if any) decides which files are shown first.
/// </summary>
public class FileField
{
    private const string EmptyText = "— Not in a file yet (pending to file) —";
    private readonly Guid _unitId;
    private readonly Func<Guid?> _taxpayer;
    private readonly Label _shown = new() { FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation };
    private FormPage? _form;

    public Guid? FileId { get; private set; }

    /// <param name="taxpayer">The paper's taxpayer now (its files are listed first).</param>
    public FileField(Guid unitId, Guid? current, Func<Guid?> taxpayer)
    {
        _unitId = unitId;
        _taxpayer = taxpayer;
        if (current is Guid id && RecordService.FindFile(id) is { } row && row.File.UnitId == unitId) FileId = id;
    }

    public void AddTo(FormPage f, string label = "Put in file")
    {
        _form = f;
        Show();
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        row.Add(_shown, 0, 0);
        row.Add(Ui.Pill("Choose", async (_, _) =>
        {
            var picked = await FilePickerPage.Choose(f.Navigation, _unitId, _taxpayer());
            if (picked == null) return;
            Set(picked);
        }, primary: false), 1, 0);
        row.Add(Ui.Pill("Clear", (_, _) => Set(null), primary: false), 2, 0);
        f.AddField("file", Ui.Field(label, row));
    }

    private void Show()
    {
        _shown.Text = FileId == null ? EmptyText : PaperService.FileLabel(FileId);
        _shown.TextColor = FileId == null ? Ui.Muted : Ui.Ink;
    }

    private void Set(Guid? id)
    {
        FileId = id;
        Show();
        _form?.MarkChanged();
    }
}
