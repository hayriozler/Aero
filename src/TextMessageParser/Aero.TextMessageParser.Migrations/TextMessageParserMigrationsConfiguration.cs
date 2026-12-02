using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Aero.TextMessageParser.Migrations;

internal static class TextMessageParserMigrationsConfiguration
{
    public const string HistorySchema = "messages";

    // Later sources win, so environment variables from the AppHost override user secrets.
    public static IConfigurationBuilder AddMigrationSources(this IConfigurationBuilder builder, string[] args) =>
        builder.AddUserSecrets(typeof(TextMessageParserMigrationsConfiguration).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

    public static DbContextOptionsBuilder UseTextMessageParserNpgsql(this DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(TextMessageParserMigrationsConfiguration).Assembly.GetName().Name)
            .MigrationsHistoryTable("__EFMigrationsHistory", HistorySchema));
}

internal sealed class TextMessageParserDesignTimeDbContextFactory : IDesignTimeDbContextFactory<TextMessageParserDbContext>
{
    public TextMessageParserDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddMigrationSources(args).Build();
        // The connection string is not used to generate a migration, so a placeholder is enough.
        var connectionString = configuration.GetConnectionString("textmessageparser")
            ?? "Host=localhost;Database=design-time";
        var options = new DbContextOptionsBuilder<TextMessageParserDbContext>();
        options.UseTextMessageParserNpgsql(connectionString);
        return new TextMessageParserDbContext(options.Options);
    }
}
