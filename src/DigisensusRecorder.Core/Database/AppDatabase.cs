using Microsoft.Data.Sqlite;

namespace DigisensusRecorder.Core;

public sealed partial class AppDatabase : IDisposable
{
    public const string FolderName = "Digisensus Recorder";
    public const string FileName = "recorder.sqlite";

    private readonly SqliteConnection connection;
    private readonly Lock gate = new();

    private AppDatabase(SqliteConnection connection, bool isTemporary)
    {
        this.connection = connection;
        IsTemporary = isTemporary;
        try
        {
            Migrate();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public bool IsTemporary { get; }

    public event Action? RecordingsChanged;

    public static AppDatabase Open(string path)
    {
        var connection = Connect(path);
        try
        {
            Run(connection, "PRAGMA journal_mode = WAL");
            Run(connection, "PRAGMA synchronous = NORMAL");
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        return new AppDatabase(connection, isTemporary: false);
    }

    public static AppDatabase InMemory(bool isTemporary = false) => new(Connect(":memory:"), isTemporary);

    public static AppDatabase OpenShared(string folder, IAppLog? log = null)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return Open(Path.Combine(folder, FileName));
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            (log ?? NoLog.Instance).Write($"database unavailable, using memory: {error.Message}");
            return InMemory(isTemporary: true);
        }
    }

    public void Dispose() => connection.Dispose();

    public static bool IsDatabaseError(Exception error) =>
        error is SqliteException or InvalidDataException or System.Text.Json.JsonException or RecordNotFoundException;

    private static SqliteConnection Connect(string dataSource)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = dataSource,
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    internal T Read<T>(Func<Access, T> body)
    {
        lock (gate)
        {
            return body(new Access(connection, null));
        }
    }

    internal void Write(Action<Access> body) =>
        Write(access =>
        {
            body(access);
            return 0;
        });

    internal T Write<T>(Func<Access, T> body)
    {
        T result;
        bool recordingsChanged;
        lock (gate)
        {
            using var transaction = connection.BeginTransaction();
            var access = new Access(connection, transaction);
            result = body(access);
            transaction.Commit();
            recordingsChanged = access.RecordingsChanged;
        }
        if (recordingsChanged) RecordingsChanged?.Invoke();
        return result;
    }

    internal sealed class Access(SqliteConnection connection, SqliteTransaction? transaction)
    {
        public bool RecordingsChanged { get; set; }

        public SqliteCommand Command(string sql, params (string Name, object? Value)[] arguments)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            foreach (var (name, value) in arguments) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return command;
        }

        public int Execute(string sql, params (string Name, object? Value)[] arguments)
        {
            using var command = Command(sql, arguments);
            return command.ExecuteNonQuery();
        }

        public long InsertedRowID()
        {
            using var command = Command("SELECT last_insert_rowid()");
            return (long)command.ExecuteScalar()!;
        }

        public List<T> Fetch<T>(string sql, Func<Row, T> map, params (string Name, object? Value)[] arguments)
        {
            using var command = Command(sql, arguments);
            using var reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read()) rows.Add(map(new Row(reader, 0, reader.FieldCount)));
            return rows;
        }

        public int ColumnCount(string table)
        {
            using var command = Command($"SELECT count(*) FROM pragma_table_info('{table}')");
            return (int)(long)command.ExecuteScalar()!;
        }
    }

    internal sealed class Row
    {
        private readonly SqliteDataReader reader;
        private readonly Dictionary<string, int> ordinals = new(StringComparer.OrdinalIgnoreCase);

        public Row(SqliteDataReader reader, int start, int count)
        {
            this.reader = reader;
            for (var ordinal = start; ordinal < start + count; ordinal++) ordinals.TryAdd(reader.GetName(ordinal), ordinal);
        }

        public Row Scope(int start, int count) => new(reader, start, count);

        public object? Value(string column) =>
            ordinals.TryGetValue(column, out var ordinal) && !reader.IsDBNull(ordinal) ? reader.GetValue(ordinal) : null;

        public string? Text(string column) => Value(column) as string;

        public long? Integer(string column) => Value(column) switch
        {
            long integer => integer,
            double number => (long)number,
            _ => null,
        };

        public double? Number(string column) => Value(column) switch
        {
            double number => number,
            long integer => integer,
            _ => null,
        };

        public bool Flag(string column) => Integer(column) is { } integer && integer != 0;

        public DateTimeOffset? Date(string column) => DatabaseDate.Parse(Value(column));

        public T Required<T>(T? value, string column) where T : struct =>
            value ?? throw new InvalidDataException($"The stored {column} cannot be read.");

        public string Required(string? value, string column) =>
            value ?? throw new InvalidDataException($"The stored {column} cannot be read.");
    }
}
