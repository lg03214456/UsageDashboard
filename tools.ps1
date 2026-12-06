﻿# 一鍵安裝 CLI 工具：Claude Code、Codex CLI、Antigravity CLI（agy），全部使用官方指令
# 由「安裝CLI工具.bat」或小額的設定導覽呼叫（小額會把這個檔案寫到 %APPDATA%\UsageBuddy\install-cli.ps1）
# 過程記錄在 %APPDATA%\UsageBuddy\cli-install-log.txt
param([switch]$Yes)

[Console]::OutputEncoding = [Text.Encoding]::UTF8
$logDir = Join-Path $env:APPDATA 'UsageBuddy'
New-Item -ItemType Directory -Force $logDir | Out-Null
Start-Transcript -Path (Join-Path $logDir 'cli-install-log.txt') -Force | Out-Null

function Refresh-Path {
    # 剛安裝完的工具，這個視窗的 PATH 還是舊的，重新讀一次
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
    $npmBin = Join-Path $env:APPDATA 'npm'
    if ((Test-Path $npmBin) -and ($env:Path -notlike "*$npmBin*")) { $env:Path += ';' + $npmBin }
}

function Find-Tool([string]$name, [string[]]$extra) {
    Refresh-Path
    $c = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($c) { return $c.Source }
    foreach ($p in $extra) { if ($p -and (Test-Path $p)) { return $p } }
    return $null
}

function Find-Claude { Find-Tool 'claude' @((Join-Path $env:USERPROFILE '.local\bin\claude.exe')) }
function Find-Codex  { Find-Tool 'codex'  @((Join-Path $env:APPDATA 'npm\codex.cmd')) }
function Find-Npm    { Find-Tool 'npm'    @((Join-Path $env:ProgramFiles 'nodejs\npm.cmd')) }
function Find-Agy {
    Find-Tool 'agy' @(
        (Join-Path $env:USERPROFILE '.local\bin\agy.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\agy\agy.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\antigravity-cli\agy.exe'),
        (Join-Path $env:USERPROFILE '.antigravity\bin\agy.exe'),
        (Join-Path $env:USERPROFILE '.gemini\antigravity-cli\bin\agy.exe'))
}

function Ver([string]$exe) {
    if (-not $exe) { return '' }
    try { return ((& $exe --version 2>&1 | Out-String).Trim() -split "`n")[0].Trim() } catch { return '' }
}

$tools = @(
    @{ key = 'claude'; name = 'Claude Code'; find = { Find-Claude }; login = 'claude'; account = 'Claude 帳號（選訂閱帳號登入）' },
    @{ key = 'codex';  name = 'Codex CLI';   find = { Find-Codex };  login = 'codex';  account = 'ChatGPT 帳號（選 Sign in with ChatGPT）' },
    @{ key = 'agy';    name = 'Antigravity CLI（agy）'; find = { Find-Agy }; login = 'agy'; account = 'Google 帳號（選 Google OAuth）' }
)
$result = @{}

