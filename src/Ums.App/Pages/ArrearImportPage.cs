using Ums.App.Data;
using Ums.App.UI;

namespace Ums.App.Pages;

/// <summary>
/// Preview of an arrear list import: what the sheet holds, rows whose taxpayer is not in the unit, duplicates and problems.
/// Nothing is saved until "Import" is pressed.
/// </summary>
public class ArrearImportPage : BasePage
{
    private const string Update = "Update them with the file's values";
    private const string Skip = "Skip them (leave as they are)";
    private const int MaxShown = 100;

    private readonly Guid _unitId;
    private readonly ArrearImportCore.Plan _plan;
    private string _existing = Update;
    private bool _done;

    public ArrearImportPage(Guid unitId, ArrearImportCore.Plan plan) : base("Import arrear list")
    {
        _unitId = unitId;
        _plan = plan;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Import arrear list";

    protected override void Build()
    {
        var p = _plan;
        Add(Ui.H1("Import arrear list"));
        Add(Ui.Small($"{p.FileName} (sheet {p.SheetName}) · into {OfficeService.FindUnit(_unitId)?.Name}. " +
            $"Each row becomes a {ArrearImportCore.TaxType} liability of a taxpayer already in the unit. Nothing is saved until you press Import."));

        Add(Ui.Tiles(
            Ui.Stat("Rows in file", p.RowsInFile.ToString("N0")),
            Ui.Stat("New liabilities", p.NewLiabilities.ToString("N0")),
            Ui.Stat("Demand to import", TaxService.Money(p.TotalDemand)),
            Ui.Stat("Skipped rows", p.SkippedRows.ToString("N0"))));
        if (p.TotalRecovered > 0)
            Add(Ui.Small($"Amount recovered in these rows: {TaxService.Money(p.TotalRecovered)} (saved as payments)."));

        List("Taxpayer not in the unit (skipped: add the taxpayer first, then import again)", p.NotFound, true);
        List("Same number and order no. on several rows (skipped)", p.Duplicates, true);
        List("Rows with problems (skipped)", p.Problems, true);
        List("Please check (imported)", p.Checks, true);
        List("Liabilities already in the unit (same taxpayer and order no.)", p.Existing, false);
        if (p.Existing.Count > 0)
        {
            var picker = Ui.Picker("Already in the unit");
            picker.Items.Add(Update);
            picker.Items.Add(Skip);
            picker.SelectedIndex = _existing == Update ? 0 : 1;
            picker.SelectedIndexChanged += (_, _) => _existing = picker.SelectedItem as string ?? Update;
            Add(Ui.Field("Liabilities already in the unit", picker));
            Add(Ui.Small("Update: demand, order date, appellate status, stayed, remarks and stage are taken from the file. Payments already entered are kept."));
        }
        List("Numbers that lost their leading 0 (corrected)", p.Fixed, false);
        if (p.UnknownColumns.Count > 0)
            Add(Ui.Small("Columns not read: " + string.Join(", ", p.UnknownColumns) + "."));

        if (p.Lines.Count == 0)
        {
            Add(Ui.Card(Ui.Body("There is nothing to import. Fix the rows above (or add the missing taxpayers), then import the file again."), Ui.WarnBg));
            return;
        }
        if (_done) return;
        Add(Ui.Primary($"Import {p.Lines.Count:N0} rows", async (_, _) => await Import()));
        Add(Ui.Secondary("Cancel", async (_, _) => await Navigation.PopAsync()));
    }

    private void List(string title, List<ArrearImportCore.Issue> items, bool warn)
    {
        if (items.Count == 0) return;
        Add(Ui.H2($"{title}: {items.Count:N0}"));
        foreach (var i in items.Take(MaxShown))
            Add(Ui.Row(new RowData($"Row {i.Row}", i.Text, "", null, warn)));
        if (items.Count > MaxShown) Add(Ui.Small($"… and {items.Count - MaxShown:N0} more."));
    }

    private bool _busy;

    private async Task Import()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var update = _existing == Update;
            if (!await DisplayAlert("Import arrear list", $"Import {_plan.Lines.Count:N0} rows into {OfficeService.FindUnit(_unitId)?.Name}?", "Import", "Cancel")) return;
            var result = await Task.Run(() => ArrearImport.Apply(_unitId, _plan, update));
            _done = true;
            await DisplayAlert("Import arrear list", $"Done: {result}.", "OK");
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Arrear import", ex);
            await DisplayAlert("Import arrear list", $"Nothing was saved: {ex.Message}", "OK");
        }
        finally { _busy = false; }
    }
}
