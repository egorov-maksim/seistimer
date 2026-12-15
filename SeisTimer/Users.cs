using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using System.Text;

public sealed record AppUser(long Id, string Username, string? DisplayName, string Role, string Stamp, bool Disabled, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);
public sealed record AuditEntry(long Id, DateTimeOffset At, string? Username, string Action, string? Detail);

/// <summary>User accounts and audit trail, stored in a single SQLite file in the data folder.</summary>
public sealed class UserStore
{
    public static readonly string[] Roles = ["admin", "main", "ecr", "gunners"];
    private readonly string connectionString;
    private readonly PasswordHasher<object> hasher = new();
    private static readonly object HashSubject = new();
    private readonly string dummyHash;

    public UserStore(string databasePath)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
        using var c = Open();
        Exec(c, "PRAGMA journal_mode=WAL;");
        Exec(c, """
            CREATE TABLE IF NOT EXISTS users (
                id            INTEGER PRIMARY KEY,
                username      TEXT NOT NULL UNIQUE COLLATE NOCASE,
                display_name  TEXT,
                role          TEXT NOT NULL,
                password_hash TEXT NOT NULL,
                stamp         TEXT NOT NULL,
                disabled      INTEGER NOT NULL DEFAULT 0,
                created_at    TEXT NOT NULL,
                last_login_at TEXT
            );
            CREATE TABLE IF NOT EXISTS audit (
                id       INTEGER PRIMARY KEY,
                at       TEXT NOT NULL,
                username TEXT,
                action   TEXT NOT NULL,
                detail   TEXT
            );
            CREATE INDEX IF NOT EXISTS audit_at ON audit(at);
            """);
        // Used to keep sign-in timing equal whether or not the username exists.
        dummyHash = hasher.HashPassword(HashSubject, Guid.NewGuid().ToString());
    }

    public static string? ValidateUsername(string? name) =>
        name is { Length: >= 2 and <= 32 } && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-')
            ? null : "Username must be 2–32 characters: letters, digits, dot, dash or underscore.";
    public static string? ValidatePassword(string? password) =>
        password is { Length: >= 8 and <= 200 } ? null : "Password must be at least 8 characters.";
    public static string? ValidateRole(string? role) =>
        role is not null && Roles.Contains(role) ? null : "Role must be admin, main, ecr or gunners.";

    public int Count() { using var c = Open(); return Convert.ToInt32(Scalar(c, "SELECT COUNT(*) FROM users")); }
    public List<AppUser> List() { using var c = Open(); return Query(c, "ORDER BY username"); }
    public AppUser? Find(long id) { using var c = Open(); return Query(c, "WHERE id = $id", ("$id", id)).FirstOrDefault(); }
    public AppUser? FindByName(string username) { using var c = Open(); return Query(c, "WHERE username = $u", ("$u", username)).FirstOrDefault(); }

    /// <summary>Returns the user when the password matches an enabled account; otherwise null.</summary>
    public AppUser? Verify(string username, string password)
    {
        using var c = Open();
        var user = Query(c, "WHERE username = $u", ("$u", username)).FirstOrDefault();
        var hash = user is null ? dummyHash : (string)Scalar(c, "SELECT password_hash FROM users WHERE id = $id", ("$id", user.Id))!;
        var result = hasher.VerifyHashedPassword(HashSubject, hash, password);
        if (user is null || user.Disabled || result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            Exec(c, "UPDATE users SET password_hash = $h WHERE id = $id", ("$h", hasher.HashPassword(HashSubject, password)), ("$id", user.Id));
        Exec(c, "UPDATE users SET last_login_at = $t WHERE id = $id", ("$t", Now()), ("$id", user.Id));
        return user;
    }

    public AppUser Create(string username, string? displayName, string role, string password)
    {
        Check(ValidateUsername(username)); Check(ValidateRole(role)); Check(ValidatePassword(password));
        displayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim()[..Math.Min(displayName.Trim().Length, 60)];
        using var c = Open();
        if (Scalar(c, "SELECT 1 FROM users WHERE username = $u", ("$u", username)) is not null) throw new ArgumentException("That username is already taken.");
        Exec(c, "INSERT INTO users (username, display_name, role, password_hash, stamp, created_at) VALUES ($u, $d, $r, $h, $s, $t)",
            ("$u", username), ("$d", displayName), ("$r", role), ("$h", hasher.HashPassword(HashSubject, password)), ("$s", NewStamp()), ("$t", Now()));
        return Query(c, "WHERE username = $u", ("$u", username)).Single();
    }

    public void SetPassword(long id, string password)
    {
        Check(ValidatePassword(password));
        using var c = Open();
        Require(c, id);
        Exec(c, "UPDATE users SET password_hash = $h, stamp = $s WHERE id = $id", ("$h", hasher.HashPassword(HashSubject, password)), ("$s", NewStamp()), ("$id", id));
    }

    public bool CheckPassword(long id, string password)
    {
        using var c = Open();
        var hash = Scalar(c, "SELECT password_hash FROM users WHERE id = $id", ("$id", id)) as string;
        return hash is not null && hasher.VerifyHashedPassword(HashSubject, hash, password) != PasswordVerificationResult.Failed;
    }

    public void SetRole(long id, string role)
    {
        Check(ValidateRole(role));
        using var c = Open();
        var user = Require(c, id);
        if (user.Role == "admin" && role != "admin") EnsureAnotherAdmin(c, id);
        Exec(c, "UPDATE users SET role = $r, stamp = $s WHERE id = $id", ("$r", role), ("$s", NewStamp()), ("$id", id));
    }

    public void SetDisabled(long id, bool disabled)
    {
        using var c = Open();
        var user = Require(c, id);
        if (disabled && user.Role == "admin") EnsureAnotherAdmin(c, id);
        Exec(c, "UPDATE users SET disabled = $d, stamp = $s WHERE id = $id", ("$d", disabled ? 1 : 0), ("$s", NewStamp()), ("$id", id));
    }

    public void Delete(long id)
    {
        using var c = Open();
        var user = Require(c, id);
        if (user.Role == "admin") EnsureAnotherAdmin(c, id);
        Exec(c, "DELETE FROM users WHERE id = $id", ("$id", id));
    }

    public void Audit(string? username, string action, string? detail = null)
    {
        try
        {
            using var c = Open();
            Exec(c, "INSERT INTO audit (at, username, action, detail) VALUES ($t, $u, $a, $d)",
                ("$t", Now()), ("$u", username is null ? null : username[..Math.Min(username.Length, 64)]), ("$a", action), ("$d", detail is null ? null : detail[..Math.Min(detail.Length, 500)]));
        }
        catch (SqliteException ex) { Console.Error.WriteLine("Audit write failed: " + ex.Message); }
    }

    public List<AuditEntry> RecentAudit(int limit)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, at, username, action, detail FROM audit ORDER BY id DESC LIMIT $n";
        cmd.Parameters.AddWithValue("$n", Math.Clamp(limit, 1, 1000));
        using var r = cmd.ExecuteReader();
        var list = new List<AuditEntry>();
        while (r.Read()) list.Add(new AuditEntry(r.GetInt64(0), DateTimeOffset.Parse(r.GetString(1)), r.IsDBNull(2) ? null : r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4)));
        return list;
    }

    private void EnsureAnotherAdmin(SqliteConnection c, long excludingId)
    {
        var others = Convert.ToInt32(Scalar(c, "SELECT COUNT(*) FROM users WHERE role = 'admin' AND disabled = 0 AND id <> $id", ("$id", excludingId)));
        if (others == 0) throw new ArgumentException("At least one active admin must remain.");
    }

    private AppUser Require(SqliteConnection c, long id) =>
        Query(c, "WHERE id = $id", ("$id", id)).FirstOrDefault() ?? throw new KeyNotFoundException("User not found.");

    private static void Check(string? error) { if (error is not null) throw new ArgumentException(error); }
    private static string Now() => DateTimeOffset.UtcNow.ToString("O");
    private static string NewStamp() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(connectionString);
        c.Open();
        Exec(c, "PRAGMA busy_timeout = 5000;");
        return c;
    }

    private static List<AppUser> Query(SqliteConnection c, string where, params (string Name, object? Value)[] parameters)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, username, display_name, role, stamp, disabled, created_at, last_login_at FROM users " + where;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        var list = new List<AppUser>();
        while (r.Read())
            list.Add(new AppUser(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetInt64(5) != 0, DateTimeOffset.Parse(r.GetString(6)), r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7))));
        return list;
    }

    private static object? Scalar(SqliteConnection c, string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd.ExecuteScalar();
    }

    private static void Exec(SqliteConnection c, string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}

