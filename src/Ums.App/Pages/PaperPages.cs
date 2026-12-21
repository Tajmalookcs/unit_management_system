using Ums.App.Data;
using Ums.App.UI;
using Ums.Core.Models;

namespace Ums.App.Pages;

/// <summary>
/// A list of DAK papers with tick boxes: the papers in a file, a taxpayer's papers, or the papers pending to file.
/// Ticked papers can be moved to another file (or a new one); from a general file, one taxpayer's papers can be
/// moved into a new file of that taxpayer in one step.
/// </summary>
public class PapersPage : BasePage
{
    private const int FirstRows = 25, MoreRows = 100;
    private readonly Guid _unitId;
    private readonly string _intro;
    private readonly Func<List<PaperService.Paper>> _load;
    private readonly Guid? _fileId;
    private readonly HashSet<Guid> _ticked = new();
    private List<PaperService.Paper> _papers = new();
    private Dictionary<Guid, string> _fileNames = new();
    private readonly Dictionary<Guid, CheckBox> _boxes = new();
    private int _filling;

    /// <param name="fileId">When the list is one file's papers (adds "Take out of file" and "Make a taxpayer file").</param>
    public PapersPage(Guid unitId, string title, string intro, Func<List<PaperService.Paper>> load, Guid? fileId = null) : base(title)
    {
        _unitId = unitId;
        _intro = intro;
        _load = load;
        _fileId = fileId;
    }

    public static PapersPage OfFile(Guid unitId, Guid fileId) => new(unitId, "Papers in file",
        $"File {PaperService.FileLabel(fileId)}", () => PaperService.InFile(fileId), fileId);

    public static PapersPage OfTaxpayer(Guid unitId, Taxpayer t) => new(unitId, "Papers",
        $"DAK papers of {t.Name}, wherever they are filed.", () => PaperService.OfTaxpayer(unitId, t.Id));

    public static PapersPage Pending(Guid unitId) => new(unitId, "Pending to file",
        "Papers not put in any file yet. Tick them and press \"Put ticked in file…\".", () => PaperService.Pending(unitId));

    protected override void Build()
    {
        _papers = _load();
        _ticked.IntersectWith(_papers.Select(p => p.Id).ToHashSet());
        _fileNames = RecordService.Files(_unitId).ToDictionary(r => r.File.Id, PaperService.FileLabel);
        _boxes.Clear();

        Add(Ui.H1(Title));
        Add(Ui.Small(_intro));

        var buttons = new HorizontalStackLayout { Spacing = 10 };
        buttons.Add(Ui.Pill(_fileId == null ? "Put ticked in file…" : "Move ticked to…", async (_, _) => await MoveTicked()));
        if (_fileId != null)
            buttons.Add(Ui.Pill("Take ticked out of file", async (_, _) => await TakeOut(), primary: false));
        buttons.Add(Ui.Pill("Tick by despatch no.", async (_, _) => await TickRange(), primary: false));
        buttons.Add(Ui.Pill("Tick all", (_, _) => TickAll(true), primary: false));
        buttons.Add(Ui.Pill("Untick all", (_, _) => TickAll(false), primary: false));
        Add(buttons);

        // From a general file: collect one taxpayer's papers into a new file of that taxpayer.
        if (_fileId != null && RecordService.FindFile(_fileId.Value)?.File.FileType == FileTypes.Misc)
        {
            var taxpayers = _papers.Where(p => p.TaxpayerId != null).Select(p => p.TaxpayerId!.Value).Distinct().ToList();
            if (taxpayers.Count > 0)
                Add(Ui.Pill("Make a file for a taxpayer and move their papers", async (_, _) => await MakeTaxpayerFile(taxpayers), primary: false));
        }

        var status = new BusyLine();
        Add(status);
        if (_papers.Count == 0) { status.Set("No papers here."); return; }
        var rows = new VerticalStackLayout { Spacing = 0 };
        Add(Ui.Card(rows, null, new Thickness(8, 4)));

        // The first rows at once, the rest after the screen is shown.
        var gen = ++_filling;
        AddRows(rows, 0, FirstRows);
        var done = $"{_papers.Count:N0} papers";
        if (_papers.Count <= FirstRows) { status.Set(done); return; }
        status.Set($"Loading {FirstRows} of {_papers.Count:N0}…", true);
        Dispatcher.Dispatch(async () =>
        {
            for (int from = FirstRows; from < _papers.Count; from += MoreRows)
            {
                await Task.Delay(20);
                if (gen != _filling) return;
                AddRows(rows, from, MoreRows);
                var shown = Math.Min(from + MoreRows, _papers.Count);
                status.Set(shown < _papers.Count ? $"Loading {shown:N0} of {_papers.Count:N0}…" : done, shown < _papers.Count);
            }
        });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        ++_filling;
    }

