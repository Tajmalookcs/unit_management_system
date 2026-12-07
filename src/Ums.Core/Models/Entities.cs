namespace Ums.Core.Models;

/// <summary>
/// Fields every record carries (see docs/PROJECT.md, section 4).
/// GUID keys and time stamps keep the later move to a shared LAN database simple.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>The PC that created the record (needed once several PCs share one database).</summary>
    public string DeviceId { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
}

// ---------------------------------------------------------------- Units

/// <summary>Which module a unit's screens belong to.</summary>
public static class UnitKinds
{
    public const string Dak = "DAK";
    public const string Record = "Record";
    public const string TaxLiability = "Tax Liability";
    public const string Other = "Other";
    public static readonly string[] All = { Dak, Record, TaxLiability, Other };
}

/// <summary>A unit (section) of the office, e.g. DAK, Record, Tax Liability.</summary>
public class Unit : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Short code used in numbers and reports, e.g. DAK, REC, TAX.</summary>
    public string Code { get; set; } = string.Empty;
    public string Kind { get; set; } = UnitKinds.Other;
    public string Description { get; set; } = string.Empty;
    /// <summary>Officer in charge of the unit (free text for now).</summary>
    public string InCharge { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---------------------------------------------------------------- People

public static class Roles
{
    /// <summary>Sees and manages everything, including users, units and settings.</summary>
    public const string Admin = "Admin";
    /// <summary>Officer of a unit: sees and approves the work of their unit.</summary>
    public const string Officer = "Officer";
    /// <summary>Clerk / staff of a unit: enters the unit's records.</summary>
    public const string Clerk = "Clerk";
    public static readonly string[] All = { Admin, Officer, Clerk };
}

/// <summary>A person who can log in. Passwords are stored only as a salted hash.</summary>
public class User : BaseEntity
{
    /// <summary>Login name, stored in lower case.</summary>
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    /// <summary>e.g. Assistant Commissioner, Inspector, UDC.</summary>
    public string Designation { get; set; } = string.Empty;
    public string Role { get; set; } = Roles.Clerk;
    /// <summary>Old single-unit field (first build). Units now live in <see cref="UserUnit"/>; kept only to move old data.</summary>
    public Guid? UnitId { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Hash of the "remember me" token kept on this PC (empty = not remembered).</summary>
    public string RememberTokenHash { get; set; } = string.Empty;
    public DateTime? LastLogin { get; set; }
}

/// <summary>A unit a user works in. One user can be in charge of several units.</summary>
public class UserUnit
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public Guid UnitId { get; set; }
}

// ---------------------------------------------------------------- System

/// <summary>One line in the audit log: who changed what, and when. Written automatically on every save.</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.Now;
    public string UserName { get; set; } = string.Empty;
    /// <summary>Added, Changed or Deleted (or Login / Logout).</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Kind of record, e.g. Unit, User.</summary>
    public string Entity { get; set; } = string.Empty;
    public Guid? EntityId { get; set; }
    /// <summary>Short readable description, e.g. the unit's name.</summary>
    public string Details { get; set; } = string.Empty;
}

/// <summary>Office settings (name, address...) kept as key / value pairs.</summary>
public class Setting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
