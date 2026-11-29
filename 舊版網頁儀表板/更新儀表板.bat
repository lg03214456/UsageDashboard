@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo 正在讀取 Claude Code 用量...
call npx -y ccusage@latest claude daily --json > claude.json 2>nul
findstr /c:"{" claude.json >nul || call npx -y ccusage@latest daily --json > claude.json 2>nul
echo 正在讀取 Codex 用量...
call npx -y ccusage@latest codex daily --json > codex.json 2>nul
findstr /c:"{" codex.json >nul || call npx -y @ccusage/codex@latest daily --json > codex.json 2>nul
echo 產生儀表板...
node build.js
start "" "%~dp0dashboard.html"
