// Claude Code 狀態列腳本：
// 1) 把 Claude Code 傳來的 rate_limits（5 小時 / 每週）存到 limits-claude.json，給儀表板用
// 2) 在 Claude Code 底部顯示「5h 剩 77% · 週 剩 59%」
const fs = require('fs');
const path = require('path');

let input = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', c => (input += c));
process.stdin.on('end', () => {
  let j = {};
  try { j = JSON.parse(input); } catch {}
  const rl = j.rate_limits;
  const file = path.join(__dirname, 'limits-claude.json');

  if (rl && (rl.five_hour || rl.seven_day)) {
    // 只有拿到新資料才覆寫，避免把舊的好資料洗掉
    let prev = {};
    try { prev = JSON.parse(fs.readFileSync(file, 'utf8')).rate_limits || {}; } catch {}
    const merged = { five_hour: rl.five_hour || prev.five_hour, seven_day: rl.seven_day || prev.seven_day };
    try { fs.writeFileSync(file, JSON.stringify({ captured_at: Math.round(Date.now() / 1000), rate_limits: merged }, null, 2)); } catch {}
  }

  const parts = [];
  const model = j.model && j.model.display_name;
  if (model) parts.push(model);
  const r = w => (w && w.used_percentage != null ? Math.max(0, Math.round(100 - w.used_percentage)) + '%' : null);
  if (rl) {
    const a = r(rl.five_hour), b = r(rl.seven_day);
    if (a) parts.push('5h 剩 ' + a);
    if (b) parts.push('週 剩 ' + b);
  }
  process.stdout.write(parts.join(' · '));
});
