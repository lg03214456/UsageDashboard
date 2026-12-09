# 額度小幫手（UsageBuddy）

一個常駐在 Windows 桌面的小人物，幫你盯著 **Claude**、**ChatGPT/Codex**、**Antigravity（AGV）** 三家訂閱方案的額度：

- **5 小時額度（5h）**、**每週額度（Week）** 剩餘 %，附重置倒數
- 點小人物就能查看；也可以設定成**常駐顯示**，工作時一眼就看得到，不用再手動輸入 `/usage` 或 `/status`
- 原創角色「小額」：頭上的電池髮夾就是額度燈，動作跟著額度變（開心、喘氣、打哈欠、睡著、跑步……）
- 三家每 30 分鐘在背景自動查詢一次，也可以按 ↻ 一起立即更新
- 額度低於 20% 時跳 Windows 通知，並預測什麼時候會用完
- 可以查看最近 7 / 14 / 30 天的每日 token 用量，並產生網頁使用報表

> 適用對象：Claude Pro / Max、ChatGPT 方案（含 Codex）、Google AI 方案（Antigravity）的**訂閱制**用戶，Windows 10 / 11。

---

## 一、使用前提（沒有就抓不到）

| 項目 | 是否必要 | 說明 |
|---|---|---|
| **Claude Code** | 要看 Claude 額度就必要 | 背景自動查詢和即時更新都靠它 |
| **Codex**（App、CLI 或 VS Code 擴充套件） | 要看 ChatGPT/Codex 額度就必要 | 有 Codex App 就讀得到；要背景自動查詢的話需要 **Codex CLI** |
| **Antigravity CLI（agy）** | 要看 AGV 額度就必要 | 只裝 Antigravity 視窗版**抓不到**，一定要有 agy |
| 各家的訂閱方案 | 必要 | 免費方案或 API Key 用戶不會有 5h / Week 額度資料 |
| .NET 10 SDK | **不用手動安裝** | `編譯exe.bat` 找不到時會自動下載到專案的 `.build\dotnet\`，不動到系統。拿到 exe 的人什麼都不用裝 |

> ⚠ **在 WSL（Windows 裡的 Linux）裡使用 Claude Code 或 Codex 的話，目前讀不到。** 紀錄會存在 Linux 那一側，額度小幫手找不到。請改用 Windows 原生版的 Claude Code / Codex。
>
> 程式本體裝在哪個槽都沒關係：額度小幫手讀的是使用者資料夾裡的紀錄（`%USERPROFILE%` 底下），會自動找到每個人自己的使用者資料夾。

**為什麼一定要裝 CLI？** 額度數字是伺服器回覆給 CLI 時附帶的。網頁版和聊天 App 不會在你電腦上留下額度資料，所以要靠 CLI 才拿得到。

不確定有沒有裝好？第一次開啟小額時會出現「設定導覽」，逐項幫你檢查；之後也可以從 設定 →「設定導覽」再打開。

**一鍵安裝 CLI：** 設定導覽第一項按「一鍵安裝」，或在專案資料夾點兩下 `安裝CLI工具.bat`，會打開一個安裝視窗：

1. 先列出 Claude Code、Codex CLI、Antigravity CLI（agy）哪些還沒裝
2. 問一次「要開始安裝嗎？」，按 Y 後全自動安裝（全部使用官方指令；Codex CLI 需要 Node.js，沒有的話會先用 winget 安裝，可能會跳出「是否允許變更」）
3. 最後列出結果，以及要登入的帳號：`claude`（Claude 帳號）、`codex`（ChatGPT 帳號）、`agy`（Google 帳號）。登入只要做一次
4. 過程記錄在 `%APPDATA%\UsageBuddy\cli-install-log.txt`

注意：安裝指令會從網路下載官方安裝程式，少數防毒軟體可能會跳警告；公司電腦若封鎖 PowerShell 或外部下載，可能無法安裝。

---

## 二、資料夾內容

| 檔案 / 資料夾 | 用途 |
|---|---|
| `編譯exe.bat` | 一鍵編譯，產生 `release\` 資料夾 |
| `UsageBuddy\` | 程式原始碼（C# / WPF，.NET 10） |
| `.build\` | 編譯時自動產生：專案專用的 .NET SDK 和暫存檔，可以刪掉 |
| `release\` | 編譯結果：`UsageBuddy.exe`、給別人的 zip、授權文件 |
| `安裝CLI工具.bat` / `tools.ps1` | 一鍵安裝 Claude Code、Codex CLI、Antigravity CLI |
| `art\gen_sprites.py` | 產生小額的角色圖片（`UsageBuddy\Sprites\`、`UsageBuddy\Tray\`） |
| `.github\workflows\release.yml` | GitHub 自動編譯：推上 `v` 開頭的標籤就會發佈到 Releases |

### 版控與資安

- **不會上傳的東西**（已寫在 `.gitignore`）：編譯產物（`.build\`、`release\`、zip）、紀錄檔、額度資料、測試輸出，以及 `.env`、金鑰、憑證，還有 `.claude`、`.codex`、`.gemini` 這些含登入資訊的資料夾。
- **額度小幫手本身不存任何帳號、密碼或登入憑證**：額度只從 CLI 的紀錄檔或狀態列讀取，個人額度資料存在 `%APPDATA%\UsageBuddy\`，不在專案資料夾裡，所以不會被版控上傳。
- 測試腳本存檔前會遮蔽 email、名字和各種 token。
- GitHub Releases 會附上 `.sha256` 檢查碼，下載的人可以用 PowerShell 的 `Get-FileHash 檔名 -Algorithm SHA256` 比對，確認檔案沒被竄改。

---

## 三、第一次使用

### 1. 編譯 exe（只需要做一次；拿到 exe 的人跳過這步）

1. 雙擊 `編譯exe.bat`。
   - 找得到 .NET 10 SDK（專案的 `.build\dotnet\` 或系統）就直接用。
   - 找不到就自動下載到 `.build\dotnet\`（只有第一次，約幾百 MB），**不會安裝到系統**。
2. 等 1～3 分鐘，完成後會打開 `release` 資料夾：
   - **`UsageBuddy.exe`**：自己用。單一檔案、自帶 .NET 執行環境。
   - **`UsageBuddy-Windows-x64.zip`**：交給別人，裡面有 exe、README 和授權文件。

> 第一次打開時 Windows 可能跳出「Windows 已保護您的電腦」，因為這個 exe 沒有數位簽章。點「其他資訊 → 仍要執行」即可。

### 2. 執行並連接 Claude Code

1. **先把 `UsageBuddy.exe` 放到固定的位置**（之後搬動要重新設定），然後雙擊它，右下角會出現小人物。
2. 點小人物 → **設定** → **設定 Claude Code 狀態列**，確認後會自動修改 `C:\Users\你的帳號\.claude\settings.json`，原檔會先備份。
3. 在 Claude Code 送出一則訊息，Claude 的額度就會出現。已經開著的 Claude Code 可能要重新啟動。

Codex 不用設定，用 Codex 送出一則訊息就會出現。

### 3. 建議設定

- 點小人物 → **常駐顯示額度**：額度條會一直掛在小人物旁邊。
- 點小人物 → 設定 → **開機自動啟動**。

---

## 四、操作方式

| 動作 | 效果 |
|---|---|
| **點小人物** | 打開選單 |
| **按住拖曳** | 移動小人物（會記住位置） |
| 選單 → 額度總覽 / 只看 Claude / 只看 ChatGPT/Codex | 跳出額度面板（固定大小，可切換「全部 / Claude / ChatGPT / AGV」分頁；右上角 ↻ 三家一起立即更新） |
| 選單 → 常駐顯示額度 | 開關常駐額度條；點常駐條可以展開詳細面板 |
| 選單 → 詳細用量 | 每日 token 圖表，可切換 7 / 14 / 30 天（App 內視窗） |
| 選單 → 詳細用量 → 產生報表 | 產生網頁使用報表（每日 token、額度變化、明細），存在「文件\額度小幫手報表」，可列印成 PDF；不含個人資料 |
| 右下角系統匣圖示 | 顯示 / 隱藏小人物、叫小額回主螢幕、檢查新版本、結束 |
| 選單 → 設定 → 全螢幕時自動躲起來 | 遊戲、影片、簡報全螢幕時小額暫時隱藏，結束後再出現（預設開） |
| 選單 → 設定 → 自動檢查新版本 | 定期查 GitHub 有沒有新版本，有的話提醒你下載（預設開） |
| 遇到硬體小管家（小晶） | 兩個人走到彼此旁邊時會停下來打招呼聊一句，然後各自走開（每 90 秒最多一次）。需要兩邊都開著 |
| 選單 → 只看 AGV（Antigravity） | 只顯示 Antigravity 的 Gemini、Claude/GPT、Argon 額度 |
| 選單 → 自由走動 | 讓小額沿著螢幕底部走來走去（開著選單、拖曳中、睡著時會停下） |
| 選單 → 設定 → Claude / ChatGPT/Codex / AGV 每 30 分鐘自動更新 | 開（預設）：每半小時在背景更新該家額度；關：只用面板上的 ↻ 手動更新 |
| 選單 → 設定 → 人物大小 | 切換小額的大小：小 / 中 / 大（預設中），系統匣右鍵也能選 |
| `Esc` | 關閉面板 |
| 點兩下小額 | 換一句台詞 |
| 選單 → 設定 → 夜間暫停自動更新 | 切換夜間不自動更新的時段（三家都適用，預設 01:00–07:00），或關閉 |
| 選單 → 設定 → 閒聊與整點報時 | 開關小額的閒聊、坐下休息和整點報時 |
| 選單 → 設定 → 自訂角色圖片 | 打開角色圖片資料夾，放入自己的 PNG 就能換角色（規則見資料夾裡的「說明.txt」） |
| 選單 → 設定 → 設定導覽 | 重新打開第一次使用時的設定導覽 |
| 選單 → 設定 → 解除安裝 / 還原所有設定 | 清除所有設定並結束（見下方「解除安裝」） |

---

## 五、資料從哪裡來（運作邏輯）

數字**最終來自各家（Anthropic、OpenAI、Google）的伺服器**。額度小幫手自己不連各家的伺服器，也不碰任何帳號登入資訊，只用兩種方式拿額度：

1. **讀官方 CLI 留在本機的資料**：CLI 每次跟伺服器溝通時，伺服器會附上額度，CLI 透過官方的「狀態列」功能或紀錄檔交給小額。不花額度。
2. **背景定期查詢**：資料超過 30 分鐘沒更新時，小額會在背景執行一次官方 CLI，讓它去跟伺服器拿最新額度。會用掉一點點額度。

所有拿到的額度都存在 `%APPDATA%\UsageBuddy\`，只存百分比和重置時間，不存 email、帳號或對話內容。

唯一的另一個網路連線是「檢查新版本」：只向 GitHub 的公開 API 查詢最新發佈的版本號，不送出任何個人資料，可以在設定關閉。

### 三家各怎麼抓

| | 即時更新（你用 CLI 時） | 背景定期查詢（每 30 分鐘） |
|---|---|---|
| **Claude** | Claude Code 的官方狀態列 → `UsageBuddy.exe --statusline` → `limits-claude.json` | 背景執行 `claude -p`，用最輕的模型回答「OK」，從回應附帶的額度資訊取得數字 |
| **ChatGPT/Codex** | Codex 每次回答都會把額度寫進 `%USERPROFILE%\.codex\sessions\` 的紀錄檔，小額讀最新一筆（App、CLI、擴充套件都會寫） | 背景執行 `codex exec`，回答「OK」後 Codex 會寫入新的額度紀錄 |
| **AGV** | agy 的官方狀態列 → `UsageBuddy.exe --agv-statusline` → `limits-agv.json` | 在看不見的虛擬終端機裡打開 agy 互動模式，agy 啟動時就會透過狀態列交出額度，拿到後立刻關閉。通常不用提問、不花額度 |

```
例：Claude 的即時更新
你在 Claude Code 送出訊息
  → Claude Code 呼叫 Anthropic 伺服器
  → 伺服器回覆時附上帳號的 5h / Week 已用 %、重置時間
  → Claude Code 透過官方狀態列，把額度交給 UsageBuddy.exe --statusline
  → 存成 %APPDATA%\UsageBuddy\limits-claude.json
  → 小人物每 15 秒讀一次
