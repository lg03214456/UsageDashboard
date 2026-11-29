# 檢查 Codex CLI 版本、安裝 Claude Code（官方指令）
# 由「安裝CLI工具.bat」呼叫。過程記錄在 .build\tools-log.txt
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot '.build') | Out-Null
Start-Transcript -Path (Join-Path $PSScriptRoot '.build\tools-log.txt') -Force | Out-Null
# npm、codex、claude 都用 UTF-8 輸出，PowerShell 也要用 UTF-8 讀，不然會變亂碼
[Console]::OutputEncoding = [Text.Encoding]::UTF8

try {
    Write-Host '=============================='
    Write-Host '  檢查 Codex / 安裝 Claude Code'
    Write-Host '=============================='
    Write-Host ''

    # ---------- [1] Codex CLI ----------
    Write-Host '[1] Codex CLI'
    $codex = Get-Command codex -ErrorAction SilentlyContinue
    if (-not $codex) {
        Write-Host '    找不到 codex 指令（如果你只用 Codex App 或 VS Code 擴充套件，這是正常的）'
    } else {
        $cur = (& codex --version 2>&1 | Out-String).Trim()
        Write-Host "    目前版本：$cur"
        $latest = $null
        if (Get-Command npm -ErrorAction SilentlyContinue) {
            $latest = (& npm view '@openai/codex' version 2>$null | Out-String).Trim()
        }
        if (-not $latest) {
            Write-Host '    查不到最新版本（可能沒有網路）'
        } else {
            Write-Host "    最新版本：$latest"
            if ($cur -match [regex]::Escape($latest)) {
                Write-Host '    OK 已經是最新版' -ForegroundColor Green
            } else {
                $ans = Read-Host '    有新版本，要更新嗎？(Y/N)'
                if ($ans -match '^[Yy]') {
                    & npm install -g '@openai/codex@latest' 2>&1 | Out-Host
                    Write-Host ('    更新後版本：' + (& codex --version 2>&1 | Out-String).Trim()) -ForegroundColor Green
                } else {
                    Write-Host '    略過更新'
                }
            }
        }
    }
    Write-Host ''

    # ---------- [2] Claude Code ----------
    Write-Host '[2] Claude Code'
    $claudeExe = Join-Path $env:USERPROFILE '.local\bin\claude.exe'
    $claude = Get-Command claude -ErrorAction SilentlyContinue
    if ($claude -or (Test-Path $claudeExe)) {
        $path = if ($claude) { $claude.Source } else { $claudeExe }
        Write-Host ('    OK 已安裝：' + (& $path --version 2>&1 | Out-String).Trim()) -ForegroundColor Green
        Write-Host '    （Claude Code 會自動更新，不用手動處理）'
    } else {
        Write-Host '    還沒有安裝。'
        Write-Host '    將使用 Anthropic 官方指令：irm https://claude.ai/install.ps1 | iex'
        $ans = Read-Host '    要現在安裝嗎？(Y/N)'
        if ($ans -match '^[Yy]') {
            Write-Host '    安裝中，下載時不會顯示進度，請耐心等候...'
            & powershell -NoProfile -ExecutionPolicy Bypass -Command 'irm https://claude.ai/install.ps1 | iex' 2>&1 | Out-Host
            if (Test-Path $claudeExe) {
                Write-Host ('    OK 安裝完成：' + (& $claudeExe --version 2>&1 | Out-String).Trim()) -ForegroundColor Green
            } else {
                Write-Host '    安裝程式跑完了，但找不到 claude.exe。請跟 Claude 說一聲，它會讀紀錄檔。' -ForegroundColor Yellow
            }
        } else {
            Write-Host '    略過安裝'
        }
    }

    Write-Host ''
    Write-Host '=============================='
    Write-Host '  接下來：'
    Write-Host '  1. 關掉這個視窗'
    Write-Host '  2. 打開「新的」PowerShell，輸入 claude 按 Enter'
    Write-Host '  3. 第一次會請你用瀏覽器登入 Claude 帳號（選訂閱帳號登入）'
    Write-Host '=============================='
}
catch {
    Write-Host ''
    Write-Host ('錯誤：' + $_.Exception.Message) -ForegroundColor Red
    Write-Host '請跟 Claude 說一聲，過程記錄在 .build\tools-log.txt。'
}
finally {
    Stop-Transcript | Out-Null
}
