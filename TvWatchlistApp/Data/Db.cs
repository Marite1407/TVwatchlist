using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TvWatchlistApp.Data
{
    public static class Db
    {
        private static string _dbPath = "watchlist.db";

        private static string ConnStr => new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath
        }.ToString();

        public static async Task InitAsync()
        {
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            var sql = @"
PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS lists (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  name TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS symbols (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  symbol TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS list_items (
  list_id INTEGER NOT NULL,
  symbol_id INTEGER NOT NULL,
  PRIMARY KEY (list_id, symbol_id),
  FOREIGN KEY(list_id) REFERENCES lists(id) ON DELETE CASCADE,
  FOREIGN KEY(symbol_id) REFERENCES symbols(id) ON DELETE CASCADE
);

-- default list
INSERT OR IGNORE INTO lists(name) VALUES ('Watchlist');
";
            using var cmd = con.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync();

            // === R-2.6.1: symbols.note + symbols.color ===

            // note column
            try
            {
                using var alter = con.CreateCommand();
                alter.CommandText = "ALTER TABLE symbols ADD COLUMN note TEXT;";
                await alter.ExecuteNonQueryAsync();
            }
            catch
            {
                // column already exists
            }

            // color column (0 = none)
            try
            {
                using var alter = con.CreateCommand();
                alter.CommandText = "ALTER TABLE symbols ADD COLUMN color INTEGER DEFAULT 0;";
                await alter.ExecuteNonQueryAsync();
            }
            catch
            {
                // column already exists
            }

            // display name column
            try
            {
                using var alter = con.CreateCommand();
                alter.CommandText = "ALTER TABLE symbols ADD COLUMN display_name TEXT;";
                await alter.ExecuteNonQueryAsync();
            }
            catch
            {
                // column already exists
            }
        }

        // -------- LISTS --------
        public static async Task<List<(long id, string name)>> GetListsAsync()
        {
            var res = new List<(long, string)>();
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT id, name FROM lists ORDER BY name;";
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                res.Add((r.GetInt64(0), r.GetString(1)));

            return res;
        }

        public static async Task<long> CreateListAsync(string name)
        {
            name = (name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
                throw new Exception("Listi nimi ei tohi olla tühi.");

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = "INSERT INTO lists(name) VALUES ($name); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$name", name);
            var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            return id;
        }

        public static async Task RenameListAsync(long listId, string newName)
        {
            newName = (newName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(newName))
                throw new Exception("Uus nimi ei tohi olla tühi.");

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = "UPDATE lists SET name=$name WHERE id=$id;";
            cmd.Parameters.AddWithValue("$name", newName);
            cmd.Parameters.AddWithValue("$id", listId);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task DeleteListAsync(long listId)
        {
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = "DELETE FROM lists WHERE id=$id;";
            cmd.Parameters.AddWithValue("$id", listId);
            await cmd.ExecuteNonQueryAsync();
        }

        // -------- SYMBOLS IN LIST --------
        public static async Task<List<string>> GetSymbolsForListAsync(long listId)
        {
            var res = new List<string>();
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
SELECT s.symbol
FROM list_items li
JOIN symbols s ON s.id = li.symbol_id
WHERE li.list_id = $listId
ORDER BY s.symbol;";
            cmd.Parameters.AddWithValue("$listId", listId);

            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                res.Add(r.GetString(0));

            return res;
        }

        // lisab sümboli valitud listi (kui juba olemas selles listis -> false)
        public static async Task<bool> AddSymbolToListAsync(long listId, string symbol)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(symbol))
                return false;

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();
            using var tx = con.BeginTransaction();

            // 1) ensure symbol row exists
            long symbolId;
            {
                using var cmd = con.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT OR IGNORE INTO symbols(symbol) VALUES ($sym);";
                cmd.Parameters.AddWithValue("$sym", symbol);
                await cmd.ExecuteNonQueryAsync();

                using var cmd2 = con.CreateCommand();
                cmd2.Transaction = tx;
                cmd2.CommandText = "SELECT id FROM symbols WHERE symbol=$sym;";
                cmd2.Parameters.AddWithValue("$sym", symbol);
                symbolId = (long)(await cmd2.ExecuteScalarAsync() ?? 0L);
            }

            // 2) link to list
            int changes;
            {
                using var cmd = con.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT OR IGNORE INTO list_items(list_id, symbol_id) VALUES ($l, $s);";
                cmd.Parameters.AddWithValue("$l", listId);
                cmd.Parameters.AddWithValue("$s", symbolId);
                changes = await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return changes > 0;
        }

        public static async Task RemoveSymbolFromListAsync(long listId, string symbol)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(symbol)) return;

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
DELETE FROM list_items
WHERE list_id = $l
  AND symbol_id = (SELECT id FROM symbols WHERE symbol = $sym);";
            cmd.Parameters.AddWithValue("$l", listId);
            cmd.Parameters.AddWithValue("$sym", symbol);
            await cmd.ExecuteNonQueryAsync();
        }
        public static async Task ClearListAsync(long listId)
        {
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = "DELETE FROM list_items WHERE list_id = $id;";
            cmd.Parameters.AddWithValue("$id", listId);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<long> CopyListAsync(long sourceListId, string newName)
        {
            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();
            using var tx = con.BeginTransaction();

            long newListId;

            // 1) create new list
            using (var cmd = con.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText =
                    "INSERT INTO lists(name) VALUES ($name); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$name", newName);
                newListId = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            }

            // 2) copy symbols
            using (var cmd = con.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO list_items(list_id, symbol_id)
SELECT $newId, symbol_id
FROM list_items
WHERE list_id = $oldId;";
                cmd.Parameters.AddWithValue("$newId", newListId);
                cmd.Parameters.AddWithValue("$oldId", sourceListId);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return newListId;
        }
        public static async Task<bool> ListContainsSymbolAsync(long listId, string symbol)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(symbol))
                return false;

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
SELECT 1
FROM list_items li
JOIN symbols s ON s.id = li.symbol_id
WHERE li.list_id = $listId
  AND s.symbol = $symbol
LIMIT 1;
";

            cmd.Parameters.AddWithValue("$listId", listId);
            cmd.Parameters.AddWithValue("$symbol", symbol);

            var result = await cmd.ExecuteScalarAsync();
            return result != null;
        }
        // ===== R-2.6: SYMBOL META =====

        public static async Task<(string note, int color)> GetSymbolMetaAsync(string symbol)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
