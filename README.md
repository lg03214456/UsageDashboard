# 額度小幫手（UsageBuddy）

一個常駐在 Windows 桌面的小人物，幫你盯著 **Claude** 和 **Codex** 訂閱方案的額度：

- **5 小時額度剩餘 %**、**每週額度剩餘 %**，附重置倒數
- 點小人物就能查看；也可以設定成**常駐顯示**，工作時一眼就看得到，不用再手動輸入 `/usage` 或 `/status`
- 原創角色「小額」的表情跟著額度變：😊 充足 → 😑 偏低 → 😴 快用完
- 額度低於 20% 時跳 Windows 通知
- 可以查看最近 14 天的每日 token 用量

> 適用對象：Claude Pro / Max、ChatGPT 方案（含 Codex）的**訂閱制**用戶，Windows 10 / 11。

---

## 一、使用前提（沒有就抓不到）

| 項目 | 是否必要 | 說明 |
|---|---|---|
| **Claude Code** | 要看 Claude 額度就必要 | 只用 claude.ai 網頁版或 Claude 桌面聊天 App **抓不到** |
| **Codex**（CLI、VS Code 擴充套件或 Codex App） | 要看 Codex 額度就必要 | 只用 ChatGPT 網頁版**抓不到** |
| Claude Pro/Max 訂閱 | 要看 Claude 額度就必要 | 免費方案或 API Key 用戶不會有 5 小時 / 每週額度資料 |
| .NET 10 SDK | **不用手動安裝** | `編譯exe.bat` 找不到時會自動下載到專案的 `.build\dotnet\`，不動到系統。拿到 exe 的人什麼都不用裝 |

> ⚠ **在 WSL（Windows 裡的 Linux）裡使用 Claude Code 或 Codex 的話，目前讀不到。** 紀錄會存在 Linux 那一側，額度小幫手找不到。請改用 Windows 原生版的 Claude Code / Codex。
>
> 程式本體裝在哪個槽都沒關係：額度小幫手讀的是使用者資料夾裡的 `.claude`、`.codex` 紀錄，會自動找到每個人自己的使用者資料夾。

**為什麼一定要裝 CLI？** 額度數字是伺服器回覆給 CLI 時附帶的，網頁版不會在你電腦上留下任何資料。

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
| 選單 → 額度總覽 / 只看 Claude / 只看 Codex | 跳出額度面板 |
| 選單 → 常駐顯示額度 | 開關常駐額度條；點常駐條可以展開詳細面板 |
| 選單 → 詳細用量 | 最近 14 天每日 token 圖表（App 內視窗） |
| 右下角系統匣圖示 | 顯示 / 隱藏小人物、結束 |
| 遇到硬體小管家（小晶） | 兩個人走到彼此旁邊時會停下來打招呼聊一句，然後各自走開（每 90 秒最多一次）。需要兩邊都開著 |
| 選單 → 只看 AGV（Antigravity） | 只顯示 Antigravity 的 Gemini、Claude/GPT、Argon 額度 |
| 選單 → 自由走動 | 讓小額沿著螢幕底部走來走去（開著選單、拖曳中、睡著時會停下） |
| 選單 → 設定 → Claude 每 30 分鐘自動更新 | 開：每半小時在背景更新 Claude 額度；關：只用面板上的 ↻ 手動更新 |
| 選單 → 設定 → 人物大小 | 切換小額的大小：小 / 中 / 大（預設中），系統匣右鍵也能選 |
| `Esc` | 關閉面板 |
| 點兩下小額 | 換一句台詞 |
| 選單 → 設定 → 夜間暫停自動更新 | 切換夜間不自動更新 Claude 的時段（預設 01:00–07:00），或關閉 |
| 選單 → 設定 → 閒聊與整點報時 | 開關小額的閒聊、坐下休息和整點報時 |
| 選單 → 設定 → 自訂角色圖片 | 打開角色圖片資料夾，放入自己的 PNG 就能換角色（規則見資料夾裡的「說明.txt」） |
| 選單 → 設定 → 設定導覽 | 重新打開第一次使用時的設定導覽 |
| 選單 → 設定 → 解除安裝 / 還原所有設定 | 清除所有設定並結束（見下方「解除安裝」） |

---

## 五、資料從哪裡來（運作邏輯）

數字**最終來自 Anthropic / OpenAI 的伺服器**。額度小幫手不連網路，只讀 CLI 收到後存在本機的副本，每 15 秒讀一次。

### Claude

```
在 Claude Code 送出訊息
  → Claude Code 呼叫 Anthropic 伺服器
  → 伺服器回覆時附上帳號的 5 小時 / 每週已用 %、重置時間
  → Claude Code 透過官方「狀態列」功能，把 rate_limits 交給 UsageBuddy.exe --statusline
  → 存成 %APPDATA%\UsageBuddy\limits-claude.json
  → 小人物讀取
