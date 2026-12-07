using Ums.Core.Models;
using Ums.Data;

namespace Ums.App.Data;

/// <summary>Office settings, saved in the database's Settings table.</summary>
public static class AppSettings
{
    private static readonly Dictionary<string, string> Values = new();

    public static void Load(UmsDbContext db)
    {
        Values.Clear();
        foreach (var s in db.Settings.ToList()) Values[s.Key] = s.Value;
    }

    internal static string Get(string key, string fallback = "") => Values.TryGetValue(key, out var v) ? v : fallback;

    private static void Put(UmsDbContext db, string key, string value)
    {
        Values[key] = value;
        var row = db.Settings.Find(key);
        if (row == null) db.Settings.Add(new Setting { Key = key, Value = value });
        else row.Value = value;
    }

    /// <summary>Saves several settings at once (and notes it in the audit log).</summary>
    public static void Save(IDictionary<string, string> changes)
    {
        using var db = Db.Open();
        foreach (var (k, v) in changes) Put(db, k, v);
        db.Audit("Changed", "Settings", string.Join(", ", changes.Keys));
        db.SaveChanges();
    }

    // ---- Office
    /// <summary>e.g. "Regional Tax Office, Peshawar".</summary>
    public static string OfficeName => Get("OfficeName", "Unit Management System");
    /// <summary>e.g. "Federal Board of Revenue".</summary>
    public static string Department => Get("Department");
    /// <summary>e.g. "Zone-I" or the formation's name.</summary>
    public static string Formation => Get("Formation");
    public static string HeadOfOffice => Get("HeadOfOffice");
    public static string Address => Get("Address");
    public static string City => Get("City");
    public static string Phone => Get("Phone");
    public static string Email => Get("Email");

    /// <summary>Window title: the office name, or the app name before setup.</summary>
    public static string WindowTitle => Get("OfficeName").Trim().Length > 0 ? Get("OfficeName").Trim() : "Unit Management System";

    /// <summary>Shows the office name at the top of the window (after setup or a name change).</summary>
    public static void UpdateWindowTitle()
    {
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window != null) window.Title = WindowTitle;
    }

    /// <summary>Line under the office name in the side menu.</summary>
    public static string MenuSubtitle => string.Join(" · ",
        new[] { Department, Formation }.Where(x => x.Trim().Length > 0));

    public static string LogoInitials
    {
        get
        {
            var initials = string.Concat(OfficeName.Split(new[] { ' ', '-', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => char.IsLetter(w[0])).Take(3).Select(w => char.ToUpperInvariant(w[0])));
            return initials.Length > 0 ? initials : "UMS";
        }
    }
}
