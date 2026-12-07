using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>Logins: users, passwords (salted PBKDF2 hash), "remember me" and the current session.</summary>
public static class Auth
{
    public static User? Current { get; private set; }
    public static bool IsAdmin => Current?.Role == Roles.Admin;
    public static string CurrentName => Current == null ? "" : (Current.DisplayName.Length > 0 ? Current.DisplayName : Current.Username);

    /// <summary>Units the logged-in user works in (loaded at login).</summary>
    public static IReadOnlyList<Guid> MyUnitIds { get; private set; } = Array.Empty<Guid>();

    /// <summary>The unit the user is working in now (chosen after login). Null for the Admin's office view.</summary>
    public static Guid? ActiveUnitId { get; set; }

    /// <summary>True if the logged-in user may open this unit: the Admin sees every unit, others only their own units.</summary>
    public static bool CanSee(Unit unit) => IsAdmin || MyUnitIds.Contains(unit.Id);

    /// <summary>Admin and Officer may change any entry; a Clerk only the entries they made.</summary>
    public static bool CanEdit(BaseEntity record) =>
        Current != null && (IsAdmin || Current.Role == Roles.Officer || record.CreatedBy == Current.Username);

    /// <summary>Reports are for the Admin and Officers.</summary>
    public static bool CanSeeReports => Current != null && (IsAdmin || Current.Role == Roles.Officer);

    /// <summary>Units a user works in.</summary>
    public static List<Guid> UnitIdsOf(Guid userId)
    {
        using var db = Db.Open();
        return db.UserUnits.AsNoTracking().Where(x => x.UserId == userId).Select(x => x.UnitId).ToList();
    }

    /// <summary>Units of every user (for the Users list).</summary>
    public static ILookup<Guid, Guid> AllUserUnits()
    {
        using var db = Db.Open();
        return db.UserUnits.AsNoTracking().ToList().ToLookup(x => x.UserId, x => x.UnitId);
    }

    private static void StartSession(User u)
    {
        Current = u;
        MyUnitIds = UnitIdsOf(u.Id);
        ActiveUnitId = null;
    }

    /// <summary>Replaces a user's units (Admins need none: they see all units).</summary>
    private static void SetUnits(Ums.Data.UmsDbContext db, User u, IEnumerable<Guid> unitIds)
    {
        var wanted = u.Role == Roles.Admin ? new HashSet<Guid>() : unitIds.ToHashSet();
        var existing = db.UserUnits.Where(x => x.UserId == u.Id).ToList();
        foreach (var x in existing.Where(x => !wanted.Contains(x.UnitId))) db.UserUnits.Remove(x);
        foreach (var id in wanted.Where(id => existing.All(x => x.UnitId != id)))
            db.UserUnits.Add(new UserUnit { UserId = u.Id, UnitId = id });
        var names = db.Units.Where(x => wanted.Contains(x.Id)).Select(x => x.Name).ToList();
        db.Audit("Units", "User", $"{u.DisplayName} (@{u.Username}): " + (names.Count > 0 ? string.Join(", ", names) : u.Role == Roles.Admin ? "all units (Admin)" : "no unit"));
    }

    private const int Iterations = 100_000;
    private const string PrefUser = "remember_user";
    private const string PrefToken = "remember_token";
    private const string PrefLastName = "last_username";

    public static string LastUsername => Preferences.Default.Get(PrefLastName, "");

    // ---------------------------------------------------------------- hashing

