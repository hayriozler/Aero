using System.Collections.Concurrent;
using System.Text.Json;
using Aero.Fids.Application.Clients;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Application.Languages;

/// <summary>Sends the screens of a tenant what they need to show its languages.</summary>
public interface ILanguagePublisher
{
    /// <summary>The wording of every language, to all screens of the tenant.</summary>
    Task PublishTextsAsync(string tenantId, LanguageTexts texts, CancellationToken ct);

    /// <summary>The language to show now, to the screens that follow the airport's language.</summary>
    Task PublishLanguageAsync(string tenantId, LanguageChange change, CancellationToken ct);
}

/// <summary>
/// Keeps connected screens up to date. Each tick it looks at every tenant with screens: it sends the texts when an admin
/// changed any wording or language, and the code of the current language when it is another one than before.
/// </summary>
public sealed class LanguageRotator(
    IConnectedClientsRegistry connectedClients, IScreenLanguageRegistry languages, ILanguagePublisher publisher,
    TimeProvider clock, ILogger<LanguageRotator> logger)
{
    // What the tenant's screens have: the snapshot it came from, the texts (to see whether another snapshot words
    // anything differently) and the language.
    private sealed record Sent(TenantScreenLanguages Languages, string Texts, string Language);

    private readonly ConcurrentDictionary<string, Sent> _sent = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A screen was given the texts of this snapshot. For the first screen of a tenant that is what the screens have, so
    /// the next tick does not send it all again.
    /// </summary>
    public void ScreenConnected(string tenantId, TenantScreenLanguages given) =>
        _sent.TryAdd(tenantId, new(given, Fingerprint(given), given.CurrentLanguage(clock.GetUtcNow())));

    public async Task TickAsync(CancellationToken ct)
    {
        var tenants = connectedClients.GetConnectedTenants();
        foreach (var gone in _sent.Keys.Except(tenants, StringComparer.OrdinalIgnoreCase).ToList())
            _sent.TryRemove(gone, out _);

        foreach (var tenantId in tenants)
        {
            try
            {
                var current = await languages.GetAsync(tenantId, ct);
                var language = current.CurrentLanguage(clock.GetUtcNow());
                var sent = _sent.GetValueOrDefault(tenantId);
                var texts = sent is not null && ReferenceEquals(sent.Languages, current) ? sent.Texts : Fingerprint(current);

                // Texts first: a new language must be there before a screen is told to show it.
                if (sent?.Texts != texts)
                    await publisher.PublishTextsAsync(tenantId, current.AllTexts, ct);
                if (sent?.Language != language)
                    await publisher.PublishLanguageAsync(tenantId, new LanguageChange(language), ct);

                _sent[tenantId] = new(current, texts, language);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One tenant's database being away must not stop the others.
                logger.LogWarning(ex, "Could not send the screen language of tenant {TenantId}.", tenantId);
            }
        }
    }

    private static string Fingerprint(TenantScreenLanguages languages) => JsonSerializer.Serialize(languages.AllTexts);
}
