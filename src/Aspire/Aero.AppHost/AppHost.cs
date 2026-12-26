var builder = DistributedApplication.CreateBuilder(args);

var postgresPassword = builder.AddParameter("postgres-password", secret: true);
var rabbitmqPassword = builder.AddParameter("rabbitmq-password", secret: true);

var seedAdminPassword = builder.AddParameter("seed-admin-password", secret: true);
var seedNormalPassword = builder.AddParameter("seed-normal-password", secret: true);
var seedReadOnlyPassword = builder.AddParameter("seed-readonly-password", secret: true);

var tenancyEncryptionKey = builder.AddParameter("tenancy-encryption-key", secret: true);

var fidsJwtKey = builder.AddParameter("fids-jwt-key", secret: true);
var flightJwtKey = builder.AddParameter("flight-jwt-key", secret: true);
var textMessageParserJwtKey = builder.AddParameter("textmessageparser-jwt-key", secret: true);
var scannerJwtKey = builder.AddParameter("scanner-jwt-key", secret: true);
// The Aero.Fids client app is no longer used by FIDS (it asks Flight over RabbitMQ); the tenant migrations still seed the hash of this secret until the client-token endpoint is removed.
var fidsClientSecret = builder.AddParameter("fids-client-secret", secret: true);
// The Scanner API logs in the same way as Aero.Scanner, to read flights.
var scannerClientSecret = builder.AddParameter("scanner-client-secret", secret: true);
var textMessageParserClientSecret = builder.AddParameter("textmessageparser-client-secret", secret: true);
// Shared secret the gateway adds to every forwarded request; the APIs reject calls without it. New random value on every start.
var gatewaySharedSecret = builder.AddParameter("gateway-shared-secret",
    () => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)), secret: true);
var postgres = builder.AddPostgres("postgres", password: postgresPassword)
    .WithHostPort(5050)
    .WithDataVolume("aeroflight-postgres-data")
    .WithArgs(
        "-c", "log_min_duration_statement=200",          // if statement runs more than 200 ms , with its duration and parameters
        "-c", "log_line_prefix=%m [%p] db=%d app=%a ");

var rabbitmq = builder.AddRabbitMQ("rabbitmq", password: rabbitmqPassword)
    .WithDataVolume("aeroflight-rabbitmq-data")
    .WithManagementPlugin();

var tenantDb = postgres.AddDatabase("tenant");

var tenantMigrations = builder.AddDotnetProject(
        "tenant-migrations",
        "../../Tenancy/Aero.Tenant.Migrations/Aero.Tenant.Migrations.csproj")
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("ClientApps__Fids__Secret", fidsClientSecret)
    .WithEnvironment("ClientApps__Scanner__Secret", scannerClientSecret)
    .WithEnvironment("ClientApps__TextMessageParser__Secret", textMessageParserClientSecret)
    .WithEnvironment("Jwt__Key", textMessageParserJwtKey)
    .WaitFor(postgres)
    .WithReference(tenantDb)
    .WaitFor(tenantDb);


var textMessageParserMigrations = builder.AddDotnetProject(
        "textmessageparser-migrations",
        "../../TextMessageParser/Aero.TextMessageParser.Migrations/Aero.TextMessageParser.Migrations.csproj")
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitFor(postgres)
    .WithReference(tenantDb)
    .WaitFor(tenantDb)
    .WaitForCompletion(tenantMigrations);

// It publishes the parsed events to RabbitMQ. It starts and accepts messages without the broker; the events wait in its database.
var textMessageParserApi = builder.AddDotnetProject(
        "textmessageparser-api",
        "../../TextMessageParser/Aero.TextMessageParser.Api/Aero.TextMessageParser.Api.csproj")
    .WithReference(tenantDb)
    .WithReference(rabbitmq)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", textMessageParserJwtKey)
    .WithEnvironment("Gateway__SharedSecret", gatewaySharedSecret)
    .WaitFor(tenantDb)
    .WaitForCompletion(textMessageParserMigrations);


var flightMigrations = builder.AddDotnetProject(
        "flight-migrations",
        "../../Flight/Aero.Flight.Migrations/Aero.Flight.Migrations.csproj")
    .WithReference(tenantDb)
    .WithEnvironment("Seed__AdminPassword", seedAdminPassword)
    .WithEnvironment("Seed__NormalPassword", seedNormalPassword)
    .WithEnvironment("Seed__ReadOnlyPassword", seedReadOnlyPassword)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitForCompletion(tenantMigrations);


