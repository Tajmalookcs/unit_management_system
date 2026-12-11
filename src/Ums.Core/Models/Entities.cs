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
    /// <summary>Username of the person who made the record (a Clerk may edit only their own entries).</summary>
    public string CreatedBy { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
}

// ---------------------------------------------------------------- Units

/// <summary>The apps a unit can use. Each unit keeps its own records in each app.</summary>
public static class UnitApps
{
    public const string Dak = "DAK";
    public const string Record = "Record";
    public const string TaxLiability = "Tax Liability";
    public static readonly string[] All = { Dak, Record, TaxLiability };

    /// <summary>Stored in <see cref="Unit.Apps"/> when the Admin unticks every app.</summary>
    public const string NoneMarker = "-";

    /// <summary>The apps a unit uses (empty value = all apps, for units made before apps could be chosen).</summary>
    public static List<string> Of(Unit unit)
    {
        if (string.IsNullOrWhiteSpace(unit.Apps)) return All.ToList();
        if (unit.Apps == NoneMarker) return new List<string>();
        var chosen = unit.Apps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return All.Where(chosen.Contains).ToList();
    }

    public static string Join(IEnumerable<string> apps)
    {
        var list = All.Where(apps.Contains).ToList();
        return list.Count == 0 ? NoneMarker : string.Join(",", list);
    }

    public static string Describe(string app) => app switch
    {
        Dak => "Receipt and despatch registers of letters.",
        Record => "Files register: where each file is and who has it.",
        TaxLiability => "Taxpayers, tax liabilities per tax year, payments and recovery.",
        _ => ""
    };
}

/// <summary>A unit of the office, e.g. Unit-05. Each unit uses the apps ticked for it (DAK, Record, Tax Liability).</summary>
public class Unit : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Short code used in numbers and reports, e.g. U05.</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>Not used any more (first build treated DAK / Record / Tax Liability as units). Kept so old databases still open.</summary>
    public string Kind { get; set; } = string.Empty;
    /// <summary>Apps this unit uses, comma separated (see <see cref="UnitApps"/>).</summary>
    public string Apps { get; set; } = string.Empty;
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
    /// <summary>Officer of a unit: edits or deletes any entry in their units and sees their reports.</summary>
    public const string Officer = "Officer";
    /// <summary>Clerk / staff of a unit: adds entries and edits only their own.</summary>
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

// ---------------------------------------------------------------- Taxpayers (shared by Record and Tax Liability)

