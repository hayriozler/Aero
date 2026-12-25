[CmdletBinding(DefaultParameterSetName = 'Single')]
param(
    [Parameter(Position = 0, ParameterSetName = 'Single')]
    [string]$FileName = "13_bad_missing_end.txt",

    [Parameter(ParameterSetName = 'All')]
    [switch]$All = $null,

    [string]$Host_ = 'http://localhost:5112',
    [string]$Tenant = 'ZMA'    
)
[string]$ClientSecret = $env:AERO_PARSER_CLIENT_SECRET
[string]$ClientId = 'Aero.TextMessageParser.Client'
$TestDataDir = Join-Path $PSScriptRoot 'TestData\Rp1745'
$TestDataDir = (Resolve-Path $TestDataDir -ErrorAction SilentlyContinue)?.Path

function Get-AuthToken {
    $authUrl = "$Host_/api/textparser-auth/client-token"
    $body = @{ clientId = $ClientId; clientSecret = $ClientSecret } | ConvertTo-Json

    try {
        $resp = Invoke-RestMethod -Uri $authUrl -Method Post -ContentType 'application/json' -Body $body -Headers @{ 'X-Tenant-Id' = $Tenant }
        return $resp.data.token
    }
    catch {
        Write-Host "AUTH FAILED: $_" -ForegroundColor Red
        return $null
    }
}

function Send-Message {
    param(
        [string]$File,
        [string]$Token)

    $content = Get-Content $File -Raw
    $fileName = Split-Path $File -Leaf

    $body = @{ message = $content } | ConvertTo-Json
    $url = "$Host_/api/textmessages"
    $headers = @{
        'Authorization' = "Bearer $Token"
        'Content-Type'  = 'application/json'
    }

    $result = Invoke-RestMethod -Uri $url -Method Post -Body $body -Headers $headers -SkipHttpErrorCheck -StatusCodeVariable 'status'
    $json = $result | ConvertTo-Json -Depth 10

    if ($status -ge 200 -and $status -lt 300) {
        Write-Host "[$status] $fileName" -ForegroundColor Green
        Write-Host $json
    } else {
        $title = $result.title
        $detail = $result.detail
        Write-Host "[$status] $fileName — $title" -ForegroundColor Red
        if ($detail) { Write-Host "  $detail" -ForegroundColor Yellow }
    }
    Write-Host ''
}

# --- Main ---

if (-not $ClientSecret) {
    Write-Host 'Set $env:AERO_PARSER_CLIENT_SECRET first.' -ForegroundColor Red
    exit 1
}

Write-Host "Authenticating against $Host_ (tenant: $Tenant)..." -ForegroundColor Cyan
$token = Get-AuthToken
if (-not $token) { exit 1 }
Write-Host "Token acquired.`n" -ForegroundColor Cyan

if ($All) {
    if (-not $TestDataDir) {
        Write-Host 'Could not resolve test data directory.' -ForegroundColor Red
        exit 1
    }
    $files = Get-ChildItem "$TestDataDir\*.txt" | Sort-Object Name
    Write-Host "Sending $($files.Count) files from $TestDataDir`n" -ForegroundColor Cyan
    foreach ($f in $files) {
        Send-Message -File $f.FullName -Token $token
    }
}
else {
    
    if (-not $FileName) {
        Write-Host 'Usage: .\Send-IataMessage.ps1 <filename> | -All' -ForegroundColor Yellow
        Write-Host "Test files in: $TestDataDir"
        exit 0
    }
    Send-Message -File "$TestDataDir\$FileName" -Token $token
}
