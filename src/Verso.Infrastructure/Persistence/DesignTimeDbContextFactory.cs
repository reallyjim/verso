using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Verso.Application.Libraries;

namespace Verso.Infrastructure.Persistence;

/// <summary>
/// Used only by the `dotnet ef` tools to create migrations. Adding a migration does not connect to a
/// database, so the connection string is a placeholder.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<VersoDbContext>
{
    public VersoDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, "Host=localhost;Database=verso_design");
        return new VersoDbContext(options.Options, new FixedCurrentLibrary(null));
    }
}