var flightApi = builder.AddDotnetProject("flight-api",
    "../../Flight/Aero.Flight.Api/Aero.Flight.Api.csproj")
    .WithReference(tenantDb)
    .WithReference(rabbitmq)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", flightJwtKey)
    .WithEnvironment("Gateway__SharedSecret", gatewaySharedSecret)
    .WaitForCompletion(tenantMigrations)
    .WaitForCompletion(flightMigrations)
    .WithHttpHealthCheck("/health");

// Components reach the Flight API through the gateway, not directly. The gateway is declared here and gets its other
// routes (fids-service, scanner-api) below. It waits only for the Flight API and the Scanner API, not for FIDS.
var gateway = builder.AddDotnetProject("api-gateway", "../../Gateway/Aero.Gateway/Aero.Gateway.csproj")
    .WithReference(flightApi)
    .WithEnvironment("Gateway__SharedSecret", gatewaySharedSecret)
    .WithReference(textMessageParserApi)
    .WaitFor(flightApi)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("flight-web", "../../Flight/Aero.Flight.Web/Aero.Flight.Web.csproj")
    .WithReference(gateway)
    .WaitFor(gateway);

var fidsMigrations = builder.AddDotnetProject(
        "fids-migrations",
        "../../Fids/Aero.Fids.Migrations/Aero.Fids.Migrations.csproj")
    .WithReference(tenantDb)
    .WithEnvironment("Seed__AdminPassword", seedAdminPassword)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitForCompletion(tenantMigrations)
    .WaitForCompletion(flightMigrations);

// FIDS asks Flight for its flights and reference data over RabbitMQ (dataset requests), so it needs neither the gateway nor a client secret.
var fidsService = builder.AddDotnetProject("fids-service", "../../Fids/Aero.Fids.Web/Aero.Fids.Web.csproj")
    .WithReference(rabbitmq)
    .WithReference(tenantDb)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", fidsJwtKey)
    .WaitFor(rabbitmq)
    .WaitForCompletion(fidsMigrations);

var scannerMigrations = builder.AddDotnetProject(
        "scanner-migrations",
        "../../Scanner/Aero.Scanner.Migrations/Aero.Scanner.Migrations.csproj")
    .WithReference(tenantDb)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Seed__AdminPassword", seedAdminPassword)
    .WithEnvironment("Seed__DeviceKey", ReadDevDeviceKey())
    .WithEnvironment("Seed__ExitPassword", builder.Configuration["Seed:ExitPassword"] ?? string.Empty)
    .WaitFor(tenantDb)
    .WaitForCompletion(tenantMigrations);

var scannerApi = builder.AddDotnetProject(
        "scanner-api",
        "../../Scanner/Aero.Scanner.Api/Aero.Scanner.Api.csproj")
    .WithReference(tenantDb)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", scannerJwtKey)
    .WithEnvironment("Gateway__SharedSecret", gatewaySharedSecret)
    .WaitForCompletion(scannerMigrations);

// The BRS data exchange: Aero Flight flights (REST load and RabbitMQ updates) and the baggage and flight events of the
// Text Message Parser (RabbitMQ) go into the BRS database.
// It has no database of its own and no endpoints. It is independent of RabbitMQ and the Flight API (it reaches the Flight API through the gateway, which it waits for) and starts without them.
builder.AddDotnetProject(
        "scanner-data-exchange",
        "../../Scanner/Aero.Scanner.DataExchange/Aero.Scanner.DataExchange.csproj")
    .WithReference(tenantDb)
    .WithReference(rabbitmq)
    .WithReference(gateway)
    .WithEnvironment("FlightApi__ClientSecret", scannerClientSecret)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitFor(gateway)
    .WaitForCompletion(scannerMigrations);

gateway
    .WithReference(scannerApi)
    .WithReference(fidsService)
    .WaitFor(scannerApi);

builder.AddDotnetProject("scanner-webapp", "../../Scanner/Aero.Scanner.WebApp/Aero.Scanner.WebApp.csproj")
    .WithReference(gateway)
    .WaitFor(gateway);

builder.Build().Run();

// Development: the seeded handhelds get the key from the mobile project's git-ignored appsettings.device.local.json,
// so the emulator and the database agree without copying a key by hand. Empty means the seed generates random keys.
static string ReadDevDeviceKey()
{
    var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Scanner/Aero.Scanner.Mobile/appsettings.device.local.json"));
    if (!File.Exists(path)) return string.Empty;
    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
    return doc.RootElement.TryGetProperty("DeviceKey", out var key) ? key.GetString() ?? string.Empty : string.Empty;
}
