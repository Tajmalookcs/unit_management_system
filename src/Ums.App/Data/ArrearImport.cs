namespace Ums.App.Data;

/// <summary>Arrear list import for the screens: template download, check (preview) and save, with access checks.</summary>
public static class ArrearImport
{
    public static string TemplateFolder => TaxpayerImport.TemplateFolder;

    /// <summary>Saves the empty template and returns its path.</summary>
    public static string SaveTemplate()
    {
        Directory.CreateDirectory(TemplateFolder);
        var path = Path.Combine(TemplateFolder, "Arrear list import template.xlsx");
        // An older copy may be open in Excel: then save under a new name.
        if (File.Exists(path))
        {
            try { File.Delete(path); }
            catch (IOException) { path = Path.Combine(TemplateFolder, $"Arrear list import template {DateTime.Now:yyyy-MM-dd HHmmss}.xlsx"); }
        }
        ArrearImportCore.WriteTemplate(path);
        Log.Info($"Arrear template saved: {path}");
        return path;
    }

    private static void Guard(Guid unitId)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
    }

    /// <summary>Reads and checks the sheet against the unit. Nothing is saved.</summary>
    public static ArrearImportCore.Plan Check(Guid unitId, string path)
    {
        Guard(unitId);
        var plan = ArrearImportCore.Read(path);
        using var db = Db.Open();
        ArrearImportCore.Compare(db, unitId, plan);
        return plan;
    }

    /// <summary>Saves the checked rows. <paramref name="update"/>: liabilities already in the unit (same taxpayer and order no.) get the file's values.</summary>
    public static ArrearImportCore.Result Apply(Guid unitId, ArrearImportCore.Plan plan, bool update)
    {
        Guard(unitId);
        using var db = Db.Open();
        var result = ArrearImportCore.Apply(db, unitId, plan, update, Auth.CanEdit);
        Log.Info($"Arrear list imported into unit {unitId}: {result}");
        return result;
    }
}
