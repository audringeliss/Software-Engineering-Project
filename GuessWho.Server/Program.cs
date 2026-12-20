using GuessWho.Server.Database;
using GuessWho.Server.Hubs;
using GuessWho.Server.Services;
using GuessWho.Server.Services.GameModes;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services
    .AddAuthentication(BearerTokenDefaults.AuthenticationScheme)
    .AddBearerToken(options => options.BearerTokenExpiration = TimeSpan.FromDays(7));
builder.Services.AddAuthorization();

builder.Services.AddExceptionHandler<GameExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddScoped<CardDataLoader>();
builder.Services.AddScoped<IPlayerStatsService, PlayerStatsService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<GameState>();
builder.Services.AddSingleton<GameRoomStore>();
builder.Services.AddSingleton<IGameRoomStore>(sp => sp.GetRequiredService<GameRoomStore>());
builder.Services.AddSingleton<IRoomStateBuilder, RoomStateBuilder>();
builder.Services.AddSingleton<RoomActionExecutor<GameRoom>>();
builder.Services.AddSingleton<IRoomActionExecutor<GameRoom>>(sp => sp.GetRequiredService<RoomActionExecutor<GameRoom>>());
builder.Services.AddSingleton<GameTurnNotifier>();
builder.Services.AddSingleton<IGameTurnNotifier>(sp => sp.GetRequiredService<GameTurnNotifier>());
builder.Services.AddScoped<RoomGameplayService>();
builder.Services.AddSingleton<GuessWhoMetrics>();
builder.Services.AddSingleton<DbContextFactoryHealthCheck>();
builder.Services.AddSingleton<IGameMode, EveryoneVsEveryoneMode>();
builder.Services.AddSingleton<IGameMode, TeamGuessWhoMode>();
builder.Services.AddSingleton<IGameMode, MysteryDetectiveMode>();
builder.Services.AddSingleton<GameModeRegistry>();
builder.Services.AddHostedService<GameTurnTimerService>();
builder.Services.AddHostedService<GameDisconnectionService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=guesswho.db";
var sqliteConnection = new SqliteConnectionStringBuilder(connectionString);
if (sqliteConnection.DataSource != ":memory:" && !Path.IsPathRooted(sqliteConnection.DataSource))
{
    sqliteConnection.DataSource = Path.Combine(builder.Environment.ContentRootPath, sqliteConnection.DataSource);
}
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlite(sqliteConnection.ToString()));

builder.Services.AddHealthChecks()
    .AddCheck<DbContextFactoryHealthCheck>("database", tags: ["ready"]);

builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(GuessWhoMetrics.MeterName)
        .AddPrometheusExporter());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsSqlite())
    {
        var connection = db.Database.GetDbConnection();
        connection.Open();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'Users')
                """;
            using var reader = command.ExecuteReader();
            reader.Read();
            var hasUsersTable = reader.GetInt64(0) != 0;
            reader.Close();

            if (hasUsersTable)
            {
                using var baselineCommand = connection.CreateCommand();
                baselineCommand.CommandText = """
                    CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                        "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                        "ProductVersion" TEXT NOT NULL
                    );
                    INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                    VALUES ('20261025135005_InitialCreate', '10.0.13');
                    """;
                baselineCommand.ExecuteNonQuery();
            }
        }
        finally
        {
            connection.Close();
        }
    }

    db.Database.Migrate();
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors("AllowReactApp");
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.MapPrometheusScrapingEndpoint();

app.MapControllers();

app.MapHub<GameHub>("/gamehub");

app.Run();

public partial class Program { }
