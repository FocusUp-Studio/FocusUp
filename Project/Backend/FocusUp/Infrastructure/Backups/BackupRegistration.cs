using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FocusUp.Infrastructure.Backups;

public static class BackupRegistration
{
    public static void AddFocusUpBackups(this WebApplicationBuilder builder, string connectionString)
    {
        if (!builder.Configuration.GetValue<bool>("Backup:Enabled"))
            return;
        var settings = BackupSettings.FromConfiguration(connectionString,
            builder.Configuration["Backup:Directory"], builder.Configuration["Backup:EncryptionKey"],
            builder.Environment.WebRootPath ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot"),
            builder.Configuration.GetValue<long?>("Backup:MinimumFreeBytes") ?? BackupSettings.DefaultMinimumFreeBytes);
        // Validate configured storage before migration; no backup unless enabled.
        builder.Services.AddSingleton(new SqliteBackupStore(settings));
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddHostedService<SqliteBackupWorker>();
    }
}
