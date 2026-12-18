using Ums.App.Data;
using Ums.App.UI;

namespace Ums.App.Pages;

/// <summary>
/// Preview of a taxpayer import: what the sheet holds, duplicates and problems. Nothing is saved until "Import" is pressed.
/// </summary>
public class TaxpayerImportPage : BasePage
{
    private const string Update = "Update them with the file's values";
    private const string Skip = "Skip them (leave as they are)";
    private const int MaxShown = 100;

    private readonly Guid _unitId;
    private readonly TaxpayerImportCore.Plan _plan;
    private string _existing = Update;
    private bool _done;

    public TaxpayerImportPage(Guid unitId, TaxpayerImportCore.Plan plan) : base("Import taxpayers")
    {
        _unitId = unitId;
        _plan = plan;
    }

    protected override string BarTitle => $"{OfficeService.FindUnit(_unitId)?.Name} › Import taxpayers";

    protected override void Build()
    {
        var p = _plan;
        Add(Ui.H1("Import taxpayers"));
        Add(Ui.Small($"{p.FileName} · into {OfficeService.FindUnit(_unitId)?.Name}. Nothing is saved until you press Import."));

        Add(Ui.Tiles(
            Ui.Stat("Rows in file", p.RowsInFile.ToString("N0")),
            Ui.Stat("New taxpayers", p.NewTaxpayers.ToString("N0")),
            Ui.Stat("New businesses (STRN)", p.NewBusinesses.ToString("N0")),
            Ui.Stat("Skipped rows", p.SkippedRows.ToString("N0"))));

        if (p.ExistingTaxpayers > 0 || p.ExistingBusinesses > 0)
            Add(Ui.Small($"Already in the unit: {p.ExistingTaxpayers:N0} taxpayers (NTN) and {p.ExistingBusinesses:N0} businesses (STRN)."));

        List("Duplicate STRNs in the file (these rows are skipped)", p.DuplicateStrns, true);
        List("Rows with problems (skipped)", p.Problems, true);
        List("Different name or CNIC (imported; please check)", p.Differences, true);
        List("STRNs already in the unit", p.ExistingStrns, false);
        if (p.ExistingStrns.Count > 0 || p.ExistingTaxpayers > 0)
        {
            var picker = Ui.Picker("Already in the unit");
            picker.Items.Add(Update);
            picker.Items.Add(Skip);
            picker.SelectedIndex = _existing == Update ? 0 : 1;
            picker.SelectedIndexChanged += (_, _) => _existing = picker.SelectedItem as string ?? Update;
            Add(Ui.Field("Taxpayers / STRNs already in the unit", picker));
            Add(Ui.Small("Update: the file's values replace the old ones; empty cells keep the old value. New STRNs of a taxpayer already in the unit are always added."));
        }
        List("NTNs with more than one STRN (allowed: one taxpayer, several businesses)", p.SharedNtns, false);

        if (p.Lines.Count == 0)
        {
            Add(Ui.Card(Ui.Body("There is nothing to import. Fix the rows above in Excel, save the file and import it again."), Ui.WarnBg));
            return;
        }
        if (_done) return;
        Add(Ui.Primary($"Import {p.Lines.Count:N0} rows", async (_, _) => await Import()));
        Add(Ui.Secondary("Cancel", async (_, _) => await Navigation.PopAsync()));
    }

    private void List(string title, List<TaxpayerImportCore.Issue> items, bool warn)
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
            if (!await DisplayAlert("Import taxpayers", $"Import {_plan.Lines.Count:N0} rows into {OfficeService.FindUnit(_unitId)?.Name}?", "Import", "Cancel")) return;
            var result = await Task.Run(() => TaxpayerImport.Apply(_unitId, _plan, update));
            _done = true;
            await DisplayAlert("Import taxpayers", $"Done: {result}.", "OK");
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Taxpayer import", ex);
            await DisplayAlert("Import taxpayers", $"Nothing was saved: {ex.Message}", "OK");
        }
        finally { _busy = false; }
    }
}
