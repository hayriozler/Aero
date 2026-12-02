using Aero.ServiceDefaults;
using Aero.Shared.Domain;
using Aero.Shared.WebUtilities.Middlewares;
using Aero.TextMessageParser.Api.Endpoints;
using Aero.TextMessageParser.Application;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services
    .AddTextMessageParserApplication()
    .AddTextMessageParserInfrastructure(builder.Configuration);

builder.Services.Configure<SlowRequestOptions>(builder.Configuration.GetSection(SlowRequestOptions.Section));
builder.Services.Configure<MessageProcessingOptions>(builder.Configuration.GetSection(MessageProcessingOptions.Section));
builder.Services.AddOpenApi();
builder.Services.AddHostedService<MessageProcessingService>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SlowRequestMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapMessagingEndpoints();
app.MapParsedMessageEndpoints();

await app.RunAsync();
