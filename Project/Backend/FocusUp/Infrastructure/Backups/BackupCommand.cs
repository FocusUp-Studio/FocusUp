using System.Security.Cryptography;
using System.Globalization;

namespace FocusUp.Infrastructure.Backups;

/// <summary>Offline operator commands; no HTTP listener, migrations or production restoration.</summary>
public static class BackupCommand
{
    public static bool IsBackupCommand(string[] args) =>
        args.Length != 0 && args[0] is "backup-create" or "backup-verify" or "backup-restore-copy";

    public static int Execute(string[] args)
    {
        byte[]? key = null;
        try
        {
            var encoded = Environment.GetEnvironmentVariable("Backup__EncryptionKey");
            if (args is ["backup-create"])
            {
                var source = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
                    ?? throw new InvalidOperationException("A persistent SQLite connection is required.");
                var settings = BackupSettings.FromConfiguration(source,
                    Environment.GetEnvironmentVariable("Backup__Directory"), encoded,
                    Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                    ParseMinimumFree());
                key = settings.Key;
                var backup = new SqliteBackupStore(settings).Create(DateTimeOffset.UtcNow, retainThirtyDays: false);
                Console.WriteLine("Verified encrypted backup created: " + Path.GetFileName(backup.Artifact.FilePath));
                return 0;
            }

            key = BackupSettings.ParseKey(encoded);
            if (args is ["backup-verify", var file])
            {
                var timestamp = SqliteBackupStore.VerifyFile(file, key);
                Console.WriteLine($"Backup restore verified. Captured UTC: {timestamp:O}.");
                return 0;
            }
            if (args is ["backup-restore-copy", var sourceFile, var parent])
            {
                var restored = SqliteBackupStore.RestoreCopy(sourceFile, key, parent);
                Console.WriteLine("Verified disposable restore copy: " + restored);
                return 0;
            }
            Console.Error.WriteLine("Usage: backup-create | backup-verify <backup> | backup-restore-copy <backup> <absolute-private-parent>");
            return 2;
        }
        catch (Exception exception)
        {
            // Exception texts may contain paths or sensitive database details.
            Console.Error.WriteLine($"Backup operation failed ({exception.GetType().Name}).");
            return 1;
        }
        finally
        {
            if (key is not null)
                CryptographicOperations.ZeroMemory(key);
        }
    }

    private static long ParseMinimumFree()
    {
        var supplied = Environment.GetEnvironmentVariable("Backup__MinimumFreeBytes");
        return supplied is null ? BackupSettings.DefaultMinimumFreeBytes
            : long.Parse(supplied, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