/// <summary>A taxpayer of one unit. At least one of CNIC, NTN or STRN is required.</summary>
public class Taxpayer : BaseEntity
{
    public Guid UnitId { get; set; }
    /// <summary>13 digits, stored without dashes.</summary>
    public string Cnic { get; set; } = string.Empty;
    public string Ntn { get; set; } = string.Empty;
    /// <summary>13 digits.</summary>
    public string Strn { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string BusinessName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    /// <summary>Free text, e.g. Active, Inactive, Non-filer.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>CNIC / NTN / STRN that are filled in, for lists.</summary>
    public string Numbers => string.Join(" · ", new[]
    {
        Cnic.Length > 0 ? "CNIC " + Cnic : "",
        Ntn.Length > 0 ? "NTN " + Ntn : "",
        Strn.Length > 0 ? "STRN " + Strn : ""
    }.Where(x => x.Length > 0));
}

// ---------------------------------------------------------------- Record (files)

public static class FileTypes
{
    public const string Misc = "Misc. file";
    public const string Taxpayer = "Taxpayer file";
}

/// <summary>A file of one unit: a Misc. file (title) or a Taxpayer file (linked taxpayer).</summary>
public class OfficeFile : BaseEntity
{
    public Guid UnitId { get; set; }
    public string FileNo { get; set; } = string.Empty;
    public string FileType { get; set; } = FileTypes.Misc;
    /// <summary>Misc. file: title / subject.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>Taxpayer file: the taxpayer.</summary>
    public Guid? TaxpayerId { get; set; }
    /// <summary>Free text: status of a Misc. file, or Short File Status of a Taxpayer file.</summary>
    public string Status { get; set; } = string.Empty;
}

/// <summary>A file given to someone; open until it is returned.</summary>
public class FileMovement : BaseEntity
{
    public Guid FileId { get; set; }
    /// <summary>Who took the file (name / designation / section).</summary>
    public string TakenBy { get; set; } = string.Empty;
    public DateTime TakenOn { get; set; } = DateTime.Today;
    public string Remarks { get; set; } = string.Empty;
    public DateTime? ReturnedOn { get; set; }
    public string ReturnRemarks { get; set; } = string.Empty;
}

// ---------------------------------------------------------------- DAK (receipt / despatch)

public static class DakStatus
{
    public const string Pending = "Pending";
    public const string Disposed = "Disposed";
    public static readonly string[] All = { Pending, Disposed };
}

public static class DakModes
{
    public const string Courier = "Courier";
    public static readonly string[] All = { "By hand", "Post", Courier, "Email", "Other" };
}

/// <summary>A letter received by a unit. Diary no. is a plain number like 332, counting from 1 every 1 January.</summary>
public class DakReceipt : BaseEntity
{
    public Guid UnitId { get; set; }
    public int Year { get; set; }
    /// <summary>Running number within the unit and year (the last part of the diary no.).</summary>
    public int Seq { get; set; }
    public string DiaryNo { get; set; } = string.Empty;
    public DateTime ReceivedOn { get; set; } = DateTime.Today;
    /// <summary>Office or person the letter came from.</summary>
    public string From { get; set; } = string.Empty;
    public string LetterNo { get; set; } = string.Empty;
    public DateTime? LetterDate { get; set; }
    public string Subject { get; set; } = string.Empty;
    public Guid? TaxpayerId { get; set; }
    public string MarkedTo { get; set; } = string.Empty;
    public string Status { get; set; } = DakStatus.Pending;
    public string Remarks { get; set; } = string.Empty;
    /// <summary>Scanned copy, stored in the app's "scans" folder (file name only).</summary>
    public string ScanFile { get; set; } = string.Empty;
}

/// <summary>A letter sent by a unit. Despatch no. is a plain number like 332, counting from 1 every 1 January.</summary>
public class DakDespatch : BaseEntity
{
    public Guid UnitId { get; set; }
    public int Year { get; set; }
    public int Seq { get; set; }
    public string DespatchNo { get; set; } = string.Empty;
    public DateTime SentOn { get; set; } = DateTime.Today;
    public string To { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Mode { get; set; } = "By hand";
    public Guid? TaxpayerId { get; set; }
    /// <summary>The receipt this letter answers (optional).</summary>
    public Guid? ReceiptId { get; set; }
    public string Remarks { get; set; } = string.Empty;
    public string ScanFile { get; set; } = string.Empty;
}

// ---------------------------------------------------------------- Tax Liability

public static class TaxTypes
{
    public static readonly string[] All = { "Income Tax", "Sales Tax", "FED", "Withholding", "Other" };
}

public static class RecoveryStages
{
    public static readonly string[] All =
        { "Demand raised", "Notice issued", "Appeal pending", "Stay granted", "Attachment", "Recovered", "Written off" };
}

/// <summary>A tax demand against a taxpayer of the unit. Balance = Amount − payments (worked out, not stored).</summary>
public class Liability : BaseEntity
{
    public Guid UnitId { get; set; }
    public Guid TaxpayerId { get; set; }
    public int TaxYear { get; set; }
    public string TaxType { get; set; } = "Income Tax";
    public string OrderNo { get; set; } = string.Empty;
    public DateTime? OrderDate { get; set; }
    public string Section { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Stage { get; set; } = "Demand raised";
    public string Remarks { get; set; } = string.Empty;
}

/// <summary>A payment against a liability (CPR = computerised payment receipt).</summary>
public class LiabilityPayment : BaseEntity
{
    public Guid LiabilityId { get; set; }
    public string CprNo { get; set; } = string.Empty;
    public DateTime PaidOn { get; set; } = DateTime.Today;
    public decimal Amount { get; set; }
    public string Remarks { get; set; } = string.Empty;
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
