using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Attention;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Application.Summary;
using Verso.Application.Tags;
using Verso.Application.Trash;
using Verso.Infrastructure.Identity;
using Verso.Infrastructure.Persistence.Repositories;

namespace Verso.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    /// <summary>
    /// Registers <see cref="VersoDbContext"/> (scoped, one per request) for Postgres. The connection string is
    /// resolved when the first context is created, after configuration has been validated.
    /// </summary>
    public static IServiceCollection AddVersoPersistence(
        this IServiceCollection services, Func<IServiceProvider, string> connectionString) =>
        services
            .AddDbContext<VersoDbContext>((provider, options) => Configure(options, connectionString(provider)))
            .AddScoped<IUnitOfWork, UnitOfWork>()
            .AddScoped<IInvitationRepository, InvitationRepository>()
            .AddScoped<ILibraryRepository, LibraryRepository>()
            .AddScoped<IEditionRepository, EditionRepository>()
            .AddScoped<IPersonRepository, PersonRepository>()
            .AddScoped<ICopyRepository, CopyRepository>()
            .AddScoped<ITagRepository, TagRepository>()
            .AddScoped<ITagAdminRepository, TagAdminRepository>()
            .AddScoped<ISummaryRepository, SummaryRepository>()
            .AddScoped<ITrashRepository, TrashRepository>()
            .AddScoped<IAttentionRepository, AttentionRepository>()
            .AddScoped<IActivityLog, ActivityLog>()
            .AddScoped<IActivityRepository, ActivityRepository>()
            .AddScoped<IUserAccounts, UserAccounts>();

    /// <summary>The one place the database provider is configured, shared by the app, tests and design-time tools.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    /// <summary>
    /// Applies pending migrations. Safe to run repeatedly: applied migrations are skipped, and EF Core takes
    /// a database lock so two instances starting together cannot both migrate.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VersoDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
