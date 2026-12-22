'use strict';

// Navigation stays inside the page. The fragment belongs to the launcher.
const $ = id => document.getElementById(id);
const key = location.hash.slice(1);
const esc = value => String(value ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
const clone = obj => JSON.parse(JSON.stringify(obj));
let state, saving = false, reading = false, epoch = 0, timer, dayKey;
const panel = $('panel');

function notice(message) {
  clearTimeout(timer);
  $('toast').textContent = message;
  $('toast').hidden = false;
  timer = setTimeout(() => $('toast').hidden = true, 3600);
}
function error(message) {
  const box = panel.open ? $('problem') : $('error');
  box.hidden = !message;
  box.textContent = message;
}
function status(text, bad = false) {
  $('refresh').textContent = text;
  $('refresh').classList.toggle('bad', bad);
}

async function request(data) {
  if (!key) throw Error('请从桌面便签重新打开看板。');
  const headers = { 'X-Study-Key': key };
  const options = { headers, cache: 'no-store', signal: AbortSignal.timeout(12000) };
  if (data) {
    headers['Content-Type'] = 'application/json';
    options.method = 'POST';
    options.body = JSON.stringify(data);
  }
  const response = await fetch('/api/state', options);
  if (response.status === 409) throw Object.assign(Error('进度有新变化，本次修改未覆盖记录。请核对后再操作。'), { conflict: true });
  if (response.status === 403 || response.status === 401) throw Error('连接已失效，请从桌面便签重新打开。');
  const result = await response.json();
  if (!response.ok) throw Error(result.error || '未能读取本地记录。');
  return result;
}

async function refresh(force = false) {
  if (saving || reading || panel.open) return;
  reading = true;
  const start = epoch;
  try {
    const next = await request();
    if (start !== epoch || saving || panel.open) return;
    const changed = !state || JSON.stringify(next) !== JSON.stringify(state);
    state = next;
    const now = new Date();
    const current = now.toDateString() + now.getHours() + '-' + now.getMinutes();
    if (changed || force || current !== dayKey) render();
    dayKey = current;
    status('本地已连接');
    if (force || changed) error('');
  } catch (e) {
    if (start !== epoch || panel.open) return;
    error(e instanceof TypeError ? '未连接到本地便签，请启动便签后重新打开看板。' : e.message);
    if (!state) $('cards').textContent = '';
    status('重新连接', true);
  } finally { reading = false; }
}

// Only replace local state with the version returned by a successful write.
async function save(next, message) {
  if (saving) return;
  saving = true;
  epoch++;
  status('保存中…');
  error('');
  $('editor').inert = true;
  let reload = false;
  try {
    state = await request(next);
    panel.close();
    render();
    status('已保存到本机');
    notice(message);
  } catch (e) {
    reload = e.conflict || e instanceof TypeError || e.name === 'TimeoutError';
    if (reload) panel.close();
    render();
    status('重新读取', true);
    if (e.conflict) notice(e.message);
    else error(reload ? '未确认保存结果，请核对最新记录再操作。' : e.message);
  } finally {
    $('editor').inert = false;
    saving = false;
    if (reload) refresh();
  }
}

function score(c) {
  if (c.mode === 'practice') {
    const count = c.skills.reduce((n, skill) => n + skill.count, 0);
    return { xp: count * 10, level: 1 + Math.floor(count / 5), percent: count % 5 * 20 };
  }
  const percent = c.stages.reduce((n, s) => n + s.count * s.weight / s.total, 0);
  const finished = c.stages.every(s => s.count === s.total);
  const ready = finished && c.checks.every(t => t.done);
  const level = ready ? 10 : Math.min(9, Math.floor((percent + 1e-8) / 10));
  return { xp: c.stages.reduce((n, s) => n + 10 * s.count, 0), level, percent, finished, ready };
}

function countdown(end) {
  const when = new Date(end), now = new Date();
  if (!end || when <= now) return '';
  const date = d => Date.UTC(d.getFullYear(),d.getMonth(),d.getDate());
  const days = (date(when) - date(now)) / 86400000;
  return days ? '距考试 ' + days + ' 天' : '今天考试';
}

function icon(exam) {
  const shape = exam
    ? '<path d="M2 4h9v2h2V4h9v16h-9v2h-2v-2H2z"/><path fill="#fffefa" d="M4 6h6v2h1v10H4zm16 0h-6v2h-1v10h7z"/>'
    : '<path d="M9 1h6v6h6v3h2v5h-4v3h-3v5H8v-5H5v-3H1v-5h2V7h6z"/><path fill="#fffefa" d="M10 8h4v3h4v3h-4v3h-4v-3H6v-3h4z"/>';
  return '<div class="icon"><svg width="28" height="28" viewBox="0 0 24 24" fill="currentColor" shape-rendering="crispEdges" aria-hidden="true">' + shape + '</svg></div>';
}

function card(c, i) {
  const exam = c.mode === 'exam', stats = score(c);
  const { xp, level, percent, finished, ready } = stats;
  const hint = !exam ? '再练 ' + (5 - xp % 50 / 10) + ' 次升级' :
    ready ? '已通过考前自测' : finished ? '等待掌握自测' : level === 9 ? '完成三项后解锁自测' : '达到 ' + (level + 1) * 10 + '% 升级';
  const detail = (exam ? c.stages : c.skills).map((s, j) => {
    const sub = exam ? s.count + '/' + s.total + ' · ' + (s.count * 100 / s.total).toFixed(1) + '% · 占 ' + s.weight + '%' : '累计 ' + s.count + ' 次';
    const max = exam ? s.total : 1000000;
    return `<div class="step">
      <div>${esc(s.title)}<small>${sub}</small></div>
      <div class="buttons"><button data-less="${j}" aria-label="撤回一项${esc(s.title)}" ${s.count ? '' : 'disabled'}>−</button>
      <button class="gain" data-more="${j}" aria-label="完成一项${esc(s.title)}" ${s.count >= max ? 'disabled' : ''}>${s.count >= max ? '已完成' : '+10 XP'}</button></div>
    </div>`;
  }).join('');
  return `<article class="card ${c.mode === 'practice' ? 'practice' : ''}" data-course="${i}">
    <div class="top">${icon(exam)}<div><small>${exam ? countdown(c.end) || '考试课' : '长期练习'}</small><h3>${esc(c.title)}</h3></div>
      <button data-edit="${i}" aria-label="设置${esc(c.title)}">设置</button></div>
    <div><div class="score"><strong>Lv.${level} <small>${exam ? '/ 10' : '∞'}</small></strong>
      <span class="points">${exam ? percent.toFixed(1) + '%' : xp % 50 + '/50 XP'}</span></div>
    <div role="progressbar" aria-valuenow="${percent.toFixed(1)}" aria-label="${esc(c.title)}进度" class="bar"><i style="width:${percent}%"></i></div>
    <div class="affix"><small>${hint}</small><small>${xp} XP</small></div></div>
    <div class="steps">${detail}</div>
    ${exam ? `<button class="check" data-check="${i}" ${finished ? '' : 'disabled'}>${ready ? '★ 已满级 · 查看自测' : finished ? '掌握自测　' + c.checks.filter(t => t.done).length + ' / ' + c.checks.length : '完成全部任务后解锁自测'}</button>` :
      '<small class="explain">每次新练习复盘后，点击 +10 XP</small>'}
  </article>`;
}

function render() {
  const { courses, assignments } = state;
  $('today').textContent = new Intl.DateTimeFormat('zh-CN', { month: 'long', day: 'numeric', weekday: 'long' }).format(new Date());
  $('xp').textContent = '✦ ' + courses.reduce((sum, c) => sum + score(c).xp, 0) + ' XP';
  $('cleared').textContent = '待交作业 ' + assignments.filter(a => !a.done).length + ' 项';
  $('newCourse').disabled = courses.length >= 12;
  $('newWork').disabled = assignments.length >= 200;
  $('cards').innerHTML = courses.map(card).join('');
  $('list').innerHTML = assignments.map((a,i) => ({ a, i }))
    .sort(({a},{a:b}) => Number(a.done) - Number(b.done) || (a.due || '9999-99').localeCompare(b.due || '9999-99'))
    .map(({ a,i }) => {
      const late = !a.done && a.due && new Date(a.due) < new Date();
      return `<div class="work ${a.done ? 'done' : ''}"><input type="checkbox" data-done="${i}" aria-label="标记已交 ${esc(a.title)}" ${a.done ? 'checked' : ''}>
        <div><b>${esc(a.title)}</b><small>${esc(a.course)}</small><p class="sub">${esc(a.method)}</p></div>
        <time class="${late ? 'late' : ''}">${a.done ? '已提交 · ' : late ? '已过期 · ' : ''}${esc(a.due.replace('T',' ') || '未设截止时间')}</time>
        <button data-work="${i}">编辑</button></div>`;
    }).join('') || '<p class="empty">暂无作业。添加后会按截止时间排列。</p>';
}

function adjust(i,j,delta) {
  const next = clone(state), c = next.courses[i], exam = c.mode === 'exam';
  const s = (exam ? c.stages : c.skills)[j];
  if (s.count + delta < 0 || s.count + delta > (exam ? s.total : 1000000)) return;
  if (delta < 0) {
    const warning = c.checks.some(t => t.done) ? '同时会清空这门课的掌握自测。' : '';
    if (!confirm('撤回一次「' + s.title + '」并扣回 10 XP？' + warning)) return;
    c.checks.forEach(t => t.done = false);
  }
  s.count += delta;
  const result = score(c);
  const bonus = result.level > score(state.courses[i]).level ? ' 升至 Lv.' + result.level :
    result.finished ? ' 已解锁掌握自测' : '';
  save(next, delta < 0 ? '已撤回一次记录' : '✦ +10 XP　' + c.title + bonus);
}

function dialog(title, fields, submit, remove) {
  $('title').textContent = title;
  $('fields').innerHTML = fields;
  $('problem').hidden = true;
  $('actions').innerHTML = (remove ? '<button type="button" class="danger" id="delete">删除</button>' : '') +
    (submit ? '<button class="primary" type="submit">保存</button>' : '');
  if (remove) $('delete').onclick = remove;
  $('editor').onsubmit = e => {
    e.preventDefault();
    if (!saving && submit) submit();
  };
  panel.showModal();
  panel.scrollTop = 0;
}

function field(id, label, value, options = 'required maxlength="80"') {
  return `<label>${label}<input id="${id}" value="${esc(value)}" ${options}></label>`;
}

function editCourse(i) {
  const existing = state.courses[i];
  const draft = existing || {
    id: 'c_' + Array.from(crypto.getRandomValues(new Uint8Array(12)), n => n.toString(16).padStart(2,'0')).join(''), title:'', mode:'exam', end:'',
    stages: ['课件','习题','模考'].map((title,j) => ({title,weight:[30,40,30][j],total:[10,8,3][j],count:0})),
    skills: ['听力','口语','阅读','写作'].map(title => ({title,count:0})),
    checks: [{title:'独立做对新题并解释依据',done:false},{title:'重做并订正错题',done:false}]
  };
  const stages = draft.stages.map((s,j) => '<div class="group">' +
    field('stage'+j, '项目名称', s.title) + field('weight'+j,'占比 %',s.weight,'type="number" min="0" max="100" required') +
    field('total'+j,'总数',s.total,'type="number" min="'+Math.max(s.count,1)+'" max="9999" required') + '</div>').join('');
  const skills = draft.skills.map((s,j) => field('skill'+j,'练习 '+(j+1),s.title)).join('');
  const mode = existing ? '' : '<label>类型<select id="mode"><option value="exam">考试课 · 满级 10</option><option value="practice">长期练习 · 无限升级</option></select></label>';
  dialog(existing ? '课程设置' : '添加课程',
    field('courseTitle','课程名', draft.title) + mode +
    '<div id="options"></div><small>已记录的完成次数跟随原来的项目位置。作业中的课程名独立保存。</small>',
    () => {
      const next = clone(state), c = clone(draft);
      c.title = $('courseTitle').value.trim();
      if (!c.title) return error('请填写课程名。');
      if (!existing) c.mode = $('mode').value;
      if (c.mode === 'exam') {
        c.end = $('end').value;
        c.skills = [];
        c.stages.forEach((s,j) => {
          s.title = $('stage'+j).value.trim();
          s.weight = +$('weight'+j).value;
          s.total = +$('total'+j).value;
        });
        if (c.stages.reduce((sum,s) => sum + s.weight, 0) !== 100) return error('三个项目的权重之和须为 100%。');
        const checks = $('checks').value.split(/\r?\n/).map(s=>s.trim()).filter(Boolean);
        if (!checks.length || checks.length > 20 || checks.some(s=>s.length > 80)) return error('请填 1 至 20 项自测，每项最多 80 个字符。');
        const changed = JSON.stringify(checks) !== JSON.stringify(c.checks.map(t=>t.title)) ||
          (existing && JSON.stringify(c.stages) !== JSON.stringify(existing.stages));
        if (changed) {
          if (c.checks.some(t=>t.done) && !confirm('更改计划会清空已有的掌握自测。继续吗？')) return;
          c.checks = checks.map(title=>({title,done:false}));
        }
      } else {
        c.stages = []; c.checks = []; c.end = '';
        c.skills.forEach((s,j)=>s.title = $('skill'+j).value.trim());
      }
      if (existing) next.courses[i] = c;
      else next.courses.push(c);
      save(next,'课程已保存');
    }, existing && state.courses.length > 1 ? () => {
      if (!confirm('删除「'+existing.title+'」及其进度？作业记录会保留。')) return;
      const next = clone(state); next.courses.splice(i,1); save(next,'已删除课程');
    } : null);
  function showOptions() {
    const exam = (existing ? draft.mode : $('mode').value) === 'exam';
    $('options').innerHTML = exam
      ? field('end','考试结束时间（可选）',draft.end,'type="datetime-local"') +
        '<fieldset><legend>备考计划</legend>'+stages+'</fieldset><label>满级自测，每行一项<textarea id="checks">'+esc(draft.checks.map(t=>t.title).join('\n'))+'</textarea></label>'
      : '<fieldset><legend>练习项目</legend><div class="group pair">'+skills+'</div></fieldset>';
  }
  showOptions();
  if (!existing) $('mode').onchange = showOptions;
}

function mastery(i) {
  const c = state.courses[i];
  if (!score(c).finished) return;
  dialog('掌握自测', '<p>独立完成并核对后勾选，全部通过后升至 Lv.10。</p>' +
    c.checks.map((t,j)=>`<label class="topic"><input type="checkbox" id="test${j}" ${t.done?'checked':''}>${esc(t.title)}</label>`).join(''),
    () => {
      const next = clone(state);
      next.courses[i].checks.forEach((t,j)=>t.done = $('test'+j).checked);
      save(next,score(next.courses[i]).ready?'★ Lv.10　考前就绪':'已记录自测');
    });
}

function editWork(i) {
  const item = state.assignments[i] || {title:'',course:'',method:'',due:'',done:false};
  dialog(i < 0 ? '添加作业' : '编辑作业',field('taskName','作业名称',item.title) +
    field('subject','课程',item.course,'maxlength="80" list="subjects"') +
    '<datalist id="subjects">'+state.courses.map(c=>'<option value="'+esc(c.title)+'"></option>').join('')+'</datalist>' +
    field('due','截止时间',item.due,'type="datetime-local"') +
    '<label>提交方式与要求<textarea id="method" maxlength="2000">'+esc(item.method)+'</textarea></label>', () => {
      const next = clone(state);
      const update = { title:$('taskName').value.trim(),course:$('subject').value.trim(),due:$('due').value,method:$('method').value.trim(),done:item.done };
      if (i < 0) next.assignments.push(update);
      else next.assignments[i] = update;
      save(next,'作业已保存');
    }, i < 0 ? null : () => {
      if (!confirm('删除「'+item.title+'」？')) return;
      const next = clone(state); next.assignments.splice(i,1); save(next,'已删除作业');
    });
}

$('goCourses').onclick = () => $('missions').scrollIntoView();
$('goWork').onclick = () => $('homework').scrollIntoView();
$('refresh').onclick = () => refresh(true);
function downloadState() {
  const data = new Blob([JSON.stringify(state)], { type: 'application/json' });
  const link = document.createElement('a');
  link.href = URL.createObjectURL(data);
  link.download = 'study-camp-' + new Date().toISOString().replace(/[:.]/g, '-') + '.json';
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(link.href), 60000);
}

