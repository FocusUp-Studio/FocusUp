using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace FocusUp.Infrastructure.Backups;

public sealed record BackupArtifact(string FilePath, DateTimeOffset CapturedAt);

public sealed record BackupResult(BackupArtifact Artifact, int ExpiredFilesRemoved, bool RetentionSucceeded);

/// <summary>Creates standalone, encrypted snapshots, and never writes to the live database.</summary>
public sealed class SqliteBackupStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private const string Prefix = "focusup-";
    private const string TimestampFormat = "yyyyMMdd'T'HHmmssfffffff'Z'";
    private const string Extension = ".fubak";
    private readonly BackupSettings _settings;

    public SqliteBackupStore(BackupSettings settings)
    {
        _settings = settings;
        PrivateBackupFiles.EnsurePrivateDirectory(settings.DirectoryPath);
        var probe = Path.Combine(settings.DirectoryPath, $".write-test-{Guid.NewGuid():N}");
        using (PrivateBackupFiles.NewFile(probe)) { }
        File.Delete(probe);
    }

    public BackupResult Create(DateTimeOffset capturedAt, bool retainThirtyDays = true,
        CancellationToken token = default)
    {
        using var backupLock = PrivateBackupFiles.AcquireLock(_settings.DirectoryPath);
        var fileName = $"{Prefix}{capturedAt.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}{Extension}";
        var final = Path.Combine(_settings.DirectoryPath, fileName);
        var partial = final + ".partial";
        var stage = PrivateBackupFiles.NewStagingDirectory("focusup-backup-");
        try
        {
            token.ThrowIfCancellationRequested();
            var snapshot = Path.Combine(stage.FullName, "snapshot.sqlite");
            CheckCapacity(stage.FullName, EstimateSourceBytes());
            Capture(snapshot);
            EnsureStandalone(snapshot);
            // Recheck actual snapshot size after the online copy; the live DB may have grown.
            CheckCapacity(stage.FullName, new FileInfo(snapshot).Length);
            CheckDatabase(snapshot);

            var restored = Path.Combine(stage.FullName, "verified.sqlite");
            EncryptedBackupFormat.Encrypt(snapshot, partial, _settings.Key, capturedAt, token);
            var authenticatedTime = EncryptedBackupFormat.Decrypt(partial, restored, _settings.Key, token);
            CheckDatabase(restored);
            ConfirmRestoredBytes(snapshot, restored, capturedAt, authenticatedTime);
            token.ThrowIfCancellationRequested();

            // Rename within the same filesystem only after successful restoration.
            File.Move(partial, final, overwrite: false);
            var artifact = new BackupArtifact(final, capturedAt.ToUniversalTime());
            return retainThirtyDays ? ApplyRetention(artifact) : new BackupResult(artifact, 0, true);
        }
        finally
        {
            try { File.Delete(partial); }
            finally { stage.Delete(recursive: true); }
        }
    }

    public BackupArtifact? LatestAt(DateTimeOffset now)
    {
        return ListFiles()
            .Where(file => file.CapturedAt <= now)
            .OrderByDescending(file => file.CapturedAt)
            .FirstOrDefault();
    }

    public void Verify(BackupArtifact artifact, CancellationToken token = default)
    {
        var authenticatedTime = VerifyFile(artifact.FilePath, _settings.Key, token);
        if (authenticatedTime != artifact.CapturedAt)
            throw new InvalidDataException("Backup filename does not match its authenticated capture time.");
    }

    public static DateTimeOffset VerifyFile(string file, byte[] key, CancellationToken token = default)
    {
        var stage = PrivateBackupFiles.NewStagingDirectory("focusup-verify-");
        try
        {
            PrivateBackupFiles.RequireCapacity(stage.FullName, new FileInfo(file).Length);
            var target = Path.Combine(stage.FullName, "verified.sqlite");
            var timestamp = EncryptedBackupFormat.Decrypt(file, target, key, token);
            CheckDatabase(target);
            token.ThrowIfCancellationRequested();
            return timestamp;
        }
        finally
        {
            stage.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Export only a validated disposable copy in a fresh, private subdirectory.
    /// Neither this method nor the CLI can replace a live database.
    /// </summary>
    public static string RestoreCopy(string file, byte[] key, string privateParent,
        CancellationToken token = default)
    {
        if (!Path.IsPathFullyQualified(privateParent))
            throw new InvalidOperationException("Restore copy requires an absolute private directory.");

        var parent = Path.GetFullPath(privateParent);
        PrivateBackupFiles.RejectPublicPath(parent);
        PrivateBackupFiles.EnsurePrivateDirectory(parent);
        var stage = PrivateBackupFiles.NewStagingDirectory("focusup-restore-");
        var destination = Path.Combine(parent, $"focusup-restored-{Guid.NewGuid():N}");
        try
        {
            var bytes = checked(new FileInfo(file).Length * 2);
            PrivateBackupFiles.RequireCapacity(stage.FullName, bytes);
            PrivateBackupFiles.RequireCapacity(parent, bytes);
            var restored = Path.Combine(stage.FullName, "restored.sqlite");
            EncryptedBackupFormat.Decrypt(file, restored, key, token);
            CheckDatabase(restored);
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(destination) || File.Exists(destination))
                throw new IOException("Restore copy path already exists.");
            PrivateBackupFiles.EnsurePrivateDirectory(destination);
            try
            {
                using var input = File.OpenRead(restored);
                var copy = Path.Combine(destination, "focusup-restored.sqlite");
                using (var output = PrivateBackupFiles.NewFile(copy))
                {
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                CheckDatabase(copy);
                ConfirmSameBytes(restored, copy);
                return copy;
            }
            catch
            {
                Directory.Delete(destination, recursive: true);
                throw;
            }
        }
        finally
        {
            stage.Delete(recursive: true);
        }
    }

    private long EstimateSourceBytes()
    {
        if (!File.Exists(_settings.DatabasePath))
            throw new FileNotFoundException("Configured SQLite database is unavailable.");
        var mainBytes = new FileInfo(_settings.DatabasePath).Length;
        var wal = _settings.DatabasePath + "-wal";
        try { return checked(mainBytes + new FileInfo(wal).Length); }
        catch (FileNotFoundException) { return mainBytes; }
    }

    private void CheckCapacity(string stage, long estimatedBytes)
    {
        // Conservatively reserve space for the snapshot, encrypted artifact, verification
        // copy and overhead on BOTH filesystems, since they may share the database volume.
        var required = checked(estimatedBytes * 3 + 1024 * 1024);
        PrivateBackupFiles.RequireCapacity(_settings.DirectoryPath, required, _settings.MinimumFreeBytes);
        PrivateBackupFiles.RequireCapacity(stage, required, _settings.MinimumFreeBytes);
    }

    private void Capture(string snapshot)
    {
        if (!File.Exists(_settings.DatabasePath))
            throw new FileNotFoundException("Configured SQLite database is unavailable.");
        using var source = Open(_settings.DatabasePath, SqliteOpenMode.ReadOnly);
        using var destination = Open(snapshot, SqliteOpenMode.ReadWriteCreate);
        source.BackupDatabase(destination);
        using var command = destination.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = DELETE;";
        if (!string.Equals(command.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Could not make the SQLite snapshot independent of journal files.");
    }

    private static SqliteConnection Open(string file, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = mode,
            Pooling = false,
            Cache = SqliteCacheMode.Private,
            DefaultTimeout = 15,
            ForeignKeys = true
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void EnsureStandalone(string file)
    {
        foreach (var suffix in new[] { "-wal", "-journal", "-shm" })
            if (File.Exists(file + suffix))
                throw new InvalidDataException("SQLite snapshot still has journal files.");
    }

    private static void CheckDatabase(string file)
    {
        using var connection = Open(file, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        using (var rows = command.ExecuteReader())
        {
            if (!rows.Read() || rows.GetString(0) != "ok" || rows.Read())
                throw new InvalidDataException("SQLite integrity check failed.");
        }
        command.CommandText = "PRAGMA foreign_key_check;";
        using (var rows = command.ExecuteReader())
        {
            if (rows.Read())
                throw new InvalidDataException("SQLite foreign key check failed.");
        }
        // A valid empty SQLite file or an unrelated SQLite schema is not FocusUp.
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type = 'table' AND name IN (
                'User','Category','Task','TaskLog','XPEvent','UserStats',
                'Badge','UserBadge','UserRefreshToken','SchemaMigrations','PasswordResetToken'
            );
            """;
        if (Convert.ToInt64(command.ExecuteScalar()) != 11)
            throw new InvalidDataException("Required FocusUp schema is missing.");
        command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations;";
        if (Convert.ToInt64(command.ExecuteScalar()) <= 0)
            throw new InvalidDataException("FocusUp migration history is missing.");
    }

    private static void ConfirmRestoredBytes(string snapshot, string restored,
        DateTimeOffset expectedTime, DateTimeOffset actualTime)
    {
        if (expectedTime != actualTime)
            throw new InvalidDataException("Restored backup has a different capture time.");
        ConfirmSameBytes(snapshot, restored);
    }

    private static void ConfirmSameBytes(string source, string restored)
    {
        using var input = File.OpenRead(source);
        using var output = File.OpenRead(restored);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(input), SHA256.HashData(output)))
            throw new InvalidDataException("Restored backup differs from its original SQLite snapshot.");
    }

    private BackupResult ApplyRetention(BackupArtifact artifact)
    {
        int removed = 0;
        try
        {
            foreach (var file in ListFiles(includePartial: true))
            {
                if (file.CapturedAt >= artifact.CapturedAt - Retention)
                    continue;
                File.Delete(file.FilePath);
                removed++;
            }
            return new BackupResult(artifact, removed, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A verified new backup remains usable even if cleanup fails.
            return new BackupResult(artifact, removed, false);
        }
    }

    private IEnumerable<BackupArtifact> ListFiles(bool includePartial = false)
    {
        foreach (var path in Directory.EnumerateFiles(_settings.DirectoryPath))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                continue;
            var name = Path.GetFileName(path);
            if (includePartial && name.EndsWith(".partial", StringComparison.Ordinal))
                name = name[..^8];
            if (!name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(Extension, StringComparison.Ordinal))
                continue;
            var body = name[Prefix.Length..^Extension.Length];
            var parts = body.Split('-');
            if (parts.Length != 2 || !Guid.TryParseExact(parts[1], "N", out _) ||
                !DateTimeOffset.TryParseExact(parts[0], TimestampFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
                continue;
            yield return new BackupArtifact(path, time);
        }
    }
}
