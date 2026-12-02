# Adds an EF Core migration to one of the migrations projects, then checks that the model has no pending changes.
# Run from anywhere:  pwsh scripts/Add-Migration.ps1 -Service Flight -Name AddFlightRemarks
param(
    [Parameter(Mandatory)]
    [ValidateSet('Flight', 'Fids', 'Scanner', 'Tenant', 'TextMessageParser')]
    [string]$Service,

    [Parameter(Mandatory)]
    [string]$Name
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$targets = @{
    Flight            = @{ Project = 'src/Flight/Aero.Flight.Migrations';                            Context = 'AeroFlightDbContext' }
    Fids              = @{ Project = 'src/Fids/Aero.Fids.Migrations';                                Context = 'FidsDbContext' }
    Scanner           = @{ Project = 'src/Scanner/Aero.Scanner.Migrations';                          Context = 'AeroScanDataContext' }
    Tenant            = @{ Project = 'src/Tenancy/Aero.Tenant.Migrations';                           Context = 'TenantDbContext' }
    TextMessageParser = @{ Project = 'src/TextMessageParser/Aero.TextMessageParser.Migrations';      Context = 'TextMessageParserDbContext' }
}

$project = Join-Path $root $targets[$Service].Project
$context = $targets[$Service].Context

Push-Location $root
try {
    dotnet tool restore
    # --no-build uses the last build output, so build first or the migration is generated from a stale model.
    dotnet build $project --nologo -v q
    dotnet ef migrations add $Name --project $project --context $context --output-dir Migrations --no-build
    dotnet build $project --nologo -v q
    dotnet ef migrations has-pending-model-changes --project $project --context $context --no-build
}
finally {
    Pop-Location
}
