$ErrorActionPreference = "Stop"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    if (Test-Path "C:\Program Files\dotnet\dotnet.exe") {
        $env:PATH = "C:\Program Files\dotnet;$env:PATH"
    }
    else {
        Write-Error ".NET 8 SDK (dotnet) not found."
    }
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$distDir = Join-Path $root "dist"
if (Test-Path $distDir) {
    Remove-Item $distDir -Recurse -Force
}

Write-Host "[1/4] Publishing Self-Contained Web API -> dist/app/Api..." -ForegroundColor Cyan
dotnet publish src/Api/SmartRoomControl.Api.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/app/Api
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[2/4] Publishing Self-Contained DeviceSimulator -> dist/app/DeviceSimulator..." -ForegroundColor Cyan
dotnet publish src/DeviceSimulator/SmartRoomControl.DeviceSimulator.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/app/DeviceSimulator
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[3/4] Publishing Self-Contained WPF Control Panel -> dist/app/ControlPanel..." -ForegroundColor Cyan
dotnet publish src/ControlPanel.Wpf/SmartRoomControl.Wpf.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/app/ControlPanel
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[4/4] Publishing Self-Contained Launcher -> dist/StartSmartRoomDemo.exe..." -ForegroundColor Cyan
dotnet publish src/DemoLauncher/StartSmartRoomDemo.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$readmeContent = @"
============================================================
  智慧會議室／戰情室「環控系統」— 免安裝展示包
============================================================

【如何啟動】
  請直接雙擊此資料夾中的：

      >>>  StartSmartRoomDemo.exe  <<<

  (不需安裝 .NET，也不要點進 app 資料夾裡手動開檔案)

【啟動後會出現什麼】
  1. 背景自動啟動 Web API 設定伺服器 (http://localhost:5100)
  2. 開啟黑色視窗「DeviceSimulator」(模擬 4 台 AV 設備)
  3. 自動全螢幕開啟「智慧會議室觸控中控面板」

【新手操作說明】
  進入中控面板後，點擊右上角藍色按鈕「使用說明」，
  即可在瀏覽器查看完整圖文教學與故障模擬測試指令。

【如何關閉】
  直接關閉「智慧會議室觸控中控面板」主視窗，
  系統會自動一併關閉背景 Web API 與模擬器視窗。

【系統需求】
  Windows 10 / 11 (64 位元)
============================================================
"@
Set-Content -Path (Join-Path $distDir "readme.txt") -Value $readmeContent -Encoding UTF8

$totalBytes = (Get-ChildItem $distDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
$totalMb = [math]::Round($totalBytes / 1MB, 1)
Write-Host ""
Write-Host "Portable package created at: $distDir ($totalMb MB)" -ForegroundColor Green
Write-Host "Copy the entire 'dist' folder to any Windows x64 PC and double-click StartSmartRoomDemo.exe!" -ForegroundColor Green
