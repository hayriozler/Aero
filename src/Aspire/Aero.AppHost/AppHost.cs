var builder = DistributedApplication.CreateBuilder(args);

// Read from Parameters:postgres-password in this project's user secrets.
var postgresPassword = builder.AddParameter("postgres-password", secret: true);

var postgres = builder.AddPostgres("postgres", password: postgresPassword)
    .WithHostPort(5050)
    .WithDataVolume("aeroflight-postgres-data");

var rabbitmqPassword = builder.AddParameter("rabbitmq-password", secret: true);

// Passwords for the seeded accounts; the migration projects read them as SeedOptions.
var seedAdminPassword = builder.AddParameter("seed-admin-password", secret: true);
var seedNormalPassword = builder.AddParameter("seed-normal-password", secret: true);
var seedReadOnlyPassword = builder.AddParameter("seed-readonly-password", secret: true);

// Encrypts the tenant connection strings, so everything that reads or writes them needs the same key.
var tenancyEncryptionKey = builder.AddParameter("tenancy-encryption-key", secret: true);

// Sign the tokens FIDS and the Flight API issue. Each is at least 32 bytes.
var fidsJwtKey = builder.AddParameter("fids-jwt-key", secret: true);
var flightJwtKey = builder.AddParameter("flight-jwt-key", secret: true);

var rabbitmq = builder.AddRabbitMQ("rabbitmq", password: rabbitmqPassword)
    .WithDataVolume("aeroflight-rabbitmq-data")
    .WithManagementPlugin();

// Only the catalog (tenant registry) DB is provisioned here; tenant DBs (including each tenant's
// own FIDS database) are created by Migrations.
var tenantDb = postgres.AddDatabase("tenant");

var tenantMigrations = builder.AddDotnetProject(
        "tenant-migrations",
        "../../Tenancy/Aero.Tenant.Migrations/Aero.Tenant.Migrations.csproj")
    .WithReference(tenantDb)
    .WaitFor(tenantDb);

// The resource name is the connection string name: WithReference sets ConnectionStrings__textmessageparser.
var textMessageParserDb = postgres.AddDatabase("textmessageparser");

var textMessageParserMigrations = builder.AddDotnetProject(
        "textmessageparser-migrations",
        "../../TextMessageParser/Aero.TextMessageParser.Migrations/Aero.TextMessageParser.Migrations.csproj")
    .WithReference(textMessageParserDb)
    .WaitFor(textMessageParserDb);

var textMessageParserApi = builder.AddDotnetProject(
        "textmessageparser-api",
        "../../TextMessageParser/Aero.TextMessageParser.Api/Aero.TextMessageParser.Api.csproj")
    .WithReference(tenantDb)
    .WithReference(textMessageParserDb)
    .WaitFor(tenantDb)
    .WaitForCompletion(textMessageParserMigrations);


var flightDb = postgres.AddDatabase("flight");
var flightMigrations = builder.AddDotnetProject(
        "flight-migrations",
        "../../Flight/Aero.Flight.Migrations/Aero.Flight.Migrations.csproj")
    .WithReference(tenantDb)
    .WithReference(flightDb)
    .WithEnvironment("Seed__AdminPassword", seedAdminPassword)
    .WithEnvironment("Seed__NormalPassword", seedNormalPassword)
    .WithEnvironment("Seed__ReadOnlyPassword", seedReadOnlyPassword)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitFor(flightDb)
    .WaitForCompletion(tenantMigrations);


var flightApi = builder.AddDotnetProject("flight-api",
    "../../Flight/Aero.Flight.Api/Aero.Flight.Api.csproj")
    .WithReference(tenantDb)
    .WithReference(flightDb)
    .WithReference(rabbitmq)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", flightJwtKey)
    .WaitForCompletion(tenantMigrations)
    .WaitForCompletion(flightMigrations);

builder.AddDotnetProject("flight-web", "../../Flight/Aero.Flight.Web/Aero.Flight.Web.csproj")
    .WithReference(flightApi);

// Each tenant gets its own FIDS database. The tenants are created by flight-migrations, so it runs after it.
var fidsMigrations = builder.AddDotnetProject(
        "fids-migrations",
        "../../Fids/Aero.Fids.Migrations/Aero.Fids.Migrations.csproj")
    .WithReference(tenantDb)
    .WithEnvironment("Seed__AdminPassword", seedAdminPassword)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WaitForCompletion(tenantMigrations)
    .WaitForCompletion(flightMigrations);
var fidsService = builder.AddDotnetProject("fids-service", "../../Fids/Aero.Fids.Web/Aero.Fids.Web.csproj")
    .WithReference(rabbitmq)
    .WithReference(tenantDb)
    .WithReference(flightApi)
    .WithEnvironment("Tenancy__EncryptionKey", tenancyEncryptionKey)
    .WithEnvironment("Jwt__Key", fidsJwtKey)
    .WaitFor(rabbitmq)
    .WaitFor(flightApi)
    .WaitForCompletion(fidsMigrations);

// Scanner is single tenant and has its own database. The migrations project creates the schema, then the API seeds it.
var scannerDb = postgres.AddDatabase("aeroscan");

var scannerMigrations = builder.AddDotnetProject(
        "scanner-migrations",
        "../../Scanner/Aero.Scanner.Migrations/Aero.Scanner.Migrations.csproj")
    .WithReference(scannerDb)
    .WaitFor(scannerDb);

var scannerApi = builder.AddDotnetProject(
        "scanner-api",
        "../../Scanner/Aero.Scanner.Api/Aero.Scanner.Api.csproj")
    .WithReference(scannerDb)
    .WaitForCompletion(scannerMigrations);

// The gateway is the front door for the Scanner clients (the WebApp calls it as api-gateway). It only routes:
// /api/** goes to scanner-api (text message paths to textmessageparser-api), /flight/** and /fids/** to those services.
var gateway = builder.AddDotnetProject("api-gateway", "../../Gateway/Aero.Gateway/Aero.Gateway.csproj")
    .WithReference(scannerApi)
    .WithReference(flightApi)
    .WithReference(fidsService)
    .WithReference(textMessageParserApi)
    .WaitFor(scannerApi);

builder.AddDotnetProject("scanner-webapp", "../../Scanner/Aero.Scanner.WebApp/Aero.Scanner.WebApp.csproj")
    .WithReference(gateway)
    .WaitFor(gateway);

builder.Build().Run();
