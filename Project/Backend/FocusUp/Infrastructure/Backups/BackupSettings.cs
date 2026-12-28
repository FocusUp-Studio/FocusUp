using Microsoft.Data.Sqlite;

namespace FocusUp.Infrastructure.Backups;

/// <summary>Operator-only settings; never include their values in logs or HTTP responses.</summary>
public sealed class BackupSettings
{
    public const long DefaultMinimumFreeBytes = 64L * 1024 * 1024;
    public string DatabasePath { get; }
    public string DirectoryPath { get; }
    internal byte[] Key { get; }
    public long MinimumFreeBytes { get; }

    private BackupSettings(string databasePath, string directoryPath, byte[] key, long minimumFreeBytes)
    {
        DatabasePath = databasePath;
        DirectoryPath = directoryPath;
        Key = key;
        MinimumFreeBytes = minimumFreeBytes;
    }

    public static BackupSettings FromConfiguration(string connectionString, string? directory,
        string? encodedKey, string? webRoot = null, long minimumFreeBytes = DefaultMinimumFreeBytes)
    {
        var config = new SqliteConnectionStringBuilder(connectionString);
        if (config.Mode == SqliteOpenMode.Memory || string.IsNullOrWhiteSpace(config.DataSource)
            || !Path.IsPathFullyQualified(config.DataSource))
            throw new InvalidOperationException("Backup requires an absolute, file-backed SQLite database.");
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("Backup:Directory must be an absolute private directory.");

        var source = Path.GetFullPath(config.DataSource);
        var target = Path.GetFullPath(directory);
        if (IsWithin(source, target))
            throw new InvalidOperationException("Backup directory must not contain the live database.");
        if (webRoot is not null && IsWithin(target, Path.GetFullPath(webRoot)))
            throw new InvalidOperationException("Backup directory must be outside the public web root.");

        if (minimumFreeBytes < DefaultMinimumFreeBytes)
            throw new InvalidOperationException("Backup:MinimumFreeBytes must be at least 64 MiB.");
        var key = ParseKey(encodedKey);
        return new BackupSettings(source, target, key, minimumFreeBytes);
    }

    public static byte[] ParseKey(string? value)
    {
        try
        {
            var result = Convert.FromBase64String(value ?? "");
            if (result.Length == 32)
                return result;
        }
        catch (FormatException) { }
        throw new InvalidOperationException("Backup:EncryptionKey must contain 32 random bytes encoded as Base64.");
    }

    internal static bool IsWithin(string candidate, string parent)
    {
        var relative = Path.GetRelativePath(parent, candidate);
        return !Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
