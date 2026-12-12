using System.Collections.Concurrent;
using Aero.Fids.Application.Clients;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Application.Languages;

/// <summary>Sends a language to the screens of a tenant that follow the airport's language.</summary>
public interface ILanguagePublisher
{
    Task PublishAsync(string tenantId, LanguageChange change, CancellationToken ct);
}

/// <summary>
/// Keeps connected screens on the airport's current language. Each tick it works out the language of every tenant with
/// screens and sends it when it is another one than before, or when an admin changed the languages, wording or settings.
/// </summary>
public sealed class LanguageRotator(
    IConnectedClientsRegistry connectedClients, IScreenLanguageRegistry languages, ILanguagePublisher publisher,
    TimeProvider clock, ILogger<LanguageRotator> logger)
{
    private readonly ConcurrentDictionary<string, (TenantScreenLanguages Languages, string Language)> _sent =
        new(StringComparer.OrdinalIgnoreCase);

    public async Task TickAsync(CancellationToken ct)
    {
        var tenants = connectedClients.GetTenantsFollowingLanguage();
        foreach (var gone in _sent.Keys.Except(tenants, StringComparer.OrdinalIgnoreCase).ToList())
            _sent.TryRemove(gone, out _);

        foreach (var tenantId in tenants)
        {
            try
            {
                var current = await languages.GetAsync(tenantId, ct);
                var language = current.CurrentLanguage(clock.GetUtcNow());
                if (_sent.TryGetValue(tenantId, out var sent) && ReferenceEquals(sent.Languages, current) && sent.Language == language)
                    continue;

                await publisher.PublishAsync(tenantId, ChangeTo(current, language), ct);
                _sent[tenantId] = (current, language);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One tenant's database being away must not stop the others.
                logger.LogWarning(ex, "Could not send the screen language of tenant {TenantId}.", tenantId);
            }
        }
    }

    public static LanguageChange ChangeTo(TenantScreenLanguages languages, string language)
    {
        var choice = languages.Choose(language);
        return new LanguageChange(choice.Language, choice.RightToLeft, choice.Texts);
    }
}
