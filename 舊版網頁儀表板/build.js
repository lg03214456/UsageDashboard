// 讀取 ccusage 匯出的 claude.json / codex.json，產生 dashboard.html
const fs = require('fs');
const path = require('path');
const dir = __dirname;

function load(file) {
  const p = path.join(dir, file);
  if (!fs.existsSync(p)) return [];
  let txt = fs.readFileSync(p, 'utf8').trim();
  // 去掉 JSON 前面可能夾帶的提示文字
  const i = txt.search(/[\[{]/);
  if (i < 0) return [];
  txt = txt.slice(i);
  let json;
  try { json = JSON.parse(txt); } catch (e) { console.log(`⚠ ${file} 無法解析：${e.message}`); return []; }
  const rows = Array.isArray(json) ? json : (json.daily || json.data || json.days || []);
  return rows.map(r => {
    const input = r.inputTokens ?? r.input_tokens ?? 0;
    const output = r.outputTokens ?? r.output_tokens ?? 0;
    const cacheW = r.cacheCreationTokens ?? r.cacheCreationInputTokens ?? 0;
    const cacheR = r.cacheReadTokens ?? r.cachedInputTokens ?? r.cacheReadInputTokens ?? 0;
    const total = r.totalTokens ?? (input + output + cacheW + cacheR);
    const cost = r.totalCost ?? r.costUSD ?? r.cost ?? 0;
    let models = r.modelsUsed ?? r.models ?? [];
    if (!Array.isArray(models)) models = Object.keys(models);
    models = models.map(m => (typeof m === 'string' ? m : m.model || m.modelName || '')).filter(Boolean);
    let breakdown = {};
    for (const mb of (r.modelBreakdowns || [])) {
      const name = mb.modelName || mb.model;
      if (name) breakdown[name] = (mb.inputTokens || 0) + (mb.outputTokens || 0) + (mb.cacheCreationTokens || 0) + (mb.cacheReadTokens || 0);
    }
    if (r.models && !Array.isArray(r.models)) {
      for (const [k, v] of Object.entries(r.models)) breakdown[k] = v.totalTokens ?? ((v.inputTokens || 0) + (v.outputTokens || 0));
    }
    return { date: String(r.date || r.day || '').slice(0, 10), input, output, cacheW, cacheR, total, cost: Number(cost) || 0, models, breakdown };
  }).filter(r => r.date);
}


// ---------- 額度（5 小時 / 每週） ----------
const os = require('os');
function readJSON(p){ try { return JSON.parse(fs.readFileSync(p,'utf8')); } catch { return null; } }
function toEpoch(v){ if(v==null||v==='') return null; if(typeof v==='number') return v>1e12?Math.round(v/1000):v; const t=Date.parse(v); return isNaN(t)?null:Math.round(t/1000); }

// Claude：由 claude-statusline.js 在 Claude Code 執行時寫入
function claudeLimits(){
  const j = readJSON(path.join(dir,'limits-claude.json'));
  if(!j || !j.rate_limits) return null;
  const rl = j.rate_limits;
  const w = x => x ? { used: Number(x.used_percentage ?? x.utilization ?? 0), resetsAt: toEpoch(x.resets_at) } : null;
  return { fiveHour: w(rl.five_hour), week: w(rl.seven_day), capturedAt: j.captured_at || null };
}

// Codex：讀 ~/.codex/sessions 最新的 token_count 事件裡的 rate_limits
function codexLimits(){
  const root = path.join(process.env.CODEX_HOME || path.join(os.homedir(),'.codex'), 'sessions');
  if(!fs.existsSync(root)) return null;
  const files = [];
  (function walk(d){ for(const e of fs.readdirSync(d,{withFileTypes:true})){ const p=path.join(d,e.name);
    if(e.isDirectory()) walk(p); else if(e.name.endsWith('.jsonl')) files.push([p, fs.statSync(p).mtimeMs]); } })(root);
  files.sort((a,b)=>b[1]-a[1]);
  for(const [f] of files.slice(0,30)){
    const lines = fs.readFileSync(f,'utf8').split('\n');
    for(let i=lines.length-1;i>=0;i--){
      const L = lines[i]; if(!L.includes('"rate_limits"')) continue;
      let o; try{ o=JSON.parse(L); }catch{ continue; }
      const rl = o.payload?.rate_limits || o.rate_limits; if(!rl) continue;
      const ts = toEpoch(o.timestamp) || Math.round(fs.statSync(f).mtimeMs/1000);
      const win = x => x ? { used:Number(x.used_percent ?? 0), minutes:x.window_minutes,
        resetsAt: toEpoch(x.resets_at) ?? (x.resets_in_seconds!=null ? ts + x.resets_in_seconds : null) } : null;
      const ws = [win(rl.primary), win(rl.secondary)].filter(Boolean);
      const five = ws.find(w=>w.minutes===300) || win(rl.primary);
      const week = ws.find(w=>w.minutes===10080) || win(rl.secondary);
      return { fiveHour: five, week, capturedAt: ts, plan: rl.plan_type || null };
    }
  }
  return null;
}

const data = { claude: load('claude.json'), codex: load('codex.json'), updated: new Date().toLocaleString('zh-TW'), limits: { claude: claudeLimits(), codex: codexLimits() } };
console.log('額度：Claude ' + (data.limits.claude?'有':'無') + '資料，Codex ' + (data.limits.codex?'有':'無') + '資料');
console.log(`Claude：${data.claude.length} 天資料，Codex：${data.codex.length} 天資料`);

const html = `<!DOCTYPE html>
<html lang="zh-Hant"><head><meta charset="utf-8">
<title>Claude × Codex 用量儀表板</title>
<script src="https://cdn.jsdelivr.net/npm/chart.js@4"></script>
<style>
 body{font-family:"Microsoft JhengHei",system-ui,sans-serif;margin:0;background:#f6f6f4;color:#222}
 header{padding:24px 32px 8px}h1{margin:0;font-size:22px}.sub{color:#777;font-size:13px;margin-top:4px}
 .wrap{padding:16px 32px 40px;max-width:1200px}
 .tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px;margin-bottom:16px}
 .tile{background:#fff;border-radius:10px;padding:16px;box-shadow:0 1px 2px #0001}
 .tile .k{font-size:12px;color:#777}.tile .v{font-size:24px;font-weight:600;margin-top:6px}
 .card{background:#fff;border-radius:10px;padding:16px;box-shadow:0 1px 2px #0001;margin-bottom:16px}
 .card h2{font-size:15px;margin:0 0 12px}
 .row{display:grid;grid-template-columns:1fr 1fr;gap:16px}@media(max-width:800px){.row{grid-template-columns:1fr}}
 .ctrl{margin-bottom:12px;font-size:13px}.ctrl button{border:1px solid #ccc;background:#fff;border-radius:6px;padding:4px 10px;margin-right:6px;cursor:pointer}
 .ctrl button.on{background:#222;color:#fff;border-color:#222}
 table{width:100%;border-collapse:collapse;font-size:13px}th,td{padding:6px 8px;text-align:right;border-bottom:1px solid #eee}th:first-child,td:first-child{text-align:left}
 .lim{display:grid;grid-template-columns:1fr 1fr;gap:16px;margin-bottom:16px}@media(max-width:800px){.lim{grid-template-columns:1fr}}
 .lim .card{margin:0}.lim h2 span{font-weight:400;color:#888;font-size:12px;margin-left:6px}
 .bar{margin:14px 0 4px}.bar .top{display:flex;justify-content:space-between;font-size:13px;margin-bottom:6px}
 .bar .top b{font-size:20px}.track{height:14px;background:#eee;border-radius:7px;overflow:hidden}
 .fill{height:100%;border-radius:7px;transition:width .4s}.bar .rs{font-size:12px;color:#888;margin-top:4px}
 .empty{font-size:13px;color:#999;padding:10px 0}
 .note{font-size:12px;color:#888}
</style></head><body>
<header><h1>Claude × Codex 用量儀表板</h1><div class="sub">最後更新：<span id="upd"></span>　｜　費用為「換算 API 計價」的估算，訂閱方案實際只付月費</div></header>
<div class="wrap">
 <div class="lim"><div class="card" id="limClaude"></div><div class="card" id="limCodex"></div></div>
 <div class="ctrl">期間：<button data-d="7">7 天</button><button data-d="30" class="on">30 天</button><button data-d="90">90 天</button><button data-d="0">全部</button></div>
 <div class="tiles" id="tiles"></div>
 <div class="card"><h2>每日 Token 用量</h2><canvas id="daily" height="90"></canvas></div>
 <div class="row">
  <div class="card"><h2>每日估算費用 (USD)</h2><canvas id="cost" height="140"></canvas></div>
  <div class="card"><h2>模型使用比例 (Token)</h2><canvas id="models" height="140"></canvas></div>
 </div>
 <div class="card"><h2>每日明細</h2><table id="tbl"></table></div>
 <p class="note">資料來源：本機 Claude Code 與 Codex CLI 紀錄（透過 ccusage）。網頁版 claude.ai / ChatGPT 的用量不包含在內。</p>
</div>
<script>
const DATA = ${JSON.stringify(data)};
const C1 = '#d97757', C2 = '#10a37f';
document.getElementById('upd').textContent = DATA.updated;
const fmt = n => n >= 1e9 ? (n/1e9).toFixed(2)+'B' : n >= 1e6 ? (n/1e6).toFixed(1)+'M' : n >= 1e3 ? (n/1e3).toFixed(1)+'K' : String(Math.round(n));
let charts = [];
function render(days){
  charts.forEach(c=>c.destroy()); charts=[];
  const all = [...new Set([...DATA.claude, ...DATA.codex].map(r=>r.date))].sort();
  let dates = days ? all.slice(-days) : all;
  if (days && all.length){ const cut = new Date(Date.now()-days*864e5).toISOString().slice(0,10); dates = all.filter(d=>d>cut); }
  const pick = src => { const m = Object.fromEntries(src.map(r=>[r.date,r])); return dates.map(d=>m[d]||{total:0,cost:0,models:[],breakdown:{}}); };
  const cl = pick(DATA.claude), cx = pick(DATA.codex);
  const sum = (a,k)=>a.reduce((s,r)=>s+(r[k]||0),0);
  const tiles = [
    ['Claude Token', fmt(sum(cl,'total'))], ['Codex Token', fmt(sum(cx,'total'))],
    ['Claude 估算費用', '$'+sum(cl,'cost').toFixed(2)], ['Codex 估算費用', '$'+sum(cx,'cost').toFixed(2)],
    ['有使用的天數', dates.filter((d,i)=>cl[i].total||cx[i].total).length + ' / ' + dates.length]
  ];
  document.getElementById('tiles').innerHTML = tiles.map(([k,v])=>'<div class="tile"><div class="k">'+k+'</div><div class="v">'+v+'</div></div>').join('');
  const opts = {responsive:true,interaction:{mode:'index',intersect:false},scales:{x:{stacked:true},y:{stacked:true,ticks:{callback:v=>fmt(v)}}}};
  charts.push(new Chart(daily,{type:'bar',data:{labels:dates,datasets:[{label:'Claude',data:cl.map(r=>r.total),backgroundColor:C1},{label:'Codex',data:cx.map(r=>r.total),backgroundColor:C2}]},options:opts}));
  charts.push(new Chart(cost,{type:'line',data:{labels:dates,datasets:[{label:'Claude',data:cl.map(r=>+r.cost.toFixed(2)),borderColor:C1,backgroundColor:C1,tension:.3},{label:'Codex',data:cx.map(r=>+r.cost.toFixed(2)),borderColor:C2,backgroundColor:C2,tension:.3}]},options:{responsive:true,interaction:{mode:'index',intersect:false},scales:{y:{ticks:{callback:v=>'$'+v}}}}}));
  const mt = {};
  [...cl,...cx].forEach(r=>{ const b=r.breakdown||{}; if(Object.keys(b).length) for(const[k,v] of Object.entries(b)) mt[k]=(mt[k]||0)+v; else (r.models||[]).forEach(m=>mt[m]=(mt[m]||0)+r.total/(r.models.length||1)); });
  const ms = Object.entries(mt).sort((a,b)=>b[1]-a[1]);
  const top = ms.slice(0,7); const rest = ms.slice(7).reduce((s,x)=>s+x[1],0); if(rest) top.push(['其他',rest]);
  const pal = ['#d97757','#10a37f','#6b8fd6','#e0b04a','#a77bd1','#5bb5c4','#c9677f','#999'];
  charts.push(new Chart(models,{type:'doughnut',data:{labels:top.map(x=>x[0]),datasets:[{data:top.map(x=>Math.round(x[1])),backgroundColor:pal}]},options:{plugins:{legend:{position:'right'},tooltip:{callbacks:{label:c=>c.label+'：'+fmt(c.raw)}}}}}));
  let t = '<tr><th>日期</th><th>Claude Token</th><th>Claude $</th><th>Codex Token</th><th>Codex $</th></tr>';
  dates.slice().reverse().forEach((d,j)=>{ const i=dates.length-1-j; if(!cl[i].total && !cx[i].total) return;
    t += '<tr><td>'+d+'</td><td>'+fmt(cl[i].total)+'</td><td>$'+cl[i].cost.toFixed(2)+'</td><td>'+fmt(cx[i].total)+'</td><td>$'+cx[i].cost.toFixed(2)+'</td></tr>'; });
  tbl.innerHTML = t;
}
document.querySelectorAll('.ctrl button').forEach(b=>b.onclick=()=>{document.querySelectorAll('.ctrl button').forEach(x=>x.classList.remove('on'));b.classList.add('on');render(+b.dataset.d);});
try { render(30); } catch (e) { console.error(e); }

function ago(sec){ const m=Math.round((Date.now()/1000-sec)/60); return m<1?'剛剛':m<60?m+' 分鐘前':m<1440?Math.round(m/60)+' 小時前':Math.round(m/1440)+' 天前'; }
function left(sec){ let s=Math.max(0,sec-Date.now()/1000); const d=Math.floor(s/86400),h=Math.floor(s%86400/3600),m=Math.floor(s%3600/60); return (d?d+' 天 ':'')+(h?h+' 小時 ':'')+m+' 分'; }
function bar(label, w){
  if(!w) return '<div class="bar"><div class="top"><span>'+label+'</span><span>—</span></div><div class="track"></div><div class="rs">沒有資料</div></div>';
  const now=Date.now()/1000, reset = w.resetsAt && w.resetsAt<now;
  const remain = reset ? 100 : Math.max(0, Math.min(100, 100 - w.used));
  const col = remain>50?'#2e9e6a':remain>20?'#e0a030':'#d64545';
  const rs = !w.resetsAt ? '' : reset ? '已重置（上次紀錄後已過重置時間）' : left(w.resetsAt)+' 後重置（'+new Date(w.resetsAt*1000).toLocaleString('zh-TW',{month:'numeric',day:'numeric',weekday:'short',hour:'2-digit',minute:'2-digit'})+'）';
  return '<div class="bar"><div class="top"><span>'+label+'</span><span>剩餘 <b>'+Math.round(remain)+'%</b></span></div><div class="track"><div class="fill" style="width:'+remain+'%;background:'+col+'"></div></div><div class="rs">'+rs+'</div></div>';
}
function limCard(id, name, L, hint){
  const el=document.getElementById(id);
  if(!L){ el.innerHTML='<h2>'+name+'</h2><div class="empty">'+hint+'</div>'; return; }
  el.innerHTML='<h2>'+name+(L.capturedAt?'<span>資料時間：'+ago(L.capturedAt)+'</span>':'')+'</h2>'+bar('5 小時額度',L.fiveHour)+bar('每週額度',L.week);
}
limCard('limClaude','Claude',DATA.limits.claude,'尚無資料：請先設定 claude-statusline.js，並用 Claude Code 送出一則訊息。');
limCard('limCodex','Codex',DATA.limits.codex,'尚無資料：用 Codex 送出一則訊息後再按一次更新。');
</script></body></html>`;

fs.writeFileSync(path.join(dir, 'dashboard.html'), html, 'utf8');
console.log('✓ 已產生 dashboard.html');
