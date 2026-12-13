using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Api.Auth;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Requests;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;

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
            System.Security.Claims.ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
        {
            if (request.Message is { Length: > Consts.MaxMessageLength })
            {
                logger.LogWarning("Message has {Length} characters, the limit is {Limit}", request.Message.Length, Consts.MaxMessageLength);
                return Results.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge,
                    title: "Message is too long",
                    detail: $"A message can have at most {Consts.MaxMessageLength} characters");
            }
            if (!request.Message.TryGetMessageIdentifier(out var messageHeader, out var messageFooter))
            {
                logger.LogWarning("Message header or footer could not be read");
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Message is not valid",
                    detail: "Message must have a 3 character header, at least one element line and a footer line");
            }
            var expectedFooter = Consts.END + messageHeader.Identifier;
            if (!string.Equals(messageFooter.EndIdentifier, expectedFooter, StringComparison.Ordinal))
            {
                logger.LogWarning("Message {Header} does not end with {ExpectedFooter}", messageHeader.Identifier, expectedFooter);
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Message is not valid",
                    detail: $"Message must end with {expectedFooter}");
            }

            // Duplicates are detected per sender: the client of the token, or its subject.
            var sender = user.FindFirst(ClientTokenHandler.ClientIdClaim)?.Value ?? user.FindFirst("sub")?.Value;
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
