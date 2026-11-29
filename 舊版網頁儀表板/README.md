# Claude × Codex 額度與用量儀表板

在同一頁看到 **Claude** 和 **Codex** 訂閱方案的：

- **5 小時額度剩餘 %**（附重置倒數）
- **每週額度剩餘 %**（附重置倒數）
- 每日 token 用量、估算費用、模型使用比例

> 適用對象：Claude Pro / Max、ChatGPT 方案（含 Codex）的**訂閱制**用戶，Windows 環境。

---

## 一、使用前提（沒有就抓不到）

| 項目 | 是否必要 | 說明 |
|---|---|---|
| **Node.js** | 必要 | 執行腳本和 ccusage 都需要。到 nodejs.org 下載 LTS 版 |
| **Claude Code（終端機版）** | 要看 Claude 數據就必要 | 只用 claude.ai 網頁版或 Claude 桌面聊天 App **抓不到** |
| **Codex CLI 或 Codex IDE 擴充套件** | 要看 Codex 數據就必要 | 只用 ChatGPT 網頁版**抓不到** |
| Claude Pro/Max 訂閱 | 要看 Claude 額度就必要 | 免費方案或 API Key 用戶不會有 5 小時 / 每週額度資料 |

**為什麼一定要裝 CLI？** 額度數字是伺服器回覆給 CLI 時附帶的，網頁版不會在你電腦上留下任何資料。沒有 CLI，就沒有資料可讀。

---

## 二、檔案說明

把以下檔案放在同一個資料夾，例如 `C:\Users\你的帳號\claude-usage\`：

| 檔案 | 用途 |
|---|---|
| `claude-statusline.js` | 掛在 Claude Code 的狀態列上，存下 Claude 額度，並在 Claude Code 底部顯示「5h 剩 xx% · 週 剩 xx%」 |
| `build.js` | 整合所有資料，產生 `dashboard.html` |
| `更新儀表板.bat` | 雙擊即可更新並打開儀表板 |

執行後會自動產生：

| 檔案 | 內容 |
|---|---|
| `limits-claude.json` | 最新的 Claude 額度（由 `claude-statusline.js` 寫入） |
| `claude.json` / `codex.json` | 每日 token 用量（由 ccusage 匯出） |
| `dashboard.html` | 儀表板頁面 |

---

## 三、設定步驟（只做一次）

1. **安裝 Node.js**。
2. **設定 Claude Code 狀態列**：打開 `C:\Users\你的帳號\.claude\settings.json`（沒有就自己建立），加入下面這段：

   ```json
   {
     "statusLine": {
       "type": "command",
       "command": "node C:/Users/你的帳號/claude-usage/claude-statusline.js"
     }
   }
   ```

   - 路徑請改成實際位置，**用正斜線 `/`**。
   - **路徑裡有空格時，要用 `\"` 把路徑包起來**，例如：
     `"command": "node \"C:/Users/user/Desktop/Side Project/UsageDashboard/claude-statusline.js\""`
   - 如果檔案裡已經有其他設定，只要把 `"statusLine": {...}` 這段加進最外層的大括號裡。
3. **產生第一筆資料**：Claude Code 和 Codex 各送出一則訊息。
4. **雙擊 `更新儀表板.bat`**，瀏覽器會打開儀表板。

---

## 四、日常使用

- 照常使用 Claude Code / Codex，額度資料會**自動、即時**寫入本機。
- Claude Code 底部會即時顯示剩餘額度，不用打開儀表板也看得到。
- 想看完整儀表板時，雙擊 `更新儀表板.bat`。

---

## 五、資料從哪裡來（運作邏輯）

數字**最終來自 Anthropic / OpenAI 的伺服器**。本工具不直接連伺服器，只讀取 CLI 收到後存在本機的副本。

### Claude

