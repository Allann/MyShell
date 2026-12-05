using Microsoft.Data.Sqlite;

namespace Event.Widget;

public sealed record LocationAdded(string Id, string Name);
public sealed record WidgetState(long Locations, long Pending, long Applied, long Deliveries);

public sealed class WidgetStore
{
    private readonly string _connection;
    public WidgetStore(IConfiguration configuration)
    {
        _connection = new SqliteConnectionStringBuilder { DataSource = configuration["Database"] ?? "/data/state.db", Pooling = false }.ToString();
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS locations (id TEXT PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS outbox (id TEXT PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS inbox (id TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS totals (id INTEGER PRIMARY KEY, applied INTEGER NOT NULL, deliveries INTEGER NOT NULL);
            INSERT OR IGNORE INTO totals VALUES (1,0,0);
            """;
        command.ExecuteNonQuery();
    }

    public void Add(LocationAdded fact)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        var inserted = Execute(db, transaction, "INSERT OR IGNORE INTO locations VALUES ($id,$name)", fact);
        if (inserted == 1) Execute(db, transaction, "INSERT INTO outbox VALUES ($id,$name)", fact);
        transaction.Commit();
    }

    public LocationAdded[] Pending()
    {
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT id,name FROM outbox ORDER BY id";
        using var reader = command.ExecuteReader();
        var facts = new List<LocationAdded>();
        while (reader.Read()) facts.Add(new(reader.GetString(0), reader.GetString(1)));
        return [.. facts];
    }

    public void Published(LocationAdded fact)
    {
        using var db = Open();
        Execute(db, null, "DELETE FROM outbox WHERE id=$id", fact);
    }

    public void Apply(LocationAdded fact)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        var inserted = Execute(db, transaction, "INSERT OR IGNORE INTO inbox VALUES ($id)", fact);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE totals SET deliveries=deliveries+1, applied=applied+$effect WHERE id=1";
        command.Parameters.AddWithValue("$effect", inserted);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public WidgetState State()
    {
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT (SELECT COUNT(*) FROM locations),(SELECT COUNT(*) FROM outbox),applied,deliveries FROM totals WHERE id=1";
        using var reader = command.ExecuteReader();
        reader.Read();
        return new(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3));
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connection);
        db.Open();
        return db;
    }

    private static int Execute(SqliteConnection db, SqliteTransaction? transaction, string sql, LocationAdded fact)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", fact.Id);
        command.Parameters.AddWithValue("$name", fact.Name);
        return command.ExecuteNonQuery();
    }
}
