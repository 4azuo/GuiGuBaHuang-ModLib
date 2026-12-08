/* Test results viewer (shared by the mods using ModLib): autotest + unit test runs from data/runs.js of the mod repository
   (written by test-viewer/update-data.ps1 of ModLib, with the page that loads this script). */
(function () {
  'use strict';

  const DATA = window.TEST_DATA || null;
  const MOD_NAME = (DATA && DATA.modName) || 'Mod';
  const MOD_PROJECT = (DATA && DATA.modProject) || '<mod project>';

  // PowerShell 5.1 writes 1-element arrays as plain values: make every list field an array.
  const arr = v => Array.isArray(v) ? v : v == null ? [] : [v];
  if (DATA) {
    ['autotest', 'unittest', 'definitions', 'status', 'modLogs'].forEach(k => DATA[k] = arr(DATA[k]));
    DATA.modLogs.forEach(l => l.lines = arr(l.lines));
    DATA.autotest.forEach(r => {
      r.log = arr(r.log); r.logErrors = arr(r.logErrors); r.scenarios = arr(r.scenarios);
      r.logs = arr(r.logs); r.logs.forEach(l => l.lines = arr(l.lines));
      r.scenarios.forEach(s => { s.checks = arr(s.checks); s.screenshots = arr(s.screenshots); });
    });
    DATA.unittest.forEach(r => { r.tests = arr(r.tests); r.tests.forEach(t => t.categories = arr(t.categories)); });
    DATA.definitions.forEach(d => { d.steps = arr(d.steps); d.expected = arr(d.expected); d.replaces = arr(d.replaces); });
  }
  const $ = (sel, root) => (root || document).querySelector(sel);
  const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const OKNG = { PASS: 'OK', FAIL: 'NG', ERROR: 'NG', SKIP: 'SKIP', RUNNING: 'NG', INFO: 'INFO' };
  const label = s => OKNG[s] || s || '-';
  const badge = (s, text) => `<span class="badge b-${esc(String(s || 'none').replace(/\s/g, ''))}">${esc(text || label(s))}</span>`;
  const fmtTime = t => t ? t.replace('T', ' ').slice(0, 16) : '';
  const runTitle = r => `${fmtTime(r.time) || r.id}  -  ${r.id}${r.pin ? '  -  pinned' + (r.pin.note ? ': ' + r.pin.note : '') : ''}`;

  const state = { tab: 'auto', run: {}, filter: 'all', query: '', group: 'all', feat: '', sort: 'order', open: new Set() };

  // ------------------------------------------------------------------ sort of the scenario lists
  const SORTS = [['order', 'Run order'], ['id', 'Id'], ['new', 'Time: newest first'], ['old', 'Time: oldest first']];
  /** Id compared by its prefix then its number (TG-9 before TG-10). */
  const idKey = id => { const m = String(id || '').match(/^([A-Z]+)-(\d+)(.*)$/); return m ? [m[1], +m[2], m[3]] : [String(id), 0, '']; };
  const byId = (a, b) => { const x = idKey(a), y = idKey(b); return x[0].localeCompare(y[0]) || x[1] - y[1] || String(x[2]).localeCompare(String(y[2])); };
  /** Time of a scenario result: when it started, else the time of its run. */
  const timeOf = s => s.startedAt || s._time || '';
  function sortScenarios(list, timeFn) {
    const l = list.slice();
    if (state.sort === 'id') l.sort((a, b) => byId(a.id, b.id));
    else if (state.sort === 'new') l.sort((a, b) => String(timeFn(b)).localeCompare(String(timeFn(a))) || byId(a.id, b.id));
    else if (state.sort === 'old') l.sort((a, b) => String(timeFn(a)).localeCompare(String(timeFn(b))) || byId(a.id, b.id));
    return l;
  }
  const sortSelect = () => `<select id="sortSelect" class="feat-select" title="Sort of the list">${SORTS.map(([v, t]) => `<option value="${v}" ${state.sort === v ? 'selected' : ''}>${t}</option>`).join('')}</select>`;

  // ------------------------------------------------------------------ groups of scenarios (id prefix) and features
  const GROUPS = {
    TT: 'Title screen', TP: 'Pre-test (new character)', TG: 'Game features', TB: 'Battles', TX: 'Time (skips, reform, rebirth)',
    TS: 'Storylines', TZ: 'End of the character', TV: 'Balance reports (tool)', TE: 'Effect galleries (tool)', TI: 'Icons (tool)', TR: 'Promotion (tool)',
  };
  const groupOf = id => String(id || '').split('-')[0];
  /** Group + feature filters shared by the autotest and status tabs. */
  function groupMatches(id, feature) {
    if (state.group !== 'all' && groupOf(id) !== state.group) return false;
    if (state.feat && String(feature || '') !== state.feat) return false;
    return true;
  }
  /** Group chips and the feature list for a list of {id, feature}. Every group of scenarios.json is shown, with
   *  "results / total": the scenario ids having a result (in items, or hasResult(item)) over the defined ones. */
  function groupBar(items, hasResult = () => true) {
    const feats = {}, total = {}, done = {};
    (DATA.definitions || []).forEach(d => { const g = groupOf(d.id); total[g] = (total[g] || 0) + 1; });
    const ids = new Set();
    items.forEach(x => {
      const g = groupOf(x.id), id = String(x.id || '').split('#')[0];
      if (!(g in total)) total[g] = 0;
      if (hasResult(x) && !ids.has(id)) { ids.add(id); done[g] = (done[g] || 0) + 1; }
      if (state.group === 'all' || g === state.group) feats[x.feature || '-'] = (feats[x.feature || '-'] || 0) + 1;
    });
    const sum = o => Object.values(o).reduce((a, b) => a + b, 0);
    const order = Object.keys(GROUPS).concat(Object.keys(total).filter(g => !(g in GROUPS)).sort()).filter(g => g in total);
    const chips = [`<button class="chip ${state.group === 'all' ? 'on' : ''}" data-group="all" title="Scenarios with a result / defined">All groups <small>${sum(done)}/${sum(total)}</small></button>`]
      .concat(order.map(g => `<button class="chip ${state.group === g ? 'on' : ''} ${done[g] ? '' : 'empty'}" data-group="${esc(g)}" title="${esc(GROUPS[g] || g)}: ${done[g] || 0} with a result / ${total[g]} defined">${esc(g)} <small>${done[g] || 0}/${total[g]}</small></button>`));
    const opts = Object.keys(feats).sort((a, b) => a.localeCompare(b)).map(f =>
      `<option value="${esc(f)}" ${state.feat === f ? 'selected' : ''}>${esc(f)} (${feats[f]})</option>`).join('');
    return `<div class="toolbar groupbar"><span class="glabel">Group</span>${chips.join('')}
      <select id="featSelect" class="feat-select" title="Feature (event class) of the scenarios"><option value="">All features</option>${opts}</select>
      ${state.group !== 'all' || state.feat ? '<button class="link" data-act="clearGroup">&times; clear</button>' : ''}</div>`;
  }

  // scenario definitions (<mod project>/tests/scenarios.json) by id; run ids may carry a suffix ("TB-01#2")
  const DEFS = {};
  if (DATA) DATA.definitions.forEach(d => DEFS[d.id] = d);
  const defOf = id => DEFS[String(id || '').split('#')[0]] || null;

  /** "What is tested" block: description, preconditions, steps, expected. */
  function renderWhat(d) {
    if (!d) return '';
    return `<div class="what">
      ${d.description ? `<p>${esc(d.description)}</p>` : ''}
      <div class="manual">
        <div><h3>Preconditions</h3>${esc(d.preconditions || '-')}${d.manualReason ? `<h3 style="margin-top:8px">Why manual</h3>${esc(d.manualReason)}` : ''}${d.replaces.length ? `<h3 style="margin-top:8px">Replaces manual</h3>${esc(d.replaces.join(', '))}` : ''}</div>
        <div><h3>Steps</h3><ol>${d.steps.map(x => `<li>${esc(x)}</li>`).join('')}</ol></div>
        <div><h3>Expected</h3><ul>${d.expected.map(x => `<li>${esc(x)}</li>`).join('')}</ul></div>
      </div></div>`;
  }
  const descLine = d => d && d.description ? `<div class="sdesc" title="${esc(d.description)}">${esc(d.description)}</div>` : '';

  // ------------------------------------------------------------------ hash (deep links)
  function readHash() {
    const p = new URLSearchParams(location.hash.slice(1));
    if (p.get('tab')) state.tab = p.get('tab');
    if (p.get('run')) state.run[state.tab] = p.get('run');
    if (p.get('sc')) state.open.add(p.get('sc'));
    if (p.get('q')) state.query = p.get('q');
    if (p.get('group')) state.group = p.get('group');
    if (p.get('feat')) state.feat = p.get('feat');
    if (p.get('sort')) state.sort = p.get('sort');
    if (p.get('baltab')) balState.tab = p.get('baltab');
    if (p.get('balvar')) balState.variant = p.get('balvar');
    if (p.get('logs')) state.logsOpen = true;
    if (p.get('bal')) balState.tab = p.get('bal');
    if (p.get('variant')) balState.variant = p.get('variant');
    if (p.get('sc') && p.get('img') != null) state.openImg = { sc: p.get('sc'), i: +p.get('img') };
  }
  function writeHash() {
    const p = new URLSearchParams();
    p.set('tab', state.tab);
    if (state.run[state.tab]) p.set('run', state.run[state.tab]);
    if (state.group !== 'all') p.set('group', state.group);
    if (state.feat) p.set('feat', state.feat);
    if (state.sort !== 'order') p.set('sort', state.sort);
    history.replaceState(null, '', '#' + p.toString());
  }

  // ------------------------------------------------------------------ runs
  const runsOf = tab => !DATA ? [] : tab === 'unit' ? DATA.unittest || [] : DATA.autotest || [];
  // "Latest of every scenario": a virtual run made of the last result of each scenario id over all runs
  const LATEST = '__latest__';
  let latestRun = null;
  function buildLatestRun() {
    const runs = DATA.autotest || [];
    if (!runs.length) return null;
    const last = {};
    runs.forEach(r => (r.scenarios || []).forEach(s => {
      last[s.id] = Object.assign({}, s, { _run: r.id, _time: r.time || r.startedAt });
    }));
    const order = {};
    (DATA.definitions || []).forEach((d, i) => order[d.id] = i);
    const scenarios = Object.values(last).sort((a, b) => ((order[a.id.split('#')[0]] ?? 999) - (order[b.id.split('#')[0]] ?? 999)) || a.id.localeCompare(b.id));
    const latest = runs[runs.length - 1];
    return { id: LATEST, virtual: true, time: latest.time, scenarios, log: [], logs: [], logErrors: [],
      modVersion: latest.modVersion, modLibVersion: latest.modLibVersion, player: latest.player,
      startedAt: runs[0].startedAt || runs[0].time, updatedAt: latest.updatedAt };
  }
  function currentRun(tab) {
    const runs = runsOf(tab);
    if (!runs.length) return null;
    if (tab !== 'unit' && (state.run[tab] === LATEST || state.run[tab] == null)) return latestRun || (latestRun = buildLatestRun());
    return runs.find(r => r.id === state.run[tab]) || runs[runs.length - 1];
  }
  /** Run a scenario result comes from (its own run in the "latest of every scenario" mode). */
  const sourceRun = s => s && s._run ? (DATA.autotest || []).find(r => r.id === s._run) : currentRun('auto');
  function runCounts(r) {
    const c = { OK: 0, NG: 0, SKIP: 0 };
    (r.scenarios || []).forEach(s => { c[s.status === 'PASS' ? 'OK' : s.status === 'SKIP' ? 'SKIP' : 'NG']++; });
    return c;
  }
  function runColor(tab, r) {
    if (tab === 'unit') return r.counts.failed ? 'var(--ng)' : 'var(--ok)';
    const c = runCounts(r);
    if (r.status === 'ERROR' || r.status === 'RUNNING') return 'var(--warn)';
    return c.NG ? 'var(--ng)' : 'var(--ok)';
  }

  function renderRunPicker() {
    const pick = $('#runpick');
    const tab = state.tab === 'unit' ? 'unit' : 'auto';
    pick.style.visibility = state.tab === 'unit' || state.tab === 'auto' ? 'visible' : 'hidden';
    const runs = runsOf(tab);
    const cur = currentRun(tab);
    const sel = $('#runSelect');
    const latestOpt = tab === 'unit' ? '' : (() => {
      const lr = latestRun || (latestRun = buildLatestRun());
      const c = lr ? runCounts(lr) : { OK: 0, NG: 0 };
      return `<option value="${LATEST}" ${state.run.auto === LATEST || state.run.auto == null ? 'selected' : ''}>Latest result of every scenario - OK ${c.OK} NG ${c.NG}</option>`;
    })();
    sel.innerHTML = latestOpt + runs.slice().reverse().map((r, i) => {
      const extra = tab === 'unit' ? `${r.counts.passed}/${r.counts.total} passed` : (() => { const c = runCounts(r); return `OK ${c.OK} NG ${c.NG}`; })();
      const pin = r.pin ? ` [PINNED${r.pin.note ? ': ' + r.pin.note : r.pin.auto ? ': full run, all passed' : ''}]` : '';
      return `<option value="${esc(r.id)}" ${cur && r.id === cur.id ? 'selected' : ''}>${esc(fmtTime(r.time) || r.id)}${i === 0 ? ' (latest)' : ''} - ${esc(extra)}${esc(pin)}</option>`;
    }).join('');
    const pb = $('#pinBtn');
    pb.hidden = !cur || !!cur.virtual;
    if (cur && !cur.virtual) {
      pb.textContent = cur.pin ? 'Unpin' : 'Pin';
      pb.classList.toggle('on', !!cur.pin);
      pb.title = cur.pin ? `Unpin run ${cur.id}: it may be deleted again by the cleanup (newest 10 runs kept)`
        : `Pin run ${cur.id}: never deleted by the cleanup (pinned.json in its folder)`;
    }
    $('#history').innerHTML = runs.slice(-40).map(r =>
      `<span data-run="${esc(r.id)}" class="${cur && r.id === cur.id ? 'sel' : ''}${r.pin ? ' pinned' : ''}" style="background:${runColor(tab, r)}" title="${esc(runTitle(r))}"></span>`).join('');
  }

  // ------------------------------------------------------------------ autotest view
  function scenarioMatches(s) {
    const st = label(s.status);
    if (state.filter !== 'all' && st !== state.filter) return false;
    if (!groupMatches(s.id, s.feature)) return false;
    if (!state.query) return true;
    const q = state.query.toLowerCase();
    return [s.id, s.feature, s.title, (defOf(s.id) || {}).description].some(x => String(x || '').toLowerCase().includes(q)) ||
      (s.checks || []).some(c => String(c.message || '').toLowerCase().includes(q));
  }

  function renderAuto() {
    const r = currentRun('auto');
    if (!r) return '<div class="empty">No autotest run yet. Run <code>scripts\\game\\run-autotest.ps1</code>.</div>';
    const c = runCounts(r);
    const total = (r.scenarios || []).length || 1;
    const shots = (r.scenarios || []).reduce((n, s) => n + (s.screenshots || []).length, 0);
    const checks = (r.scenarios || []).reduce((n, s) => n + (s.checks || []).filter(x => x.id).length, 0);
    const defs = (DATA.definitions || []);
    const executed = new Set((r.scenarios || []).map(s => s.id.split('#')[0]));
    const notRun = defs.filter(d => d.kind === 'auto' && !executed.has(d.id));
    const rows = sortScenarios((r.scenarios || []).filter(scenarioMatches), timeOf).map(renderScenarioRow).join('');
    return `
      <div class="card">
        <div class="summary">
          <div class="stat ok"><b>${c.OK}</b><small>OK</small></div>
          <div class="stat ng"><b>${c.NG}</b><small>NG</small></div>
          <div class="stat skip"><b>${c.SKIP}</b><small>Skip</small></div>
          <div class="stat warn"><b>${notRun.length}</b><small>Not run</small></div>
          <div class="stat"><b>${checks}</b><small>Checks</small></div>
          <div class="stat"><b>${shots}</b><small>Screenshots</small></div>
          <div class="bar">
            <div class="track">
              <i style="width:${c.OK / total * 100}%;background:var(--ok)"></i>
              <i style="width:${c.NG / total * 100}%;background:var(--ng)"></i>
              <i style="width:${c.SKIP / total * 100}%;background:var(--skip)"></i>
            </div>
            <small>${r.virtual ? 'Latest result of every scenario over all runs (the run of each result is shown on its row)' : `Runner ${badge(r.status === 'DONE' ? 'OK' : 'NG', r.status)} &nbsp; exit ${esc(r.exitCode)}`}</small>
          </div>
          <dl class="meta">
            <dt>Run</dt><dd>${r.virtual ? 'latest of every scenario' : `<code>${esc(r.id)}</code>`}</dd>
            <dt>${esc(MOD_NAME)} / ModLib</dt><dd>${esc(r.modVersion)} / ${esc(r.modLibVersion)}</dd>
            <dt>Player</dt><dd>${esc(r.player || '-')}</dd>
            <dt>Time</dt><dd>${esc(fmtTime(r.startedAt))} &rarr; ${esc((r.updatedAt || '').slice(11, 16))}</dd>
          </dl>
        </div>
      </div>
      <div class="card">
        <div class="card-head sticky-head">
          <h2>Scenarios <small class="count">${(r.scenarios || []).filter(scenarioMatches).length} / ${(r.scenarios || []).length}</small></h2>
          <div class="toolbar">
            ${['all', 'NG', 'OK', 'SKIP'].map(f => `<button class="chip ${state.filter === f ? 'on' : ''}" data-filter="${f}">${f === 'all' ? 'All' : f}</button>`).join('')}
            <input class="search" id="search" placeholder="Search id, feature, description, check..." value="${esc(state.query)}">
            ${sortSelect()}
            ${listActs()}
          </div>
          ${groupBar((r.scenarios || []).map(s => ({ id: s.id, feature: s.feature })))}
        </div>
        <table class="rows sticky-rows">
          <thead><tr><th></th><th>Id</th><th>Result</th><th>Feature / scenario</th><th class="num">Checks</th><th class="cam">Evidence</th></tr></thead>
          <tbody>${rows || '<tr><td colspan="6" class="noshot">No scenario matches.</td></tr>'}</tbody>
        </table>
      </div>
      ${notRun.length ? `<details class="card box"><summary>Not run (${notRun.length})</summary><table class="rows"><tbody>${notRun.map(d =>
        `<tr><td class="id">${esc(d.id)}</td><td>${badge('NOTRUN', 'NOT RUN')}</td><td><div>${esc(d.title)}</div><div class="feat">${esc(d.feature)}</div>${descLine(d)}</td><td class="feat">${esc(d.preconditions)}</td></tr>`).join('')}</tbody></table></details>` : ''}
      ${(r.logErrors || []).length ? `<details class="card box"><summary>Errors in game logs (${r.logErrors.length})</summary><pre class="log">${esc(r.logErrors.join('\n'))}</pre></details>` : ''}
      ${r.virtual ? '' : renderLogsCard(r)}`;
  }

  function renderScenarioRow(s) {
    const checks = (s.checks || []).filter(c => c.id);
    const ok = checks.filter(c => c.status === 'PASS').length;
    const open = state.open.has(s.id);
    const shots = (s.screenshots || []).length;
    return `
      <tr class="row ${open ? 'open' : ''}" data-sc="${esc(s.id)}">
        <td><span class="caret">&#9656;</span></td>
        <td class="id">${esc(s.id)}</td>
        <td>${badge(s.status)}</td>
        <td><div>${esc(s.title)}</div><div class="feat">${esc(s.feature)} <span class="kind">${esc(s.kind)}</span>${s._run ? ` <button class="kind runlink" data-gorun="${esc(s._run)}" title="Open this run">run ${esc(fmtTime(s._time) || s._run)}</button>` : ''}</div>${open ? '' : descLine(defOf(s.id))}</td>
        <td class="num">${ok}/${checks.length}</td>
        <td class="cam">${shots ? `&#128247; ${shots}` : '-'}</td>
      </tr>
      ${open ? `<tr class="detail"><td colspan="6">${renderScenarioDetail(s)}</td></tr>` : ''}`;
  }

  // ------------------------------------------------------------------ logs
  const TS = /^\[(\d\d:\d\d:\d\d\.\d{3})/;
  const isErr = l => /\u3010Error\u3011|Exception|\berror\b|\[ERROR\]/i.test(l);

  /** [start, end] (HH:mm:ss.fff strings) of a scenario, from the runner log ("<time> [id] start" ... "<time> [id] PASS"). */
  function scenarioWindow(r, id) {
    let from = null, to = null;
    (r.log || []).forEach(l => {
      const m = /^(\d\d:\d\d:\d\d\.\d{3}) \[([^\]]+)\] (start|PASS|FAIL|ERROR|SKIP)/.exec(l);
      if (!m || m[2] !== id) return;
      if (m[3] === 'start') from = m[1]; else to = m[1];
    });
    return from ? [from, to || '99'] : null;
  }

  /** ModLib/mod log lines written while the scenario ran (continuation lines follow their timestamped line). */
  function scenarioLog(r, id) {
    const w = scenarioWindow(r, id);
    if (!w) return [];
    const out = [];
    (r.logs || []).filter(l => l.name.startsWith('mod-')).forEach(l => {
      let inside = false;
      l.lines.forEach(line => {
        const m = TS.exec(line);
        if (m) inside = m[1] >= w[0] && m[1] <= w[1];
        if (inside) out.push(line);
      });
    });
    return out;
  }

  function logHtml(lines, query, errorsOnly) {
    const q = (query || '').toLowerCase();
    const shown = [];
    lines.forEach((l, i) => {
      if (errorsOnly && !isErr(l)) return;
      if (q && !l.toLowerCase().includes(q)) return;
      shown.push(`<div class="ll ${isErr(l) ? 'lerr' : ''}${/\[AUTOTEST\]/.test(l) ? ' lat' : ''}"><i>${i + 1}</i>${esc(l)}</div>`);
    });
    return shown.length ? shown.join('') : '<div class="noshot" style="padding:8px">No line.</div>';
  }

  function renderLogsCard(r) {
    const sources = [{ name: 'runner', lines: r.log || [] }].concat(r.logs || []);
    if (!state.logSrc || !sources.some(x => x.name === state.logSrc)) state.logSrc = (sources.find(x => x.name.startsWith('mod-')) || sources[0]).name;
    const src = sources.find(x => x.name === state.logSrc);
    const errs = sources.reduce((n, x) => n + x.lines.filter(isErr).length, 0);
    return `<details class="card box" id="logsCard" ${state.logsOpen ? 'open' : ''}>
      <summary>Logs <span class="feat">(${sources.length} files${errs ? `, <span style="color:var(--ng)">${errs} error lines</span>` : ''})</span></summary>
      <div class="logbar">
        ${sources.map(x => `<button class="chip ${x.name === state.logSrc ? 'on' : ''}" data-logsrc="${esc(x.name)}" title="${x.lines.length} lines">${esc(x.name.replace(/^mod-/, 'mod: ').replace(/-\d{8}$/, ''))}
          ${x.lines.some(isErr) ? '<b style="color:var(--ng)">&#9679;</b>' : ''}</button>`).join('')}
        <label class="chk"><input type="checkbox" id="logErrOnly" ${state.logErrOnly ? 'checked' : ''}> errors only</label>
        <input class="search" id="logSearch" placeholder="Filter lines..." value="${esc(state.logQuery || '')}">
      </div>
      <div class="logview" id="logView">${state.logsOpen ? logHtml(src.lines, state.logQuery, state.logErrOnly) : ''}</div>
    </details>`;
  }

  // ------------------------------------------------------------------ evidence files (balance-report.md...)
  const inline = s => esc(s).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>').replace(/`([^`]+)`/g, '<code>$1</code>');
  const cellsOf = line => line.trim().replace(/^\|/, '').replace(/\|$/, '').split(/(?<!\\)\|/).map(x => x.trim().replace(/\\\|/g, '|'));
  function mdHtml(text) {
    const out = [];
    const lines = String(text || '').replace(/\r/g, '').split('\n');
    for (let i = 0; i < lines.length; i++) {
      const l = lines[i];
      if (/^\s*\|/.test(l)) {
        const rows = [];
        while (i < lines.length && /^\s*\|/.test(lines[i])) rows.push(lines[i++]);
        i--;
        const body = rows.filter(r => !/^\s*\|[\s:|-]+\|\s*$/.test(r));
        const head = cellsOf(body.shift() || '');
        out.push(`<div class="evtable"><table><thead><tr>${head.map(c => `<th>${inline(c)}</th>`).join('')}</tr></thead><tbody>${
          body.map(r => `<tr>${cellsOf(r).map(c => `<td>${inline(c)}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`);
      } else if (/^#{1,6}\s/.test(l)) {
        const n = Math.min(6, l.match(/^#+/)[0].length + 2);
        out.push(`<h${n}>${inline(l.replace(/^#+\s*/, ''))}</h${n}>`);
      } else if (l.trim()) out.push(`<p>${inline(l)}</p>`);
    }
    return out.join('');
  }
  function parseCsv(text) {
    return String(text || '').replace(/\r/g, '').split('\n').filter(x => x.trim())
      .map(r => r.match(/("([^"]|"")*"|[^,]*)(,|$)/g).filter(x => x !== '').map(x => x.replace(/,$/, '').replace(/^"|"$/g, '').replace(/""/g, '"')));
  }
  function csvHtml(text) {
    const rows = parseCsv(text);
    if (!rows.length) return '';
    const head = rows.shift();
    return `<div class="evtable"><table><thead><tr>${head.map(c => `<th>${esc(c)}</th>`).join('')}</tr></thead><tbody>${
      rows.map(r => `<tr>${r.map(c => `<td>${esc(c)}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
  }

  // ------------------------------------------------------------------ balance view (TB-25: balance-units.csv + balance-matrix.csv)
  // hits to bring a target down, on a diverging scale: red = down too fast, grey = a fair fight, blue = too tough
  const BAL_BANDS = [
    { max: 1, cls: 'b-r3', label: '1 hit' }, { max: 2, cls: 'b-r2', label: '2' }, { max: 4, cls: 'b-r1', label: '3-4' },
    { max: 9, cls: 'b-r0', label: '5-9' }, { max: 30, cls: 'b-n', label: '10-30' }, { max: 100, cls: 'b-b0', label: '31-100' },
    { max: 1000, cls: 'b-b1', label: '101-1k' }, { max: Infinity, cls: 'b-b2', label: '> 1k' }];
  const balBand = h => h == null ? 'b-none' : h === Infinity ? 'b-b3' : (BAL_BANDS.find(b => h <= b.max) || BAL_BANDS[BAL_BANDS.length - 1]).cls;
  const num = v => { const n = parseFloat(v); return isNaN(n) ? null : n; };
  const short = v => v == null ? '-' : Math.abs(v) >= 1e9 ? (v / 1e9).toFixed(2).replace(/\.?0+$/, '') + 'B' : Math.abs(v) >= 1e6 ? (v / 1e6).toFixed(2).replace(/\.?0+$/, '') + 'M'
    : Math.abs(v) >= 1e4 ? (v / 1e3).toFixed(1).replace(/\.0$/, '') + 'k' : Math.round(v).toLocaleString('en-US');
  const balState = {};
  const BAL_UNITS = /^balance-units(-.+)?\.csv$/, BAL_MATRIX = /^balance-matrix(-.+)?\.csv$/;
  /** The balance data of files ({name, text}): units and matrix rows, the kinds, realms, variants; hits(realm, a, d). */
  function balDataOf(files) {
    const rows = re => files.filter(f => re.test(f.name)).flatMap(f => {
      const r = parseCsv(f.text), h = r.shift() || [];
      return r.map(x => Object.assign({ variant: 'base' }, Object.fromEntries(h.map((k, i) => [k, x[i]])), f._run ? { _run: f._run } : {}));
    });
    const U = rows(BAL_UNITS), M = rows(BAL_MATRIX);
    if (!U.length || !M.length) return null;
    const kinds = ORDER_KINDS.filter(k => U.some(u => u.kind === k)).concat([...new Set(U.map(u => u.kind))].filter(k => !ORDER_KINDS.includes(k)));
    const realms = [...new Set(U.map(u => +u.realm))].sort((a, b) => a - b);
    const hits = (realm, a, d) => {
      const c = M.find(x => +x.realm === realm && x.attacker === a && x.target === d);
      if (!c) return null;
      const dmg = num(c.damage);
      return { dmg, raw: num(c.rawHit), hits: dmg != null && dmg <= 0 ? Infinity : num(c.hitsToKill) };
    };
    const diffOf = u => { const m = /^d(\d)-sm/.exec(u.variant || '') || /difficulty[^;]*\((\d)\)/.exec(u.settings || ''); return m ? +m[1] : 2; };
    const diff = U.length ? diffOf(U[0]) : 2;
    const T = balTargetsFor(diff);
    // a measure of the reference monster (TV_Balance RefOnly: the only monster fought): it alone is judged, every
    // other unit (its hits from the reference's through the damage pipeline) a reference
    const hasRef = U.some(u => u.kind === 'RefMonster');
    if (hasRef) Object.keys(T).forEach(k => { if (k !== 'RefMonster') T[k] = Object.assign({}, T[k], { cal: false, calOut: false }); });
    // by: one attacker or several (the tortoise: the wave and the area monsters, as scripts/game/calibrate-balance.py),
    // several: the geometric mean of their hits (never only when none of them hurts it)
    const inHits = (realm, k) => {
      const by = [].concat((T[k] || {}).by || 'Cultivator');
      if (by.length === 1) return hits(realm, by[0], k);
      const hs = by.map(a => hits(realm, a, k)).filter(Boolean);
      if (!hs.length) return null;
      const fin = hs.filter(h => h.hits !== Infinity && h.hits > 0);
      if (!fin.length) return { dmg: 0, raw: null, hits: Infinity };
      const g = f => Math.exp(fin.reduce((s, h) => s + Math.log(Math.max(1e-9, f(h))), 0) / fin.length);
      return { dmg: g(h => h.dmg || 1e-9), raw: null, hits: g(h => h.hits) };
    };
    // the target of a monster by its kind of HpCalibration in the game (calKind: the wave monster of a realm is an elite
    // from the realm 3 or 4), else by its row
    const CAL_ROW = { Common: 'Monster', Elite: 'Elite', BOSS: 'Boss', Tortoise: 'Tortoise', Guardian: 'SectGuardian' };
    const judgedAs = (k, r) => { if (k === 'RefMonster') return k; const u = U.find(x => +x.realm === r && x.kind === k); return (u && CAL_ROW[u.calKind]) || k; };
    return { U, M, kinds, realms, hits, diff, T, inHits, judgedAs, hasRef, range: (k, dir, r) => {
      // a monster judged as another kind at a realm (the wave monster: an elite from the realm 3) whose new kind has
      // no target that way (the hits on the NPC: the commons only): not judged there (no band of a reference)
      const j = judgedAs(k, r);
      const has = x => !!(T[x] || {})[dir === 'in' ? 'grows' : 'growsOut'];
      if (j !== k && has(k) && !has(j)) return null;
      return balRange(T, j, dir, r);
    } };
  }
  const ORDER_KINDS = ['Player', 'CultivatorBase', 'Cultivator', 'Copy', 'Minion', 'DocSummon', 'Pet', 'RefMonster', 'Monster', 'Elite', 'Boss', 'Tortoise', 'SectGuardian',
    'AreaMonster', 'AreaElite', 'AreaBoss', 'FixedMonster', 'FixedElite', 'FixedBoss'];
  /** Names of the kinds (TV-xx): the monsters of the realm's area of the base game, the same monsters at every realm. */
  const KIND_NAMES = { RefMonster: 'Reference monster (Bambuki, the mean stats of the commons)', CultivatorBase: 'NPC before the variant', Monster: 'Wave monster (a common of the area)', Elite: 'Elite (first of the configs)', Boss: 'Boss (Taoist list)', AreaMonster: 'Area monster (game)',
    AreaElite: 'Area elite (game)', AreaBoss: 'Area boss (game)', FixedMonster: 'Fixed monster (same at every realm)', FixedElite: 'Fixed elite (same at every realm)', FixedBoss: 'Fixed boss (same at every realm)' };
  const kindName = k => KIND_NAMES[k] || ((m => m ? `Area monster ${m[1]} (game)` : k)(/^AreaMonster(\d)$/.exec(k)));
  const _balData = {};
  const balData = run => run.id in _balData ? _balData[run.id] : (_balData[run.id] = balDataOf((run.evidence || []).filter(f => BAL_UNITS.test(f.name) || BAL_MATRIX.test(f.name))));
  /** The latest measure of every realm and variant over all runs (a later run of a realm replaces the older one). */
  function balLatest(only) {
    const byKey = {};
    (DATA.autotest || []).slice().sort((a, b) => String(a.id).localeCompare(String(b.id))).forEach(r => {
      const d = balData(r);
      if (!d) return;
      d.U.forEach(u => { if (!only || (u.variant || 'base') === only) byKey[`${u.variant || 'base'}|${u.realm}`] = r; });
    });
    const files = [];
    Object.entries(byKey).forEach(([key, r]) => {
      const [variant, realm] = key.split('|');
      const keep = x => (x.variant || 'base') === variant && x.realm === realm;
      const d = balData(r);
      const q = v => /[",]/.test(String(v == null ? '' : v)) ? '"' + String(v).replace(/"/g, "'") + '"' : (v == null ? '' : v);
      files.push({ name: 'balance-units.csv', _run: r.id, text: 'realm,kind,atk,def,hp,basis,rawHit,hitsMeasured,variant,name,settings,calKind,grade,hpBase,hpGrowth,atkMult\n' + d.U.filter(keep).map(u => [u.realm, u.kind, u.atk, u.def, u.hp, u.basis, u.rawHit, u.hitsMeasured, u.variant, q(u.name), q(u.settings), u.calKind || '', u.grade || '', u.hpBase || '', u.hpGrowth || '', u.atkMult || ''].join(',')).join('\n') });
      files.push({ name: 'balance-matrix.csv', _run: r.id, text: 'realm,attacker,target,rawHit,damage,hitsToKill,variant\n' + d.M.filter(keep).map(m => [m.realm, m.attacker, m.target, m.rawHit, m.damage, m.hitsToKill, m.variant].join(',')).join('\n') });
    });
    return { files, runs: byKey };
  }
  /** balLatest of a variant, read once (the overview reads 55 of them: built and parsed again on every click, slow). */
  const _balLatestD = {};
  const balLatestData = v => v in _balLatestD ? _balLatestD[v] : (_balLatestD[v] = (L => ({ L, D: balDataOf(L.files) }))(balLatest(v)));
  // ------------------------------------------------------------------ targets: what a good balance is
  /** The hits a fight should take against the NPC cultivator of the same realm, by kind of unit (TV-xx):
   *  in = the NPC brings it down in [lo, hi] hits; out = it brings the NPC down in [lo, hi] hits (null: not judged). */
  const BAL_TARGETS_BASE = {
    Copy: { in: [10, 30], out: [10, 30], why: 'a copy of its owner: an even fight' },
    Minion: { in: [3, 8], out: [30, 60], why: 'a weak helper: falls fast, hits lightly' },
    DocSummon: { in: [8, 20], out: [30, 60], why: 'a summon of Dao of Creation: sturdier than a minion, hits lightly' },
    Pet: { in: [3, 10], out: [30, 60], why: "the player's pet: a helper" },
    Monster: { in: [3, 6], out: [15, 30], why: 'a monster of a town raid: many of them, each weak' },
    AreaMonster: { in: [3, 6], out: [15, 30], why: 'a common monster of the map' },
    FixedMonster: { in: [3, 6], out: [15, 30], why: 'the same common monster at every realm' },
    Elite: { in: [15, 30], out: [8, 15], why: 'an elite: a real fight' },
    AreaElite: { in: [15, 30], out: [8, 15], why: 'an elite of the map' },
    FixedElite: { in: [15, 30], out: [8, 15], why: 'the same elite at every realm' },
    Boss: { in: [60, 150], out: [3, 6], why: 'a boss: long, dangerous' },
    AreaBoss: { in: [60, 150], out: [3, 6], why: 'a boss of the map' },
    FixedBoss: { in: [60, 150], out: [3, 6], why: 'the same boss at every realm' },
    Tortoise: { in: [100, 300], out: null, why: 'a venerable tortoise: does not move, a wall of HP' },
    FixedMonster: { in: null, out: null, why: 'the monster of realm 1 at every realm: not judged (how one monster grows)' },
    FixedElite: { in: null, out: null, why: 'the same elite at every realm: not judged' },
    FixedBoss: { in: null, out: null, why: 'the same boss at every realm: not judged' },
    SectGuardian: { in: [15, 40], out: [5, 15], why: 'the guardian of a sect: an elite of the sect' },
  };
  /** The hits the standard cultivator (the bare NPCs of the realm at p40) should need by game difficulty
   *  (monst_stronger_configs.json BalanceTargets, S&M Level 2): a common monster 5 / 10 / 20 / 32 / 45 at the realm 1,
   *  an elite x4, a boss x15, a sect guardian x30; the tortoise by the hits of the monsters on it (500 / 300 / 200 /
   *  120 / 60); the other way (BalanceTargetsOut) a common monster brings it down in 30 / 25 / 20 / 10 / 5 hits;
   *  +- BAL_TOLERANCE (for now 40 %; scripts/game/calibrate-balance.py TOLERANCE). */
  const BAL_TOLERANCE = 0.4;
  /** The common monsters: the wave monster and the 8 commons of the realm's area (TV_Balance AREA_COMMONS). */
  const BAL_COMMONS = ['RefMonster', 'Monster', 'AreaMonster', 'AreaMonster2', 'AreaMonster3', 'AreaMonster4', 'AreaMonster5', 'AreaMonster6', 'AreaMonster7', 'AreaMonster8'];
  const BAL_BAND = v => [Math.round(v * (1 - BAL_TOLERANCE)), Math.round(v * (1 + BAL_TOLERANCE))];
  const BAL_COMMON = [5, 10, 20, 32, 45].map(BAL_BAND), BAL_TORTOISE = [500, 300, 200, 120, 60], BAL_OUT_T = [30, 25, 20, 10, 5], BAL_OUT = BAL_OUT_T.map(BAL_BAND);
  // the hits of an elite / a boss on the NPC: half / a fifth of those of a common monster (BalanceTargetsOut)
  const BAL_OUT_ELITE = BAL_OUT_T.map(v => BAL_BAND(v / 2)), BAL_OUT_BOSS = BAL_OUT_T.map(v => BAL_BAND(v / 5));
  function balTargetsFor(diff) {
    const d = Math.max(1, Math.min(5, diff || 2)) - 1, c = BAL_COMMON[d], x = (r, f) => [r[0] * f, r[1] * f];
    const t = Object.assign({}, BAL_TARGETS_BASE);
    const lvl = `difficulty ${d + 1}`;
    BAL_COMMONS.forEach(k => t[k] =Object.assign({}, t[k], { in: c, out: BAL_OUT[d], calOut: true, why: `a common monster: ${c[0]}-${c[1]} hits at ${lvl} at the realm 1; it brings the NPC down in ${BAL_OUT[d][0]}-${BAL_OUT[d][1]}` }));
    ['Elite', 'AreaElite'].forEach(k => t[k] = Object.assign({}, t[k], { in: x(c, 4), out: BAL_OUT_ELITE[d], calOut: true, why: `an elite: 4x a common monster at ${lvl}; it brings the NPC down in half the hits of one` }));
    ['Boss', 'AreaBoss'].forEach(k => t[k] = Object.assign({}, t[k], { in: x(c, 15), out: BAL_OUT_BOSS[d], calOut: true, why: `a boss: 15x a common monster at ${lvl}; it brings the NPC down in a fifth of the hits of one` }));
    t.SectGuardian = Object.assign({}, t.SectGuardian, { in: x(c, 30), why: `the guardian of a sect: 30x a common monster at ${lvl} (twice a boss: a sect war)` });
    const tt = BAL_TORTOISE[d];
    t.Tortoise = { in: BAL_BAND(tt), out: null, by: ['Monster', 'AreaMonster'], why: `a venerable tortoise: the hits of a monster on it, ~${tt} at ${lvl}` };
    // the standard: the hits to bring the monsters down (their HP is calibrated on it, HpCalibration); every other
    // target (the summons, the hits of the monsters on the NPC) is a reference, shown but not in the score
    // grows / growsOut: the band goes up realm by realm (a monster with a formula), judged or a reference alike
    Object.keys(t).forEach(k => { t[k] = Object.assign({}, t[k], { cal: BAL_CALIBRATED.includes(k), grows: BAL_CALIBRATED.includes(k), growsOut: !!t[k].calOut }); });
    return t;
  }
  /** The targets are those of the realm 1; each realm after it takes 20 % to 40 % more hits than the one before it
   *  (scripts/game/calibrate-balance.py GROW_MIN, GROW_MAX). */
  const BAL_GROW_MIN = 1.2, BAL_GROW_MAX = 1.4;
  /** The other way (a monster brings the NPC down): 10 % to 20 % more a realm (GROW_OUT_MIN, GROW_OUT_MAX). */
  const BAL_GROW_OUT_MIN = 1.1, BAL_GROW_OUT_MAX = 1.2;
  /** The target of a kind in a direction at a realm: the monsters calibrated (not the tortoise) go up realm by realm. */
  function balRange(T, k, dir, r) {
    const range = (T[k] || {})[dir];
    if (!range || !(dir === 'in' ? (T[k] || {}).grows : (T[k] || {}).growsOut) || k === 'Tortoise' || !(r > 1)) return range;
    const [lo, hi] = dir === 'in' ? [BAL_GROW_MIN, BAL_GROW_MAX] : [BAL_GROW_OUT_MIN, BAL_GROW_OUT_MAX];
    const round = v => v < 10 ? Math.round(v * 10) / 10 : Math.round(v);
    return [round(range[0] * Math.pow(lo, r - 1)), round(range[1] * Math.pow(hi, r - 1))];
  }
  const BAL_CALIBRATED = BAL_COMMONS.concat(['Elite','AreaElite', 'Boss', 'AreaBoss', 'Tortoise', 'SectGuardian']);
  /** Is this target part of the standard (calibrated: the NPC brings a monster down)? */
  const balIsStd = (T, k, dir) => dir === 'in' ? !!(T[k] || {}).cal : !!(T[k] || {}).calOut;
  /** The geometric mean of the hits of the monsters judged as one of the kinds (D.judgedAs: by their type in the game)
   *  over the realms (never: left out, counted apart). */
  const BAL_MONSTER_ROWS = BAL_COMMONS.concat(['Elite', 'AreaElite', 'Boss', 'AreaBoss', 'Tortoise']);
  function balMeanHits(D, kinds) {
    const hs = [];
    const at = [];
    // never (no damage at all): a bug, listed; a monster down in one hit is judged by its band like any other (an
    // easy difficulty / S&M Level can have it)
    D.realms.forEach(r => BAL_MONSTER_ROWS.filter(k => kinds.includes(D.judgedAs ? D.judgedAs(k, r) : k)).forEach(k => {
      const h = (D.inHits(r, k) || {}).hits;
      if (h === Infinity) at.push(`R${r} ${k} never`);
      else if (h > 0) hs.push(h);
    }));
    return { mean: hs.length ? Math.exp(hs.reduce((s, h) => s + Math.log(h), 0) / hs.length) : null, never: at.length, at };
  }
  /** The yellow zone: past either end of a band by 20 % at the realm 1, wider realm by realm up to 50 % at the realm
   *  10 (the higher realms: more features add stats). */
  const BAL_NEAR_R1 = 0.2, BAL_NEAR_R10 = 0.5;
  const balNear = r => BAL_NEAR_R1 + (BAL_NEAR_R10 - BAL_NEAR_R1) * (Math.max(1, Math.min(10, r || 1)) - 1) / 9;
  /** ok / near (past the band by balNear(realm) at most) / far / never / none, and the direction: 'many' (more hits than the target) or 'few'. */
  function balVerdict(h, range, realm) {
    const near = balNear(realm);
    if (!range || h == null) return { level: 'none' };
    if (h === Infinity) return { level: 'far', dir: 'many', text: 'never' };
    if (h < range[0]) return { level: h >= range[0] * (1 - near) ? 'near' : 'far', dir: 'few' };
    if (h > range[1]) return { level: h <= range[1] * (1 + near) ? 'near' : 'far', dir: 'many' };
    return { level: 'ok' };
  }
  const VERDICT_MARK = { ok: '✓', near: '~', far: '✗', none: '' };
  function balTargetCell(h, range, title, realm) {
    const v = h == null ? null : h.hits, vd = balVerdict(v, range, realm);
    const arrow = vd.dir === 'many' ? '▲' : vd.dir === 'few' ? '▼' : '';
    const tip = title + (range ? ` · target ${range[0]}-${range[1]} hits: ${vd.level === 'ok' ? 'good' : vd.dir === 'many' ? 'too many hits' : 'too few hits'}` : '');
    return `<td class="bcell bv-${vd.level}" title="${esc(tip)}">${v == null ? '' : (v === Infinity ? '&infin;' : short(v)) + (arrow ? ` <span class="barrow">${arrow}</span>` : '')}</td>`;
  }
  function balVerdictLegend() {
    return `<div class="blegend"><span class="bkey bv-ok">✓ in the target</span><span class="bkey bv-near">~ up to 20 % (realm 1) to 50 % (realm 10) past the target</span><span class="bkey bv-far">✗ far off</span>
      <span class="bnote">▲ more hits than the target (too tough / too weak a hitter) · ▼ fewer (falls / kills too fast)</span></div>`;
  }

  function balCell(h, title) {
    const v = h == null ? null : h.hits;
    return `<td class="bcell ${balBand(v)}" title="${esc(title)}">${v == null ? '' : v === Infinity ? '&infin;' : short(v)}</td>`;
  }
  function balLegend() {
    return `<div class="blegend"><span>hits to bring down:</span>${BAL_BANDS.map(b => `<span class="bkey ${b.cls}">${b.label}</span>`).join('')}<span class="bkey b-b3">never</span>
      <span class="bnote">red: down too fast · grey: a fair fight · blue: too tough</span></div>`;
  }
  /** only: 'all' the overview alone (no buttons), 'realm' the realms alone; none: both (the evidence of a run). */
  function renderBalance(key, D, only) {
    if (!D) return '';
    let st = balState[key] || (D.realms.length === 1 ? String(D.realms[0]) : 'all');
    if (only === 'all') st = 'all';
    if (only === 'realm' && st === 'all') st = String(D.realms[0]);
    const tabs = only === 'all' ? '' : `<div class="btabs">${D.realms.length > 1 && only !== 'realm' ? `<button data-bal="${esc(key)}" data-bal-v="all" class="${st === 'all' ? 'on' : ''}">Overview</button>` : ''}${
      D.realms.map(r => `<button data-bal="${esc(key)}" data-bal-v="${r}" class="${st == r ? 'on' : ''}">Realm ${r}</button>`).join('')}</div>`;
    let body;
    const ref = 'Cultivator';
    if (st === 'all') {
      const others = D.kinds.filter(k => k !== ref);
      const grid = (title, sub, fn) => `<div class="bblock"><h4>${esc(title)}</h4><div class="bsub">${esc(sub)}</div>
        <div class="evtable"><table class="bheat"><thead><tr><th>Unit</th>${D.realms.map(r => `<th>R${r}</th>`).join('')}</tr></thead><tbody>${
        others.map(k => `<tr><th>${esc(k)}</th>${D.realms.map(r => fn(k, r)).join('')}</tr>`).join('')}</tbody></table></div></div>`;
      body = '<div class="bpair">' + grid('How fast the NPC cultivator of the realm brings each one down', 'hits of the NPC to bring it down (its average hit through the damage pipeline)',
          (k, r) => { const h = D.inHits(r, k); return balTargetCell(h, D.range(k, 'in', r), h ? `R${r}: NPC -> ${k}: ${short(h.dmg)} a hit, ${h.hits === Infinity ? 'never' : short(h.hits) + ' hits'}` : 'not measured', r); })
        + grid('How fast each one brings the NPC cultivator down', 'its hits to bring the NPC of the realm down (the player only takes hits in the test)',
          (k, r) => { const h = D.hits(r, k, ref); return balTargetCell(h, D.range(k, 'out', r), h ? `R${r}: ${k} -> NPC: ${short(h.dmg)} a hit, ${h.hits === Infinity ? 'never' : short(h.hits) + ' hits'}` : 'does not attack / not measured', r); }) + '</div>';
    } else {
      const r = +st, us = D.U.filter(u => +u.realm === r), npc = us.find(u => u.kind === ref);
      const x = (v, b) => { const a = num(v), c = num(b); return a == null || c == null || c === 0 ? '' : `<span class="bx">${(a / c) >= 10 ? Math.round(a / c) : (a / c).toFixed(a / c >= 1 ? 1 : 2)}×</span>`; };
      const stats = `<div class="bblock"><h4>Realm ${r}: the units</h4><div class="bsub">value, then × the NPC cultivator of the realm</div><div class="evtable"><table class="bstats"><thead><tr><th>Unit</th><th>Attack</th><th>Defense</th><th>Max HP</th><th>Highest basis</th><th>Raw hit</th></tr></thead><tbody>${
        us.map(u => `<tr><th title="${esc(u.name || '')}">${esc(kindName(u.kind))}${u.name ? `<div class="bsub">${esc(u.name)}</div>` : ''}</th><td>${short(num(u.atk))} ${x(u.atk, npc && npc.atk)}</td><td>${short(num(u.def))} ${x(u.def, npc && npc.def)}</td><td>${short(num(u.hp))} ${x(u.hp, npc && npc.hp)}</td><td>${esc(u.basis)}</td><td>${short(num(u.rawHit))} ${x(u.rawHit, npc && npc.rawHit)}</td></tr>`).join('')}</tbody></table></div></div>`;
      const atk = us.filter(u => D.M.some(m => +m.realm === r && m.attacker === u.kind));
      const matrix = `<div class="bblock"><h4>Realm ${r}: who brings whom down</h4><div class="bsub">rows attack, columns are hit; a cell: hits to bring the target down (hover: damage a hit)</div><div class="evtable"><table class="bheat"><thead><tr><th>Attacker → target</th>${
        us.map(u => `<th>${esc(u.kind)}</th>`).join('')}</tr></thead><tbody>${
        atk.map(a => `<tr><th>${esc(a.kind)}</th>${us.map(d => a.kind === d.kind ? '<td class="bcell b-self"></td>' : (h => balCell(h, h ? `${a.kind} -> ${d.kind}: ${short(h.dmg)} a hit (raw ${short(h.raw)}), ${h.hits === Infinity ? 'never' : short(h.hits) + ' hits'}` : 'not measured'))(D.hits(r, a.kind, d.kind))).join('')}</tr>`).join('')}</tbody></table></div></div>`;
      body = stats + matrix;
    }
    return `<div class="balance" data-bal-run="${esc(key)}" data-bal-only="${esc(only || '')}">${tabs}${st === 'all' ? balVerdictLegend() : balLegend()}${body}</div>`;
  }
  document.addEventListener('click', e => {
    const b = e.target.closest('[data-bal]');
    if (!b) return;
    const key = b.dataset.bal;
    balState[key] = b.dataset.balV;
    const box = document.querySelector(`.balance[data-bal-run="${CSS.escape(key)}"]`);
    if (!box) return;
    const run = (DATA.autotest || []).find(r => r.id === key);
    box.outerHTML = renderBalance(key, key === 'latest' ? balLatestData(balState.variant || 'base').D : run && balData(run), box.dataset.balOnly || undefined);
  });
  function renderEvidence(s, run) {
    const said = (s.checks || []).map(c => c.message || '').join('\n');
    const files = ((run && run.evidence) || []).filter(f => said.includes(f.name));
    const bal = files.some(f => BAL_UNITS.test(f.name)) ? renderBalance(run.id, balData(run)) : '';
    return bal + files.map(f => `<details class="sclog evidence"${/\.md$/i.test(f.name) && !bal ? ' open' : ''}><summary>${esc(f.name)}</summary>
      <div class="evbody">${/\.md$/i.test(f.name) ? mdHtml(f.text) : csvHtml(f.text)}</div></details>`).join('');
  }

  // ------------------------------------------------------------------ Balance tab (the TV-xx reports, latest of every realm)
  const TARGET_LOGMAX = 4; // the verdict charts: up to 10k hits
  /** Stats × the NPC of the realm: one panel a stat, a bar a unit, diverging from 1× on a log scale (left weaker, right stronger). */
  const STATS = [['atk', 'Attack'], ['def', 'Defense'], ['hp', 'Max HP'], ['rawHit', 'Raw hit']];
  const RATIO_MAX = 3; // 10^±3: the ends of the axis (beyond: cut, the value in the label)
  function balStatsChart(D, realm) {
    const us = D.U.filter(u => +u.realm === realm), npc = us.find(u => u.kind === 'Cultivator');
    const rows = ORDER_KINDS.filter(k => k !== 'Cultivator' && us.some(u => u.kind === k));
    if (!npc || !rows.length) return '<p class="bsub">No NPC cultivator measured for this realm.</p>';
    const W = 340, rowH = 22, T = 22, B = 22, L = 92, R = 12, pw = W - L - R, H = T + rows.length * rowH + B;
    const x = v => L + ((Math.max(-RATIO_MAX, Math.min(RATIO_MAX, v)) + RATIO_MAX) / (2 * RATIO_MAX)) * pw;
    const ticks = [-3, -2, -1, 0, 1, 2, 3].map(e => `<line class="bgrid${e === 0 ? ' bzero' : ''}" x1="${x(e)}" x2="${x(e)}" y1="${T - 4}" y2="${H - B}"/><text class="baxis" x="${x(e)}" y="${H - 8}" text-anchor="middle">${e === 0 ? '1×' : e < 0 ? '1/' + Math.pow(10, -e) : Math.pow(10, e) + '×'}</text>`).join('');
    const panel = ([key, label]) => {
      const bars = rows.map((k, i) => {
        const u = us.find(z => z.kind === k), a = num(u[key]), b = num(npc[key]);
        const y = T + i * rowH;
        const name = `<text class="blabel" x="${L - 6}" y="${y + rowH / 2 + 4}" text-anchor="end">${esc(k)}</text>`;
        if (a == null || b == null || b <= 0) return name + `<text class="baxis" x="${x(0) + 4}" y="${y + rowH / 2 + 4}">-</text>`;
        if (a <= 0) return name + `<text class="baxis" x="${x(0) - 4}" y="${y + rowH / 2 + 4}" text-anchor="end">0</text>`;
        const lr = Math.log10(a / b), x0 = x(0), x1 = x(lr), w = Math.max(2, Math.abs(x1 - x0));
        const ratio = a / b, txt = ratio >= 10 ? Math.round(ratio) + '×' : ratio >= 1 ? ratio.toFixed(1) + '×' : ratio >= 0.1 ? ratio.toFixed(2) + '×' : ratio.toExponential(0) + '×';
        const right = lr >= 0;
        return name + `<rect class="${right ? 'bbar-up' : 'bbar-dn'}" x="${right ? x0 : x0 - w}" y="${y + 4}" width="${w}" height="${rowH - 8}" rx="3"><title>${esc(`${k}: ${label} ${short(a)} = ${txt} the NPC (${short(b)})`)}</title></rect>`
          + `<text class="bval" x="${right ? Math.min(W - R, x0 + w + 4) : Math.max(L, x0 - w - 4)}" y="${y + rowH / 2 + 4}" text-anchor="${right ? 'start' : 'end'}">${txt}</text>`;
      }).join('');
      return `<div class="bchart"><div class="bchart-t">${esc(label)}</div><svg viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" role="img" aria-label="${esc(label)} × the NPC, realm ${realm}">${ticks}${bars}</svg></div>`;
    };
    return `<div class="bcharts bstatcharts">${STATS.map(panel).join('')}</div>`;
  }
  const BAL_TABS = [['grid', 'Overview: difficulty × S&M Level'], ['hits', 'Summary: hits to bring down'], ['trend', 'Trend: hits by realm'], ['stats', 'Stats × NPC'], ['heat', 'Heat maps'], ['realm', 'By realm']];
  /** The variants measured (base: the save as it is; gear, taoist...: TV-11.., TV-21..). */
  let _balVariants = null;
  function balVariants() { return _balVariants || (_balVariants = balVariantsOf()); }
  function balVariantsOf() {
    const v = new Set();
    (DATA.autotest || []).forEach(r => { const d = balData(r); if (d) d.U.forEach(u => v.add(u.variant || 'base')); });
    const all = ['base'].concat([...v].filter(x => x !== 'base').sort()).filter(x => v.has(x) || x === 'base');
    // the grid measured (TW-xx: the standard settings): "base" (the test save as it is, not the standard) is left out
    return all.some(x => /^d\d-sm\d+$/.test(x)) ? all.filter(x => x !== 'base') : all;
  }
  /** The hits a measured point would have at the formulas of the mod now (DATA.balanceFormula: HpFormula, AtkFormula,
   *  GuardianHp), from the multiplier the monster had in the measure: HP, the hits go with it (hp / (hpBase x hpGrowth),
   *  the guardian its hp); attack, by the damage formula of the game, max(A - D, 0.3 A) with D the defense of the NPC
   *  (scripts/game/calibrate-balance.py atk_scale, --optimize). null: no formula for it (its attack is the game's). */
  function balPredict(D, kind, dir, r, h) {
    const F = DATA && DATA.balanceFormula;
    if (!F || h == null || h === Infinity || !(h > 0)) return null;
    const u = D.U.find(x => +x.realm === r && x.kind === kind);
    const ck = u && (u.calKind || (kind === 'SectGuardian' ? 'Guardian' : ''));
    if (!ck) return null;
    const g = Math.max(1, Math.min(10, num(u.grade) || r));
    const val = f => { if (!f || !(f.A > 0)) return null; const dd = (f.D || [])[Math.min(D.diff, (f.D || []).length) - 1]; return f.A * Math.pow(f.Q || 1, g - 1) * (dd > 0 ? dd : 1); };
    if (dir === 'in') {
      const hp = num(u.hp), base = num(u.hpBase), gr = num(u.hpGrowth);
      const v = val(ck === 'Guardian' ? F.GuardianHp : (F.HpFormula || {})[ck]);
      const old = ck === 'Guardian' ? hp : (hp && base && gr ? hp / (base * gr) : null);
      return v && old ? h * v / old : null;
    }
    const v = val((F.AtkFormula || {})[ck]), am = num(u.atkMult), a = num(u.atk);
    if (!v || !am || !a) return null;
    const npc = D.U.find(x => +x.realm === r && x.kind === 'Cultivator'), dn = Math.max(0, num(npc && npc.def) || 0);
    const dmg = x => Math.max(x - dn, 0.3 * x);
    return h * dmg(a) / dmg(a * v / am);
  }
  /** One direction of a kind across the realms: the target band in green, each point marked by its verdict. */
  function balTargetChart(kind, dir, D) {
    const range = (D.T[kind] || {})[dir];
    const W = 420, H = 200, L = 38, R = 10, T = 30, B = 24, pw = W - L - R, ph = H - T - B;
    const xs = D.realms, x = r => L + (xs.length < 2 ? pw / 2 : (xs.indexOf(r) / (xs.length - 1)) * pw);
    // up to 10k hits (even difficulty 5 + S&M Level 10 is about 1k): more, drawn at the top
    const y = h => h === Infinity ? T - 18 : T + ph - (Math.min(TARGET_LOGMAX, Math.log10(Math.max(1, h))) / TARGET_LOGMAX) * ph;
    const pts = xs.map(r => ({ r, h: (dir === 'in' ? D.inHits(r, kind) : D.hits(r, kind, 'Cultivator')) || {} })).map(p => ({ r: p.r, h: p.h.hits, dmg: p.h.dmg })).filter(p => p.h != null);
    const grid = [0, 1, 2, 3, 4].map(e => `<line class="bgrid" x1="${L}" x2="${W - R}" y1="${y(Math.pow(10, e))}" y2="${y(Math.pow(10, e))}"/><text class="baxis" x="${L - 4}" y="${y(Math.pow(10, e)) + 3}" text-anchor="end">${['1', '10', '100', '1k', '10k'][e]}</text>`).join('');
    // the band of each realm (the monsters calibrated: wider upwards realm by realm)
    const rr = r => D.range(kind, dir, r);
    // the band (green) and the yellow zone around it (up to balNear(realm) past either end): k, the share past them
    // the realms with a band: judged there (a target for its kind) and measured (the tortoise: the realm 3 alone; a
    // monster with no hit that way: none); runs of realms next to each other, each drawn on its own, half a step past
    // its ends (a single realm: a strip of a step)
    const banded = xs.filter(r => rr(r) && pts.some(p => p.r === r));
    const runs = banded.reduce((a, r) => { const l = a[a.length - 1]; if (l && xs.indexOf(r) === xs.indexOf(l[l.length - 1]) + 1) l.push(r); else a.push([r]); return a; }, []);
    const half = xs.length < 2 ? pw / 2 : pw / (xs.length - 1) / 2;
    const poly = (k, cls, title) => runs.map(bx => {
      const at = r => [rr(r)[0] * (1 - k(r)), rr(r)[1] * (1 + k(r))], first = at(bx[0]), last = at(bx[bx.length - 1]);
      const x0 = Math.max(L, x(bx[0]) - half).toFixed(1), x1 = Math.min(W - R, x(bx[bx.length - 1]) + half).toFixed(1);
      const top = bx.map(r => `${x(r).toFixed(1)},${y(at(r)[1]).toFixed(1)}`), bottom = bx.slice().reverse().map(r => `${x(r).toFixed(1)},${y(at(r)[0]).toFixed(1)}`);
      const pad = [`${x0},${y(first[1]).toFixed(1)}`].concat(top, [`${x1},${y(last[1]).toFixed(1)}`, `${x1},${y(last[0]).toFixed(1)}`], bottom, [`${x0},${y(first[0]).toFixed(1)}`]).join(' ');
      return `<polygon class="${cls}" points="${pad}"><title>${esc(title)}</title></polygon>`;
    }).join('');
    const lastR = xs[xs.length - 1], grows = range && xs.length && rr(lastR) && rr(lastR)[1] !== range[1];
    const unjudged = xs.filter(r => !rr(r));
    const band = range && xs.length ? poly(balNear, 'bnear', `near: up to ${BAL_NEAR_R1 * 100} % past the target at realm 1, ${BAL_NEAR_R10 * 100} % at realm 10`)
      + poly(() => 0, 'btarget', `target: ${range[0]}-${range[1]} hits at realm 1${grows ? `, up to ${rr(xs[xs.length - 1])[1]} at realm ${xs[xs.length - 1]} (${dir === 'in' ? '+20 % to +40 %' : '+10 % to +20 %'} a realm)` : ''}`) : '';
    const xl = xs.map(r => `<text class="baxis" x="${x(r)}" y="${H - 6}" text-anchor="middle">R${r}</text>`).join('');
    const line = pts.length ? `<path class="bline ${dir === 'in' ? 'bl-in' : 'bl-out'}" d="${pts.map((p, i) => `${i ? 'L' : 'M'}${x(p.r).toFixed(1)},${y(p.h).toFixed(1)}`).join('')}"/>` : '';
    // the trend: log(hits) by realm, least squares over the realms measured (a monster with damage): what the formula
    // A x Q ^ (realm - 1) should follow; grey dashes
    const fin = pts.filter(p => p.h !== Infinity && p.h > 0);
    const trend = fin.length >= 3 ? (() => {
      const n = fin.length, mx = fin.reduce((s, p) => s + p.r, 0) / n, my = fin.reduce((s, p) => s + Math.log(p.h), 0) / n;
      const sxx = fin.reduce((s, p) => s + (p.r - mx) * (p.r - mx), 0), b = sxx ? fin.reduce((s, p) => s + (p.r - mx) * (Math.log(p.h) - my), 0) / sxx : 0;
      const at = r => Math.exp(my + b * (r - mx));
      return `<path class="btrend" d="M${x(xs[0]).toFixed(1)},${y(at(xs[0])).toFixed(1)}L${x(xs[xs.length - 1]).toFixed(1)},${y(at(xs[xs.length - 1])).toFixed(1)}"><title>${esc(`trend: ${short(at(xs[0]))} hits at realm ${xs[0]}, x${Math.exp(b).toFixed(2)} a realm, ${short(at(xs[xs.length - 1]))} at realm ${xs[xs.length - 1]}`)}</title></path>`;
    })() : '';
    const dots = pts.map(p => {
      const pr = rr(p.r), vd = balVerdict(p.h, pr, p.r);
      const tip = `realm ${p.r}: ${p.h === Infinity ? 'never' : short(p.h) + ' hits'} (${short(p.dmg)} a hit)` + (pr ? ` · target ${pr[0]}-${pr[1]}: ${vd.level === 'ok' ? 'good' : vd.dir === 'many' ? 'too many hits' : 'too few hits'}` : '');
      const mark = vd.level === 'ok' ? '✓' : vd.dir === 'many' ? '▲' : vd.dir === 'few' ? '▼' : '';
      return `<g><circle class="bdot bv-${vd.level}" cx="${x(p.r).toFixed(1)}" cy="${y(p.h).toFixed(1)}" r="6"><title>${esc(tip)}</title></circle><text class="bmark" x="${x(p.r).toFixed(1)}" y="${(y(p.h) + 3.5).toFixed(1)}" text-anchor="middle">${mark}</text></g>`;
    }).join('');
    const ok = pts.filter(p => balVerdict(p.h, rr(p.r), p.r).level === 'ok').length, judged = pts.filter(p => rr(p.r)).length;
    // the predicted line: the same measure at the formulas of the mod now (purple; hollow dots, green edge in the band)
    const pre = pts.map(p => ({ r: p.r, h: balPredict(D, kind, dir, p.r, p.h) })).filter(p => p.h != null);
    const pok = pre.filter(p => balVerdict(p.h, rr(p.r), p.r).level === 'ok').length, pjudged = pre.filter(p => rr(p.r)).length;
    const yc = h => Math.max(T - 12, y(h));
    const pred = pre.length ? `<path class="bpred" d="${pre.map((p, i) => `${i ? 'L' : 'M'}${x(p.r).toFixed(1)},${yc(p.h).toFixed(1)}`).join('')}"/>` + pre.map(p => {
      const vd = balVerdict(p.h, rr(p.r), p.r);
      return `<circle class="bpred-dot bp-${vd.level}" cx="${x(p.r).toFixed(1)}" cy="${yc(p.h).toFixed(1)}" r="3.5"><title>${esc(`realm ${p.r}, predicted at the formula now (${DATA.balanceFormula.file || 'the config'}): ${short(p.h)} hits · ${vd.level === 'ok' ? 'good' : vd.dir === 'many' ? 'too many hits' : 'too few hits'}`)}</title></circle>`;
    }).join('') : '';
    const head = dir === 'in' ? `the NPC brings it down` : `it brings the NPC down`;
    return `<div class="bchart"><div class="bchart-t">${esc(head)} <span class="bsub">${!pts.length ? 'not measured' : range ? `${balIsStd(D.T, kind, dir) ? '' : 'reference '}target ${range[0]}-${range[1]} hits${grows ? ` at realm 1, ${dir === 'in' ? '+20 % to +40 %' : '+10 % to +20 %'} a realm` : ''} · <b>${ok}/${judged}</b> realms good${pjudged ? ` · <span class="bpred-t">predicted <b>${pok}/${pjudged}</b></span>` : ''}${range && unjudged.length ? ` · not judged at ${unjudged.map(r => 'R' + r).join(', ')} (another kind there)` : ''}` : 'not judged'}</span></div>
      <svg viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" role="img" aria-label="${esc(kindName(kind) + ': ' + head)}">${band}${grid}${xl}<text class="baxis" x="${L - 4}" y="${T - 15}" text-anchor="end">never</text>${trend}${line}${dots}${pred}</svg></div>`;
  }
  /** One line a kind: its role, the targets, what was measured, how many realms are good, in words. */
  function balScorecard(D, kinds) {
    const sum = (k, dir) => {
      const range = (D.T[k] || {})[dir];
      const hs = D.realms.map(r => ((dir === 'in' ? D.inHits(r, k) : D.hits(r, k, 'Cultivator')) || {}).hits).filter(h => h != null);
      if (!hs.length) return { cell: '<td class="bsc-na">not measured</td>', ok: null };
      if (!range) {
        // no target (the fixed monsters: one monster at every realm, how it grows): the measure alone
        const fin0 = hs.filter(h => h !== Infinity);
        const never0 = hs.length - fin0.length;
        return { cell: `<td class="bsc-na">not judged · measured ${fin0.length ? `${short(Math.min(...fin0))}-${short(Math.max(...fin0))}` : '-'}${never0 ? ` <b class="bnever">never ×${never0}</b>` : ''}<div class="bsub">${D.realms.map(r => { const h = ((dir === 'in' ? D.inHits(r, k) : D.hits(r, k, 'Cultivator')) || {}).hits; return h == null ? '' : `R${r} ${h === Infinity ? '∞' : short(h)}`; }).filter(Boolean).join(' · ')}</div></td>`, ok: null };
      }
      // the realms judged (not those where the monster is of another kind with no target that way)
      const vds = D.realms.map(r => ({ r, h: ((dir === 'in' ? D.inHits(r, k) : D.hits(r, k, 'Cultivator')) || {}).hits })).filter(x => x.h != null && D.range(k, dir, x.r)).map(x => balVerdict(x.h, D.range(k, dir, x.r), x.r));
      if (!vds.length) return { cell: '<td class="bsc-na">not judged at the realms measured</td>', ok: null };
      const ok = vds.filter(v => v.level === 'ok').length, many = vds.filter(v => v.dir === 'many').length, few = vds.filter(v => v.dir === 'few').length;
      const fin = hs.filter(h => h !== Infinity);
      const span = fin.length ? `${short(Math.min(...fin))}-${short(Math.max(...fin))}` : '';
      const word = ok === vds.length ? 'good' : many >= few ? (dir === 'in' ? 'too tough' : 'hits too lightly') : (dir === 'in' ? 'falls too fast' : 'kills too fast');
      const std = balIsStd(D.T, k, dir);
      const level = !std ? 'ref' : ok === vds.length ? 'ok' : ok >= vds.length / 2 ? 'near' : 'far';
      return { cell: `<td class="bsc bv-${level}"><b>${ok}/${vds.length}</b> ${esc(word)}${std ? '' : ' <span class="bref">reference, not calibrated</span>'}<div class="bsub">measured ${span}${hs.includes(Infinity) ? ', never at times' : ''} · target ${range[0]}-${range[1]}${D.realms.length && (D.range(k, dir, D.realms[D.realms.length - 1]) || range)[1] !== range[1] ? ` at realm 1, ${dir === 'in' ? '+20 % to +40 %' : '+10 % to +20 %'} a realm` : ''}</div></td>`, ok };
    };
    return `<div class="evtable"><table class="bscore"><thead><tr><th>Unit</th><th>Role</th><th>The NPC brings it down</th><th>It brings the NPC down</th></tr></thead><tbody>${
      kinds.map(k => { const a = sum(k, 'in'), b = sum(k, 'out'); return `<tr><th>${esc(kindName(k))}</th><td class="bsub">${esc((D.T[k] || {}).why || '')}</td>${a.cell}${b.cell}</tr>`; }).join('')}</tbody></table></div>`;
  }

  /** The share of the standard met by a variant: the calibrated targets (the NPC brings each monster down), every realm. */
  function balScore(D) {
    let ok = 0, many = 0, few = 0, n = 0;
    Object.keys(D.T).forEach(k => ['in', 'out'].forEach(dir => {
      const range = D.T[k][dir];
      if (!range || !balIsStd(D.T, k, dir)) return;
      D.realms.forEach(r => {
        const h = ((dir === 'in' ? D.inHits(r, k) : D.hits(r, k, 'Cultivator')) || {}).hits;
        const rg = D.range(k, dir, r);
        if (h == null || !rg) return;
        const v = balVerdict(h, rg, r); n++;
        if (v.level === 'ok') ok++; else if (v.dir === 'many') many++; else few++;
      });
    }));
    return { ok, many, few, n, share: n ? ok / n : null };
  }
  /** The grid of the TW-xx reports: game difficulty 1-5 (rows) x S&M Level 0-10 (columns), each cell the share of the
   *  targets met (click: that variant). The standard is difficulty 2, Level 2. */
  function balGrid(variants) {
    const cells = {};
    variants.forEach(v => { const m = /^d(\d)-sm(\d+)$/.exec(v); if (m) cells[`${m[1]}|${+m[2]}`] = v; });
    if (!Object.keys(cells).length) return '<p class="bsub">No grid yet: run the TW-xx scenarios (55, every difficulty x S&M Level) with -ConfirmTools.</p>';
    const levels = [...Array(11).keys()];
    const row = d => `<tr><th>Difficulty ${d}</th>${levels.map(l => {
      const v = cells[`${d}|${l}`];
      if (!v) return '<td class="bgcell"></td>';
      const D = balLatestData(v).D;
      if (!D) return '<td class="bgcell"></td>';
      const s = balScore(D);
      const m = ks => balMeanHits(D, ks);
      // by the type of the monster in the game (the wave monster: an elite from the realm 3 or 4)
      const c = m(['Monster', 'AreaMonster']), e = m(['Elite', 'AreaElite']), b = m(['Boss', 'AreaBoss']), t = m(['Tortoise']);
      const tc = (D.T.Monster || {}).in;
      // the S&M Level 2 column is judged: the averages of the four groups against their targets (ok: all in,
      // near: all within the yellow zone); one realm alone is noisy (the NPCs differ from world to world): the % of the
      // realms in the target is shown beside it. The other Levels leave the standard on purpose
      const mr = D.realms.reduce((s, r) => s + r, 0) / Math.max(1, D.realms.length);
      // the reference monster (a measure of it): its means both ways judged alone, the others references
      const ref = D.hasRef ? m(['RefMonster']) : null;
      const refOut = D.hasRef ? (hs => hs.length ? Math.exp(hs.reduce((a, h) => a + Math.log(h), 0) / hs.length) : null)(D.realms.map(r => (D.hits(r, 'RefMonster', 'Cultivator') || {}).hits).filter(h => h > 0 && h !== Infinity)) : null;
      const vds = D.hasRef ? [[ref.mean, 'in'], [refOut, 'out']].filter(([x]) => x != null).map(([x, dir]) => balVerdict(x, D.range('RefMonster', dir, mr), mr).level)
        : [[c, 'Monster'], [e, 'Elite'], [b, 'Boss'], [t, 'Tortoise']].filter(([x]) => x.mean != null).map(([x, k]) => balVerdict(x.mean, D.range(k, 'in', mr), mr).level);
      const nv = c.never + e.never + b.never + t.never + (ref ? ref.never : 0);
      // never (no damage at all): a bug, red in every column
      const lv = nv ? 'far' : l !== 2 ? 'ref' : !vds.length ? 'none' : vds.every(x => x === 'ok') ? 'ok' : vds.every(x => x !== 'far') ? 'near' : 'far';
      const arrow = c.mean == null || !tc ? '' : c.mean > tc[1] ? ' ▲' : c.mean < tc[0] ? ' ▼' : '';
      const std = d === 2 && l === 2 ? ' bstd' : '';
      const f = x => x.mean == null ? '-' : short(x.mean);
      // the other Levels: blue, darker the more hits a common monster takes (log scale, 1 to 300 hits)
      const shade = lv === 'ref' && c.mean != null ? ` style="background: color-mix(in oklab, #2f7fd8 ${Math.round(8 + 42 * Math.min(1, Math.log10(Math.max(1, c.mean)) / Math.log10(300)))}%, var(--panel))"` : '';
      return `<td class="bgcell bv-${lv}${std}"${shade} data-balvar="${esc(v)}" data-baltab="hits" title="${esc(`difficulty ${d}, S&M Level ${l}: hits of the cultivator to bring down a common monster ${f(c)} (target at Level 2: ${tc ? tc[0] + '-' + tc[1] : '-'}), an elite ${f(e)}, a boss ${f(b)}; hits of a monster on the tortoise ${f(t)}${nv ? ` · NO DAMAGE (never): ${c.at.concat(e.at, b.at, t.at).join(', ')}` : ''} · standard met: ${s.ok}/${s.n} · click: the details`)}">
        <b>${ref ? `${f(ref)} / ${refOut == null ? '-' : short(refOut)}` : f(c)}${ref ? '' : arrow}</b>${ref ? `<div class="bsub">common ${f(c)}</div>` : ''}<div class="bsub">E ${f(e)} · B ${f(b)}</div><div class="bsub">T ${f(t)}${l === 2 && s.share != null ? ` · ${Math.round(s.share * 100)}%` : ''}${nv ? ` · <b class="bnever">∞${nv}</b>` : ''}</div></td>`;
    }).join('')}</tr>`;
    return `<p class="bexplain">Each cell: one game difficulty with one S&M Level preset, every realm measured. <b>A measure of the reference monster</b> (Bambuki with the mean stats of the commons of the realm, the only monster fought): the big number is its hits to bring down / its hits to bring the NPC down, and it alone is judged; every other unit (its hits from the reference's through the damage pipeline) is a reference. <b>Big number: the hits of a cultivator</b> (the standard: four bare NPCs of the realm at p40, the median of their hits) <b>to bring down a common monster</b>; E an elite, B a boss; T the hits of a monster on the venerable tortoise (geometric means over the realms). The standard (monst_stronger_configs.json BalanceTargets, the HP of the monsters is calibrated on it at <b>S&M Level 2</b>): a common monster ~5 hits at difficulty 1, 10 at 2, 20 at 3, 32 at 4, 45 at 5 at the realm 1 (+-40 % for now; each realm after it takes 20 % to 40 % more than the one before; the other way a common monster brings the NPC down in 30 / 25 / 20 / 10 / 5 hits at the realm 1, 10 % to 20 % more a realm; an elite in half, a boss in a fifth), an elite 4×, a boss 15×, the tortoise ~500 / 300 / 200 / 120 / 60 (measured at the realm 3 only: the Spiritlock Circles of the game). Only the <b>S&M Level 2</b> column is judged (color: the four averages against their targets, green all in, yellow all within the yellow zone (20 % past the target at realm 1, up to 50 % at realm 10); %: the realms in the target, one realm alone is noisy; <b>difficulty 2, Level 2</b> framed); the other Levels move away from it on purpose: to the left weaker monsters (▼), to the right tougher (▲); not judged, blue: darker = more hits; a cell shows the latest measure of its variant, of the measure and the formulas of its day (an old grid run until the grid runs again). <b>Red ∞N in any column: N measures where the attacker did no damage at all (a bug to look at, hover for the realms).</b> A monster down in one hit is judged by its band like any other. Click a cell for its details.</p>
      ${balVerdictLegend()}
      <div class="evtable"><table class="bgrid-t"><thead><tr><th></th>${levels.map(l => `<th>S&M Level ${l}</th>`).join('')}</tr></thead><tbody>${[1, 2, 3, 4, 5].map(row).join('')}</tbody></table></div>`;
  }

  function renderBalanceTab() {
    const variants = balVariants();
    // default: the standard (difficulty 2, S&M Level 2) when the grid is measured, else the save as it is
    const variant = variants.includes(balState.variant) ? balState.variant : variants.includes('d2-sm02') ? 'd2-sm02' : 'base';
    balState.variant = variant;
    const { L, D } = balLatestData(variant);
    if (!D) return `<section class="card balance-tab"><h3>Balance</h3><p>No balance report yet: run <code>run-autotest-parallel.ps1 -Scenario TV-01,TV-02,TV-03,TV-04,TV-05,TV-06,TV-07,TV-08,TV-09,TV-10 -ConfirmTools</code> (TV-xx: one realm a scenario, side by side), then update the viewer.</p></section>`;
    const src = Object.entries(L.runs).map(([k, r]) => `R${k.split('|')[1]}${k.split('|')[0] !== 'base' ? ' (' + esc(k.split('|')[0]) + ')' : ''}: ${esc(r.id)}`).join(' · ');
    const hasGrid = variants.some(v => /^d\d-sm\d+$/.test(v));
    const sub = balState.tab || (hasGrid ? 'grid' : 'hits');
    const realm = +(balState.statsRealm || D.realms[0]);
    const kinds = D.kinds.filter(k => k !== 'Cultivator' && k !== 'Player');
    const VNAME = { base: 'Base (the save as it is)', gear: 'Gear (ring, outfit, artifact of the realm)', taoist: 'Taoist paths (body, heart, sense, karma)', difficulty2: 'Difficulty 2 (instead of the save: CrueltyShura)', hardest: 'Hardest (difficulty 5, S&M Level 10, long game, boss rage)' };
    const vname = v => { const m = /^d(\d)-sm(\d+)$/.exec(v); return m ? `Difficulty ${m[1]} · S&M Level ${+m[2]}` : (VNAME[v] || v); };
    // two levels: the views (tabs); under every view but the overview (the whole grid at once) the variant it shows,
    // in one box with what it was measured with and where from
    const views = `<nav class="bviews">${BAL_TABS.map(([k, l]) => `<button data-baltab="${k}" class="${sub === k ? 'on' : ''}">${esc(l)}</button>`).join('')}</nav>`;
    const grid = variants.filter(v => /^d\d-sm\d+$/.test(v)), other = variants.filter(v => !/^d\d-sm\d+$/.test(v));
    const opt = v => `<option value="${esc(v)}"${v === variant ? ' selected' : ''}>${esc(vname(v))}${v === 'd2-sm02' ? ' (the standard)' : ''}</option>`;
    const settings = [...new Set(D.U.map(u => u.settings).filter(Boolean))];
    // prev / next: the variants in the order of the list (the grid, then the other measures); also the keys left / right
    const order = grid.concat(other), at = order.indexOf(variant);
    const step = (k, label, title) => `<button class="bctx-step" ${order[at + k] ? `data-balvar="${esc(order[at + k])}"` : 'disabled'} title="${esc(title + (order[at + k] ? ': ' + vname(order[at + k]) : ''))} (key ${k < 0 ? 'left' : 'right'})">${label}</button>`;
    const ctx = sub === 'grid' ? '' : `<div class="bctx">
      ${step(-1, '◀', 'Previous')}<label class="bctx-pick"><b>Variant</b> <select data-balvar-select>${grid.length ? `<optgroup label="The grid (TW-xx: difficulty × S&M Level)">${grid.map(opt).join('')}</optgroup>` : ''}${other.length ? `<optgroup label="Other measures (TV-xx)">${other.map(opt).join('')}</optgroup>` : ''}</select></label>${step(1, '▶', 'Next')}
      ${variant !== 'd2-sm02' && grid.includes('d2-sm02') ? '<button class="bctx-std" data-balvar="d2-sm02">Back to the standard</button>' : ''}
      <div class="bctx-info"><b>Measured with:</b> ${settings.length ? settings.map(esc).join('<br>') : 'not recorded (a report older than the settings column)'}</div>
      <details class="bctx-src"><summary>Sources (the run of each realm)</summary>${src}</details>
    </div>`;
    const subtabs = views + ctx;
    let body = '';
    if (sub === 'grid') body = balGrid(variants);
    else if (sub === 'hits') body = `<p class="bexplain">Every kind of unit is set against the NPC cultivator of its realm: how many hits the NPC needs to bring it down, how many it needs to bring the NPC down. Each kind has a target (its role: a minion should fall fast, a boss should last and hit hard). <b>Green: in the target. ▲ more hits than the target</b> (it is too tough, or it hits too lightly). <b>▼ fewer</b> (it falls too fast, or it kills too fast).</p>
      ${balVerdictLegend()}
      ${balScorecard(D, kinds)}`;
    else if (sub === 'trend') body = `<div class="bsub">left: the NPC brings it down · right: it brings the NPC down · green band: the target · y: hits, log scale · top: never · grey dots: the trend${DATA.balanceFormula ? ` · <span class="bpred-t">purple: predicted, the same measure at the formulas now (${esc(DATA.balanceFormula.file || 'the config')}; HP: the hits go with the multiplier, attack: max(A - D, 0.3 A))</span>` : ''}</div>
      ${kinds.map(k => `<div class="bkind"><div class="bkind-t">${esc(kindName(k))} <span class="bsub">${esc((D.T[k] || {}).why || '')}</span></div><div class="bcharts bpair2">${balTargetChart(k, 'in', D)}${balTargetChart(k, 'out', D)}</div></div>`).join('')}`;
    else if (sub === 'stats') body = `<div class="btabs">${D.realms.map(r => `<button data-balstat="${r}" class="${realm === r ? 'on' : ''}">Realm ${r}</button>`).join('')}</div>
      <div class="blegend2"><span><span class="bkey2 bbar-up"></span> stronger than the NPC cultivator of the realm</span><span><span class="bkey2 bbar-dn"></span> weaker</span><span>log scale, 1× = the NPC</span></div>
      ${balStatsChart(D, realm)}`;
    else if (sub === 'heat') body = renderBalance('latest', D, 'all');
    else body = renderBalance('latest', D, 'realm');
    return `<section class="card balance-tab">
      <h3>Balance</h3>
      <div class="bsub">How many hits the standard NPC cultivator of each realm needs to bring the monsters down, and they it (the latest measure of every realm; TW-xx: every realm, one difficulty × S&M Level a scenario; TV-xx: one realm a scenario).</div>
      ${subtabs}<div class="bview-body">${body}</div>
    </section>`;
  }
  document.addEventListener('click', e => {
    const t = e.target.closest('[data-baltab],[data-balstat],[data-balvar]');
    if (!t) return;
    if (t.dataset.balvar) balState.variant = t.dataset.balvar;
    if (t.dataset.baltab) balState.tab = t.dataset.baltab;
    if (t.dataset.balstat) balState.statsRealm = t.dataset.balstat;
    const sec = document.querySelector('.balance-tab');
    if (sec) sec.outerHTML = renderBalanceTab();
  });
  // the keys left / right: the previous / next variant (the balance tab, no image open, not typing)
  document.addEventListener('keydown', e => {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight' || !$('#modal').hidden || e.altKey || e.ctrlKey || e.metaKey) return;
    if (e.target.closest && e.target.closest('input, textarea, select')) return;
    const b = document.querySelectorAll('.balance-tab .bctx-step')[e.key === 'ArrowLeft' ? 0 : 1];
    if (b && !b.disabled) { e.preventDefault(); b.click(); }
  });
  document.addEventListener('change', e => {
    const s = e.target.closest('[data-balvar-select]');
    if (!s) return;
    balState.variant = s.value;
    const sec = document.querySelector('.balance-tab');
    if (sec) sec.outerHTML = renderBalanceTab();
  });

  function renderScenarioDetail(s) {
    const r = currentRun('auto');
    const checkLi = c => `<li><span class="cid">${esc(c.id || '')}</span><span>${badge(c.status)}</span>
      <span><span class="cstep">${esc(c.step)}:</span> ${esc(c.message)}</span></li>`;
    // one card per screenshot group (step), with the checks of that step under the image
    const groups = [];
    (s.screenshots || []).forEach((sh, i) => {
      let g = groups.find(x => x.no === sh.stepNo);
      if (!g) { g = { no: sh.stepNo, step: sh.step, items: [] }; groups.push(g); }
      g.items.push({ sh, i });
    });
    groups.sort((a, b) => a.no - b.no);
    const used = new Set();
    const cards = groups.map(g => {
      const sc = g.no === 0 ? [] : (s.checks || []).filter(c => c.step === g.step);
      sc.forEach(c => used.add(c));
      const st = !sc.filter(c => c.id).length ? '' : sc.some(c => c.status === 'FAIL') ? badge('FAIL') : badge('PASS');
      return `<div class="shot-card">
        <div class="step-head"><span class="step-no">${g.no === 0 ? 'before' : 'step ' + g.no}</span><b>${esc(g.no === 0 ? 'state before the scenario' : g.step)}</b><span class="spacer"></span>${st}</div>
        ${g.items.map(({ sh, i }) => `<div class="shot" data-sc="${esc(s.id)}" data-i="${i}" title="Click to enlarge">
          <img loading="lazy" src="${esc(sh.file)}" alt="">${sh.kind === 'extra' ? `<span>${esc(sh.step)}</span>` : ''}</div>`).join('')}
        ${sc.length ? `<ul class="checks small">${sc.map(checkLi).join('')}</ul>` : ''}
      </div>`;
    }).join('');
    const rest = (s.checks || []).filter(c => !used.has(c));
    const src = sourceRun(s);
    const log = src ? scenarioLog(src, s.id) : [];
    const logErr = log.filter(isErr).length;
    return `<div class="detail-box">
      ${renderWhat(defOf(s.id))}
      ${rest.length ? `<ul class="checks cols">${rest.map(checkLi).join('')}</ul>` : ''}
      ${s.error ? `<div class="err">${esc(s.error)}</div>` : ''}
      ${renderEvidence(s, src)}
      ${cards ? `<div class="shot-grid">${cards}</div>` : '<div class="noshot">No screenshot.</div>'}
      <details class="sclog"><summary>Mod log during the scenario <span class="feat">(${log.length} lines${logErr ? `, <span style="color:var(--ng)">${logErr} errors</span>` : ''})</span></summary>
        <div class="logview">${logHtml(log)}</div></details>
    </div>`;
  }

  // ------------------------------------------------------------------ unit test view
  function unitTestMatches(t) {
    const q = state.query.toLowerCase();
    return (state.filter === 'all' || (state.filter === 'NG' ? t.outcome === 'Failed' : state.filter === 'OK' ? t.outcome === 'Passed' : !['Passed', 'Failed'].includes(t.outcome))) &&
      (!q || (t.name + ' ' + t.className + ' ' + (t.description || '') + ' ' + (t.output || '')).toLowerCase().includes(q));
  }

  function renderUnit() {
    const r = currentRun('unit');
    if (!r) return '<div class="empty">No unit test run yet. Run <code>scripts\\run-unittests.ps1</code>.</div>';
    const tests = r.tests.filter(unitTestMatches);
    const byClass = {};
    tests.forEach(t => (byClass[t.className] = byClass[t.className] || []).push(t));
    const total = r.counts.total || 1;
    const body = Object.keys(byClass).sort().map(cls => `
      <tr><td colspan="5" class="feat" style="background:var(--panel-2);font-weight:600">${esc(cls)}</td></tr>
      ${byClass[cls].map(t => {
        const key = 'u:' + cls + '.' + t.name, open = state.open.has(key), canOpen = !!(t.message || t.output || t.description);
        return `<tr class="row ${open ? 'open' : ''}" data-sc="${esc(key)}">
          <td>${canOpen ? '<span class="caret">&#9656;</span>' : ''}</td>
          <td>${badge(t.outcome, t.outcome === 'Passed' ? 'OK' : t.outcome === 'Failed' ? 'NG' : 'SKIP')}</td>
          <td><div class="id">${esc(t.name)}</div>${t.description ? `<div class="udesc">${esc(t.description)}</div>` : ''}</td>
          <td>${(t.categories || []).map(c => `<span class="kind">${esc(c)}</span>`).join(' ')}</td>
          <td class="num">${esc((t.duration || '').replace(/^00:00:0?/, '').slice(0, 6))}s</td></tr>
          ${open && canOpen ? `<tr class="detail"><td colspan="5"><div class="udetail">
            ${t.description ? `<div><h3>What is tested</h3>${esc(t.description)}</div>` : ''}
            ${t.output ? `<div><h3>Values (test output)</h3><pre class="uout">${esc(t.output.trim())}</pre></div>` : ''}
            ${t.message ? `<div><h3>Failure</h3><div class="err">${esc(t.message)}\n\n${esc(t.stack || '')}</div></div>` : ''}</div></td></tr>` : ''}`;
      }).join('')}`).join('');
    return `
      <div class="card"><div class="summary">
        <div class="stat ok"><b>${r.counts.passed}</b><small>OK</small></div>
        <div class="stat ng"><b>${r.counts.failed}</b><small>NG</small></div>
        <div class="stat skip"><b>${r.counts.skipped}</b><small>Skip</small></div>
        <div class="stat"><b>${r.counts.total}</b><small>Total</small></div>
        <div class="bar"><div class="track">
          <i style="width:${r.counts.passed / total * 100}%;background:var(--ok)"></i>
          <i style="width:${r.counts.failed / total * 100}%;background:var(--ng)"></i></div>
          <small><code>${esc(r.file)}</code></small></div>
      </div></div>
      <div class="card">
        <div class="card-head"><h2>Tests</h2>
          <div class="toolbar">${['all', 'NG', 'OK', 'SKIP'].map(f => `<button class="chip ${state.filter === f ? 'on' : ''}" data-filter="${f}">${f === 'all' ? 'All' : f}</button>`).join('')}
          <input class="search" id="search" placeholder="Search test, description, values..." value="${esc(state.query)}">${listActs()}</div>
          </div>
        <table class="rows sticky-rows"><thead><tr><th></th><th>Result</th><th>Test</th><th>Category</th><th class="num">Time</th></tr></thead>
        <tbody>${body || '<tr><td colspan="5" class="noshot">No test matches.</td></tr>'}</tbody></table>
      </div>`;
  }

  // ------------------------------------------------------------------ mod folder logs
  function renderModLogs() {
    const files = DATA.modLogs || [];
    if (!files.length) return `<div class="empty">No log in <code>${esc(DATA.modLogDir || '%USERPROFILE%\\AppData\\LocalLow\\guigugame\\guigubahuang\\mod')}</code>.</div>`;
    if (!state.mlFile || !files.some(f => f.name === state.mlFile)) state.mlFile = files[0].name;
    const cur = files.find(f => f.name === state.mlFile);
    const errs = cur.lines.filter(isErr).length;
    const kb = n => n > 1048576 ? (n / 1048576).toFixed(1) + ' MB' : Math.max(1, Math.round(n / 1024)) + ' KB';
    return `
      <div class="card"><div class="card-head"><h2>Mod folder logs</h2><span class="feat"><code>${esc(DATA.modLogDir || '')}</code> &middot; newest ${files.length} files, last 6000 lines each &middot; data generated ${esc(fmtTime(DATA.generatedAt))}</span></div>
        <div class="logbar modlog-files">${files.map(f => `<button class="chip ${f.name === state.mlFile ? 'on' : ''}" data-mlfile="${esc(f.name)}" title="${esc(fmtTime(f.time))} - ${f.lines.length} lines">${esc(f.name)}<small>${esc(fmtTime(f.time).slice(5))} &middot; ${kb(f.size)}</small>
          ${f.lines.some(isErr) ? '<b style="color:var(--ng)">&#9679;</b>' : ''}</button>`).join('')}</div>
        <div class="logbar">
          <span class="feat">${cur.lines.length} lines${errs ? `, <span style="color:var(--ng)">${errs} error lines</span>` : ''}</span>
          <label class="chk"><input type="checkbox" id="mlErrOnly" ${state.mlErrOnly ? 'checked' : ''}> errors only</label>
          <input class="search" id="mlSearch" placeholder="Filter lines..." value="${esc(state.mlQuery || '')}">
        </div>
        <div class="logview" id="mlView">${logHtml(cur.lines, state.mlQuery, state.mlErrOnly)}</div>
      </div>`;
  }

  // ------------------------------------------------------------------ status view
  function statusMap() {
    const status = {};
    (DATA.status || []).forEach(s => status[s.id] = s);
    return status;
  }
  /** Definitions shown in the status tab (filter + search). */
  function statusDefs() {
    const status = statusMap(), q = state.query.toLowerCase();
    return (DATA.definitions || []).filter(d => {
      const st = (status[d.id] || {}).result || '-';
      if (state.filter !== 'all' && !(state.filter === '-' ? st === '-' : st === state.filter)) return false;
      if (!groupMatches(d.id, d.feature)) return false;
      return !q || [d.id, d.feature, d.title, d.description].some(x => String(x || '').toLowerCase().includes(q));
    });
  }

  function renderStatus() {
    const defs = DATA.definitions || [];
    const status = statusMap();
    const runs = (DATA.autotest || []).slice(-12);
    const histOf = id => runs.map(r => {
      const sc = (r.scenarios || []).filter(s => s.id.split('#')[0] === id);
      if (!sc.length) return `<i title="${esc(r.id)}: not run"></i>`;
      const st = sc.some(s => ['FAIL', 'ERROR', 'RUNNING'].includes(s.status)) ? 'NG' : sc.some(s => s.status === 'PASS') ? 'OK' : 'SKIP';
      return `<i class="c-${st}" title="${esc(r.id)}: ${st}"></i>`;
    }).join('');
    const list = sortScenarios(statusDefs(), d => (status[d.id] || {}).lastRun || '');
    const counts = { OK: 0, NG: 0, SKIP: 0, '-': 0 };
    defs.forEach(d => { const st = (status[d.id] || {}).result || '-'; counts[st in counts ? st : '-']++; });
    const body = list.map(d => {
      const s = status[d.id] || {}, st = s.result || '-', key = 's:' + d.id, open = state.open.has(key);
      const ng = Object.keys(s.checks || {}).filter(k => s.checks[k] === 'NG');
      return `<tr class="row ${open ? 'open' : ''}" data-sc="${esc(key)}">
        <td><span class="caret">&#9656;</span></td><td class="id">${esc(d.id)}</td>
        <td>${badge(st === '-' ? 'none' : st.replace(' ', ''), st === '-' ? 'not tested' : st)}</td>
        <td><div>${esc(d.title)}</div><div class="feat">${esc(d.feature)} <span class="kind">${esc(d.kind)}</span></div>${open ? '' : descLine(d)}</td>
        <td>${d.kind === 'manual' ? '<span class="feat">manual</span>' : `<span class="cells">${histOf(d.id)}</span>`}</td>
        <td class="feat">${esc(fmtTime(s.lastRun))}${s.tester ? ' &middot; ' + esc(s.tester) : ''}${ng.length ? `<div style="color:var(--ng)">NG: ${esc(ng.join(', '))}</div>` : ''}${s.note ? `<div>${esc(s.note)}</div>` : ''}</td></tr>
        ${open ? `<tr class="detail"><td colspan="6"><div class="detail-box">${renderWhat(d)}</div></td></tr>` : ''}`;
    }).join('');
    return `
      <div class="card"><div class="summary">
        <div class="stat ok"><b>${counts.OK}</b><small>OK</small></div>
        <div class="stat ng"><b>${counts.NG}</b><small>NG</small></div>
        <div class="stat skip"><b>${counts.SKIP}</b><small>Skip</small></div>
        <div class="stat"><b>${counts['-']}</b><small>Not tested</small></div>
        <div class="bar"><small>Latest result of every scenario id (<code>${esc(MOD_PROJECT)}/tests/scenario-status.json</code>).
          Result by hand: <code>scripts\\game\\set-scenario-status.ps1 -Id TG-45 -Result OK</code>. History: last ${runs.length} autotest runs.</small></div>
      </div></div>
      <div class="card"><div class="card-head sticky-head"><h2>Scenarios <small class="count">${list.length} / ${defs.length}</small></h2>
        <div class="toolbar">${[['all', 'All'], ['NG', 'NG'], ['OK', 'OK'], ['SKIP', 'SKIP'], ['-', 'Not tested']].map(([f, t]) => `<button class="chip ${state.filter === f ? 'on' : ''}" data-filter="${f}">${t}</button>`).join('')}
        <input class="search" id="search" placeholder="Search..." value="${esc(state.query)}">${sortSelect()}${listActs()}</div>${groupBar(defs, d => ((status[d.id] || {}).result || '-') !== '-')}</div>
        <table class="rows sticky-rows"><thead><tr><th></th><th>Id</th><th>Latest</th><th>Scenario</th><th>History</th><th>Last run</th></tr></thead><tbody>${body}</tbody></table>
      </div>`;
  }

  // expand / collapse every row of the list (next to its filters)
  function listActs() {
    return `<span class="list-acts"><button class="link" data-act="expandAll" title="Expand every row of the list (after filters)">&#9662; Expand all</button>`
      + `<button class="link" data-act="collapse" title="Collapse every row">&#9656; Collapse all</button></span>`;
  }

  // ------------------------------------------------------------------ render
  function render() {
    document.querySelectorAll('#tabs button').forEach(b => b.classList.toggle('active', b.dataset.tab === state.tab));
    if (!DATA) { $('#empty').hidden = false; $('#view').innerHTML = ''; return; }
    $('#generated').textContent = 'Data generated ' + fmtTime(DATA.generatedAt);
    renderRunPicker();
    $('#view').innerHTML = state.tab === 'unit' ? renderUnit() : state.tab === 'status' ? renderStatus() : state.tab === 'modlog' ? renderModLogs() : state.tab === 'balance' ? renderBalanceTab() : renderAuto();
    stickyOffsets();
    writeHash();
  }

  /** The list toolbar sticks under the page header, the table header under the toolbar: their heights as CSS variables. */
  function stickyOffsets() {
    const top = $('.top'), head = $('.sticky-head');
    document.documentElement.style.setProperty('--top-h', (top ? top.offsetHeight : 0) + 'px');
    document.documentElement.style.setProperty('--head-h', (head ? head.offsetHeight : 0) + 'px');
  }
  window.addEventListener('resize', stickyOffsets);

  function keepSearchFocus(fn) {
    const el = $('#search'), pos = el ? el.selectionStart : null, had = document.activeElement === el;
    fn();
    if (had) { const n = $('#search'); n.focus(); n.setSelectionRange(pos, pos); }
  }

  // ------------------------------------------------------------------ events
  document.addEventListener('click', e => {
    const t = e.target;
    const tabBtn = t.closest('#tabs button');
    if (tabBtn) { state.tab = tabBtn.dataset.tab; state.filter = 'all'; state.query = ''; state.group = 'all'; state.feat = ''; render(); return; }
    const go = t.closest('[data-gorun]');
    if (go) { e.stopPropagation(); state.run.auto = go.dataset.gorun; state.open.clear(); render(); window.scrollTo(0, 0); return; }
    const hist = t.closest('#history span');
    if (hist) { state.run[state.tab] = hist.dataset.run; state.open.clear(); render(); return; }
    const chip = t.closest('[data-filter]');
    if (chip) { state.filter = chip.dataset.filter; render(); return; }
    const gchip = t.closest('[data-group]');
    if (gchip) { state.group = gchip.dataset.group; state.feat = ''; render(); return; }
    const act = t.closest('[data-act]');
    if (act) {
      if (act.dataset.act === 'expandAll') {
        if (state.tab === 'auto') { const r = currentRun('auto'); if (r) r.scenarios.filter(scenarioMatches).forEach(s => state.open.add(s.id)); }
        else if (state.tab === 'unit') { const u = currentRun('unit'); if (u) u.tests.filter(t => unitTestMatches(t) && (t.message || t.output || t.description)).forEach(x => state.open.add('u:' + x.className + '.' + x.name)); }
        else if (state.tab === 'status') statusDefs().forEach(d => state.open.add('s:' + d.id));
      }
      else if (act.dataset.act === 'clearGroup') { state.group = 'all'; state.feat = ''; }
      else state.open.clear();
      const y = window.scrollY; render(); window.scrollTo(0, y); return;
    }
    const thumb = t.closest('.shot');
    if (thumb) { openModal(thumb.dataset.sc, +thumb.dataset.i); return; }
    const mf = t.closest('[data-mlfile]');
    if (mf) { state.mlFile = mf.dataset.mlfile; render(); return; }
    const ls = t.closest('[data-logsrc]');
    if (ls) { e.preventDefault(); state.logSrc = ls.dataset.logsrc; render(); return; }
    if (t.closest('.logbar') || t.closest('details') && !t.closest('tr.row')) return;
    const row = t.closest('tr.row');
    if (row) { const k = row.dataset.sc; state.open.has(k) ? state.open.delete(k) : state.open.add(k); render(); }
  });
  // pin / unpin the selected run: saved by the viewer server (GuiGuBaHuang-ModLib/scripts/effect-viewer-server.py, http://localhost:8765/
  // test-viewer/); opened as a file, the pin-test-run.ps1 command is copied to the clipboard instead
  $('#pinBtn').addEventListener('click', async () => {
    const tab = state.tab === 'unit' ? 'unit' : 'auto';
    const r = currentRun(tab);
    if (!r || r.virtual) return;
    const pin = !r.pin;
    let note = '';
    if (pin) {
      note = window.prompt(`Pin run ${r.id} (never deleted by the cleanup). Note (optional):`, '');
      if (note === null) return;
    }
    if (location.protocol.startsWith('http')) {
      try {
        const res = await fetch('/api/pin-run', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ kind: tab, id: r.id, pin, note, file: r.file }),
        });
        const j = await res.json();
        if (!j.ok) throw new Error(j.error || res.status);
        r.pin = j.pin || null;
        render();
        return;
      } catch (ex) {
        if (!window.confirm(`Saving failed (${ex.message}). Copy the command instead?`)) return;
      }
    }
    const cmd = `powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib\\scripts\\pin-test-run.ps1${tab === 'unit' ? ' -Unit' : ''} -Run ${r.id}` +
      (pin ? (note ? ` -Note "${note.replace(/"/g, "'")}"` : '') : ' -Unpin');
    try { await navigator.clipboard.writeText(cmd); } catch (ex) { /* the prompt below shows it */ }
    window.prompt('The viewer opened as a file cannot save. Run this command (copied), or open the viewer with the server ' +
      '(python GuiGuBaHuang-ModLib/scripts/effect-viewer-server.py --open --page test-viewer):', cmd);
  });
  $('#runSelect').addEventListener('change', e => { state.run[state.tab] = e.target.value; state.open.clear(); render(); });
  document.addEventListener('change', e => {
    if (e.target.id === 'featSelect') { state.feat = e.target.value; render(); }
    if (e.target.id === 'sortSelect') { state.sort = e.target.value; render(); }
  });
  document.addEventListener('input', e => {
    if (e.target.id === 'search') { state.query = e.target.value; keepSearchFocus(render); }
    if (e.target.id === 'mlSearch' || e.target.id === 'mlErrOnly') {
      state.mlQuery = $('#mlSearch').value; state.mlErrOnly = $('#mlErrOnly').checked;
      const f = (DATA.modLogs || []).find(x => x.name === state.mlFile);
      $('#mlView').innerHTML = logHtml(f ? f.lines : [], state.mlQuery, state.mlErrOnly);
      return;
    }
    if (e.target.id === 'logSearch' || e.target.id === 'logErrOnly') {
      state.logQuery = $('#logSearch').value; state.logErrOnly = $('#logErrOnly').checked;
      const r = currentRun('auto');
      const src = [{ name: 'runner', lines: r.log || [] }].concat(r.logs || []).find(x => x.name === state.logSrc);
      $('#logView').innerHTML = logHtml(src ? src.lines : [], state.logQuery, state.logErrOnly);
    }
  });
  document.addEventListener('toggle', e => {
    if (e.target.id === 'logsCard') {
      const was = state.logsOpen; state.logsOpen = e.target.open;
      if (state.logsOpen && !was) { const y = window.scrollY; render(); window.scrollTo(0, y); }
    }
  }, true);

  // ------------------------------------------------------------------ image modal (zoom, pan, prev/next)
  const modal = { list: [], i: 0, scale: 1, x: 0, y: 0, fit: 1, drag: null, sc: null };
  const img = $('#modalImg'), stage = $('#stage');

  function openModal(scId, index) {
    const r = currentRun('auto');
    const s = r && r.scenarios.find(x => x.id === scId);
    if (!s) return;
    modal.list = s.screenshots || [];
    modal.sc = s;
    $('#modal').hidden = false;
    document.body.style.overflow = 'hidden';
    $('#strip').innerHTML = modal.list.map((sh, i) => `<img src="${esc(sh.file)}" data-i="${i}" title="${esc(sh.kind)}: ${esc(sh.step)}">`).join('');
    show(index);
  }
  function closeModal() { $('#modal').hidden = true; document.body.style.overflow = ''; img.removeAttribute('src'); }
  function show(i) {
    if (!modal.list.length) return;
    modal.i = Math.max(0, Math.min(modal.list.length - 1, i));
    const sh = modal.list[modal.i];
    img.onload = () => fitImage();
    img.src = sh.file;
    $('#openRaw').href = sh.file;
    const what = sh.stepNo === 0 ? 'before the scenario' : `step ${sh.stepNo} ${sh.kind === 'after' ? '(after)' : '(' + sh.kind + ')'}: ${sh.step}`;
    $('#modalCaption').innerHTML = `<b>${esc(modal.sc.id)}</b> ${esc(modal.sc.title)} &nbsp;&middot;&nbsp; ${esc(what)} &nbsp;&middot;&nbsp; ${modal.i + 1}/${modal.list.length}`;
    $('#prevImg').disabled = modal.i === 0;
    $('#nextImg').disabled = modal.i === modal.list.length - 1;
    document.querySelectorAll('#strip img').forEach(x => x.classList.toggle('cur', +x.dataset.i === modal.i));
    const cur = $(`#strip img[data-i="${modal.i}"]`);
    if (cur) cur.scrollIntoView({ block: 'nearest', inline: 'center' });
  }
  function apply() {
    img.style.transform = `translate(${modal.x}px, ${modal.y}px) scale(${modal.scale})`;
    $('#zoomLevel').textContent = Math.round(modal.scale * 100) + '%';
  }
  function fitImage() {
    const w = stage.clientWidth, h = stage.clientHeight, iw = img.naturalWidth || 1, ih = img.naturalHeight || 1;
    modal.fit = Math.min(w / iw, h / ih, 1) * 0.98;
    modal.scale = modal.fit;
    modal.x = (w - iw * modal.scale) / 2;
    modal.y = (h - ih * modal.scale) / 2;
    apply();
  }
  function zoomAt(factor, cx, cy) {
    const ns = Math.max(0.1, Math.min(8, modal.scale * factor));
    if (cx == null) { cx = stage.clientWidth / 2; cy = stage.clientHeight / 2; }
    modal.x = cx - (cx - modal.x) * (ns / modal.scale);
    modal.y = cy - (cy - modal.y) * (ns / modal.scale);
    modal.scale = ns;
    apply();
  }
  function actualSize() {
    const r = stage.getBoundingClientRect();
    zoomAt(1 / modal.scale, r.width / 2, r.height / 2);
  }

  stage.addEventListener('wheel', e => {
    e.preventDefault();
    const r = stage.getBoundingClientRect();
    zoomAt(e.deltaY < 0 ? 1.15 : 1 / 1.15, e.clientX - r.left, e.clientY - r.top);
  }, { passive: false });
  stage.addEventListener('mousedown', e => {
    if (e.target.closest('.nav')) return;
    modal.drag = { x: e.clientX - modal.x, y: e.clientY - modal.y };
    stage.classList.add('dragging');
  });
  window.addEventListener('mousemove', e => {
    if (!modal.drag) return;
    modal.x = e.clientX - modal.drag.x; modal.y = e.clientY - modal.drag.y; apply();
  });
  window.addEventListener('mouseup', () => { modal.drag = null; stage.classList.remove('dragging'); });
  stage.addEventListener('dblclick', e => {
    if (e.target.closest('.nav')) return;
    if (Math.abs(modal.scale - modal.fit) < 0.01) { const r = stage.getBoundingClientRect(); zoomAt(2 / modal.scale, e.clientX - r.left, e.clientY - r.top); }
    else fitImage();
  });
  $('#zoomIn').onclick = () => zoomAt(1.25);
  $('#zoomOut').onclick = () => zoomAt(1 / 1.25);
  $('#zoomFit').onclick = fitImage;
  $('#zoom100').onclick = actualSize;
  $('#prevImg').onclick = () => show(modal.i - 1);
  $('#nextImg').onclick = () => show(modal.i + 1);
  $('#modalClose').onclick = closeModal;
  $('#strip').addEventListener('click', e => { const t = e.target.closest('img'); if (t) show(+t.dataset.i); });
  window.addEventListener('resize', () => { if (!$('#modal').hidden) fitImage(); });
  document.addEventListener('keydown', e => {
    if ($('#modal').hidden) return;
    if (e.key === 'Escape') closeModal();
    else if (e.key === 'ArrowLeft') show(modal.i - 1);
    else if (e.key === 'ArrowRight') show(modal.i + 1);
    else if (e.key === '+' || e.key === '=') zoomAt(1.25);
    else if (e.key === '-') zoomAt(1 / 1.25);
    else if (e.key === '0') fitImage();
    else if (e.key === '1') actualSize();
  });

  // ------------------------------------------------------------------ start
  readHash();
  render();
  if (state.openImg) openModal(state.openImg.sc, state.openImg.i);
})();
