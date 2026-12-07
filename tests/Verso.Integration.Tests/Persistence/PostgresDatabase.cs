using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Verso.Application.Libraries;
using Verso.Infrastructure.Persistence;

namespace Verso.Integration.Tests.Persistence;

/// <summary>
/// One throwaway Postgres container for every test in the "Postgres" collection, with all migrations
/// applied. Tests share the database, so each one creates its own data (fresh IDs and ISBNs) rather than
/// assuming the tables are empty. Never points at a real server.
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateContext(libraryId: null);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>A context scoped to <paramref name="libraryId"/>, as a request for that library would get.</summary>
    public VersoDbContext CreateContext(Guid? libraryId)
    {
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, ConnectionString);
        return new VersoDbContext(options.Options, new FixedCurrentLibrary(libraryId));
    }

    /// <summary>Runs SQL directly, bypassing EF Core and the domain, to test what the database itself enforces.</summary>
    public async Task<int> ExecuteAsync(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync();
    }

    public async Task<List<T>> QueryAsync<T>(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        var results = new List<T>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(reader.GetFieldValue<T>(0));
        }

        return results;
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresDatabase>
{
    public const string Name = "Postgres";
}
