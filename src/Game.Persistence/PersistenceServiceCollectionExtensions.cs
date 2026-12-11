using Game.Core.Repositories;
using Game.Persistence.Repositories;
using Game.Persistence.WriteBehind;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Game.Persistence;

/// <summary>
/// Dependency injection registration helpers for the persistence layer.
/// </summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="GameDbContext"/> configured for SQL Server LocalDB along with
    /// repositories and the <see cref="WriteBehindFlushWorker"/> background service.
    /// </summary>
    public static IServiceCollection AddGamePersistence(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return services.AddGamePersistence(options =>
            options.UseSqlServer(
                connectionString,
                sql => sql.MigrationsAssembly(typeof(GameDbContext).Assembly.FullName)));
    }

    /// <summary>
    /// Registers persistence services using a custom EF Core provider configuration (useful for tests).
    /// </summary>
    public static IServiceCollection AddGamePersistence(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext)
    {
        ArgumentNullException.ThrowIfNull(configureDbContext);

        services.AddDbContextFactory<GameDbContext>(configureDbContext);

        services.AddSingleton<CharacterWriteBehindBuffer>();
        services.AddSingleton<IAccountRepository, AccountRepository>();
        services.AddSingleton<IPlayerRepository, PlayerRepository>();
        services.AddSingleton<IWorldTileRepository, WorldTileRepository>();
        services.AddSingleton<IAuraSourceRepository, AuraSourceRepository>();
        services.AddSingleton<IServerConfigRepository, ServerConfigRepository>();
        services.AddSingleton<IInventoryRepository, InventoryRepository>();

        services.AddHostedService<WriteBehindFlushWorker>();

        return services;
    }
}