    private void AddRows(VerticalStackLayout rows, int from, int count)
    {
        foreach (var p in _papers.Skip(from).Take(count))
        {
            var paper = p;
            var box = new CheckBox { Color = Ui.Brand, IsChecked = _ticked.Contains(p.Id), VerticalOptions = LayoutOptions.Center };
            box.CheckedChanged += (_, e) => { if (e.Value) _ticked.Add(paper.Id); else _ticked.Remove(paper.Id); };
            _boxes[p.Id] = box;
            var where = _fileId != null ? "" : p.FileId is Guid f ? " · In file " + _fileNames.GetValueOrDefault(f, "?") : " · Not in a file";
            var row = Ui.Row(new RowData($"{p.Heading} · {DateText.Show(p.Date)}", $"{p.Party} · {p.Subject}{where}", ""), () => Open(paper));
            var line = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            line.Add(box, 0, 0);
            line.Add(row, 1, 0);
            if (rows.Children.Count > 0) rows.Add(Ui.Separator());
            rows.Add(line);
        }
    }

    private void TickAll(bool on)
    {
        if (on) _ticked.UnionWith(_papers.Select(p => p.Id)); else _ticked.Clear();
        foreach (var b in _boxes.Values) b.IsChecked = on;
    }

    private static int SeqOf(string no) => int.TryParse(new string(no.TakeWhile(char.IsAsciiDigit).ToArray()), out var n) ? n : -1;

    /// <summary>Ticks the despatches numbered From–To of one year (304, 304-A … 323), optionally only notices or reminders.</summary>
    private async Task TickRange()
    {
        var fromText = await DisplayPromptAsync("Tick by despatch no.", "From despatch no.", "Next", "Cancel", "e.g. 304", keyboard: Keyboard.Numeric);
        if (!int.TryParse(fromText?.Trim(), out var from)) return;
        var toText = await DisplayPromptAsync("Tick by despatch no.", $"To despatch no. (from {from})", "Next", "Cancel", "e.g. 323", keyboard: Keyboard.Numeric, initialValue: from.ToString());
        if (!int.TryParse(toText?.Trim(), out var to)) return;
        if (to < from) (from, to) = (to, from);
        var yearText = await DisplayPromptAsync("Tick by despatch no.", "Year", "Next", "Cancel", keyboard: Keyboard.Numeric, initialValue: DateTime.Today.Year.ToString());
        if (!int.TryParse(yearText?.Trim(), out var year)) return;
        const string notices = "Show cause notices", reminders = "Reminders", all = "All despatches";
        var kind = await DisplayActionSheet($"Which papers {from}–{to} of {year}?", "Cancel", null, notices, reminders, all);
        if (kind is not (notices or reminders or all)) return;

        var match = _papers.Where(p => !p.IsReceipt && p.Date.Year == year && SeqOf(p.No) is var n && n >= from && n <= to
            && (kind == all || (kind == notices ? p.Kind == DespatchKinds.Notice : p.Kind == DespatchKinds.Reminder))).ToList();
        foreach (var p in match)
        {
            _ticked.Add(p.Id);
            if (_boxes.TryGetValue(p.Id, out var b)) b.IsChecked = true;
        }
        var other = kind == all ? 0 : _papers.Count(p => !p.IsReceipt && p.Date.Year == year && SeqOf(p.No) is var n && n >= from && n <= to) - match.Count;
        await Info($"{match.Count} {kind.ToLowerInvariant()} ticked (despatch no. {from}–{to} of {year})."
            + (other > 0 ? $" {other} other paper(s) in that range were left unticked." : "")
            + $" {_ticked.Count} ticked in all. Press \"{(_fileId == null ? "Put ticked in file…" : "Move ticked to…")}\" when ready.");
    }

