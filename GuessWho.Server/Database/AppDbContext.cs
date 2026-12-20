using GuessWho.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Server.Database;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<GameRoomEntity> GameRooms => Set<GameRoomEntity>();
    public DbSet<RoomPlayerEntity> RoomPlayers => Set<RoomPlayerEntity>();
    public DbSet<GameSessionEntity> GameSessions => Set<GameSessionEntity>();
    public DbSet<QuestionHistoryEntity> QuestionHistories => Set<QuestionHistoryEntity>();
    public DbSet<PlayerGameResultEntity> PlayerGameResults => Set<PlayerGameResultEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GameRoomEntity>(entity =>
        {
            entity.HasKey(room => room.Code);
            entity.Property(room => room.Code).HasMaxLength(6);
            entity.HasMany(room => room.Players)
                .WithOne(player => player.Room)
                .HasForeignKey(player => player.RoomCode)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(room => room.GameSession)
                .WithOne(session => session.Room)
                .HasForeignKey<GameSessionEntity>(session => session.RoomCode)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RoomPlayerEntity>(entity =>
        {
            entity.HasKey(player => player.PlayerId);
            entity.HasIndex(player => new { player.RoomCode, player.SeatIndex }).IsUnique();
            entity.HasIndex(player => new { player.RoomCode, player.Role });
            entity.Property(player => player.FlippedCardIdsJson).IsRequired().HasDefaultValue("[]");
            entity.Property(player => player.GuessedTargetPlayerIdsJson).IsRequired().HasDefaultValue("[]");
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(player => player.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<GameSessionEntity>(entity =>
        {
            entity.HasKey(session => session.RoomCode);
            entity.Property(session => session.GameMode).IsRequired().HasDefaultValue("EveryoneVsEveryone");
            entity.Property(session => session.TargetPlayerCount).HasDefaultValue(2);
            entity.Property(session => session.BoardJson).IsRequired();
            entity.Property(session => session.CreatorFlippedCardIdsJson).IsRequired();
            entity.Property(session => session.JoinerFlippedCardIdsJson).IsRequired();
            entity.Property(session => session.RematchAcceptedPlayerIdsJson).IsRequired().HasDefaultValue("[]");
            entity.Property(session => session.RoundNumber).HasDefaultValue(1);
            entity.Property(session => session.RematchCreatorAccepted).HasDefaultValue(false);
            entity.Property(session => session.RematchJoinerAccepted).HasDefaultValue(false);
            entity.Property(session => session.CompletedGamesJson).IsRequired().HasDefaultValue("[]");
            entity.HasMany(session => session.QuestionHistory)
                .WithOne(history => history.GameSession)
                .HasForeignKey(history => history.RoomCode)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuestionHistoryEntity>(entity =>
        {
            entity.HasKey(history => history.Id);
            entity.HasIndex(history => new { history.RoomCode, history.Sequence }).IsUnique();
            entity.Property(history => history.AskedByPlayerId).HasMaxLength(64);
            entity.Property(history => history.TargetPlayerId).HasMaxLength(64);
            entity.Property(history => history.TargetPlayerName).HasMaxLength(64);
        });

        modelBuilder.Entity<PlayerGameResultEntity>(entity =>
        {
            entity.HasKey(result => result.Id);
            entity.HasIndex(result => result.UserId);
            entity.HasIndex(result => new { result.RoomCode, result.RoundNumber, result.UserId }).IsUnique();
            entity.Property(result => result.RoomCode).HasMaxLength(6);
            entity.Property(result => result.Category).HasMaxLength(64);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(result => result.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        base.OnModelCreating(modelBuilder);
    }
}