```

### 背景定期查詢的規則

- 某一家的資料超過 30 分鐘沒更新，才會查詢；你最近剛用過 CLI，就會跳過
- 夜間暫停時段（預設 01:00–07:00）不會自動查詢，可以在設定調整或關閉
- 設定裡可以分別關掉「Claude / ChatGPT/Codex / AGV 每 30 分鐘自動更新」
- 額度面板右上角的 **↻**：三家一起立即查詢
- 查詢失敗時，第一次 5 分鐘後重試，之後照平常的間隔
- 每次查詢的結果記在 `%APPDATA%\UsageBuddy\` 的 `claude-ping-last.txt`、`codex-ping-last.txt`、`agv-ping-last.txt`

### 第一次設定（狀態列）

Claude Code 和 agy 的狀態列要設定一次：小額的 設定 →「設定 Claude Code 狀態列」、「設定 agy 狀態列」，或在設定導覽裡按「設定」。

- 會修改各自的設定檔（`%USERPROFILE%\.claude\settings.json`、`%USERPROFILE%\.gemini\antigravity-cli\settings.json`），**改之前會先問你，並備份原檔**
- 只加入 `statusLine` 一項，其他設定不動
- agy 原本的狀態列會保留，額度顯示在它下面一行

### 每日 token 用量

| | 資料來源 | 包含 |
|---|---|---|
| Claude | 本機的 Claude Code 紀錄（`%USERPROFILE%\.claude\projects`） | 只有 Claude Code |
| Codex | 本機的 Codex 紀錄（`%USERPROFILE%\.codex\sessions`） | Codex App、CLI、擴充套件 |
| AGV | agy 狀態列每次附帶的對話 token 數，小額累計存在 `agv-tokens.json` | 只有 agy，從設定狀態列之後開始累計 |

網頁版、聊天 App、Antigravity 視窗版的 token 不會留在電腦上，所以不包含在內。

### 計算方式

- **剩餘 % = 100 − 已用 %**
- 已經過了重置時間 → 顯示 100%，並標示「已重置」
- 顏色：🟢 剩餘 > 50%　🟡 > 20%　🔴 ≤ 20%
- 小人物的表情和電池燈看**剩最少的那條**：> 50% 開心（綠 3 格）、20～50% 偏低（黃 2 格）、≤ 20% 快用完（紅 1 格會閃）

---

## 六、常見問題

### 會吃掉我的額度嗎？

**即時更新不會**，只讀 CLI 交給它的資料。**背景定期查詢會用掉一點點**：Claude 和 ChatGPT/Codex 每次問一句「OK」；AGV 通常不用提問。不想花任何額度的話，可以在設定關掉三個「每 30 分鐘自動更新」，需要時再按 ↻。

### 顯示的是哪個額度？

| | 顯示的額度 | 哪些使用會扣這個額度 |
|---|---|---|
| Claude | Pro/Max 帳號的 5h 和 Week 額度 | claude.ai 網頁、Claude App、Claude Code，全部共用 |
| ChatGPT/Codex | ChatGPT 方案的 5h 和 Week 額度 | 2026 年 12 月起，ChatGPT 聊天和 Codex（App、CLI、擴充套件、雲端任務）共用 |
| AGV Gemini | Antigravity 的 Gemini 模型額度 | Antigravity 視窗版和 agy 共用。gemini.google.com 網頁和 Gemini App 是另一份，不算在內 |
| AGV Claude/GPT | Antigravity 裡 Claude 和 GPT 模型共用的額度（agy 裡的代號是 `3p`） | 同上。跟 Claude Code 的 Claude 額度是分開的 |
| AGV Argon | Gemini 4 Argon 的獨立額度 | 有這個額度時才會顯示 |

### 我在網頁上用，抓得到嗎？

**抓得到。** 額度是帳號共用的，背景定期查詢（或按 ↻）時，拿回來的百分比已經包含網頁上用掉的部分。面板上的「資料時間：X 分鐘前」會告訴你數字有多新。每日 token 圖表則不包含網頁的使用。

### 各家官方的用量頁在哪？

- Claude：claude.ai → 設定 → 用量
- ChatGPT/Codex：chatgpt.com → 設定 → 用量，或在 Codex CLI 輸入 `/status`
- AGV：Antigravity → 設定 → Models，或在 agy 輸入 `/usage`

### 會讀取我的帳號密碼或登入憑證嗎？

**不會。** 只讀上面列出的檔案，背景查詢也是直接執行你已經登入好的官方 CLI。會修改的只有 Claude Code 和 agy 的狀態列設定，而且只在你按下設定並確認之後才會改，改之前會先備份。

### 我原本就有自訂的 Claude Code 狀態列

設定時會提醒你原本的設定會被取代，並且備份原檔。不想取代的話就按「否」；這種情況下讀不到 Claude 的額度，Codex 不受影響。

---

## 解除安裝

點小人物 → **設定** → **解除安裝 / 還原所有設定**，確認後會自動：

1. 關閉開機自動啟動
2. 從 Claude Code 設定檔移除額度小幫手的狀態列（會先備份；如果狀態列是別的程式設定的，就不會動）
3. 刪除資料資料夾 `%APPDATA%\UsageBuddy`
4. 結束程式

最後把 `UsageBuddy.exe` 刪掉就移除乾淨了。Claude Code 和 Codex 本身的紀錄不會被刪除。

---

## 額度用完預測

小額會把每次拿到的額度記在 `%APPDATA%\UsageBuddy\history.jsonl`（只留最近 8 天），用同一個重置週期裡的變化算出你用額度的速度：

- 面板上每條額度下方會顯示「照目前速度，約 X 後用完」或「重置前夠用 ✓」
- 5 小時額度預測 30 分鐘內會用完時，會跳泡泡和通知提醒一次
- 面板下方有近 12 小時的額度折線圖
- 資料要累積一段時間（5 小時額度至少 10 分鐘、每週額度至少 3 小時）才會開始預測

---

## 發佈新版本（GitHub 自動編譯）

專案裡的 `.github\workflows\release.yml` 會讓 GitHub 自動編譯：

1. 修改 `UsageBuddy\UsageBuddy.csproj` 裡的 `<Version>` 和 `CHANGELOG.md`，Commit 並 Push
2. 在 SourceTree 對那一筆 Commit 加上標籤（例如 `v1.2.0`），Push 時勾選「Push all tags」
3. 大約 3～5 分鐘後，GitHub 倉庫的「Releases」頁面就會出現 `UsageBuddy-Windows-x64.zip`

編譯進度和錯誤可以在 GitHub 倉庫的「Actions」頁面看到。

---

## 錯誤紀錄

程式出錯時會寫進 `%APPDATA%\UsageBuddy\error.log`（超過 1 MB 會自動換新檔）。遇到問題時，把這個檔案提供給開發者，就能快速找到原因。

---

## 七、疑難排解

| 狀況 | 解法 |
|---|---|
| Claude 顯示「尚無資料」 | ① 設定 → 設定 Claude Code 狀態列 ② 重新啟動 Claude Code 再送出一則訊息 ③ 確認是 Pro/Max 訂閱 |
| 搬動 exe 之後 Claude 不更新 | 到設定裡重新按一次「設定 Claude Code 狀態列」 |
| Claude Code 底部沒出現「5h 剩 xx%」 | 在 VS Code 擴充套件裡狀態列可能不會被呼叫，請用終端機版 Claude Code |
| 在 WSL 裡用 Claude Code / Codex | 目前不支援，請改用 Windows 原生版 |
| ChatGPT/Codex 顯示「尚無資料」 | 用 Codex 送出一則訊息，或安裝 Codex CLI 後按 ↻；如果 Codex 資料放在別的位置，設定環境變數 `CODEX_HOME` |
| AGV 顯示「尚無資料」 | ① 一鍵安裝 agy 並在 PowerShell 輸入 `agy` 登入 ② 設定 → 設定 agy 狀態列 ③ 按面板的 ↻ |
| 背景查詢一直失敗 | 看 `%APPDATA%\UsageBuddy\` 裡的 `*-ping-last.txt`，通常是 CLI 需要重新登入 |
| 小人物不見了 | 右下角系統匣圖示 → 顯示 / 隱藏小人物 |
| 編譯失敗 | 把錯誤訊息截圖給開發者；下載 SDK 失敗時，可以手動安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| 編譯時說程式正在執行 | 先在系統匣圖示按「結束」再編譯 |

---

## 八、限制

- 額度數字是「最後一次 CLI 和伺服器溝通當下」的狀態：你用 CLI 時即時更新，否則每 30 分鐘背景查詢一次（或按 ↻）。
- exe 沒有數位簽章，第一次執行會出現 SmartScreen 提示。
- Claude、AGV 的額度來自各自 CLI 官方狀態列的資料；ChatGPT/Codex 來自 Codex 本機紀錄檔的格式。官方改版時可能需要更新程式。
- AGV 的背景查詢需要 Windows 10 1809 以上（使用 Windows 內建的虛擬終端機）。
- 角色「小額」是原創角色，不屬於任何既有作品。
