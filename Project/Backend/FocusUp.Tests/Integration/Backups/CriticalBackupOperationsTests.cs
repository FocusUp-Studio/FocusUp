using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using FocusUp.Infrastructure.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Integration.Backups;

public sealed class CriticalBackupOperationsTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("focusup-backup-operations-");
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private string Source => Path.Combine(_root.FullName, "source.sqlite");
    private string Backups => Path.Combine(_root.FullName, "backups");
    private string RestoreRoot => Path.Combine(_root.FullName, "restores");
    private static string Connection(string file) => new SqliteConnectionStringBuilder
    {
        DataSource = file,
        Pooling = false,
        ForeignKeys = true
    }.ToString();
    private string KeyText => Convert.ToBase64String(_key);

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_key);
        _root.Delete(recursive: true);
    }

    [Fact]
    public void InvalidBackupConfigurationCannotUseNonpersistentSourceOrUnsafeCapacity()
    {
        foreach (var connection in new[] { "Data Source=;Mode=Memory", "Data Source=", "Data Source=relative.sqlite" })
            Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(connection, Backups, KeyText));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(Connection(Source), null, KeyText));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(Connection(Source), Backups, KeyText, minimumFreeBytes: 1));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.ParseKey(null));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.ParseKey(Convert.ToBase64String(new byte[31])));
        Assert.Throws<InvalidOperationException>(() => SqliteBackupStore.RestoreCopy("missing", _key, "relative-restore"));
        Assert.Throws<InvalidOperationException>(() =>
            SqliteBackupStore.RestoreCopy("missing", _key, Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "private")));
        Assert.False(Directory.Exists(Backups));
    }

    [Fact]
    public void SymbolicLinksCannotRedirectBackupDirectoryLockOrRetention()
    {
        if (OperatingSystem.IsWindows())
            return; // Creating symbolic links on Windows requires an additional privilege.
        CreateDatabase();
        var outside = Path.Combine(_root.FullName, "outside");
        Directory.CreateDirectory(outside, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.CreateSymbolicLink(Backups, outside);
        Assert.Throws<InvalidOperationException>(() => Store());
        Directory.Delete(Backups);
        var store = Store();

        var untouched = Path.Combine(outside, "untouched.txt");
        File.WriteAllText(untouched, "sentinel");
        string lockPath = Path.Combine(Backups, ".focusup-backup.lock");
        File.CreateSymbolicLink(lockPath, untouched);
        Assert.Throws<InvalidOperationException>(() => store.Create(DateTimeOffset.UtcNow));
        Assert.Equal("sentinel", File.ReadAllText(untouched));
        File.Delete(lockPath);

        var old = store.Create(DateTimeOffset.UtcNow.AddDays(-31), retainThirtyDays: false).Artifact;
        File.Delete(old.FilePath);
        File.CreateSymbolicLink(old.FilePath, untouched);
        // These malformed filenames are not valid FocusUp retention candidates.
        var malformed = new[]
        {
            Path.Combine(Backups, "focusup-garbage.fubak"),
            Path.Combine(Backups, "focusup-not-a-date-" + new string('a', 32) + ".fubak"),
            Path.Combine(Backups, "focusup-20260101T0000000000000Z-not-a-guid.fubak"),
            Path.Combine(Backups, "focusup-invalid-" + new string('a', 32) + ".fubak")
        };
        foreach (var file in malformed)
            File.WriteAllText(file, "manual artifact");
        var latest = store.Create(DateTimeOffset.UtcNow);
        Assert.True(latest.RetentionSucceeded);
        Assert.Equal(0, latest.ExpiredFilesRemoved);
        Assert.Equal("sentinel", File.ReadAllText(untouched));
        Assert.True(File.Exists(old.FilePath));
        Assert.All(malformed, path => Assert.True(File.Exists(path)));
        Assert.Equal(latest.Artifact, store.LatestAt(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void UnrecognizedOrEmptyEncryptedHeaderCannotProduceARestore()
    {
        CreateDatabase();
        var backup = Store().Create(DateTimeOffset.UtcNow).Artifact;
        var bytes = File.ReadAllBytes(backup.FilePath);
        var unknown = (byte[])bytes.Clone();
        unknown[0] ^= 1;
        var wrongFormat = Path.Combine(_root.FullName, "unknown.fubak");
        File.WriteAllBytes(wrongFormat, unknown);
        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.RestoreCopy(wrongFormat, _key, RestoreRoot));

        var empty = (byte[])bytes.Clone();
        // Header length field is a signed big-endian Int64 at offset 24.
        BinaryPrimitives.WriteInt64BigEndian(empty.AsSpan(24, 8), 0);
        var emptyFile = Path.Combine(_root.FullName, "empty.fubak");
        File.WriteAllBytes(emptyFile, empty);
        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.RestoreCopy(emptyFile, _key, RestoreRoot));
        Assert.Empty(Directory.GetDirectories(RestoreRoot));
        Assert.True(File.Exists(Source));
    }

    [Fact]
    public void MissingMigrationHistoryPreventsBackupEvenIfAllRequiredTablesExist()
    {
        CreateDatabase();
        using (var connection = new SqliteConnection(Connection(Source)))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM SchemaMigrations;";
            command.ExecuteNonQuery();
        }
        Assert.Throws<InvalidDataException>(() => Store().Create(DateTimeOffset.UtcNow));
        Assert.Empty(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public async AsyncTask WorkerExecutesAndStopsWithoutExternalServices()
    {
        CreateDatabase();
        var store = Store();
        var logger = new CapturingLogger("backup created");
        using var worker = new SqliteBackupWorker(store, TimeProvider.System, logger);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StartAsync(timeout.Token);
        await logger.Signal.Task.WaitAsync(timeout.Token);
        await worker.StopAsync(timeout.Token);
        var backup = Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
        SqliteBackupStore.VerifyFile(backup, _key);
        Assert.DoesNotContain(logger.Messages, message => message.Contains(KeyText, StringComparison.Ordinal));
        Assert.True(SqliteBackupWorker.IsDue(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow));
    }

    [Fact]
    public async AsyncTask WorkerLogsSanitizedFailureAndRemainsStoppable()
    {
        var store = Store(); // Source file intentionally absent.
        var logger = new CapturingLogger("attempt failed");
        using var worker = new SqliteBackupWorker(store, TimeProvider.System, logger);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StartAsync(timeout.Token);
        await logger.Signal.Task.WaitAsync(timeout.Token);
        await worker.StopAsync(timeout.Token);
        Assert.Empty(Directory.GetFiles(Backups, "*.fubak"));
        Assert.DoesNotContain(logger.Messages, message => message.Contains(Source, StringComparison.Ordinal) ||
            message.Contains(KeyText, StringComparison.Ordinal));
    }

    private SqliteBackupStore Store() => new(BackupSettings.FromConfiguration(Connection(Source), Backups, KeyText));

    private void CreateDatabase()
    {
        using var connection = new SqliteConnection(Connection(Source));
        connection.Open();
        using var command = connection.CreateCommand();
        var directory = Path.Combine(AppContext.BaseDirectory, "database");
        command.CommandText = "CREATE TABLE SchemaMigrations (script_name TEXT UNIQUE NOT NULL);";
        command.ExecuteNonQuery();
        var scripts = new[] { Path.Combine(directory, "create.sql") }.Concat(
            Directory.GetFiles(Path.Combine(directory, "migrations"), "*.sql").Order());
        foreach (var script in scripts)
        {
            command.CommandText = File.ReadAllText(script);
            command.ExecuteNonQuery();
            command.CommandText = "INSERT INTO SchemaMigrations VALUES ($name);";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$name", Path.GetFileName(script));
            command.ExecuteNonQuery();
            command.Parameters.Clear();
        }
    }

    private sealed class CapturingLogger(string expected) : ILogger<SqliteBackupWorker>
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public TaskCompletionSource Signal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            string message = formatter(state, exception);
            Messages.Enqueue(message);
            if (message.Contains(expected, StringComparison.OrdinalIgnoreCase))
                Signal.TrySetResult();
        }
    }
}
