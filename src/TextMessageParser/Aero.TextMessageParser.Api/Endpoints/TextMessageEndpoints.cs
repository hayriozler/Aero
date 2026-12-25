using Aero.TextMessageParser.Api.Auth;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.Shared.Application.Tenancy;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Requests;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using System.Security.Claims;

namespace Aero.TextMessageParser.Api.Endpoints;

internal sealed class TextMessageEndpoints : ITenantEndpoints
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/textmessages").WithTags("TextMessages");

        group.MapPost("/", async (
            MessageRequest request,
            ILogger<TextMessage> logger,
            ITextMessageIntake intake,
            ITextMessageParserDbContext db,
            ITenantContext tenantContext,
            HttpContext httpContext,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
        {
            var clientId = user.FindFirst(ClientTokenHandler.ClientIdClaim)?.Value;

            // Stores the refused text for later inspection; a failure to store must not change the answer.
            async Task<IResult> RejectAsync(int statusCode, string title, string detail)
            {
                try
                {
                    db.RejectedMessages.Add(RejectedMessage.Create(
                        request.Message, title, detail,
                        httpContext.Connection.RemoteIpAddress?.ToString(), clientId,
                        tenantContext.IsResolved ? tenantContext.TenantId : null));
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not store the rejected message");
                }
                return Results.Problem(statusCode: statusCode, title: title, detail: detail);
            }

            if (request.Message is { Length: > Consts.MaxMessageLength })
            {
                logger.LogWarning("Message has {Length} characters, the limit is {Limit}", request.Message.Length, Consts.MaxMessageLength);
                return await RejectAsync(StatusCodes.Status413PayloadTooLarge, "Message is too long", $"A message can have at most {Consts.MaxMessageLength} characters");
            }
            if (!request.Message.TryGetMessageIdentifier(out var messageHeader, out var messageFooter))
            {
                logger.LogWarning("Message header or footer could not be read");
                return await RejectAsync(StatusCodes.Status400BadRequest, "Message is not valid", "Message must have a 3 character header, at least one element line and a footer line");
            }
            var expectedFooter = Consts.END + messageHeader.Identifier;
            if (!string.Equals(messageFooter.EndIdentifier, expectedFooter, StringComparison.Ordinal))
            {
                logger.LogWarning("Message {Header} does not end with {ExpectedFooter}", messageHeader.Identifier, expectedFooter);
                return await RejectAsync(StatusCodes.Status400BadRequest, "Message is not valid", $"Message must end with {expectedFooter}");
            }

            // Duplicates are detected per sender: the client of the token, or its subject.
            var sender = clientId ?? user.FindFirst("sub")?.Value;
            var message = TextMessage.Create(request.Message, messageHeader, messageFooter, sender);
            var stored = await intake.StoreAsync(message, cancellationToken);
            if (stored.IsDuplicate)
            {
                logger.LogInformation("Message {Id} received again, counted as a duplicate", stored.Id);
                return Results.Ok(new TextMessageAcceptedResponse(stored.Id, AlreadyProcessed: true, stored.AckRequest, TextMessageProcessingStatus.Duplicate));
            }
            return Results.Accepted(value: new TextMessageAcceptedResponse(stored.Id, AlreadyProcessed: false, stored.AckRequest));
        })
        .WithName("SubmitTextMessage")
        .WithSummary("Accepts a raw IATA baggage text message for asynchronous parsing")
        .WithDescription("Validates the envelope (3 character header, element lines, matching END line, at most 4000 characters), stores the raw text and returns its id. Parsing happens in the background. The same text from the same sender and message type within the duplicate window (DuplicateDetection:Window, by default 7 days since it was last received) is a resend: it answers 200 with alreadyProcessed = true and the id of the first copy, and is only counted (duplicateCount); the parsed data is not touched again. After the window the text is stored and applied as a new message. ackRequest echoes the acknowledgement request of the .V element.")
        .Produces<TextMessageAcceptedResponse>(StatusCodes.Status202Accepted)
        .Produces<TextMessageAcceptedResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
    }
}
