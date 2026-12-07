using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Verso.Application.Libraries;
using Verso.Infrastructure.Persistence;

namespace Verso.Integration.Tests.Persistence;

/// <summary>
/// One throwaway Postgres container for every test in the "Postgres" collection, with all migrations
/// applied. Persistence tests share the default database, so each one creates its own data (fresh IDs and
/// ISBNs) rather than assuming the tables are empty. API tests get a fresh database each, copied from a
/// migrated template (<see cref="CreateDatabaseAsync"/>). Never points at a real server.
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    private const string TemplateDatabase = "verso_template";

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using (var db = CreateContext(libraryId: null))
        {
            await db.Database.MigrateAsync();
        }

        // A migrated template, never used directly, so CREATE DATABASE ... TEMPLATE can copy it quickly.
        // Pooling is off so no idle connection keeps the template busy (copying needs it unused).
        await ExecuteAsync($"CREATE DATABASE {TemplateDatabase}");
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, WithDatabase(TemplateDatabase, pooling: false));
        await using (var template = new VersoDbContext(options.Options, new FixedCurrentLibrary(null)))
        {
            await template.Database.MigrateAsync();
        }
    }

    /// <summary>A new, empty, fully migrated database. Returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"verso_{Guid.NewGuid():N}";
        await ExecuteAsync($"CREATE DATABASE {name} TEMPLATE {TemplateDatabase}");
        return WithDatabase(name, pooling: true);
    }

    /// <summary>
    /// Drops a database made by <see cref="CreateDatabaseAsync"/>. Each test's app keeps a pool of idle
    /// connections to its own database; without this they add up across tests until Postgres refuses new
    /// clients ("53300: too many clients"). FORCE closes any connection still open.
    /// </summary>
    public async Task DropDatabaseAsync(string connectionString)
    {
        NpgsqlConnection.ClearPool(new NpgsqlConnection(connectionString));
        var name = new NpgsqlConnectionStringBuilder(connectionString).Database;
        await ExecuteAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
    }

    private string WithDatabase(string name, bool pooling) =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name, Pooling = pooling }.ConnectionString;

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>A context scoped to <paramref name="libraryId"/>, as a request for that library would get.</summary>
    public VersoDbContext CreateContext(Guid? libraryId)
    {
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, ConnectionString);
        return new VersoDbContext(options.Options, new FixedCurrentLibrary(libraryId));
    }

    /// <summary>Runs SQL directly on the shared database, bypassing EF Core and the domain.</summary>
    public Task<int> ExecuteAsync(string sql, params object[] parameters) => Sql.ExecuteAsync(ConnectionString, sql, parameters);

    public Task<List<T>> QueryAsync<T>(string sql, params object[] parameters) => Sql.QueryAsync<T>(ConnectionString, sql, parameters);
}

/// <summary>Plain SQL helpers, to check what the database itself stores and enforces. Parameters are $1, $2, ...</summary>
public static class Sql
{
    public static async Task<int> ExecuteAsync(string connectionString, string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    public static async Task<List<T>> QueryAsync<T>(string connectionString, string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = Command(connection, sql, parameters);
        var results = new List<T>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(reader.GetFieldValue<T>(0));
        }

        return results;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return command;
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresDatabase>
{
    public const string Name = "Postgres";
}
