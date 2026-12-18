namespace Ums.App.Data;

/// <summary>Taxpayer import for the screens: template download, check (preview) and save, with access checks.</summary>
public static class TaxpayerImport
{
    /// <summary>Folder where the template is saved: Documents\UMS Templates.</summary>
    public static string TemplateFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UMS Templates");

    /// <summary>Saves the empty template and returns its path.</summary>
    public static string SaveTemplate()
    {
        Directory.CreateDirectory(TemplateFolder);
        var path = Path.Combine(TemplateFolder, "Taxpayers import template.xlsx");
        // An older copy may be open in Excel: then save under a new name.
        if (File.Exists(path))
        {
            try { File.Delete(path); }
            catch (IOException) { path = Path.Combine(TemplateFolder, $"Taxpayers import template {DateTime.Now:yyyy-MM-dd HHmmss}.xlsx"); }
        }
        TaxpayerImportCore.WriteTemplate(path);
        Log.Info($"Taxpayer template saved: {path}");
        return path;
    }

    private static void Guard(Guid unitId)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
    }

    /// <summary>Reads and checks the sheet against the unit. Nothing is saved.</summary>
    public static TaxpayerImportCore.Plan Check(Guid unitId, string path)
    {
        Guard(unitId);
        var plan = TaxpayerImportCore.Read(path);
        using var db = Db.Open();
        TaxpayerImportCore.Compare(db, unitId, plan);
        return plan;
    }

    /// <summary>Saves the checked rows. <paramref name="update"/>: STRNs / NTNs already in the unit get the file's values.</summary>
    public static TaxpayerImportCore.Result Apply(Guid unitId, TaxpayerImportCore.Plan plan, bool update)
    {
        Guard(unitId);
        using var db = Db.Open();
        var result = TaxpayerImportCore.Apply(db, unitId, plan, update, Auth.CanEdit);
        Log.Info($"Taxpayers imported into unit {unitId}: {result}");
        return result;
    }
}
