using Aero.Fids.Application.Languages;
using Aero.Fids.Domain.Boards;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Web.Boards;

internal sealed class HubLanguagePublisher(IHubContext<BoardHub> hub) : ILanguagePublisher
{
    public Task PublishTextsAsync(string tenantId, LanguageTexts texts, CancellationToken ct) =>
        hub.Clients.Group(BoardGroups.NameForTenant(tenantId)).SendAsync("languageTexts", texts, ct);

    public Task PublishLanguageAsync(string tenantId, LanguageChange change, CancellationToken ct) =>
        hub.Clients.Group(BoardGroups.NameForFollowingLanguage(tenantId)).SendAsync("languageChanged", change, ct);
}
