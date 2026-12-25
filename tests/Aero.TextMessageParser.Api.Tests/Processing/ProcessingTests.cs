using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public partial class ProcessingTests
{
    private const string _processingServicePath = "Services/MessageProcessingService.cs";

    [Fact(DisplayName = "Bug 8 (reproduction, skipped): a message whose processing throws must end in a persisted terminal state")]
    [Trait("Bug", "8")]
    public void Failed_message_is_persisted_as_terminal()
    {
    }

    [Fact(DisplayName = "Bug 8 (source guard): the per-message catch block must call RecordFailureAsync, which persists Status, Completed and an error row")]
    [Trait("Bug", "8")]
    [Trait("Kind", "SourceGuard")]
    public void Catch_block_persists_failure()
    {
        const string Why = "If the catch block only changes the entity in memory, the row stays PROCESSING with Completed false, is recovered as stale and retried forever. The catch must call RecordFailureAsync and that helper must write Completed = true, an error row and call SaveChangesAsync. Static source guard because the claim query needs PostgreSQL.";
        var source = SourceLocator.ReadSource("Application", _processingServicePath);
        var marker = source.IndexOf("Failed to process message", StringComparison.Ordinal);
        Check.True(marker > 0, "Log statement of the per-message catch block not found; update this guard.");
        var catchStart = source.LastIndexOf("catch (Exception ex)", marker, StringComparison.Ordinal);
        var catchBody = source.Substring(catchStart, marker - catchStart + 300);
        Check.True(catchBody.Contains("RecordFailureAsync"), "The catch block does not call RecordFailureAsync. " + Why);
        var helperStart = source.IndexOf("private async Task<bool> RecordFailureAsync", StringComparison.Ordinal);
        Check.True(helperStart > 0, "RecordFailureAsync not found. " + Why);
        var helperBody = source[helperStart..];
        Check.True(helperBody.Contains("MarkFailed") && helperBody.Contains("ParsedMessageErrors.Add") && helperBody.Contains("SaveChangesAsync"),
            "RecordFailureAsync must call TextMessage.MarkFailed (which sets Status ERROR and Completed), add a ParsedMessageError and call SaveChangesAsync. " + Why);
    }

    [Fact(DisplayName = "Bug 8 (source guard): stale PROCESSING rows are recovered periodically inside the loop, not only once at startup")]
    [Trait("Bug", "8")]
    [Trait("Kind", "SourceGuard")]
    public void Stale_recovery_runs_inside_the_loop()
    {
        var source = SourceLocator.ReadSource("Application", _processingServicePath);
        var loopStart = source.IndexOf("while (!stoppingToken.IsCancellationRequested)", StringComparison.Ordinal);
        Check.True(loopStart > 0, "Main loop not found; update this guard.");
        Check.True(source[loopStart..].Contains("RecoverStaleRecordsAsync"),
            "RecoverStaleRecordsAsync is only called before the loop, so rows left in PROCESSING by a crash or cancellation stay stuck until the next restart. Static source guard because the service needs PostgreSQL.");
    }

    [Fact(DisplayName = "BUM: a message with .V and .N is mapped to a bag removal DTO with its bag tag")]
    [Trait("Kind", "Baseline")]
    public void Bum_is_mapped_to_a_bag_removal()
    {
        var raw = SampleMessages.Build("BUM", null, SampleMessages.NativeNewLine, SampleMessages.V, SampleMessages.F, SampleMessages.N1);
        var bum = new BumParser(ElementMapFactory.Create());
        using var db = TestDbContextFactory.Create();
        var dto = bum.ProcessMessage(TextMessages.From(raw), db);
        Check.True(dto is not null, "A BUM with .V and .N must parse.");
        Check.SequenceEqual(["0220123456"], dto!.BagTags, "Bag tags.");
        Check.Equal('L', dto.SourceIndicator, "Source indicator.");
    }

    [Fact(DisplayName = "Bug 9 (reproduction, skipped): SqlQueryRaw<long> over 'RETURNING \"Id\"' must work")]
    [Trait("Bug", "9")]
    public void Raw_sql_returns_value_column()
    {
    }

    [Fact(DisplayName = "Bug 9 (source guard): the claim SQL must alias the returned id as \"Value\"")]
    [Trait("Bug", "9")]
    [Trait("Kind", "SourceGuard")]
    public void Claim_sql_aliases_id_as_value()
    {
        var source = SourceLocator.ReadSource("Infrastructure", "Persistence/TextMessageParserDbContext.cs").Replace("\"\"", "\"");
        Check.True(MyRegex.IsMatch(source),
            "SqlQueryRaw<long> requires the scalar column to be named Value; the statement ends with RETURNING \"Id\" without an alias. Static source guard because Postgres is not available.");
    }

    [Fact(DisplayName = "Bug 14: the DbContext model must contain an entity for parsed results beyond TextMessages, ParsedMessageErrors and ParsedElementErrors")]
    [Trait("Bug", "14")]
    public void Model_contains_parsed_result_storage()
    {
        using var db = TestDbContextFactory.Create();
        var apiAssembly = typeof(TextMessage).Assembly;
        var known = new[] { typeof(TextMessage), typeof(ParsedMessageError), typeof(ParsedElementError) };
        var extra = db.Model.GetEntityTypes()
            .Where(e => !e.IsOwned() && e.ClrType.Assembly == apiAssembly && !known.Contains(e.ClrType))
            .Select(e => e.ClrType.Name)
            .ToList();
        Check.True(extra.Count > 0,
            "The service is meant to store parsed baggage data in its own database, but the model only has TextMessages, ParsedMessageErrors and ParsedElementErrors; parsed DTOs are only POSTed elsewhere. The schema decision belongs to the owner; this test stays red until some parsed-result entity exists.");
    }

    [Fact(DisplayName = "Baseline: the DbContext model builds on InMemory and contains the three known entities")]
    [Trait("Kind", "Baseline")]
    public void Model_contains_known_entities()
    {
        using var db = TestDbContextFactory.Create();
        var names = db.Model.GetEntityTypes().Select(e => e.ClrType).ToList();
        Check.True(names.Contains(typeof(TextMessage)) && names.Contains(typeof(ParsedMessageError)) && names.Contains(typeof(ParsedElementError)),
            "TextMessage, ParsedMessageError and ParsedElementError must be mapped.");
    }

    [GeneratedRegex("RETURNING\\s+\"Id\"\\s+AS\\s+\"Value\"", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex MyRegex { get; }
}
