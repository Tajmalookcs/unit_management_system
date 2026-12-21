using Microsoft.EntityFrameworkCore;
using Ums.Core.Models;

namespace Ums.App.Data;

/// <summary>Tax Liability app: liabilities (demands) of the unit's taxpayers, payments and the balance.</summary>
public static class TaxService
{
    private static bool Has(string text, string search) => text.Contains(search, StringComparison.OrdinalIgnoreCase);
    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    private static void Guard(Guid unitId, BaseEntity? existing)
    {
        var unit = OfficeService.FindUnit(unitId) ?? throw new InvalidOperationException("Unit not found.");
        if (!Auth.CanSee(unit)) throw new InvalidOperationException("You don't have access to this unit.");
        if (existing != null && !Auth.CanEdit(existing))
            throw new InvalidOperationException("A Clerk can change only the entries they made. Ask the unit's Officer.");
    }

    /// <summary>Reads an amount typed by the user ("1,25,000" or "125000.50").</summary>
    public static bool TryAmount(string text, out decimal amount)
    {
        var clean = text.Replace(",", "").Replace("Rs", "", StringComparison.OrdinalIgnoreCase).Trim();
        return decimal.TryParse(clean, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>Money as shown on screen, e.g. "Rs 125,000".</summary>
    public static string Money(decimal amount) => $"Rs {amount:N0}";

    // ---------------------------------------------------------------- reading

    /// <summary>A liability with its taxpayer, what has been paid, and the balance.</summary>
    public record Row(Liability Liability, Taxpayer? Taxpayer, decimal Paid)
    {
        public decimal Balance => Liability.Amount - Paid;
        public bool FullyPaid => Balance <= 0;
        public string TaxpayerName => Taxpayer?.Name ?? "(taxpayer deleted)";
    }

    public static class Filters
    {
        public const string All = "All liabilities";
        public const string Outstanding = "Outstanding";
        public const string FullyPaid = "Fully paid";
        public static readonly string[] List = { All, Outstanding, FullyPaid };
        public const string AnyYear = "All tax years";
        public const string AnyType = "All tax types";
        public const string AnyStage = "All stages";
    }

    public record Query(string Search = "", string Show = Filters.All, string Year = Filters.AnyYear,
        string Type = Filters.AnyType, string Stage = Filters.AnyStage, Guid? TaxpayerId = null);

    public static List<Row> Rows(Guid unitId, Query? query = null)
    {
        query ??= new Query();
        using var db = Db.Open();
        var q = db.Liabilities.AsNoTracking().Where(l => l.UnitId == unitId);
        if (query.TaxpayerId is Guid tid) q = q.Where(l => l.TaxpayerId == tid);
        if (int.TryParse(query.Year, out var year)) q = q.Where(l => l.TaxYear == year);
        if (query.Type != Filters.AnyType) q = q.Where(l => l.TaxType == query.Type);
        if (query.Stage != Filters.AnyStage) q = q.Where(l => l.Stage == query.Stage);
        var list = q.ToList();

        var ids = list.Select(l => l.Id).ToList();
        var paid = db.Payments.AsNoTracking().Where(p => ids.Contains(p.LiabilityId)).ToList()
            .GroupBy(p => p.LiabilityId).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var taxpayers = db.Taxpayers.AsNoTracking().Where(t => t.UnitId == unitId).ToDictionary(t => t.Id);

        var rows = list.Select(l => new Row(l, taxpayers.GetValueOrDefault(l.TaxpayerId), paid.GetValueOrDefault(l.Id))).ToList();
        rows = query.Show switch
        {
            Filters.Outstanding => rows.Where(r => !r.FullyPaid).ToList(),
            Filters.FullyPaid => rows.Where(r => r.FullyPaid).ToList(),
            _ => rows
        };

        var search = query.Search.Trim();
        if (search.Length > 0)
        {
            var digits = Digits(search);
            rows = rows.Where(r => Has(r.TaxpayerName, search) || Has(r.Liability.OrderNo, search) || Has(r.Liability.Section, search)
                || (r.Taxpayer != null && (Has(r.Taxpayer.BusinessName, search) || Has(r.Taxpayer.Ntn, search)
                    || (digits.Length > 0 && (r.Taxpayer.Cnic.Contains(digits) || r.Taxpayer.Strn.Contains(digits)))))).ToList();
        }
        return rows.OrderByDescending(r => r.Liability.TaxYear).ThenBy(r => r.TaxpayerName).ToList();
    }

    public static Row? Find(Guid liabilityId)
    {
        using var db = Db.Open();
        var l = db.Liabilities.AsNoTracking().FirstOrDefault(x => x.Id == liabilityId);
        if (l == null) return null;
        var paid = db.Payments.AsNoTracking().Where(p => p.LiabilityId == liabilityId).ToList().Sum(p => p.Amount);
        return new Row(l, db.Taxpayers.AsNoTracking().FirstOrDefault(t => t.Id == l.TaxpayerId), paid);
    }

    public static List<LiabilityPayment> PaymentsOf(Guid liabilityId)
    {
        using var db = Db.Open();
        return db.Payments.AsNoTracking().Where(p => p.LiabilityId == liabilityId).ToList()
            .OrderBy(p => p.PaidOn).ThenBy(p => p.CreatedAt).ToList();
    }

    /// <summary>Tax years used in the unit (for the filter), newest first.</summary>
    public static List<int> Years(Guid unitId)
    {
        using var db = Db.Open();
        return db.Liabilities.Where(l => l.UnitId == unitId).Select(l => l.TaxYear).Distinct().ToList()
            .OrderByDescending(y => y).ToList();
    }

    public record Totals(int Count, int Outstanding, decimal Demand, decimal Paid)
    {
        public decimal Balance => Demand - Paid;
    }

    public static Totals TotalsOf(IEnumerable<Row> rows)
    {
        var list = rows.ToList();
        return new Totals(list.Count, list.Count(r => !r.FullyPaid), list.Sum(r => r.Liability.Amount), list.Sum(r => r.Paid));
    }

    public static Totals UnitTotals(Guid unitId) => TotalsOf(Rows(unitId));

    // ---------------------------------------------------------------- liabilities

    public record LiabilityInput(Guid TaxpayerId, Guid? BusinessId, string TaxYear, string TaxType, string OrderNo, DateTime? OrderDate,
        string Section, string Amount, string Stage, string Remarks,
        string AppellateStatus = "", bool Stayed = false, string Recoverability = "");

    public static Guid SaveLiability(Guid unitId, Guid? id, LiabilityInput x)
    {
        if (!int.TryParse(x.TaxYear.Trim(), out var year) || year < 1980 || year > DateTime.Today.Year + 1)
            throw new InvalidOperationException("Please enter the tax year, e.g. 2024.");
        if (!TryAmount(x.Amount, out var amount) || amount <= 0)
            throw new InvalidOperationException("Please enter the amount of the demand.");
        using var db = Db.Open();
        if (!db.Taxpayers.Any(t => t.Id == x.TaxpayerId && t.UnitId == unitId))
            throw new InvalidOperationException("Please choose the taxpayer.");
        if (x.BusinessId is Guid bid && !db.Businesses.Any(b => b.Id == bid && b.TaxpayerId == x.TaxpayerId))
            throw new InvalidOperationException("The business (STRN) chosen belongs to another taxpayer. Choose one of this taxpayer's businesses, or \"Taxpayer as a whole\".");
        Liability? row = id is Guid existing ? db.Liabilities.Find(existing) ?? throw new InvalidOperationException("Liability not found.") : null;
        Guard(unitId, row);
        if (row == null)
        {
            row = new Liability { UnitId = unitId };
            db.Liabilities.Add(row);
        }
        row.TaxpayerId = x.TaxpayerId;
        row.BusinessId = x.BusinessId;
        row.TaxYear = year;
        row.TaxType = x.TaxType.Trim().Length > 0 ? x.TaxType.Trim() : TaxTypes.All[0];
        row.OrderNo = x.OrderNo.Trim();
        row.OrderDate = x.OrderDate?.Date;
        row.Section = x.Section.Trim();
        row.Amount = amount;
        row.Stage = x.Stage.Trim().Length > 0 ? x.Stage.Trim() : RecoveryStages.All[0];
        row.Remarks = x.Remarks.Trim();
        row.AppellateStatus = x.AppellateStatus.Trim();
        row.Stayed = x.Stayed;
        row.Recoverability = RecoverabilityTypes.All.Contains(x.Recoverability) ? x.Recoverability : "";
        db.SaveChanges();
        return row.Id;
    }

    public static string? DeleteLiability(Guid id)
    {
        using var db = Db.Open();
        var row = db.Liabilities.Find(id);
        if (row == null) return "Liability not found.";
        Guard(row.UnitId, row);
        db.Liabilities.Remove(row); // soft delete, payments with it
        foreach (var p in db.Payments.Where(p => p.LiabilityId == id)) db.Payments.Remove(p);
        db.SaveChanges();
        return null;
    }

    // ---------------------------------------------------------------- payments

    public static void SavePayment(Guid liabilityId, Guid? id, string cprNo, DateTime paidOn, string amountText, string remarks)
    {
        if (cprNo.Trim().Length == 0) throw new InvalidOperationException("Please enter the CPR no.");
        if (!TryAmount(amountText, out var amount) || amount <= 0) throw new InvalidOperationException("Please enter the amount paid.");
        using var db = Db.Open();
        var liability = db.Liabilities.Find(liabilityId) ?? throw new InvalidOperationException("Liability not found.");
        LiabilityPayment? row = id is Guid existing ? db.Payments.Find(existing) ?? throw new InvalidOperationException("Payment not found.") : null;
        Guard(liability.UnitId, row);
        var cpr = cprNo.Trim();
        var lower = cpr.ToLowerInvariant();
        var unitLiabilities = db.Liabilities.Where(l => l.UnitId == liability.UnitId).Select(l => l.Id).ToList();
        if (db.Payments.Where(p => unitLiabilities.Contains(p.LiabilityId) && p.Id != id).AsEnumerable().Any(p => p.CprNo.ToLowerInvariant() == lower))
            throw new InvalidOperationException($"CPR no. {cpr} is already entered in this unit.");
        if (row == null)
        {
            row = new LiabilityPayment { LiabilityId = liabilityId };
            db.Payments.Add(row);
        }
        row.CprNo = cpr;
        row.PaidOn = paidOn.Date;
        row.Amount = amount;
        row.Remarks = remarks.Trim();
        db.SaveChanges();
    }

    public static string? DeletePayment(Guid id)
    {
        using var db = Db.Open();
        var row = db.Payments.Find(id);
        if (row == null) return "Payment not found.";
        var liability = db.Liabilities.Find(row.LiabilityId);
        if (liability != null) Guard(liability.UnitId, row);
        db.Payments.Remove(row);
        db.SaveChanges();
        return null;
    }
}
