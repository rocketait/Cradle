using Game.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence;

/// <summary>
/// EF Core database context targeting SQL Server LocalDB (or In-Memory in automated tests).
/// </summary>
public sealed class GameDbContext : DbContext
{
    public GameDbContext(DbContextOptions<GameDbContext> options)
        : base(options)
    {
    }

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<PlayerCharacter> Characters => Set<PlayerCharacter>();

    public DbSet<PlayerCore> PlayerCores => Set<PlayerCore>();

    public DbSet<PlayerTechnique> PlayerTechniques => Set<PlayerTechnique>();

    public DbSet<PlayerSkill> PlayerSkills => Set<PlayerSkill>();

    public DbSet<WorldTile> WorldTiles => Set<WorldTile>();

    public DbSet<TerrainVertex> TerrainVertices => Set<TerrainVertex>();

    public DbSet<WorldAuraSource> AuraSources => Set<WorldAuraSource>();

    public DbSet<ServerConfig> ServerConfigs => Set<ServerConfig>();

    public DbSet<ItemDefinition> ItemDefinitions => Set<ItemDefinition>();

    public DbSet<InventoryContainer> InventoryContainers => Set<InventoryContainer>();

    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Account>(entity =>
        {
            entity.ToTable("Accounts");
            entity.HasKey(a => a.Id);

            entity.Property(a => a.DisplayName)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(a => a.DisplayName)
                .IsUnique();

            entity.Property(a => a.HighestStageReached)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(a => a.CreatedAt)
                .IsRequired();
        });

