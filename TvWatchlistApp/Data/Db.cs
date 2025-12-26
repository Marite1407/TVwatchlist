using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace TvWatchlistApp.Data
{
    public static class Db
    {
        // DB fail samas kaustas, kus exe jookseb
        private static readonly string DbPath =
            Path.Combine(AppContext.BaseDirectory, "watchlist.db");

        private static string ConnectionString => $"Data Source={DbPath}";

        public static async Task InitAsync()
        {
            // Loob faili automaatselt, kui pole olemas
            using var conn = new SqliteConnection(ConnectionString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText =
            """
            CREATE TABLE IF NOT EXISTS watchlist_items (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                symbol TEXT NOT NULL UNIQUE,
                added_at TEXT NOT NULL
            );
            """;
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<List<string>> GetSymbolsAsync()
        {
            var result = new List<string>();

            using var conn = new SqliteConnection(ConnectionString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT symbol FROM watchlist_items ORDER BY id DESC;";

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result.Add(reader.GetString(0));
            }

            return result;
        }

        public static async Task AddSymbolAsync(string symbol)
        {
            symbol = (symbol ?? "").Trim();
            if (string.IsNullOrWhiteSpace(symbol))
                throw new ArgumentException("Symbol is empty.");

            using var conn = new SqliteConnection(ConnectionString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText =
            """
            INSERT OR IGNORE INTO watchlist_items(symbol, added_at)
            VALUES ($symbol, $added_at);
            """;
            cmd.Parameters.AddWithValue("$symbol", symbol);
            cmd.Parameters.AddWithValue("$added_at", DateTimeOffset.Now.ToString("O"));

            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task DeleteSymbolAsync(string symbol)
        {
            symbol = (symbol ?? "").Trim();
            if (string.IsNullOrWhiteSpace(symbol))
                return;

            using var conn = new SqliteConnection(ConnectionString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM watchlist_items WHERE symbol = $symbol;";
            cmd.Parameters.AddWithValue("$symbol", symbol);

            await cmd.ExecuteNonQueryAsync();
        }
    }
}
