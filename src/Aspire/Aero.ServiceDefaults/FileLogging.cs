using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Debugging;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Compact;
using System.Text;

namespace Aero.ServiceDefaults;

/// <summary>
/// Settings read from <c>Logging:File</c>. Every key can be set with an environment variable, for example
/// <c>Logging__File__Path=/app/logs</c>.
/// </summary>
public sealed class FileLoggingOptions
{
    public const string SectionName = "Logging:File";

    /// <summary>Set to false to turn the file log off (the console and OpenTelemetry logs stay on).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Folder of the log files. A relative path is taken from the content root. Default: <c>logs</c> there (<c>/app/logs</c> in a container).</summary>
    public string? Path { get; set; }

    /// <summary>Files older than this many days are deleted. Default 30.</summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>A file that reaches this size (in MB) rolls to a new file of the same day (<c>name-20260101_001.log</c>). Default 100.</summary>
    public int MaxFileSizeMb { get; set; } = 100;
}

public static class FileLoggingExtensions
{
    // Chatty categories the file log keeps at Warning unless Logging:LogLevel or Logging:File:LogLevel says otherwise.
    // Hosting.Diagnostics writes "Request starting ... ?query", which can carry secrets, so the file log has its own request line instead.
    private static readonly KeyValuePair<string, LogLevel>[] _categoryDefaults =
    [
        new("Microsoft.AspNetCore", LogLevel.Warning),
        new("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning),
        new("Microsoft.EntityFrameworkCore", LogLevel.Warning),
        new("System.Net.Http.HttpClient", LogLevel.Warning),
    ];

    private static int _selfLogEnabled;

    /// <summary>
    /// Adds a rolling file log (compact JSON lines, one file set per <paramref name="serviceName"/>) next to the console and
    /// OpenTelemetry loggers. A folder that cannot be written is reported on stderr and the service carries on without the file log.
    /// </summary>
    public static TBuilder AddAeroFileLogging<TBuilder>(this TBuilder builder, string serviceName) where TBuilder : IHostApplicationBuilder
    {
        try
        {
            var options = builder.Configuration.GetSection(FileLoggingOptions.SectionName).Get<FileLoggingOptions>() ?? new FileLoggingOptions();
            if (!options.Enabled)
                return builder;

            var directory = ResolveDirectory(options, builder.Environment.ContentRootPath);
            if (!CanWrite(directory, out var reason))
            {
                Console.Error.WriteLine($"[{serviceName}] File logging is off: cannot write to '{directory}' ({reason}). " +
                    "Make the folder writable for the user the service runs as, or set Logging:File:Path.");
                return builder;
            }

            if (Interlocked.Exchange(ref _selfLogEnabled, 1) == 0)
                SelfLog.Enable(message => Console.Error.WriteLine("[serilog] " + message));

            var logger = CreateLogger(options, serviceName, directory);
            builder.Logging.AddSerilog(logger, dispose: true);
            ApplyFileFilters(builder.Logging, builder.Configuration);
        }
        catch (Exception ex)
        {
            // Never take the service down because its log file cannot be set up.
            Console.Error.WriteLine($"[{serviceName}] File logging is off: {ex.GetType().Name}: {ex.Message}");
        }

        return builder;
    }

    internal static Serilog.Core.Logger CreateLogger(FileLoggingOptions options, string serviceName, string directory)
    {
        var retention = options.RetentionDays > 0 ? TimeSpan.FromDays(options.RetentionDays) : (TimeSpan?)null;
        var sizeLimit = options.MaxFileSizeMb > 0 ? options.MaxFileSizeMb * 1024L * 1024L : (long?)null;

        // The file name prefix is the service name: flight-api-20261218.log, then flight-api-20261218_001.log after a size roll.
        // Compact JSON: one event per line (@t UTC time, @m message, @l level, @x exception, @tr trace id, @sp span id, then the
        // properties such as Service, TenantId, RequestId). Seq reads it as is; Filebeat/Logstash read it with a JSON decoder.
        return new LoggerConfiguration()
            .MinimumLevel.Verbose() // The Microsoft.Extensions.Logging filters decide what reaches the file.
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.File(
                new RenderedCompactJsonFormatter(),
                System.IO.Path.Combine(directory, serviceName + "-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: sizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: null, // the default of 31 files would cut across the day-based retention below
                retainedFileTimeLimit: retention,
                shared: true, // two instances may share one mounted folder
                encoding: new UTF8Encoding(false))
            .CreateLogger();
    }

    internal static string ResolveDirectory(FileLoggingOptions options, string contentRoot)
    {
        var path = string.IsNullOrWhiteSpace(options.Path) ? "logs" : options.Path.Trim();
        return System.IO.Path.GetFullPath(path, contentRoot);
    }

    private static bool CanWrite(string directory, out string reason)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = System.IO.Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            reason = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            reason = ex.GetType().Name;
            return false;
        }
    }

    // The file log has its own category levels: the defaults above, then Logging:LogLevel, then Logging:File:LogLevel.
    // Logging:File:LogLevel:Default is the file's level for everything else, falling back to Logging:LogLevel:Default.
    private static void ApplyFileFilters(ILoggingBuilder logging, IConfiguration configuration)
    {
        var levels = new Dictionary<string, LogLevel>(StringComparer.OrdinalIgnoreCase);
        foreach (var (category, level) in _categoryDefaults)
            levels[category] = level;

        Read(configuration.GetSection("Logging:LogLevel"), levels);
        Read(configuration.GetSection("Logging:File:LogLevel"), levels);

        var fallback = levels.TryGetValue("Default", out var configured) ? configured : LogLevel.Information;
        levels.Remove("Default");

        logging.AddFilter<SerilogLoggerProvider>(null, fallback);
        foreach (var (category, level) in levels)
            logging.AddFilter<SerilogLoggerProvider>(category, level);

        static void Read(IConfigurationSection section, Dictionary<string, LogLevel> into)
        {
            foreach (var child in section.GetChildren())
            {
                if (Enum.TryParse<LogLevel>(child.Value, ignoreCase: true, out var level))
                    into[child.Key] = level;
            }
        }
    }
}
