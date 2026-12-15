using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Data;

/// <summary>
/// Автоматично обновяване на съществуваща база данни (PostgreSQL или SQLite) при нова версия на сайта.
/// EnsureCreated() създава таблиците само в празна база, затова тук:
///  1) взимаме скрипта, с който EF Core би създал цялата база за текущия код;
///  2) създаваме таблиците, които липсват (с индексите им);
///  3) добавяме колоните, които липсват в съществуващите таблици.
/// Нищо не се изтрива — регистрираните потребители, отзивите и т.н. остават.
/// </summary>
public static class SchemaUpgrader
{
    public static async Task UpgradeAsync(ApplicationDbContext context, bool isPostgres, ILogger logger)
    {
        var script = context.Database.GenerateCreateScript();
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();
        try
        {
            var existingTables = await ReadTablesAsync(connection, isPostgres);
            var columnsCache = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> ColumnsOf(string table)
            {
                if (!columnsCache.TryGetValue(table, out var cols))
                {
                    cols = ReadColumnsAsync(connection, isPostgres, table).GetAwaiter().GetResult();
                    columnsCache[table] = cols;
                }
                return cols;
            }

            var statements = Plan(script, t => existingTables.Contains(t), ColumnsOf, isPostgres);
            foreach (var sql in statements)
            {
                logger.LogInformation("Обновяване на базата: {Sql}", FirstLine(sql));
                await using var cmd = connection.CreateCommand();
                cmd.CommandText = sql;
                await cmd.ExecuteNonQueryAsync();
            }
            if (statements.Count > 0)
                logger.LogInformation("Базата данни е обновена ({Count} промени). Данните са запазени.", statements.Count);
        }
        finally
        {
            await connection.CloseAsync();
        }
    }

    /// <summary>Чиста функция (без база) — какви SQL команди са нужни. Отделена, за да може да се тества.</summary>
    public static List<string> Plan(string createScript, Func<string, bool> tableExists, Func<string, HashSet<string>> columnsOf, bool isPostgres)
    {
        var result = new List<string>();
        var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var statements = Regex.Split(createScript, @";\s*(?:\r?\n|$)")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0 && !s.StartsWith("--"))
            .ToList();

        foreach (var statement in statements)
        {
            var table = Regex.Match(statement, @"^CREATE TABLE (?:IF NOT EXISTS )?""([^""]+)""", RegexOptions.IgnoreCase);
            if (table.Success)
            {
                var name = table.Groups[1].Value;
                if (!tableExists(name))
                {
                    result.Add(statement);
                    created.Add(name);
                    continue;
                }

                var existing = columnsOf(name);
                foreach (var column in ParseColumns(statement))
                {
                    if (existing.Contains(column.Name)) continue;
                    result.Add(AddColumnSql(name, column, isPostgres));
                }
                continue;
            }

            var index = Regex.Match(statement, @"^CREATE (?:UNIQUE )?INDEX .*? ON ""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (index.Success && created.Contains(index.Groups[1].Value))
                result.Add(statement);
        }
        return result;
    }

    public record ColumnDef(string Name, string Type, bool NotNull, string? Default);

    public static List<ColumnDef> ParseColumns(string createTable)
    {
        var body = createTable[(createTable.IndexOf('(') + 1)..createTable.LastIndexOf(')')];
        var list = new List<ColumnDef>();
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim().TrimEnd(',');
            var m = Regex.Match(line, @"^""([^""]+)""\s+(.+)$");
            if (!m.Success) continue;                       // CONSTRAINT ... редове
            var rest = m.Groups[2].Value;
            if (Regex.IsMatch(rest, @"\b(PRIMARY KEY|GENERATED)\b", RegexOptions.IgnoreCase)) continue; // ключовата колона Id

            var def = Regex.Match(rest, @"\bDEFAULT\s+(.+?)(?:\s+(?:NOT NULL|NULL)\b|$)", RegexOptions.IgnoreCase);
            var type = Regex.Replace(rest, @"\s+(NOT NULL|NULL)\b.*$", "", RegexOptions.IgnoreCase);
            type = Regex.Replace(type, @"\s+(COLLATE|DEFAULT)\b.*$", "", RegexOptions.IgnoreCase).Trim();
            list.Add(new ColumnDef(m.Groups[1].Value, type, Regex.IsMatch(rest, @"\bNOT NULL\b", RegexOptions.IgnoreCase),
                def.Success ? def.Groups[1].Value.Trim() : null));
        }
        return list;
    }

    private static string AddColumnSql(string table, ColumnDef c, bool isPostgres)
    {
        var sql = $"ALTER TABLE \"{table}\" ADD COLUMN \"{c.Name}\" {c.Type}";
        if (!c.NotNull) return sql + " NULL";
        return sql + " NOT NULL DEFAULT " + (c.Default ?? DefaultFor(c.Type, isPostgres));
    }

    private static string DefaultFor(string type, bool isPostgres)
    {
        var t = type.ToLowerInvariant();
        if (t.Contains("bool")) return isPostgres ? "FALSE" : "0";
        if (t.Contains("int") || t.Contains("numeric") || t.Contains("decimal") || t.Contains("real") || t.Contains("double") || t.Contains("float"))
            return "0";
        if (t.Contains("timestamp")) return "'1970-01-01 00:00:00+00'";
        if (t == "date") return "'1970-01-01'";
        if (t.Contains("bytea") || t.Contains("blob")) return isPostgres ? "''::bytea" : "X''";
        return "''";
    }

    private static async Task<HashSet<string>> ReadTablesAsync(DbConnection connection, bool isPostgres)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = isPostgres
            ? "SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema()"
            : "SELECT name FROM sqlite_master WHERE type = 'table'";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) set.Add(reader.GetString(0));
        return set;
    }

    private static async Task<HashSet<string>> ReadColumnsAsync(DbConnection connection, bool isPostgres, string table)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = connection.CreateCommand();
        if (isPostgres)
        {
            cmd.CommandText = "SELECT column_name FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = @t";
            var p = cmd.CreateParameter();
            p.ParameterName = "@t";
            p.Value = table;
            cmd.Parameters.Add(p);
        }
        else
        {
            cmd.CommandText = $"PRAGMA table_info(\"{table.Replace("\"", "")}\")";
        }
        await using var reader = await cmd.ExecuteReaderAsync();
        var nameOrdinal = isPostgres ? 0 : reader.GetOrdinal("name");
        while (await reader.ReadAsync()) set.Add(reader.GetString(nameOrdinal));
        return set;
    }

    private static string FirstLine(string sql) => sql.Split('\n')[0].Trim();
}
