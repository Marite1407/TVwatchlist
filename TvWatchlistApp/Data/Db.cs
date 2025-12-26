using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace TvWatchlistApp.Data
{
    public static class Db
    {
        private static readonly string DbPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "watchlist.db");

        private static readonly string ConnString =
            $"Data Source={DbPath}";

        public static async Task InitAsync()
        {
            using var conn = new SqliteConnection(ConnString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS watchlist (
    symbol TEXT NOT NULL UNIQUE
);";
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<List<string>> GetSymbolsAsync()
        {
            var list = new List<string>();

            using var conn = new SqliteConnection(ConnString);
            await conn.OpenAsync();

            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT symbol FROM watchlist ORDER BY symbol;";

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(reader.GetString(0));
            }

            return list;
        }

        public static async Task<bool> AddSymbolAsync(string symbol)
        {
            if (string.IsNullOrWhiteSpace(symbol)) return false;

            using var conn = new SqliteConnection(ConnString);
            await conn.OpenAsync();

            try
            {
                var cmd = conn.CreateCommand();
                cmd.CommandText = "INSERT INTO watchlist(symbol) VALUES(@s);";
                cmd.Parameters.AddWithValue("@s", symbol.Trim());
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // UNIQUE constraint
            {
                return false;
            }
        }

        public static async Task DeleteSymbolAsync(string symbol)
        {
            if (string.IsNullOrWhiteSpace(symbol)) return;

            using var conn = new SqliteConnection(ConnString);
            await conn.OpenAsync();

            // täpne kustutus
            var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM watchlist WHERE symbol = @s;";
            cmd.Parameters.AddWithValue("@s", symbol.Trim());
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
