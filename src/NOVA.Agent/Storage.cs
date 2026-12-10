using Microsoft.Data.Sqlite;

namespace Nova.Agent;

/// <summary>Local SQLite store: notes + conversation history. Never leaves the machine.</summary>
public sealed class Storage : IDisposable
{
    private readonly SqliteConnection _db;

    public Storage(string? path = null)
    {
        path ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA", "nova.db");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();

        Exec("""
             CREATE TABLE IF NOT EXISTS notes (
               id INTEGER PRIMARY KEY AUTOINCREMENT,
               text TEXT NOT NULL,
               created_at TEXT NOT NULL
             );
             CREATE TABLE IF NOT EXISTS messages (
               id INTEGER PRIMARY KEY AUTOINCREMENT,
               conversation_id TEXT NOT NULL,
               role TEXT NOT NULL,
               content TEXT NOT NULL,
               created_at TEXT NOT NULL
             );
             """);
    }

    public string SaveNote(string text)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO notes (text, created_at) VALUES ($t, $c); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$t", text);
        cmd.Parameters.AddWithValue("$c", DateTimeOffset.UtcNow.ToString("O"));
        return $"saved note #{cmd.ExecuteScalar()}";
    }

    public string SearchNotes(string query)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, text FROM notes WHERE text LIKE $q ORDER BY id DESC LIMIT 5;";
        cmd.Parameters.AddWithValue("$q", $"%{query}%");

        var hits = new List<string>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            hits.Add($"#{r.GetInt64(0)}: {r.GetString(1)}");

        return hits.Count == 0 ? "no notes matched" : string.Join("\n", hits);
    }

    public void AppendMessage(string conversationId, string role, string content)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO messages (conversation_id, role, content, created_at) VALUES ($c, $r, $m, $t);";
        cmd.Parameters.AddWithValue("$c", conversationId);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$m", content);
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