/// <summary>Server-side account commands, e.g. creating the first admin: SeisTimer user add &lt;name&gt; admin</summary>
public static class UserCli
{
    private const string Usage = """
        Usage:
          user list
          user add <username> <admin|main|ecr|gunners>
          user passwd <username>
          user role <username> <admin|main|ecr|gunners>
          user enable <username>
          user disable <username>
        """;

    public static int Run(string[] args, UserStore users)
    {
        try
        {
            switch (args)
            {
                case ["list"]:
                    foreach (var u in users.List())
                        Console.WriteLine($"{u.Username,-24} {u.Role,-8} {(u.Disabled ? "disabled" : "active"),-8} last login: {u.LastLoginAt?.ToString("u") ?? "never"}");
                    return 0;
                case ["add", var name, var role]:
                    users.Create(name, null, role, ReadNewPassword());
                    users.Audit("(server console)", "user-created", $"{name} as {role}");
                    Console.WriteLine($"Created {name} ({role}).");
                    return 0;
                case ["passwd", var name]:
                    users.SetPassword(Get(users, name).Id, ReadNewPassword());
                    users.Audit("(server console)", "password-reset", name);
                    Console.WriteLine("Password changed. Existing sign-ins for this user are signed out.");
                    return 0;
                case ["role", var name, var role]:
                    users.SetRole(Get(users, name).Id, role);
                    users.Audit("(server console)", "role-changed", $"{name} → {role}");
                    Console.WriteLine($"{name} is now {role}.");
                    return 0;
                case ["enable" or "disable", var name]:
                    users.SetDisabled(Get(users, name).Id, args[0] == "disable");
                    users.Audit("(server console)", "user-" + args[0] + "d", name);
                    Console.WriteLine($"{name} {args[0]}d.");
                    return 0;
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static AppUser Get(UserStore users, string name) => users.FindByName(name) ?? throw new KeyNotFoundException($"No user named {name}.");

    private static string ReadNewPassword()
    {
        var password = ReadSecret("New password: ");
        if (UserStore.ValidatePassword(password) is string error) throw new ArgumentException(error);
        if (ReadSecret("Repeat password: ") != password) throw new ArgumentException("Passwords do not match.");
        return password;
    }

    private static string ReadSecret(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
        }
        Console.WriteLine();
        return text.ToString();
    }
}