try {
    Write-Host '=============================='
    Write-Host '  額度小幫手：一鍵安裝 CLI 工具'
    Write-Host '=============================='
    Write-Host ''
    Write-Host '目前狀態：'
    $missing = @()
    foreach ($t in $tools) {
        $exe = & $t.find
        if ($exe) {
            Write-Host ('  ✓ ' + $t.name + '  ' + (Ver $exe)) -ForegroundColor Green
            $result[$t.key] = '已安裝'
        } else {
            Write-Host ('  ○ ' + $t.name + '  還沒安裝') -ForegroundColor Yellow
            $missing += $t
        }
    }
    Write-Host ''

    if ($missing.Count -eq 0) {
        Write-Host '三個工具都已經安裝好了，不用再裝。' -ForegroundColor Green
    } else {
        Write-Host ('將安裝：' + (($missing | ForEach-Object { $_.name }) -join '、'))
        Write-Host '  - 全部使用官方指令下載（Anthropic、OpenAI、Google）'
        if ($missing | Where-Object { $_.key -eq 'codex' }) {
            if (-not (Find-Npm)) {
                Write-Host '  - Codex CLI 需要 Node.js，會先用 Windows 內建的 winget 安裝 Node.js LTS'
                Write-Host '    （可能會跳出「是否允許變更」的視窗，請按「是」）'
            }
        }
        Write-Host ''
        $go = $Yes
        if (-not $go) { $go = (Read-Host '要開始安裝嗎？(Y/N)') -match '^[Yy]' }
        if (-not $go) {
            Write-Host '已取消，沒有安裝任何東西。'
            foreach ($t in $missing) { $result[$t.key] = '略過' }
        } else {
            foreach ($t in $missing) {
                Write-Host ''
                Write-Host ('---- 安裝 ' + $t.name + ' ----') -ForegroundColor Cyan
                try {
                    switch ($t.key) {
                        'claude' {
                            Write-Host '官方指令：irm https://claude.ai/install.ps1 | iex（下載時不會顯示進度，請稍候）'
                            & powershell -NoProfile -ExecutionPolicy Bypass -Command 'irm https://claude.ai/install.ps1 | iex' 2>&1 | Out-Host
                        }
                        'agy' {
                            Write-Host '官方指令：irm https://antigravity.google/cli/install.ps1 | iex'
                            & powershell -NoProfile -ExecutionPolicy Bypass -Command 'irm https://antigravity.google/cli/install.ps1 | iex' 2>&1 | Out-Host
                        }
                        'codex' {
                            $npm = Find-Npm
                            if (-not $npm) {
                                if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
                                    throw '找不到 winget，沒辦法自動安裝 Node.js。請到 https://nodejs.org 下載 LTS 版安裝後再執行一次。'
                                }
                                Write-Host '先安裝 Node.js LTS：winget install -e --id OpenJS.NodeJS.LTS'
                                & winget install -e --id OpenJS.NodeJS.LTS --accept-source-agreements --accept-package-agreements 2>&1 | Out-Host
                                $npm = Find-Npm
                                if (-not $npm) { throw 'Node.js 安裝後還是找不到 npm。請關掉視窗、重新執行一次。' }
                            }
                            Write-Host '官方指令：npm install -g @openai/codex'
                            & $npm install -g '@openai/codex' 2>&1 | Out-Host
                        }
                    }
                    $exe = & $t.find
                    if ($exe) {
                        Write-Host ('✓ 安裝完成：' + (Ver $exe)) -ForegroundColor Green
                        $result[$t.key] = '剛安裝'
                    } else {
                        Write-Host '✗ 安裝程式跑完了，但找不到這個工具。' -ForegroundColor Red
                        $result[$t.key] = '失敗'
                    }
                }
                catch {
                    Write-Host ('✗ 安裝失敗：' + $_.Exception.Message) -ForegroundColor Red
                    $result[$t.key] = '失敗'
                }
            }
        }
    }

    Write-Host ''
    Write-Host '=============================='
    Write-Host '  結果'
    Write-Host '=============================='
    foreach ($t in $tools) {
        $r = $result[$t.key]
        $color = switch ($r) { '已安裝' { 'Green' } '剛安裝' { 'Green' } '失敗' { 'Red' } default { 'Yellow' } }
        Write-Host ('  ' + $t.name.PadRight(22) + $r) -ForegroundColor $color
    }

    $needLogin = $tools | Where-Object { $result[$_.key] -eq '剛安裝' }
    if ($needLogin) {
        Write-Host ''
        Write-Host '接下來請登入（每個只要做一次）：' -ForegroundColor Cyan
        Write-Host '  1. 關掉這個視窗，打開「新的」PowerShell'
        $i = 2
        foreach ($t in $needLogin) {
            Write-Host ("  $i. 輸入 " + $t.login + ' 按 Enter，用瀏覽器登入' + $t.account + '，完成後輸入 /quit 或按 Ctrl+C 離開')
            $i++
        }
    }
    if ($tools | Where-Object { $result[$_.key] -eq '失敗' }) {
        Write-Host ''
        Write-Host '有工具安裝失敗。請跟 Claude 說一聲，過程記錄在：' -ForegroundColor Yellow
        Write-Host ('  ' + (Join-Path $logDir 'cli-install-log.txt'))
    }
}
catch {
    Write-Host ''
    Write-Host ('錯誤：' + $_.Exception.Message) -ForegroundColor Red
    Write-Host ('請跟 Claude 說一聲，過程記錄在 ' + (Join-Path $logDir 'cli-install-log.txt'))
}
finally {
    Stop-Transcript | Out-Null
}
Write-Host ''
Read-Host '按 Enter 關閉這個視窗' | Out-Null
