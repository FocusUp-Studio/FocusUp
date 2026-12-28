namespace FocusUp.Infrastructure.Backups;

/// <summary>Private plaintext staging and encrypted backup artifacts.</summary>
internal static class PrivateBackupFiles
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    public static void EnsurePrivateDirectory(string path)
    {
        RejectLinkedAncestors(path);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, PrivateDirectory);
            if ((File.GetUnixFileMode(path) & ~PrivateDirectory) != 0)
                throw new InvalidOperationException("Backup directory must be accessible only to the service account.");
        }

        RejectLinkedAncestors(path);
    }

    private static void RejectLinkedAncestors(string path)
    {
        for (DirectoryInfo? current = new DirectoryInfo(path); current is not null; current = current.Parent)
        {
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Backup directories must not traverse symbolic links.");
        }
    }

    public static DirectoryInfo NewStagingDirectory(string prefix)
    {
        var tempRoot = Path.GetFullPath(Path.GetTempPath());
        RejectPublicPath(tempRoot);
        var stage = Directory.CreateTempSubdirectory(prefix);
        EnsurePrivateDirectory(stage.FullName);
        return stage;
    }

    public static void RejectPublicPath(string path)
    {
        if (BackupSettings.IsWithin(path, Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"))
            || BackupSettings.IsWithin(path, Path.Combine(AppContext.BaseDirectory, "wwwroot")))
            throw new InvalidOperationException("Backup and restore staging must not be inside the public web root.");
    }

    public static void RequireCapacity(string location, long neededBytes,
        long reserve = BackupSettings.DefaultMinimumFreeBytes)
    {
        var drive = DriveInfo.GetDrives()
            .Where(candidate => BackupSettings.IsWithin(location, candidate.RootDirectory.FullName))
            .OrderByDescending(candidate => candidate.RootDirectory.FullName.Length)
            .FirstOrDefault() ?? throw new IOException("Unable to establish backup free space.");
        if (drive.AvailableFreeSpace < checked(neededBytes + reserve))
            throw new IOException("Insufficient free space for a safe backup or restoration.");
    }

    public static FileStream NewFile(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = PrivateFile;
        return new FileStream(path, options);
    }

    public static FileStream AcquireLock(string directory)
    {
        var path = Path.Combine(directory, ".focusup-backup.lock");
        var options = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = PrivateFile;
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Backup lock must not be a symbolic link.");
        return new FileStream(path, options);
    }
}