```

設定狀態列之後，Claude Code 底部也會顯示「5h 剩 77% · 週 剩 59%」。

#### Claude 自動更新（給主要用 Claude App / 網頁的人）

在 Claude App 或網頁上聊天不會留下額度資料，所以小額會**每 30 分鐘在背景執行一次官方 Claude Code**（`claude -p`，用最輕的 Haiku 模型回答「OK」），從回應裡的額度資訊取得最新數字。

- 不讀任何登入憑證，等於代替你用了一次 Claude Code
- 每次大約只用掉一點點額度；如果你最近才用過 Claude Code（資料夠新），就會跳過
- 小額啟動時、以及打開這個設定時，會先更新一次
- 設定 →「Claude 每 30 分鐘自動更新」可以關掉，關掉後只在你手動按更新時才會查
- 額度面板的 Claude 欄位右上角有 ↻ 按鈕，點一下立即更新
- 需要先安裝並登入 Claude Code

### Codex

```
在 Codex 送出訊息
  → Codex 呼叫 OpenAI 伺服器
  → 伺服器回覆時附上 rate_limits（primary = 5 小時、secondary = 每週）
  → Codex 寫入 %USERPROFILE%\.codex\sessions\年\月\日\rollout-xxx.jsonl
  → 小人物讀取最新一筆
```

### 每日 token 用量

讀取本機的 Claude Code 紀錄（`.claude\projects`）和 Codex 紀錄（`.codex\sessions`），依日期加總。

### 計算方式

- **剩餘 % = 100 − 已用 %**
- 已經過了重置時間 → 顯示 100%，並標示「已重置」
- 顏色：🟢 剩餘 > 50%　🟡 > 20%　🔴 ≤ 20%
- 小人物表情看 4 條裡**剩最少的那條**：> 50% 開心、10～50% 疲倦、≤ 10% 睡著

---

## 六、常見問題

### 會吃掉我的額度嗎？

**不會。** 額度小幫手完全不呼叫 AI，也不連網路，只讀本機檔案。

### 顯示的是哪個額度？

| | 顯示的額度 | 哪些使用會扣這個額度 |
|---|---|---|
| Claude | Pro/Max 帳號的 5 小時和每週額度 | claude.ai 網頁、桌面 App、Claude Code，全部共用 |
| Codex | ChatGPT 方案中 Codex 的 5 小時和每週額度 | Codex CLI、IDE 擴充套件、Codex App、網頁版 Codex 雲端任務（一般 ChatGPT 對話不算） |

### 我在網頁上用，抓得到嗎？

**間接抓得到。** 額度是帳號共用的，所以下次你用 CLI 送出訊息時，帶回來的百分比已經包含網頁上用掉的部分。只用網頁、不開 CLI 的話，數字會停在上次的狀態，面板上的「資料時間：X 分鐘前」會告訴你數字有多新。每日 token 圖表則不包含網頁的使用。

### 會讀取我的帳號密碼或登入憑證嗎？

**不會。** 只讀上面列出的檔案。唯一會修改的檔案是 Claude Code 的 `settings.json`，而且只在你按下「設定 Claude Code 狀態列」並確認之後才會改，改之前會先備份。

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

## Antigravity

小額透過 **Antigravity CLI（agy）官方的「自訂狀態列」** 讀取 Antigravity 的額度，做法跟 Claude Code 狀態列一樣。項目前面都會加上「**AGV**」，跟 Claude Code 的額度區分：

| 項目 | 內容 |
|---|---|
| Gemini | 5 小時額度、每週額度 |
| Claude/GPT | 5 小時額度、每週額度（Antigravity 裡 Claude 和 GPT 共用同一個額度池） |
| Argon | Gemini 4 Argon 的獨立額度，有這個額度時才會顯示 |

**設定步驟（只要做一次）：**
1. 安裝 agy：設定導覽按「一鍵安裝」，或執行 `安裝CLI工具.bat`
2. 在 PowerShell 輸入 `agy`，選 Google OAuth 登入
3. 設定導覽（或 設定 →「設定 agy 狀態列」）按「設定」：會在 `%USERPROFILE%\.gemini\antigravity-cli\settings.json` 加上狀態列設定（原檔會先備份；agy 原本的狀態列會保留）
4. 打開 agy 用一下，小額就會收到額度

**要知道的事：**
- 額度在**你使用 agy 時**才會更新；只用 Antigravity 視窗版、不開 agy 的話，數字會停在上次的值（額度是帳號共用的，下次打開 agy 就會是最新的）
- 小額只存額度和重置時間（`%APPDATA%\UsageBuddy\limits-agv.json`），**不存 email 或其他個人資料，不碰 Google 帳號登入，不另外吃額度**
- 搬動 exe 位置後，要重新按一次「設定 agy 狀態列」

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
| Codex 顯示「尚無資料」 | 用 Codex 送出一則訊息；如果 Codex 裝在別的位置，設定環境變數 `CODEX_HOME` |
| 小人物不見了 | 右下角系統匣圖示 → 顯示 / 隱藏小人物 |
| 編譯失敗 | 把錯誤訊息截圖給開發者；下載 SDK 失敗時，可以手動安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| 編譯時說程式正在執行 | 先在系統匣圖示按「結束」再編譯 |

---

## 八、限制

- 額度數字是「最後一次使用 CLI 當下」的狀態，不是即時向伺服器查詢。
- exe 沒有數位簽章，第一次執行會出現 SmartScreen 提示。
- Claude 額度資料來自 Claude Code 官方狀態列的 `rate_limits` 欄位；Codex 額度資料來自 Codex 本機紀錄檔的格式。官方改版時可能需要更新程式。
- 角色「小額」是原創角色，不屬於任何既有作品。
