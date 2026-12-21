using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ums.Data;

/// <summary>
/// Brings an existing database up to date when a new app version adds tables or columns,
/// without touching existing data. New tables are created from the model; new columns are
/// added with ALTER TABLE and a safe default value.
/// </summary>
public static class SchemaUpgrade
{
    public static void Upgrade(UmsDbContext db)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) conn.Open();

        var tables = Query(conn, "SELECT name FROM sqlite_master WHERE type='table'")
            .Select(r => r[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 1. Missing tables (and their indexes), taken from the model's own create script.
        var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in db.Database.GenerateCreateScript().Split(';'))
        {
            var sql = raw.Trim();
            if (sql.StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase))
            {
                var name = Quoted(sql);
                if (name != null && !tables.Contains(name))
                {
                    Execute(conn, sql);
                    created.Add(name);
                }
            }
            else if (sql.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && sql.Contains(" INDEX ", StringComparison.OrdinalIgnoreCase))
            {
                var on = sql.IndexOf(" ON ", StringComparison.OrdinalIgnoreCase);
                var table = on > 0 ? Quoted(sql[on..]) : null;
                if (table != null && created.Contains(table)) Execute(conn, sql);
            }
        }

        // 2. Missing columns in tables that already existed.
        foreach (var entity in db.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table == null || created.Contains(table) || !tables.Contains(table)) continue;
            var columns = Query(conn, $"PRAGMA table_info(\"{table}\")").Select(r => r[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var store = StoreObjectIdentifier.Table(table, null);
            foreach (var prop in entity.GetProperties())
            {
                var column = prop.GetColumnName(store);
                if (column == null || columns.Contains(column)) continue;
                var type = prop.GetColumnType();
                var sql = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {type}";
                if (!prop.IsColumnNullable(store)) sql += " NOT NULL DEFAULT " + DefaultFor(prop.ClrType, type);
                Execute(conn, sql);
            }
        }

        // 3. One-time data fixes (each runs once; a row in Settings records it).
        FixTaxpayerAddresses(conn);
    }

    /// <summary>
    /// The first taxpayer import saved the Address column only on the businesses: give each taxpayer with an empty
    /// address the address of their first business. Runs once.
    /// </summary>
    private static void FixTaxpayerAddresses(DbConnection conn)
    {
        const string key = "Fix.TaxpayerAddressFromBusiness";
        if (Query(conn, $"SELECT 1 FROM \"Settings\" WHERE \"Key\" = '{key}'").Count > 0) return;
        const string firstAddress =
            "SELECT b.\"Address\" FROM \"Businesses\" b WHERE b.\"TaxpayerId\" = \"Taxpayers\".\"Id\" AND b.\"IsDeleted\" = 0 AND b.\"Address\" <> '' ORDER BY b.\"CreatedAt\" LIMIT 1";
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"UPDATE \"Taxpayers\" SET \"Address\" = ({firstAddress}) WHERE \"Address\" = '' AND \"IsDeleted\" = 0 AND EXISTS ({firstAddress})";
        var filled = cmd.ExecuteNonQuery();
        cmd.CommandText = $"INSERT INTO \"Settings\" (\"Key\", \"Value\", \"UpdatedAt\") VALUES ('{key}', '{filled} filled', '{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}')";
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private static string DefaultFor(Type clr, string sqlType)
    {
        var t = Nullable.GetUnderlyingType(clr) ?? clr;
        if (t == typeof(Guid)) return "'00000000-0000-0000-0000-000000000000'";
        if (t == typeof(DateTime)) return "'0001-01-01 00:00:00'";
        if (t == typeof(string)) return "''";
        if (sqlType.Contains("INT", StringComparison.OrdinalIgnoreCase) || sqlType.Contains("REAL", StringComparison.OrdinalIgnoreCase)) return "0";
        return "''";
    }

    private static string? Quoted(string sql)
    {
        var a = sql.IndexOf('"');
        if (a < 0) return null;
        var b = sql.IndexOf('"', a + 1);
        return b > a ? sql[(a + 1)..b] : null;
    }

    private static void Execute(DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static List<string[]> Query(DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var rows = new List<string[]>();
        while (r.Read())
        {
            var row = new string[r.FieldCount];
            for (int i = 0; i < r.FieldCount; i++) row[i] = r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i)) ?? "";
            rows.Add(row);
        }
        return rows;
    }
}
