using Npgsql;

namespace UserDirectory.Database;

public sealed record UserSummary(int Id, string Login, string DisplayName, bool IsAdmin, bool IsActive);

public sealed class UserStore(NpgsqlDataSource source)
{
    public async Task<List<UserSummary>> ListUsers(string? name, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            SELECT id, login, display_name, is_admin, is_active
            FROM public.directory_users
            WHERE $1 = '' OR strpos(lower(normalize(display_name)), lower(normalize($1))) > 0
            ORDER BY login
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = name?.Trim() ?? string.Empty });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var users = new List<UserSummary>();

        while (await reader.ReadAsync(ct))
        {
            users.Add(new UserSummary(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                reader.GetBoolean(3), reader.GetBoolean(4)));
        }

        return users;
    }
}