        modelBuilder.Entity<PlayerCharacter>(entity =>
        {
            entity.ToTable("Characters");
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(c => c.Name)
                .IsUnique();

            entity.Property(c => c.Stage)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(c => c.ZoneId)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(c => c.CoreAspect)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(c => c.AttunementAspect)
                .HasMaxLength(32);

            entity.Property(c => c.ClanId)
                .IsRequired()
                .HasMaxLength(32)
                .HasDefaultValue("clanless");

            entity.Property(c => c.SchoolId)
                .HasMaxLength(32);

            entity.Property(c => c.FactionReputationJson)
                .IsRequired()
                .HasMaxLength(4000)
                .HasDefaultValue("{}");

            entity.Property(c => c.UnlockedTeachIdsJson)
                .IsRequired()
                .HasMaxLength(4000)
                .HasDefaultValue("[]");

            entity.Property(c => c.DiscoveredRecipesJson)
                .IsRequired()
                .HasMaxLength(4000);

            entity.Property(c => c.DiscoveredTechniqueIdsJson)
                .IsRequired()
                .HasMaxLength(4000);

            entity.Property(c => c.DiscoveredRuneIdsJson)
                .IsRequired()
                .HasMaxLength(4000)
                .HasDefaultValue("[]");

            entity.Property(c => c.DiscoveredCyclingIdsJson)
                .IsRequired()
                .HasMaxLength(4000);

            entity.Property(c => c.QuestProgressJson)
                .IsRequired()
                .HasMaxLength(4000);

            // Optimistic concurrency token prevents silent overwrites during write-behind flushes.
            entity.Property(c => c.Version)
                .IsConcurrencyToken();

            entity.HasIndex(c => c.AccountId);

            entity.HasOne<Account>()
                .WithMany()
                .HasForeignKey(c => c.AccountId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            entity.HasMany(c => c.Cores)
                .WithOne()
                .HasForeignKey(core => core.CharacterId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            entity.HasMany(c => c.Techniques)
                .WithOne()
                .HasForeignKey(t => t.CharacterId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            entity.HasMany(c => c.Skills)
                .WithOne()
                .HasForeignKey(s => s.CharacterId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity<PlayerCore>(entity =>
        {
            entity.ToTable("PlayerCores");
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(c => c.AspectCompositionJson)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(c => c.ActiveCyclingTechnique)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(c => c.TargetPurifyAspect)
                .HasMaxLength(32);

            entity.Property(c => c.TargetAspectRatioJson)
                .HasMaxLength(512);

            entity.HasIndex(c => new { c.CharacterId, c.CoreIndex })
                .IsUnique();
        });

        modelBuilder.Entity<PlayerSkill>(entity =>
        {
            entity.ToTable("PlayerSkills");
            entity.HasKey(s => s.Id);

            entity.Property(s => s.SkillId)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(s => new { s.CharacterId, s.SkillId })
                .IsUnique();
        });

        modelBuilder.Entity<PlayerTechnique>(entity =>
        {
            entity.ToTable("PlayerTechniques");
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(t => t.TechniqueType)
                .IsRequired()
                .HasMaxLength(24);

            entity.Property(t => t.Aspect)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(t => t.EnforcerTarget)
                .IsRequired()
                .HasMaxLength(24);

            entity.Property(t => t.ForgerShape)
                .IsRequired()
                .HasMaxLength(24);

            entity.Property(t => t.PathPointsJson)
                .IsRequired()
                .HasMaxLength(4000);

            entity.HasIndex(t => new { t.CharacterId, t.CoreId, t.SlotIndex });
        });

        modelBuilder.Entity<WorldTile>(entity =>
        {
            entity.ToTable("WorldTiles");
            entity.HasKey(t => t.Id);

            entity.Property(t => t.ZoneId)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(t => t.TileType)
                .IsRequired()
                .HasMaxLength(32);

            entity.HasIndex(t => new { t.ZoneId, t.TileX, t.TileY, t.Z })
                .IsUnique();
        });

        modelBuilder.Entity<TerrainVertex>(entity =>
        {
            entity.ToTable("TerrainVertices");
            entity.HasKey(v => v.Id);

            entity.Property(v => v.ZoneId)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(v => new { v.ZoneId, v.VertexX, v.VertexY })
                .IsUnique();
        });

        modelBuilder.Entity<WorldAuraSource>(entity =>
        {
            entity.ToTable("AuraSources");
            entity.HasKey(s => s.Id);

            entity.Property(s => s.ZoneId)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(s => s.Name)
                .IsRequired()
                .HasMaxLength(80);

            entity.Property(s => s.SourceKind)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(s => s.Aspect)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(s => s.SecondaryAspect)
                .HasMaxLength(32);

            entity.HasIndex(s => new { s.ZoneId, s.IsActive });
        });

        modelBuilder.Entity<ServerConfig>(entity =>
        {
            entity.ToTable("ServerConfigs");
            entity.HasKey(s => s.Key);

            entity.Property(s => s.Key)
                .HasMaxLength(100);

            entity.Property(s => s.Value)
                .IsRequired()
                .HasMaxLength(1000);
        });

        modelBuilder.Entity<ItemDefinition>(entity =>
        {
            entity.ToTable("ItemDefinitions");
            entity.HasKey(i => i.Id);

            entity.Property(i => i.Id)
                .HasMaxLength(64);

            entity.Property(i => i.Name)
                .IsRequired()
                .HasMaxLength(80);

            entity.Property(i => i.Description)
                .IsRequired()
                .HasMaxLength(256);

            entity.Property(i => i.Category)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(i => i.SizeCategory)
                .IsRequired()
                .HasMaxLength(16);

            entity.Property(i => i.EmittedAuraAspect)
                .HasMaxLength(32);

            entity.Property(i => i.IconGlyph)
                .IsRequired()
                .HasMaxLength(16);

            entity.Property(i => i.ColorHex)
                .IsRequired()
                .HasMaxLength(16);

            entity.Property(i => i.ActionsJson);

            entity.Property(i => i.EquipSlot)
                .HasMaxLength(16);
        });

        modelBuilder.Entity<InventoryContainer>(entity =>
        {
            entity.ToTable("InventoryContainers");
            entity.HasKey(c => c.Id);

            entity.Property(c => c.ContainerType)
                .IsRequired()
                .HasMaxLength(32);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(c => c.ZoneId)
                .HasMaxLength(64);

            entity.Property(c => c.HaulerProfile)
                .HasMaxLength(32);

            entity.HasIndex(c => c.OwnerCharacterId);
            entity.HasIndex(c => new { c.ZoneId, c.ContainerType });

            entity.HasOne<PlayerCharacter>()
                .WithMany()
                .HasForeignKey(c => c.OwnerCharacterId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired(false);

            entity.HasMany(c => c.Items)
                .WithOne()
                .HasForeignKey(i => i.ContainerId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity<InventoryItem>(entity =>
        {
            entity.ToTable("InventoryItems");
            entity.HasKey(i => i.Id);

            entity.Property(i => i.ItemDefinitionId)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(i => new { i.ContainerId, i.SlotIndex });
            entity.HasIndex(i => i.ItemDefinitionId);

            entity.HasOne<ItemDefinition>()
                .WithMany()
                .HasForeignKey(i => i.ItemDefinitionId)
                .OnDelete(DeleteBehavior.NoAction)
                .IsRequired();
        });
    }
}
