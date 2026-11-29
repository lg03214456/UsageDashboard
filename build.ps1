# 額度小幫手 - 編譯 exe（.NET 10）
# 由「編譯exe.bat」呼叫。過程會記錄在 .build\build-log.txt
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot '.build') | Out-Null
$log = Join-Path $PSScriptRoot '.build\build-log.txt'
Start-Transcript -Path $log -Force | Out-Null

try {
    Write-Host '=============================='
    Write-Host '  額度小幫手 - 編譯 exe (.NET 10)'
    Write-Host '=============================='
    Write-Host ''

    if (Get-Process -Name UsageBuddy -ErrorAction SilentlyContinue) {
        throw '額度小幫手正在執行中，請先在右下角系統匣圖示按「結束」，再執行一次。'
    }

    # ---------- 找 .NET 10 SDK ----------
    $local = Join-Path $PSScriptRoot '.build\dotnet\dotnet.exe'
    $dotnet = $null
    if (Test-Path $local) {
        $dotnet = $local
    } else {
        $sys = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($sys) {
            $sdks = & $sys.Source --list-sdks
            if ($sdks -match '^10\.') { $dotnet = $sys.Source }
        }
    }

    if (-not $dotnet) {
        Write-Host '找不到 .NET 10 SDK，正在下載到專案的 .build\dotnet 資料夾。'
        Write-Host '（只有第一次需要，大約幾百 MB，不會安裝到系統）'
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $installer = Join-Path $PSScriptRoot '.build\dotnet-install.ps1'
        Invoke-WebRequest -UseBasicParsing 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -ErrorAction Stop
        & $installer -Channel 10.0 -InstallDir (Join-Path $PSScriptRoot '.build\dotnet') -NoPath
        if (-not (Test-Path $local)) { throw '.NET 10 SDK 下載失敗，請確認網路連線。' }
        $dotnet = $local
    }

    Write-Host "使用的 SDK：$dotnet"
    Write-Host '編譯中，第一次會下載套件，大約需要 1 到 3 分鐘...'
    Write-Host ''
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    # .NET 用 UTF-8 輸出中文，PowerShell 也要用 UTF-8 讀，不然會變亂碼
    [Console]::OutputEncoding = [Text.Encoding]::UTF8

    & $dotnet publish 'UsageBuddy\UsageBuddy.csproj' -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:DebugType=none -o '.build\publish' 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "編譯失敗（錯誤代碼 $LASTEXITCODE）。" }

    # ---------- 整理成 release 資料夾 ----------
    if (Test-Path 'release') { Remove-Item 'release' -Recurse -Force -ErrorAction Stop }
    New-Item -ItemType Directory -Force 'release\licenses' | Out-Null
    Copy-Item '.build\publish\UsageBuddy.exe' 'release\' -ErrorAction Stop
    Copy-Item 'README.md' 'release\'
    if (Test-Path 'CHANGELOG.md') { Copy-Item 'CHANGELOG.md' 'release\' }

    $droot = Split-Path $dotnet -Parent
    foreach ($p in @(@('LICENSE.txt', 'Microsoft-NET-License.txt'), @('ThirdPartyNotices.txt', 'Microsoft-NET-ThirdPartyNotices.txt'))) {
        $src = Join-Path $droot $p[0]
        if (Test-Path $src) { Copy-Item $src (Join-Path 'release\licenses' $p[1]) }
    }
    Compress-Archive -Path 'release\UsageBuddy.exe', 'release\README.md', 'release\CHANGELOG.md', 'release\licenses' `
        -DestinationPath 'release\UsageBuddy-Windows-x64.zip' -Force

    Write-Host ''
    Write-Host '==============================' -ForegroundColor Green
    Write-Host '  完成！' -ForegroundColor Green
    Write-Host '  release\UsageBuddy.exe              自己用' -ForegroundColor Green
    Write-Host '  release\UsageBuddy-Windows-x64.zip  交給別人' -ForegroundColor Green
    Write-Host '==============================' -ForegroundColor Green
    Start-Process explorer.exe (Resolve-Path 'release').Path
}
catch {
    Write-Host ''
    Write-Host ('錯誤：' + $_.Exception.Message) -ForegroundColor Red
    Write-Host '請把這個視窗截圖給 Claude（過程也記錄在 .build\build-log.txt）。'
}
finally {
    Stop-Transcript | Out-Null
}
