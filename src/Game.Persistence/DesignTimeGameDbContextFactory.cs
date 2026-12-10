using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Game.Persistence;

/// <summary>
/// Allows EF Core design-time commands (e.g., <c>dotnet ef migrations add</c> or Package Manager Console)
/// to instantiate <see cref="GameDbContext"/> targeting LocalDB without booting the full web host.
/// </summary>
public sealed class DesignTimeGameDbContextFactory : IDesignTimeDbContextFactory<GameDbContext>
{
    private const string DefaultLocalDbConnection =
        "Server=(localdb)\\mssqllocaldb;Database=CradleRpgDb;Trusted_Connection=True;MultipleActiveResultSets=true";

    public GameDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<GameDbContext>();
        optionsBuilder.UseSqlServer(DefaultLocalDbConnection);
        return new GameDbContext(optionsBuilder.Options);
    }
}
