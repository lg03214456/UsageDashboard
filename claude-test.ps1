# 測試：在背景讓 Claude Code 回答一次，看能不能拿到額度資料
# 由「測試Claude背景.bat」呼叫。結果存在 .build\claude-test-*.txt
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot '.build') | Out-Null
$out = Join-Path $PSScriptRoot '.build\claude-test-output.txt'
$sum = Join-Path $PSScriptRoot '.build\claude-test-summary.txt'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

function Say($msg, $color = 'Gray') { Write-Host $msg -ForegroundColor $color; Add-Content -Path $sum -Value $msg -Encoding UTF8 }
Set-Content -Path $sum -Value ("測試時間：" + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')) -Encoding UTF8

try {
    Write-Host '=============================='
    Write-Host '  測試 Claude Code 背景模式'
    Write-Host '=============================='
    Write-Host ''

    $claude = (Get-Command claude -ErrorAction SilentlyContinue).Source
    if (-not $claude) { $claude = Join-Path $env:USERPROFILE '.local\bin\claude.exe' }
    if (-not (Test-Path $claude)) { throw '找不到 Claude Code，請先執行「安裝CLI工具.bat」。' }
    Say ("Claude Code：" + $claude)

    Write-Host ''
    Write-Host '會在背景讓 Claude Code（Haiku 模型）回答一次「OK」，會用掉一點點額度。'
    $ans = Read-Host '要執行嗎？(Y/N)'
    if ($ans -notmatch '^[Yy]') { Say '已取消'; return }

    $marker = Join-Path $env:APPDATA 'UsageBuddy\statusline-last.txt'
    $before = if (Test-Path $marker) { (Get-Item $marker).LastWriteTime } else { $null }

    $work = Join-Path $env:TEMP 'usagebuddy-test'
    New-Item -ItemType Directory -Force $work | Out-Null
    Push-Location $work
    Write-Host '執行中，大約 10～30 秒...'
    & $claude -p 'Reply with just: OK' --model haiku --output-format stream-json --verbose 2>&1 |
        ForEach-Object { "$_" } | Set-Content -Path $out -Encoding UTF8
    $code = $LASTEXITCODE
    Pop-Location
    Say ("結束代碼：" + $code)

    $text = Get-Content $out -Raw -Encoding UTF8
    if ($text -match 'login|log in|authenticat|/login') { Say '⚠ 看起來還沒登入：請先在 PowerShell 輸入 claude 完成登入。' 'Yellow' }

    $hits = Select-String -Path $out -Pattern 'rate_limit|five_hour|seven_day|utilization|resets_at' -AllMatches
    if ($hits) {
        Say ("找到額度相關欄位：" + $hits.Count + " 處") 'Green'
        $hits | Select-Object -First 5 | ForEach-Object {
            $line = $_.Line; if ($line.Length -gt 400) { $line = $line.Substring(0, 400) + '...' }
            Say ("  " + $line)
        }
    } else {
        Say '輸出裡沒有額度相關欄位' 'Yellow'
    }

    $after = if (Test-Path $marker) { (Get-Item $marker).LastWriteTime } else { $null }
    if ($after -and $after -ne $before) {
        Say ('背景模式有呼叫狀態列：' + (Get-Content $marker -Raw -Encoding UTF8).Trim()) 'Green'
    } else {
        Say '背景模式沒有呼叫狀態列'
    }

    Write-Host ''
    Write-Host '測試完成，跟 Claude 說一聲，它會讀結果。' -ForegroundColor Green
}
catch {
    Say ('錯誤：' + $_.Exception.Message) 'Red'
}