```
在 Claude Code 送出訊息
  → Claude Code 呼叫 Anthropic 伺服器
  → 伺服器回覆時附上帳號的 5 小時 / 每週已用 %、重置時間
  → Claude Code 透過官方「狀態列」功能，把 rate_limits 交給 claude-statusline.js
  → 存成 limits-claude.json
  → build.js 讀取
```

### Codex

```
在 Codex 送出訊息
  → Codex 呼叫 OpenAI 伺服器
  → 伺服器回覆時附上 rate_limits（primary = 5 小時、secondary = 每週）
  → Codex 寫入 ~/.codex/sessions/年/月/日/rollout-xxx.jsonl
  → build.js 讀取最新一筆
```

### 每日 token 用量

由開源工具 [ccusage](https://github.com/ryoppippi/ccusage) 讀取本機的 Claude Code 和 Codex 紀錄檔，再匯出成 JSON。

### 計算方式

- **剩餘 % = 100 − 已用 %**
- 已經過了重置時間 → 顯示 100%，並標示「已重置」
- 顏色：🟢 剩餘 > 50%　🟡 > 20%　🔴 ≤ 20%

---

## 六、常見問題

### 會吃掉我的額度嗎？

**不會。** 本工具完全不呼叫 AI，只讀本機檔案、計算數字。ccusage 第一次執行時會從網路下載工具本身，但那跟 AI 額度無關。

### 顯示的是哪個額度？

| | 顯示的額度 | 哪些使用會扣這個額度 |
|---|---|---|
| Claude | Pro/Max 帳號的 5 小時和每週額度 | claude.ai 網頁、桌面 App、Claude Code，全部共用 |
| Codex | ChatGPT 方案中 Codex 的 5 小時和每週額度 | Codex CLI、IDE 擴充套件、網頁版 Codex 雲端任務（一般 ChatGPT 對話不算） |

### 我在網頁上用，抓得到嗎？

- **額度條：間接抓得到。** 額度是帳號共用的，所以下次你用 CLI 送出訊息時，帶回來的百分比已經包含網頁上用掉的部分。只用網頁、不開 CLI 的話，數字會停在上次的狀態。
- **token 用量圖表：抓不到。** 網頁上的對話不會留在本機。

### 數字是即時的嗎？

- **資料檔是即時的**：每次在 Claude Code / Codex 送出訊息都會更新。
- **儀表板頁面不是**：要再雙擊一次 `更新儀表板.bat` 才會刷新。卡片上的「資料時間：X 分鐘前」就是最後一次 CLI 跟伺服器通訊的時間。

### 會讀取我的帳號密碼或登入憑證嗎？

**不會。** 只讀上面列出的本機檔案，不讀憑證，也不連網路。

---

## 七、疑難排解

| 狀況 | 可能原因 / 解法 |
|---|---|
| Claude 卡片顯示「尚無資料」 | ① settings.json 的路徑有誤（記得用 `/`）② 設定完還沒在 Claude Code 送出訊息 ③ 不是 Pro/Max 訂閱 |
| Claude Code 底部沒有出現「5h 剩 xx%」 | 狀態列沒設定成功。在 VS Code 擴充套件裡用 Claude 時，狀態列可能不會被呼叫，請改用終端機版 Claude Code |
| Codex 卡片顯示「尚無資料」 | 還沒用 Codex CLI 或擴充套件送出過訊息，或 Codex 不是裝在預設位置（可設定環境變數 `CODEX_HOME`） |
| 圖表沒有資料 | 確認 Node.js 已安裝，並且能連網路下載 ccusage |
| 儀表板的圖表不顯示 | 圖表套件從網路載入，離線時只會顯示額度條 |

---

## 八、限制

- 只支援在本機使用 CLI 的情況，看不到網頁版的用量明細。
- 額度數字是「最後一次使用 CLI 當下」的狀態。
- 估算費用是**換算成 API 計價**的參考值，訂閱方案實際只付月費。
- Claude 額度資料來自 Claude Code 的官方狀態列欄位；Codex 額度資料來自 Codex 本機紀錄檔的格式。如果官方改版，可能需要調整 `build.js`。
