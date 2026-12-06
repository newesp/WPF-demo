$ErrorActionPreference = "Stop"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    if (Test-Path "C:\Program Files\dotnet\dotnet.exe") {
        $env:PATH = "C:\Program Files\dotnet;$env:PATH"
    }
    else {
        Write-Error ".NET 8 SDK (dotnet) not found. Please install .NET 8 SDK first."
    }
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host "[1/4] Building SmartRoomControl.sln..." -ForegroundColor Cyan
dotnet build SmartRoomControl.sln
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[2/4] Starting ASP.NET Core Web API (http://localhost:5100)..." -ForegroundColor Cyan
$apiProc = Start-Process -FilePath "dotnet" `
    -ArgumentList "run --no-build --project src/Api/SmartRoomControl.Api.csproj --urls http://localhost:5100" `
    -WorkingDirectory $root `
    -PassThru

$apiReady = $false
for ($i = 0; $i -lt 30; $i++) {
    try {
        $resp = Invoke-WebRequest -Uri "http://localhost:5100/api/rooms/default" -UseBasicParsing -TimeoutSec 2
        if ($resp.StatusCode -eq 200) {
            $apiReady = $true
            break
        }
    }
    catch {
        Start-Sleep -Milliseconds 500
    }
}

if (-not $apiReady) {
    Write-Warning "Web API did not respond in time on http://localhost:5100. Check the API console window."
}
else {
    Write-Host "    Web API ready (Swagger: http://localhost:5100/swagger)" -ForegroundColor Green
}

Write-Host "[3/4] Starting DeviceSimulator Console (TCP :5001-5004)..." -ForegroundColor Cyan
$simProc = Start-Process -FilePath "dotnet" `
    -ArgumentList "run --no-build --project src/DeviceSimulator/SmartRoomControl.DeviceSimulator.csproj" `
    -WorkingDirectory $root `
    -PassThru

Start-Sleep -Seconds 1

Write-Host "[4/4] Launching WPF Touch Control Panel..." -ForegroundColor Cyan
$wpfProc = Start-Process -FilePath "dotnet" `
    -ArgumentList "run --no-build --project src/ControlPanel.Wpf/SmartRoomControl.Wpf.csproj" `
    -WorkingDirectory $root `
    -PassThru

Write-Host ""
Write-Host "All services launched!" -ForegroundColor Green
Write-Host "  - Web API PID: $($apiProc.Id) -> http://localhost:5100/swagger"
Write-Host "  - Simulator PID: $($simProc.Id) -> Interactive CLI (delay/drop/up/overheat/err)"
Write-Host "  - WPF UI PID: $($wpfProc.Id)"
