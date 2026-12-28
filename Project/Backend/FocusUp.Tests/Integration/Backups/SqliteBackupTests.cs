using System.Security.Cryptography;
using FocusUp.Infrastructure.Backups;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;

namespace FocusUp.Tests.Integration.Backups;

public sealed class SqliteBackupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 2, 0, 0, TimeSpan.Zero);
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("focusup-backup-tests-");
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private string Source => Path.Combine(_temp.FullName, "source.sqlite");
    private string Backups => Path.Combine(_temp.FullName, "backups");
    private string Restores => Path.Combine(_temp.FullName, "restores");
    private static string ConnectionString(string file) => new SqliteConnectionStringBuilder
    {
        DataSource = file,
        Pooling = false,
        ForeignKeys = true
    }.ToString();

    public SqliteBackupTests()
    {
        using var connection = Open(Source);
        var directory = Path.Combine(AppContext.BaseDirectory, "database");
        Execute(connection, "CREATE TABLE SchemaMigrations (script_name TEXT UNIQUE NOT NULL);");
        Execute(connection, File.ReadAllText(Path.Combine(directory, "create.sql")));
        Execute(connection, "INSERT INTO SchemaMigrations VALUES ('create.sql');");
        foreach (var script in Directory.GetFiles(Path.Combine(directory, "migrations"), "*.sql").Order())
        {
            Execute(connection, File.ReadAllText(script));
            using var log = connection.CreateCommand();
            log.CommandText = "INSERT INTO SchemaMigrations VALUES ($name);";
            log.Parameters.AddWithValue("$name", Path.GetFileName(script));
            log.ExecuteNonQuery();
        }
        Execute(connection, """
            INSERT INTO User(username,email,password_hash) VALUES('demo','demo@example.test','synthetic');
            INSERT INTO Category(user_id,name) VALUES(1,'Test');
            INSERT INTO Task(user_id,category_id,title,status) VALUES(1,1,'Before snapshot','Open');
            """);
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_key);
        _temp.Delete(recursive: true);
    }

    [Fact]
    public void OnlineSnapshotIncludesCommittedWalDataButNotUncommittedWrites()
    {
        using var writer = Open(Source);
        Assert.Equal("wal", Scalar(writer, "PRAGMA journal_mode=WAL;"));
        Execute(writer, "PRAGMA wal_autocheckpoint=0;");
        Execute(writer, "INSERT INTO Task(user_id,title,status) VALUES(1,'Committed in WAL','Open');");
        Assert.True(File.Exists(Source + "-wal"));
        using var pending = writer.BeginTransaction();
        Execute(writer, "INSERT INTO Task(user_id,title,status) VALUES(1,'Not committed during snapshot','Open');", pending);

        var backup = Store().Create(Now);
        Assert.Equal(Now, SqliteBackupStore.VerifyFile(backup.Artifact.FilePath, _key));
        var restored = SqliteBackupStore.RestoreCopy(backup.Artifact.FilePath, _key, Restores);
        Assert.False(File.Exists(restored + "-wal"));
        using var copy = Open(restored);
        Assert.Equal(2L, Scalar(copy, "SELECT COUNT(*) FROM Task;"));
        Assert.Equal(1L, Scalar(copy, "SELECT COUNT(*) FROM Task WHERE title='Committed in WAL';"));
        Assert.Equal(0L, Scalar(copy, "SELECT COUNT(*) FROM Task WHERE title='Not committed during snapshot';"));
        Assert.Equal(1L, Scalar(copy, "SELECT COUNT(*) FROM Task JOIN Category ON Task.category_id=Category.id;"));
        pending.Commit();
        Assert.Equal(3L, Scalar(writer, "SELECT COUNT(*) FROM Task;"));
        Assert.Equal(2L, Scalar(copy, "SELECT COUNT(*) FROM Task;"));
    }

    [Fact]
    public void EncryptedMultiChunkBackupRoundTripsAndRejectsWrongKeyAndTampering()
    {
        using (var connection = Open(Source))
            Execute(connection, "CREATE TABLE SyntheticBlob(payload BLOB); INSERT INTO SyntheticBlob VALUES(zeroblob(3145728));");

        var artifact = Store().Create(Now).Artifact;
        var bytes = File.ReadAllBytes(artifact.FilePath);
        Assert.True(bytes.Length > 3 * 1024 * 1024);
        Assert.False(bytes.AsSpan(0, 16).SequenceEqual("SQLite format 3\0"u8));
        Assert.ThrowsAny<CryptographicException>(() =>
            SqliteBackupStore.VerifyFile(artifact.FilePath, RandomNumberGenerator.GetBytes(32)));

        foreach (int index in new[] { 24, 32, 48, 1024 * 1024 + 64, bytes.Length - 1 })
        {
            var changed = (byte[])bytes.Clone();
            changed[index] ^= 1;
            var bad = Path.Combine(_temp.FullName, $"corrupt-{index}.fubak");
            File.WriteAllBytes(bad, changed);
            if (index == 24)
                Assert.Throws<InvalidDataException>(() => SqliteBackupStore.VerifyFile(bad, _key));
            else
                Assert.ThrowsAny<CryptographicException>(() => SqliteBackupStore.VerifyFile(bad, _key));
        }

        const int headerSize = 40;
        const int encryptedChunkSize = 1024 * 1024 + 16;
        var reordered = (byte[])bytes.Clone();
        bytes.AsSpan(headerSize + encryptedChunkSize, encryptedChunkSize)
            .CopyTo(reordered.AsSpan(headerSize, encryptedChunkSize));
        bytes.AsSpan(headerSize, encryptedChunkSize)
            .CopyTo(reordered.AsSpan(headerSize + encryptedChunkSize, encryptedChunkSize));
        var reorderedFile = Path.Combine(_temp.FullName, "reordered.fubak");
        File.WriteAllBytes(reorderedFile, reordered);
        Assert.ThrowsAny<CryptographicException>(() => SqliteBackupStore.VerifyFile(reorderedFile, _key));

        var truncated = Path.Combine(_temp.FullName, "truncated.fubak");
        File.WriteAllBytes(truncated, bytes[..^1]);
        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.VerifyFile(truncated, _key));
        var appended = Path.Combine(_temp.FullName, "appended.fubak");
        File.WriteAllBytes(appended, [.. bytes, 1]);
        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.VerifyFile(appended, _key));

        var destination = SqliteBackupStore.RestoreCopy(artifact.FilePath, _key, Restores);
        using var restored = Open(destination);
        Assert.Equal(3145728L, Scalar(restored, "SELECT length(payload) FROM SyntheticBlob;"));
    }

    [Fact]
    public void ExpirationKeepsExactlyThirtyDaysAndOnlyRemovesOwnOlderArtifacts()
    {
        var store = Store();
        var old = store.Create(Now.AddDays(-31), retainThirtyDays: false).Artifact;
        var boundary = store.Create(Now.AddDays(-30), retainThirtyDays: false).Artifact;
        var inside = store.Create(Now.AddDays(-29), retainThirtyDays: false).Artifact;
        var future = store.Create(Now.AddDays(1), retainThirtyDays: false).Artifact;
        var unrelated = Path.Combine(Backups, "unrelated.fubak");
        File.WriteAllText(unrelated, "do not touch");
        var stalePartial = old.FilePath + ".partial";
        File.WriteAllText(stalePartial, "unpublished encrypted file");

        var newBackup = store.Create(Now);
        Assert.True(newBackup.RetentionSucceeded);
        Assert.Equal(2, newBackup.ExpiredFilesRemoved);
        Assert.False(File.Exists(old.FilePath));
        Assert.False(File.Exists(stalePartial));
        Assert.True(File.Exists(boundary.FilePath));
        Assert.True(File.Exists(inside.FilePath));
        Assert.True(File.Exists(future.FilePath));
        Assert.True(File.Exists(unrelated));
        Assert.Equal(newBackup.Artifact, store.LatestAt(Now));
    }

    [Fact]
    public void FailedBackupDoesNotDeleteOlderEvidenceOrPublishAFile()
    {
        var store = Store();
        var old = store.Create(Now.AddDays(-45), retainThirtyDays: false).Artifact;
        File.Delete(Source);
        Assert.Throws<FileNotFoundException>(() => store.Create(Now));
        Assert.True(File.Exists(old.FilePath));
        Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
        File.WriteAllText(Source, "not a SQLite database");
        Assert.ThrowsAny<SqliteException>(() => store.Create(Now));
        Assert.True(File.Exists(old.FilePath));
        Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void InsufficientSpaceFailsBeforePublishingOrPruning()
    {
        var original = Store().Create(Now.AddDays(-31), retainThirtyDays: false).Artifact;
        var store = new SqliteBackupStore(BackupSettings.FromConfiguration(ConnectionString(Source),
            Backups, Convert.ToBase64String(_key), minimumFreeBytes: long.MaxValue / 2));
        Assert.Throws<IOException>(() => store.Create(Now));
        Assert.True(File.Exists(original.FilePath));
        Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void ForeignKeyViolationsPreventPublishingAnIncompleteSnapshot()
    {
        using (var connection = Open(Source))
        {
            Execute(connection, "PRAGMA foreign_keys=OFF;");
            Execute(connection, "INSERT INTO Task(user_id,title,status) VALUES(99999,'orphan fixture','Open');");
        }
        Assert.Throws<InvalidDataException>(() => Store().Create(Now));
        Assert.Empty(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void RestoreCopiesArePrivateUniqueAndNeverOverwriteExistingFiles()
    {
        var artifact = Store().Create(Now).Artifact;
        var first = SqliteBackupStore.RestoreCopy(artifact.FilePath, _key, Restores);
        var second = SqliteBackupStore.RestoreCopy(artifact.FilePath, _key, Restores);
        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(artifact.FilePath));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(first));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(first)!));
        }

        int existing = Directory.GetDirectories(Restores).Length;
        var corrupt = Path.Combine(_temp.FullName, "bad-restore.fubak");
        File.WriteAllBytes(corrupt, [0, 1, 2]);
        Assert.ThrowsAny<IOException>(() => SqliteBackupStore.RestoreCopy(corrupt, _key, Restores));
        Assert.Equal(existing, Directory.GetDirectories(Restores).Length);
        Assert.True(File.Exists(Source));
    }

    [Fact]
    public void StartupRevalidatesExistingBackupAndRecoversFromCorruption()
    {
        var store = Store();
        var clock = new MutableClock(Now);
        var worker = new SqliteBackupWorker(store, clock, NullLogger<SqliteBackupWorker>.Instance);
        Assert.True(worker.CheckOnce(default));
        Assert.False(worker.CheckOnce(default));
        var first = store.LatestAt(Now)!;
        var restarted = new SqliteBackupWorker(store, clock, NullLogger<SqliteBackupWorker>.Instance);
        Assert.False(restarted.CheckOnce(default));

        File.WriteAllText(first.FilePath, "corrupt");
        clock.Current = Now.AddMinutes(15);
        var next = new SqliteBackupWorker(store, clock, NullLogger<SqliteBackupWorker>.Instance);
        Assert.True(next.CheckOnce(default));
        Assert.NotEqual(first, store.LatestAt(clock.Current));

        clock.Current = Now.AddHours(23).AddMinutes(14);
        Assert.False(next.CheckOnce(default));
        clock.Current = Now.AddHours(23).AddMinutes(15);
        Assert.True(next.CheckOnce(default));
    }

    [Fact]
    public void ConfigurationIsOptInAndRejectsInvalidOrUnsafeSetup()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Backup:Enabled"] = "false";
        builder.AddFocusUpBackups("not a connection string"); // no backup setup when disabled

        builder.Configuration["Backup:Enabled"] = "true";
        Assert.Throws<InvalidOperationException>(() => builder.AddFocusUpBackups(ConnectionString(Source)));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            "Data Source=:memory:", Backups, Convert.ToBase64String(_key)));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            ConnectionString(Source), "relative", Convert.ToBase64String(_key)));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            ConnectionString(Source), Backups, "bad-key"));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            ConnectionString(Source), _temp.FullName, Convert.ToBase64String(_key)));
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            ConnectionString(Source), Backups, Convert.ToBase64String(_key), Backups));

        if (!OperatingSystem.IsWindows())
        {
            // A restrictive CI umask may strip unsafe bits during creation.
            // Set and verify the unsafe mode explicitly before exercising the guard.
            var insecureMode = UnixFileMode.UserRead | UnixFileMode.UserWrite |
                UnixFileMode.UserExecute | UnixFileMode.OtherRead;
            Directory.CreateDirectory(Backups);
            File.SetUnixFileMode(Backups, insecureMode);
            Assert.Equal(insecureMode, File.GetUnixFileMode(Backups));
            Assert.Throws<InvalidOperationException>(() => Store());
        }
    }

    [Fact]
    public void ValidConfigurationRegistersTheOptInWorker()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Backup:Enabled"] = "true";
        builder.Configuration["Backup:Directory"] = Backups;
        builder.Configuration["Backup:EncryptionKey"] = Convert.ToBase64String(_key);
        builder.AddFocusUpBackups(ConnectionString(Source));
        Assert.Contains(builder.Services, service => service.ServiceType == typeof(SqliteBackupStore));
        Assert.Contains(builder.Services, service => service.ServiceType == typeof(IHostedService)
            && service.ImplementationType == typeof(SqliteBackupWorker));
    }

    [Fact]
    public void CancelledBackupLeavesNoFinalOrPartialFile()
    {
        var store = Store();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => store.Create(Now, token: cancellation.Token));
        Assert.Empty(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void LatestBackupCannotBeRelabelledWithANewerCaptureTime()
    {
        var store = Store();
        var backup = store.Create(Now).Artifact;
        Assert.Throws<InvalidDataException>(() =>
            store.Verify(new BackupArtifact(backup.FilePath, backup.CapturedAt.AddDays(1))));
    }

    [Fact]
    public void BackupCommandUsesOnlyIsolatedEnvironmentAndNeverStartsTheHost()
    {
        var variables = new Dictionary<string, string?>
        {
            ["Backup__EncryptionKey"] = Convert.ToBase64String(_key),
            ["Backup__Directory"] = Backups,
            ["Backup__MinimumFreeBytes"] = null,
            ["ConnectionStrings__DefaultConnection"] = ConnectionString(Source)
        };
        var previous = variables.Keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var entry in variables)
                Environment.SetEnvironmentVariable(entry.Key, entry.Value);
            Assert.True(BackupCommand.IsBackupCommand(["backup-create"]));
            Assert.False(BackupCommand.IsBackupCommand([]));
            Assert.False(BackupCommand.IsBackupCommand(["--urls", "http://localhost:5167"]));
            Assert.Equal(0, BackupCommand.Execute(["backup-create"]));
            var file = Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
            Assert.Equal(0, BackupCommand.Execute(["backup-verify", file]));
            Assert.Equal(0, BackupCommand.Execute(["backup-restore-copy", file, Restores]));
            Assert.Equal(2, BackupCommand.Execute(["backup-verify"]));
            Environment.SetEnvironmentVariable("Backup__MinimumFreeBytes", "not-a-number");
            Assert.Equal(1, BackupCommand.Execute(["backup-create"]));
            Environment.SetEnvironmentVariable("Backup__EncryptionKey", "invalid");
            Assert.Equal(1, BackupCommand.Execute(["backup-verify", file]));
            Environment.SetEnvironmentVariable("Backup__EncryptionKey", Convert.ToBase64String(_key));
            Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", null);
            Assert.Equal(1, BackupCommand.Execute(["backup-create"]));
            Assert.Single(Directory.GetFiles(Backups, "*.fubak"));
            Assert.True(File.Exists(Source));
        }
        finally
        {
            foreach (var entry in previous)
                Environment.SetEnvironmentVariable(entry.Key, entry.Value);
        }
    }

    [Fact]
    public void BackupOfUnrelatedDatabaseCannotPassTheRestoreGate()
    {
        using (var connection = Open(Source))
            Execute(connection, "DROP TABLE PasswordResetToken;");
        Assert.Throws<InvalidDataException>(() => Store().Create(Now));
        Assert.Empty(Directory.GetFiles(Backups, "*.fubak"));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void AuthenticatedContainerRejectsImpossibleLengthWithoutRestoringPlaintext()
    {
        var artifact = Store().Create(Now).Artifact;
        var malformed = File.ReadAllBytes(artifact.FilePath);
        // An attacker-controlled size must not overflow the container length calculation
        // or trigger disk allocation for an impossible plaintext size.
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(
            malformed.AsSpan(24, 8), long.MaxValue);
        var file = Path.Combine(_temp.FullName, "impossible-length.fubak");
        File.WriteAllBytes(file, malformed);

        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.VerifyFile(file, _key));
        Assert.Throws<InvalidDataException>(() => SqliteBackupStore.RestoreCopy(file, _key, Restores));
        Assert.Empty(Directory.GetDirectories(Restores));
        Assert.Equal(Now, SqliteBackupStore.VerifyFile(artifact.FilePath, _key));
    }

    [Fact]
    public void BackupRejectsDatabaseWithCorruptedIndexAndPreservesLastGoodSnapshot()
    {
        var store = Store();
        var previous = store.Create(Now.AddDays(-31), retainThirtyDays: false).Artifact;
        int indexPage;
        int pageSize;
        using (var connection = Open(Source))
        {
            Assert.Equal("delete", Scalar(connection, "PRAGMA journal_mode=DELETE;"));
            Execute(connection, "CREATE INDEX synthetic_title_index ON Task(title);");
            indexPage = Convert.ToInt32(Scalar(connection,
                "SELECT rootpage FROM sqlite_master WHERE name='synthetic_title_index';"));
            pageSize = Convert.ToInt32(Scalar(connection, "PRAGMA page_size;"));
        }

        // Damage only the index's stored key; the table row and SQLite page
        // structure remain intact, so integrity_check must detect disagreement.
        var bytes = File.ReadAllBytes(Source);
        int pageOffset = (indexPage - 1) * pageSize;
        int keyOffset = bytes.AsSpan(pageOffset, pageSize).IndexOf("Before snapshot"u8);
        Assert.True(keyOffset >= 0, "Expected synthetic key in the index page.");
        bytes[pageOffset + keyOffset] = (byte)'X';
        File.WriteAllBytes(Source, bytes);

        var failure = Assert.Throws<InvalidDataException>(() => store.Create(Now));
        Assert.Equal("SQLite integrity check failed.", failure.Message);
        Assert.Equal(previous.FilePath, Assert.Single(Directory.GetFiles(Backups, "*.fubak")));
        Assert.Equal(previous.CapturedAt, SqliteBackupStore.VerifyFile(previous.FilePath, _key));
        Assert.Empty(Directory.GetFiles(Backups, "*.partial"));
    }

    [Fact]
    public void SchedulingHandlesInitialRunClockRollbackAndExactDueBoundary()
    {
        Assert.True(SqliteBackupWorker.IsDue(null, Now));
        Assert.True(SqliteBackupWorker.IsDue(Now.AddTicks(1), Now));
        Assert.False(SqliteBackupWorker.IsDue(Now, Now));
        Assert.False(SqliteBackupWorker.IsDue(Now.AddHours(-23).AddTicks(1), Now));
        Assert.True(SqliteBackupWorker.IsDue(Now.AddHours(-23), Now));
    }

    [Fact]
    public void BackupDirectoryMayBeSiblingOfWebRootButCannotBeItsDescendant()
    {
        var webRoot = Path.Combine(_temp.FullName, "wwwroot");
        var sibling = Path.Combine(_temp.FullName, "wwwroot-private");
        var allowed = BackupSettings.FromConfiguration(ConnectionString(Source), sibling,
            Convert.ToBase64String(_key), webRoot);
        Assert.Equal(sibling, allowed.DirectoryPath);
        Assert.Throws<InvalidOperationException>(() => BackupSettings.FromConfiguration(
            ConnectionString(Source), Path.Combine(webRoot, "private"),
            Convert.ToBase64String(_key), webRoot));
    }

    private SqliteBackupStore Store() => new(BackupSettings.FromConfiguration(
        ConnectionString(Source), Backups, Convert.ToBase64String(_key)));

    private static SqliteConnection Open(string file)
    {
        var connection = new SqliteConnection(ConnectionString(file));
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}