async function restoreState(file) {
  if (!file || saving || !state) return;
  const revision = state.revision;
  if (file.size > 1024 * 1024) return error('请选择不超过 1 MiB 的备份文件。');
  let incoming;
  try {
    incoming = JSON.parse(await file.text());
  } catch {
    return error('无法读取备份，请选择有效的 JSON 文件。');
  }
  if (!panel.open || saving || state.revision !== revision) return;
  if (incoming?.version !== 1 || !Array.isArray(incoming.courses) || !Array.isArray(incoming.assignments))
    return error('仅支持学习营地 v1 备份。');
  if (!confirm('将导入 ' + incoming.courses.length + ' 门课程和 ' + incoming.assignments.length +
      ' 份作业，覆盖当前全部课程、进度和作业。确认继续吗？')) return;
  incoming.revision = revision;
  await save(incoming, '已恢复备份');
}

$('help').onclick = () => {
  if (saving) return;
  dialog('升级规则与备份',
    '<p>每完成并核对一项任务，点击对应的 +10 XP。点减号可撤回。</p><p>考试课按各项完成率和权重计算进度，每 10% 升一级。全部完成后再通过自测即可满级，满级只代表通过本计划自测。</p><p>长期练习从 Lv.1 开始。每五次练习升一级，可连续练习同一项，累计经验会一直保留。</p>' +
    (state ? '<h3>数据备份</h3><p class="sub">备份包含本地课程、进度和作业，请妥善保管。导入会覆盖当前记录，建议先导出一份。</p>' +
      '<div><button class="primary" id="export" type="button">导出数据</button> <button id="import" type="button">导入备份</button></div>' +
      '<input id="backup" type="file" accept=".json,application/json" hidden>' : ''));
  if (!state) return;
  $('export').onclick = downloadState;
  $('import').onclick = () => { $('backup').value = ''; $('backup').click(); };
  $('backup').onchange = () => restoreState($('backup').files[0]);
};
$('close').onclick = () => { if (!saving) panel.close(); };
panel.oncancel = e => { if (saving) e.preventDefault(); };
$('newCourse').onclick = () => { if (!saving) editCourse(-1); };
$('newWork').onclick = () => { if (!saving) editWork(-1); };
$('cards').onclick = e => {
  const b = e.target.closest('button');
  if (!b || saving || b.disabled) return;
  const i = +b.closest('[data-course]').dataset.course;
  if ('edit' in b.dataset) editCourse(i);
  else if ('check' in b.dataset) mastery(i);
  else if ('more' in b.dataset) adjust(i,+b.dataset.more,1);
  else if ('less' in b.dataset) adjust(i,+b.dataset.less,-1);
};
$('list').onclick = e => {
  if (saving) return e.preventDefault();
  const b = e.target.closest('[data-work]');
  if (b) editWork(+b.dataset.work);
};
$('list').onchange = e => {
  const next = clone(state);
  next.assignments[+e.target.dataset.done].done = e.target.checked;
  save(next,e.target.checked?'已标记为提交':'已恢复到待交');
};
document.addEventListener('visibilitychange',()=>{ if (!document.hidden) refresh(); });
setInterval(()=>{ if (!document.hidden) refresh(); },10000);
refresh(true);
