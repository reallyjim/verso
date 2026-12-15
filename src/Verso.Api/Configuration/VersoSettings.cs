using Npgsql;

namespace Verso.Api.Configuration;

/// <summary>
/// Application settings read from environment variables (docs/SPEC.md section 14).
/// Locally the variables come from a git-ignored .env file (loaded with DotNetEnv);
/// in Docker Compose they come from env_file. Property names match the variable names.
/// </summary>
public sealed class VersoSettings
{
    public const string PostgresDbKey = "POSTGRES_DB";
    public const string PostgresUserKey = "POSTGRES_USER";
    public const string PostgresPasswordKey = "POSTGRES_PASSWORD";
    public const string DatabaseConnectionKey = "DATABASE_CONNECTION";
    public const string AppBaseUrlKey = "APP_BASE_URL";
    public const string OpenLibraryUserAgentKey = "OPENLIBRARY_USER_AGENT";
    public const string OpenLibraryBaseUrlKey = "OPENLIBRARY_BASE_URL";
    public const string OpenLibraryCoversBaseUrlKey = "OPENLIBRARY_COVERS_BASE_URL";

    // POSTGRES_* are only required when DATABASE_CONNECTION (a full override) is not set.
    public string? PostgresDb { get; set; }
    public string? PostgresUser { get; set; }
    public string? PostgresPassword { get; set; }

    public string PostgresHost { get; set; } = "localhost";
    public int PostgresPort { get; set; } = 5432;

    public string? DatabaseConnection { get; set; }
    public string AppBaseUrl { get; set; } = "";
    public string OpenLibraryUserAgent { get; set; } = "";
    public string? GoogleBooksApiKey { get; set; }
    public string? LibraryThingDevKey { get; set; }

    /// <summary>Overrides https://openlibrary.org/, e.g. with a stub server in end-to-end tests. Normally unset.</summary>
    public string? OpenLibraryBaseUrl { get; set; }

    /// <summary>Overrides https://covers.openlibrary.org/, for the same purpose. Normally unset.</summary>
    public string? OpenLibraryCoversBaseUrl { get; set; }
    public string CoversPath { get; set; } = "/data/covers";
    /// <summary>Days a deleted copy stays in the Trash (TRASH_RETENTION_DAYS, default 30). Below 1 is invalid.</summary>
    public int TrashRetentionDays { get; set; } = DefaultTrashRetentionDays;

    public const int DefaultTrashRetentionDays = 30;
    public const string TrashRetentionDaysKey = "TRASH_RETENTION_DAYS";

    /// <summary>Days activity log entries are kept (ACTIVITY_RETENTION_DAYS, default 365). Below 1 is invalid.</summary>
    public int ActivityRetentionDays { get; set; } = DefaultActivityRetentionDays;

    public const int DefaultActivityRetentionDays = 365;
    public const string ActivityRetentionDaysKey = "ACTIVITY_RETENTION_DAYS";

    public string? AdminEmail { get; set; }
    public string? AdminInitialPassword { get; set; }

    /// <summary>DATABASE_CONNECTION when set; otherwise a connection string built from the POSTGRES_* values.</summary>
    public string ConnectionString() =>
        DatabaseConnection ?? new NpgsqlConnectionStringBuilder
        {
            Host = PostgresHost,
            Port = PostgresPort,
            Database = PostgresDb,
            Username = PostgresUser,
            Password = PostgresPassword,
        }.ConnectionString;

    /// <summary>Fills this instance from configuration (environment variables) using the variable names above.</summary>
    public void Load(IConfiguration configuration)
    {
        PostgresDb = Read(configuration, PostgresDbKey);
        PostgresUser = Read(configuration, PostgresUserKey);
        PostgresPassword = Read(configuration, PostgresPasswordKey);
        PostgresHost = Read(configuration, "POSTGRES_HOST") ?? "localhost";
        PostgresPort = int.TryParse(Read(configuration, "POSTGRES_PORT"), out var port) ? port : 5432;
        DatabaseConnection = Read(configuration, DatabaseConnectionKey);
        AppBaseUrl = Read(configuration, AppBaseUrlKey) ?? "";
        OpenLibraryUserAgent = Read(configuration, OpenLibraryUserAgentKey) ?? "";
        GoogleBooksApiKey = Read(configuration, "GOOGLE_BOOKS_API_KEY");
        LibraryThingDevKey = Read(configuration, "LIBRARYTHING_DEV_KEY");
        OpenLibraryBaseUrl = Read(configuration, OpenLibraryBaseUrlKey);
        OpenLibraryCoversBaseUrl = Read(configuration, OpenLibraryCoversBaseUrlKey);
        CoversPath = Read(configuration, "COVERS_PATH") ?? "/data/covers";
        // A value that is not a whole number becomes 0, which the validator reports by name.
        TrashRetentionDays = Read(configuration, TrashRetentionDaysKey) is { } days
            ? (int.TryParse(days, out var parsed) ? parsed : 0)
            : DefaultTrashRetentionDays;
        ActivityRetentionDays = Read(configuration, ActivityRetentionDaysKey) is { } activityDays
            ? (int.TryParse(activityDays, out var parsedActivity) ? parsedActivity : 0)
            : DefaultActivityRetentionDays;
        AdminEmail = Read(configuration, "ADMIN_EMAIL");
        AdminInitialPassword = Read(configuration, "ADMIN_INITIAL_PASSWORD");
    }

    private static string? Read(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