SELECT note, color
FROM symbols
WHERE symbol = $sym;
";
            cmd.Parameters.AddWithValue("$sym", symbol);

            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                var note = r.IsDBNull(0) ? "" : r.GetString(0);
                var color = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                return (note, color);
            }

            return ("", 0);
        }

        public static async Task UpdateSymbolNoteAsync(string symbol, string note)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            note = note ?? "";

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
UPDATE symbols
SET note = $note
WHERE symbol = $sym;
";
            cmd.Parameters.AddWithValue("$note", note);
            cmd.Parameters.AddWithValue("$sym", symbol);

            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task UpdateSymbolColorAsync(string symbol, int color)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
UPDATE symbols
SET color = $color
WHERE symbol = $sym;
";
            cmd.Parameters.AddWithValue("$color", color);
            cmd.Parameters.AddWithValue("$sym", symbol);

            await cmd.ExecuteNonQueryAsync();
        }
        public static async Task<List<(string symbol, string note, int color, string displayName)>>
    GetSymbolItemsForListAsync(long listId)
        {
            var res = new List<(string, string, int, string)>();

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
SELECT s.symbol,
       IFNULL(s.note, ''),
       IFNULL(s.color, 0),
       IFNULL(s.display_name, '')
FROM list_items li
JOIN symbols s ON s.id = li.symbol_id
WHERE li.list_id = $listId
ORDER BY s.symbol;
";
            cmd.Parameters.AddWithValue("$listId", listId);

            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                res.Add((
                    r.GetString(0),
                    r.GetString(1),
                    r.GetInt32(2),
                    r.GetString(3)
                ));
            }

            return res;
        }
        public static async Task<string?> GetSymbolNoteAsync(string symbol)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(symbol))
                return null;

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
        SELECT note
        FROM symbols
        WHERE symbol = $symbol;
    ";

            cmd.Parameters.AddWithValue("$symbol", symbol);

            var result = await cmd.ExecuteScalarAsync();

            if (result == null || result == DBNull.Value)
                return null;

            return result.ToString();
        }

        public static async Task UpdateSymbolDisplayNameAsync(string symbol, string displayName)
        {
            symbol = (symbol ?? "").Trim().ToUpperInvariant();
            displayName = displayName ?? "";

            if (string.IsNullOrWhiteSpace(symbol))
                return;

            using var con = new SqliteConnection(ConnStr);
            await con.OpenAsync();

            using var cmd = con.CreateCommand();
            cmd.CommandText = @"
UPDATE symbols
SET display_name = $displayName
WHERE symbol = $sym;
";
            cmd.Parameters.AddWithValue("$displayName", displayName);
            cmd.Parameters.AddWithValue("$sym", symbol);

            await cmd.ExecuteNonQueryAsync();
        }
    }
}