    private Task Open(PaperService.Paper p)
    {
        if (p.IsReceipt) return Go(new ReceiptPage(p.Id));
        if (DespatchKinds.IsNotice(p.Kind)) return Go(new NoticePage(p.Id));
        return DakService.FindDespatch(p.Id) is DakDespatch d ? Go(DakForms.Despatch(_unitId, d, null)) : Task.CompletedTask;
    }

    private List<PaperService.Paper> Ticked() => _papers.Where(p => _ticked.Contains(p.Id)).ToList();

    private async Task MoveTicked()
    {
        var ticked = Ticked();
        if (ticked.Count == 0) { await Info("Tick the papers to move first."); return; }
        // All ticked papers of one taxpayer: that taxpayer's files are shown first.
        var taxpayers = ticked.Select(p => p.TaxpayerId).Distinct().ToList();
        var file = await FilePickerPage.Choose(Navigation, _unitId, taxpayers.Count == 1 ? taxpayers[0] : null);
        if (file == null) return;
        await MoveTo(ticked, file);
    }

    private async Task TakeOut()
    {
        var ticked = Ticked();
        if (ticked.Count == 0) { await Info("Tick the papers to take out first."); return; }
        if (!await DisplayAlert(Title, $"Take {ticked.Count} paper(s) out of this file? They will show in Pending to file.", "Take out", "Cancel")) return;
        await MoveTo(ticked, null);
    }

    private async Task MakeTaxpayerFile(List<Guid> taxpayers)
    {
        var names = taxpayers.Select(id => RecordService.FindTaxpayer(id)).OfType<Taxpayer>().ToList();
        var labels = names.Select(t => $"{t.Name} ({_papers.Count(p => p.TaxpayerId == t.Id)} papers)").ToArray();
        var pick = await DisplayActionSheet("Whose papers?", "Cancel", null, labels);
        var i = Array.IndexOf(labels, pick);
        if (i < 0) return;
        var tp = names[i];
        var theirs = _papers.Where(p => p.TaxpayerId == tp.Id).ToList();
        // Their own file if they have one, else make it now.
        var existing = RecordService.Files(_unitId).Where(r => r.File.TaxpayerId == tp.Id).ToList();
        if (existing.Count > 0)
        {
            var file = await FilePickerPage.Choose(Navigation, _unitId, tp.Id);
            if (file != null) await MoveTo(theirs, file);
            return;
        }
        await Go(FileForms.TaxpayerFile(_unitId, null, tp.Id, async id => await MoveTo(theirs, id)));
    }

    private async Task MoveTo(List<PaperService.Paper> papers, Guid? file)
    {
        try
        {
            var moved = PaperService.Move(papers, file);
            _ticked.Clear();
            await Info(file == null ? $"{moved} paper(s) taken out of the file." : $"{moved} paper(s) put in {PaperService.FileLabel(file)}.");
            Redraw();
        }
        catch (Exception ex) { await Info(ex.Message); }
    }
}

/// <summary>"Put in file" / "Move to another file" for one paper (from a notice or receipt screen).</summary>
public static class PaperMoves
{
    public static async Task MoveOne(Page page, Guid unitId, string paperType, Guid paperId, string no, Guid? taxpayerId, Action done)
    {
        var file = await FilePickerPage.Choose(page.Navigation, unitId, taxpayerId);
        if (file == null) return;
        try
        {
            var paper = new PaperService.Paper(paperType, paperId, unitId, "", no, DateTime.Today, "", "", taxpayerId, null);
            PaperService.Move(new[] { paper }, file);
            await page.DisplayAlert("File", $"Put in {PaperService.FileLabel(file)}.", "OK");
            done();
        }
        catch (Exception ex) { await page.DisplayAlert("File", ex.Message, "OK"); }
    }
}