    private static (string Hash, string Salt) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    private static bool Verify(User u, string password)
    {
        try
        {
            var salt = Convert.FromBase64String(u.PasswordSalt);
            var expected = Convert.FromBase64String(u.PasswordHash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    private static string Sha(string token) => Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static string Normalize(string username) => username.Trim().ToLowerInvariant();

    public static string? CheckPassword(string password) =>
        password.Length < 4 ? "Password must be at least 4 characters." : null;

    // ---------------------------------------------------------------- users

    public static bool AnyUsers()
    {
        using var db = Db.Open();
        return db.Users.Any();
    }

    public static List<User> Users()
    {
        using var db = Db.Open();
        return db.Users.AsNoTracking().ToList().OrderBy(u => u.Role).ThenBy(u => u.Username).ToList();
    }

    public static User CreateUser(string username, string displayName, string role, string password, string designation = "", IEnumerable<Guid>? unitIds = null)
    {
        var name = Normalize(username);
        if (name.Length == 0) throw new InvalidOperationException("Please enter a username.");
        if (name.Any(char.IsWhiteSpace)) throw new InvalidOperationException("Username can't contain spaces.");
        var bad = CheckPassword(password);
        if (bad != null) throw new InvalidOperationException(bad);

        using var db = Db.Open();
        var units = (unitIds ?? Array.Empty<Guid>()).ToList();
        if (role != Roles.Admin && units.Count == 0) throw new InvalidOperationException("Please tick at least one unit for this user.");
        if (db.Users.Any(u => u.Username == name)) throw new InvalidOperationException("This username is already taken.");
        var (hash, salt) = HashPassword(password);
        var user = new User
        {
            Username = name,
            DisplayName = displayName.Trim().Length > 0 ? displayName.Trim() : username.Trim(),
            Designation = designation.Trim(),
            Role = role,
            PasswordHash = hash,
            PasswordSalt = salt
        };
        db.Users.Add(user);
        SetUnits(db, user, units);
        db.SaveChanges();
        return user;
    }

    /// <summary>Changes name, designation, role, units and active state. Keeps at least one active admin.</summary>
    public static void UpdateUser(Guid id, string displayName, string designation, string role, IEnumerable<Guid> unitIds, bool active)
    {
        using var db = Db.Open();
        var u = db.Users.Find(id) ?? throw new InvalidOperationException("User not found.");
        bool losesAdmin = u.Role == Roles.Admin && u.IsActive && (role != Roles.Admin || !active);
        if (losesAdmin && db.Users.Count(x => x.Role == Roles.Admin && x.IsActive) <= 1)
            throw new InvalidOperationException("There must always be at least one active Admin.");
        if (Current?.Id == id && !active) throw new InvalidOperationException("You can't switch off your own account.");
        u.DisplayName = displayName.Trim().Length > 0 ? displayName.Trim() : u.Username;
        var units = unitIds.ToList();
        if (role != Roles.Admin && units.Count == 0) throw new InvalidOperationException("Please tick at least one unit for this user.");
        u.Designation = designation.Trim();
        u.Role = role;
        u.IsActive = active;
        if (!active) u.RememberTokenHash = "";
        SetUnits(db, u, units);
        db.SaveChanges();
    }

    /// <summary>Admin sets a new password for a user (e.g. a clerk who forgot it).</summary>
    public static void ResetPassword(Guid id, string newPassword)
    {
        var bad = CheckPassword(newPassword);
        if (bad != null) throw new InvalidOperationException(bad);
        using var db = Db.Open();
        var u = db.Users.Find(id) ?? throw new InvalidOperationException("User not found.");
        (u.PasswordHash, u.PasswordSalt) = HashPassword(newPassword);
        u.RememberTokenHash = ""; // must log in again with the new password
        db.SaveChanges();
    }

    /// <summary>The logged-in user changes their own password. Returns an error message or null.</summary>
    public static string? ChangePassword(string current, string newPassword, string confirm)
    {
        if (Current == null) return "Not logged in.";
        if (newPassword != confirm) return "The new passwords don't match.";
        var bad = CheckPassword(newPassword);
        if (bad != null) return bad;
        using var db = Db.Open();
        var u = db.Users.Find(Current.Id);
        if (u == null || !Verify(u, current)) return "Current password is wrong.";
        (u.PasswordHash, u.PasswordSalt) = HashPassword(newPassword);
        db.SaveChanges();
        Current = u;
        return null;
    }

    // ---------------------------------------------------------------- session

    /// <summary>Checks the password and starts a session. Returns an error message or null.</summary>
    public static string? Login(string username, string password, bool remember)
    {
        var name = Normalize(username);
        using var db = Db.Open();
        var u = db.Users.FirstOrDefault(x => x.Username == name);
        if (u == null || !Verify(u, password)) return "Wrong username or password.";
        if (!u.IsActive) return "This account is switched off. Ask the Admin.";

        u.LastLogin = DateTime.Now;
        db.Audit("Login", "User", $"{u.DisplayName} (@{u.Username})");
        if (remember)
        {
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            u.RememberTokenHash = Sha(token);
            Preferences.Default.Set(PrefUser, u.Id.ToString());
            Preferences.Default.Set(PrefToken, token);
        }
        else
        {
            Forget();
        }
        db.SaveChanges();
        Preferences.Default.Set(PrefLastName, u.Username);
        StartSession(u);
        Log.Info($"Login: {u.Username} ({u.Role})");
        return null;
    }

    /// <summary>Logs in automatically when "Remember me" was ticked on this device.</summary>
    public static bool TryAutoLogin()
    {
        try
        {
            var id = Preferences.Default.Get(PrefUser, "");
            var token = Preferences.Default.Get(PrefToken, "");
            if (id.Length == 0 || token.Length == 0 || !Guid.TryParse(id, out var guid)) return false;
            using var db = Db.Open();
            var u = db.Users.Find(guid);
            if (u == null || !u.IsActive || u.RememberTokenHash.Length == 0 || u.RememberTokenHash != Sha(token))
            {
                Forget();
                return false;
            }
            u.LastLogin = DateTime.Now;
            db.Audit("Login", "User", $"{u.DisplayName} (@{u.Username}), remembered on this PC");
            db.SaveChanges();
            StartSession(u);
            Log.Info($"Auto login: {u.Username}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Auto login", ex);
            return false;
        }
    }

    public static void Logout()
    {
        if (Current != null)
        {
            using var db = Db.Open();
            var u = db.Users.Find(Current.Id);
            if (u != null) u.RememberTokenHash = "";
            db.Audit("Logout", "User", $"{Current.DisplayName} (@{Current.Username})");
            db.SaveChanges();
        }
        Forget();
        Current = null;
        MyUnitIds = Array.Empty<Guid>();
        ActiveUnitId = null;
    }

    /// <summary>Developer reset: forgets the logged-in user and "remember me" without touching the database.</summary>
    public static void ResetSession()
    {
        Forget();
        Preferences.Default.Remove(PrefLastName);
        Current = null;
        MyUnitIds = Array.Empty<Guid>();
        ActiveUnitId = null;
    }

    private static void Forget()
    {
        Preferences.Default.Remove(PrefUser);
        Preferences.Default.Remove(PrefToken);
    }
}
