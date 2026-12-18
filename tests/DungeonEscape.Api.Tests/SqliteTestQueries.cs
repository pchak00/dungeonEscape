using System.Security.Cryptography;
using DungeonEscape.Api.Contracts;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;

namespace DungeonEscape.Api.Tests;

internal static class SqliteTestQueries
{
    internal static SqliteConnection Open(SqliteTestHost host)
    {
        var connection = new SqliteConnection(host.ConnectionString);
        connection.Open();
        return connection;
    }

    internal static int Execute(this SqliteConnection connection, string sql, params (string Name, object? Value)[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        return command.ExecuteNonQuery();
    }

    internal static T Scalar<T>(this SqliteConnection connection, string sql, params (string Name, object? Value)[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        return Assert.IsType<T>(command.ExecuteScalar());
    }

    internal static string TokenHash(GameSnapshot state) =>
        Convert.ToHexString(SHA256.HashData(WebEncoders.Base64UrlDecode(state.GameId)));

    private static SqliteCommand Command(SqliteConnection connection, string sql, (string Name, object? Value)[] values)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }
}
