param(
    [switch] $KeepUp
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$testProjectPath = Join-Path $repoRoot "tests\HubData.Api.Tests\HubData.Api.Tests.csproj"

Write-Host "Starting docker infrastructure for acceptance tests..."
try {
    Push-Location $repoRoot

    docker compose up -d --build mongodb minio keycloak keycloak-bootstrap vault api
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose up failed."
    }

    Write-Host "Waiting for API readiness on http://localhost:8080/health/ready ..."
    $deadline = (Get-Date).AddMinutes(3)
    $ready = $false
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-WebRequest -UseBasicParsing http://localhost:8080/health/ready -TimeoutSec 5
            if ($response.StatusCode -eq 200) {
                $ready = $true
                break
            }
        }
        catch {
        }

        Start-Sleep -Seconds 3
    }

    if (-not $ready) {
        throw "API did not become ready within timeout."
    }

    Write-Host "Running docker acceptance tests..."
    dotnet test $testProjectPath --filter "Category=DockerAcceptance"
}
finally {
    if (-not $KeepUp) {
        Write-Host "Stopping docker infrastructure..."
        docker compose down
    }

    Pop-Location
}
