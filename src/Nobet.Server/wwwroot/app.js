const I18N = {
  tr: {
    subtitle: 'Telekom & Cloud Arıza Kök-Neden ve Chaos Replay Konsolu',
    live: 'Canlı',
    replay: 'Geri Sarma',
    pause: 'Duraklat',
    resume: 'Devam Et',
    benchBtn: '30-Senaryo Benchmark',
    injectLabel: 'Arıza enjekte et',
    heal: 'Sistemi iyileştir',
    topologyTitle: 'Canlı servis topolojisi',
    legOk: 'Sağlıklı',
    legWarn: 'Yavaş / Uyarı',
    legCrit: 'Kritik / Kök Neden',
    errRate: 'Hata',
    saturation: 'Doygunluk',
    queue: 'Kuyruk',
    sparkLabel: 'p99 geçmişi (son 45 sn)',
    incidentTitle: 'Kök-neden ve alarm korelasyonu',
    rawAlerts: 'Ham alarm',
    correlated: 'Kök olay',
    noiseCut: 'Gürültü azaltma',
    allHealthy: 'Tüm 10 servis normal taban aralığında. Yayılım ve kök-neden tespitini izlemek için yukarıdan bir arıza enjekte et.',
    rankedTitle: 'Kök-neden sıralaması (Top-3)',
    postmortemTitle: 'Kanıtlı postmortem (sıfır LLM)',
    copy: 'Kopyala',
    copied: 'Kopyalandı',
    runbookTitle: 'Önerilen müdahale (Runbook)',
    tracesTitle: 'Son dağıtık izler (Trace Spans)',
    timeTravel: 'Zaman yolculuğu (Time-Travel Replay)',
    backLive: 'Canlıya dön',
    benchTitle: '30 Senaryo × 3 Tohum Kök-Neden Benchmark’ı',
    close: 'Kapat',
    rootTag: 'KÖK NEDEN',
    benchRunning: '90 deterministik deneme koşuluyor…'
  },
  en: {
    subtitle: 'Telecom & Cloud Root-Cause Correlation and Chaos Replay Console',
    live: 'Live',
    replay: 'Replay',
    pause: 'Pause',
    resume: 'Resume',
    benchBtn: '30-Scenario Benchmark',
    injectLabel: 'Inject fault',
    heal: 'Heal all',
    topologyTitle: 'Live service topology',
    legOk: 'Healthy',
    legWarn: 'Degraded',
    legCrit: 'Critical / Root Cause',
    errRate: 'Error',
    saturation: 'Saturation',
    queue: 'Queue',
    sparkLabel: 'p99 history (last 45 s)',
    incidentTitle: 'Root-cause & alert correlation',
    rawAlerts: 'Raw alerts',
    correlated: 'Incident',
    noiseCut: 'Noise cut',
    allHealthy: 'All 10 services are within nominal baselines. Inject a fault above to watch propagation, alert compression and root-cause ranking.',
    rankedTitle: 'Root-cause ranking (Top-3)',
    postmortemTitle: 'Evidence postmortem (zero LLM)',
    copy: 'Copy',
    copied: 'Copied',
    runbookTitle: 'Suggested runbook',
    tracesTitle: 'Recent distributed trace spans',
    timeTravel: 'Time-Travel Replay',
    backLive: 'Back to live',
    benchTitle: '30 Scenarios × 3 Seeds Root-Cause Benchmark',
    close: 'Close',
    rootTag: 'ROOT CAUSE',
    benchRunning: 'Running 90 deterministic trials…'
  }
};

const state = {
  lang: 'tr',
  topology: null,
  nodeMap: new Map(),
  quickChaos: [],
  history: [],
  replayIndex: null, // null = live
  selectedServiceId: 'pg-primary',
  paused: false,
  activeScenarioId: null
};

const $ = (id) => document.getElementById(id);

function t(key) { return I18N[state.lang][key] ?? key; }

function applyLanguage() {
  document.documentElement.lang = state.lang;
  document.querySelectorAll('[data-i18n]').forEach((el) => {
    const k = el.getAttribute('data-i18n');
    if (k === 'pause') el.textContent = state.paused ? t('resume') : t('pause');
    else el.textContent = t(k);
  });
  renderChaosButtons();
  renderCurrentSnapshot();
}

function renderChaosButtons() {
  const host = $('chaos-buttons');
  host.innerHTML = '';
  for (const sc of state.quickChaos) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'chaos-btn' + (state.activeScenarioId === sc.id ? ' is-active' : '');
    btn.textContent = state.lang === 'tr' ? sc.titleTr : sc.titleEn;
    btn.title = state.lang === 'tr' ? sc.summaryTr : sc.summaryEn;
    btn.addEventListener('click', () => triggerChaos(sc.id));
    host.appendChild(btn);
  }
}

async function triggerChaos(scenarioId) {
  state.replayIndex = null;
  state.activeScenarioId = scenarioId;
  renderChaosButtons();
  const res = await fetch(`/api/chaos/${encodeURIComponent(scenarioId)}`, { method: 'POST' });
  if (res.ok) {
    const data = await res.json();
    if (data.latest) pushSnapshot(data.latest);
  }
}

async function healAll() {
  state.replayIndex = null;
  state.activeScenarioId = null;
  renderChaosButtons();
  const res = await fetch('/api/heal', { method: 'POST' });
  if (res.ok) {
    const data = await res.json();
    if (data.latest) pushSnapshot(data.latest);
  }
}

function buildGraphSkeleton() {
  const edgesLayer = $('layer-edges');
  const nodesLayer = $('layer-nodes');
  edgesLayer.innerHTML = '';
  nodesLayer.innerHTML = '';

  const svgNs = 'http://www.w3.org/2000/svg';

  for (const e of state.topology.edges) {
    const a = state.nodeMap.get(e.from);
    const b = state.nodeMap.get(e.to);
    const line = document.createElementNS(svgNs, 'line');
    line.setAttribute('x1', a.layoutX);
    line.setAttribute('y1', a.layoutY);
    line.setAttribute('x2', b.layoutX);
    line.setAttribute('y2', b.layoutY);
    line.setAttribute('class', 'edge-line' + (e.mode === 'Async' ? ' is-async' : ''));
    line.setAttribute('marker-end', 'url(#arrow-ok)');
    line.dataset.from = e.from;
    line.dataset.to = e.to;
    edgesLayer.appendChild(line);
  }

  for (const n of state.topology.nodes) {
    const g = document.createElementNS(svgNs, 'g');
    g.setAttribute('class', 'node-group state-ok');
    g.setAttribute('transform', `translate(${n.layoutX}, ${n.layoutY})`);
    g.dataset.id = n.id;

    const ring = document.createElementNS(svgNs, 'rect');
    ring.setAttribute('class', 'root-ring');
    ring.setAttribute('x', -72);
    ring.setAttribute('y', -30);
    ring.setAttribute('width', 144);
    ring.setAttribute('height', 60);
    ring.setAttribute('rx', 10);

    const rect = document.createElementNS(svgNs, 'rect');
    rect.setAttribute('class', 'node-rect');
    rect.setAttribute('x', -66);
    rect.setAttribute('y', -24);
    rect.setAttribute('width', 132);
    rect.setAttribute('height', 48);

    const title = document.createElementNS(svgNs, 'text');
    title.setAttribute('class', 'node-title');
    title.setAttribute('x', 0);
    title.setAttribute('y', -4);
    title.setAttribute('text-anchor', 'middle');
    title.textContent = n.displayName;

    const meta = document.createElementNS(svgNs, 'text');
    meta.setAttribute('class', 'node-meta');
    meta.setAttribute('x', 0);
    meta.setAttribute('y', 13);
    meta.setAttribute('text-anchor', 'middle');
    meta.textContent = '—';

    const rootPill = document.createElementNS(svgNs, 'g');
    rootPill.setAttribute('class', 'root-pill');
    rootPill.setAttribute('visibility', 'hidden');
    const pillBg = document.createElementNS(svgNs, 'rect');
    pillBg.setAttribute('x', -44);
    pillBg.setAttribute('y', -40);
    pillBg.setAttribute('width', 88);
    pillBg.setAttribute('height', 15);
    pillBg.setAttribute('rx', 4);
    pillBg.setAttribute('fill', '#ef4444');
    const pillTxt = document.createElementNS(svgNs, 'text');
    pillTxt.setAttribute('class', 'node-badge');
    pillTxt.setAttribute('x', 0);
    pillTxt.setAttribute('y', -29.5);
    pillTxt.setAttribute('text-anchor', 'middle');
    pillTxt.textContent = t('rootTag');
    rootPill.append(pillBg, pillTxt);

    g.append(ring, rect, title, meta, rootPill);
    g.addEventListener('click', () => {
      state.selectedServiceId = n.id;
      renderCurrentSnapshot();
    });
    nodesLayer.appendChild(g);
  }
}

function getDisplayedSnapshot() {
  if (state.history.length === 0) return null;
  if (state.replayIndex !== null && state.replayIndex < state.history.length)
    return state.history[state.replayIndex];
  return state.history[state.history.length - 1];
}

function renderCurrentSnapshot() {
  const snap = getDisplayedSnapshot();
  if (!snap) return;

  const isReplay = state.replayIndex !== null;
  const inc = snap.activeIncident;
  const rootId = inc ? inc.primaryRootCause : null;
  const affected = new Set(inc ? inc.affectedServices : []);
  const chainEdges = new Set();
  if (inc && inc.candidates && inc.candidates.length > 0) {
    const path = inc.candidates[0].causalPath || [];
    for (let i = 0; i < path.length - 1; i++) {
      // path walks root -> caller, while graph edges point caller -> dependency
      chainEdges.add(`${path[i + 1]}->${path[i]}`);
    }
  }

  // Top status pill
  const pill = $('conn-status');
  pill.classList.toggle('is-replay', isReplay);
  pill.classList.toggle('is-incident', !isReplay && !!inc);
  $('conn-label').textContent = isReplay ? t('replay') : t('live');
  $('tick-badge').textContent = `t=${String(snap.tick).padStart(4, '0')}`;
  $('hash-badge').textContent = `0x${BigInt(snap.stateHash).toString(16).padStart(16, '0').slice(0, 12)}`;

  // Replay banner
  $('replay-indicator').textContent = isReplay
    ? `${t('replay').toUpperCase()} · t=${snap.tick}`
    : `${t('live').toUpperCase()} · t=${snap.tick}`;
  $('btn-back-live').hidden = !isReplay;

  // Metrics lookup
  const mById = new Map(snap.metrics.map((m) => [m.serviceId, m]));

  // Update edges
  const eByKey = new Map(snap.edgeTraffic.map((e) => [`${e.from}->${e.to}`, e]));
  document.querySelectorAll('#layer-edges .edge-line').forEach((line) => {
    const key = `${line.dataset.from}->${line.dataset.to}`;
    const traffic = eByKey.get(key);
    const hot = chainEdges.has(key) || (traffic && traffic.errorRate > 0.08);
    const warn = !hot && traffic && traffic.errorRate > 0.025;
    line.classList.toggle('is-hot', !!hot);
    line.classList.toggle('is-warn', !!warn);
    line.setAttribute('marker-end', hot ? 'url(#arrow-hot)' : 'url(#arrow-ok)');
  });

  // Update nodes
  document.querySelectorAll('#layer-nodes .node-group').forEach((g) => {
    const id = g.dataset.id;
    const m = mById.get(id);
    const isRoot = id === rootId;
    const st = m.healthScore < 0.55 || isRoot ? 'state-crit' : (m.healthScore < 0.85 || affected.has(id) ? 'state-warn' : 'state-ok');

    g.classList.remove('state-ok', 'state-warn', 'state-crit');
    g.classList.add(st);
    g.classList.toggle('is-root', isRoot);
    g.classList.toggle('is-selected', id === state.selectedServiceId);

    const meta = g.querySelector('.node-meta');
    meta.textContent = `${m.p99Ms.toFixed(0)}ms · ${(m.errorRate * 100).toFixed(1)}%`;

    const rp = g.querySelector('.root-pill');
    rp.setAttribute('visibility', isRoot ? 'visible' : 'hidden');
    rp.querySelector('text').textContent = t('rootTag');
  });

  // Update inspector
  renderInspector(mById.get(state.selectedServiceId));

  // Update compression banner & incident pane
  $('comp-raw').textContent = inc ? inc.rawAlertCount : 0;
  $('comp-inc').textContent = inc ? 1 : 0;
  $('comp-pct').textContent = inc ? `${(inc.compressionRatio * 100).toFixed(1)}%` : '0.0%';

  $('incident-empty').hidden = !!inc;
  $('incident-active').hidden = !inc;

  if (inc) {
    const list = $('candidates-list');
    list.innerHTML = '';
    inc.candidates.forEach((c, idx) => {
      const node = state.nodeMap.get(c.serviceId);
      const li = document.createElement('li');
      li.className = 'cand-item' + (idx === 0 ? ' is-top' : '');
      const pathText = c.causalPath.map((id) => state.nodeMap.get(id)?.displayName ?? id).join(' → ');
      li.innerHTML = `
        <div class="cand-top">
          <span class="cand-name">#${idx + 1} ${node ? node.displayName : c.serviceId}</span>
          <span class="cand-conf mono">${(c.confidence * 100).toFixed(1)}%</span>
        </div>
        <div class="cand-bar"><i style="width:${Math.max(4, c.confidence * 100)}%"></i></div>
        <div class="cand-signals mono">
          <span>direct=${c.directAnomalyScore.toFixed(2)}</span>
          <span>lead=${c.temporalLeadScore.toFixed(2)}</span>
          <span>impact=${c.downstreamImpactScore.toFixed(2)}</span>
          <span>upPen=-${c.upstreamPenalty.toFixed(2)}</span>
        </div>
        <div class="cand-path">${pathText}</div>
      `;
      li.addEventListener('click', () => {
        state.selectedServiceId = c.serviceId;
        renderCurrentSnapshot();
      });
      list.appendChild(li);
    });

    $('postmortem-text').textContent = state.lang === 'tr' ? inc.postmortemTr : inc.postmortemEn;
    const rb = $('runbook-list');
    rb.innerHTML = '';
    const steps = state.lang === 'tr' ? inc.runbookTr : inc.runbookEn;
    for (const step of steps) {
      const li = document.createElement('li');
      li.textContent = step;
      rb.appendChild(li);
    }
  }

  // Update trace spans
  const traceHost = $('trace-list');
  traceHost.innerHTML = '';
  for (const sp of snap.sampleTraces.slice(0, 8)) {
    const row = document.createElement('div');
    row.className = 'trace-row';
    const isErr = sp.statusCode >= 400;
    const hop = sp.targetServiceId ? `${sp.serviceId} → ${sp.targetServiceId}` : sp.serviceId;
    row.innerHTML = `
      <span class="muted">${sp.traceId}</span>
      <span>${hop}</span>
      <span>${sp.durationMs.toFixed(0)} ms</span>
      <span class="trace-code ${isErr ? 'err' : 'ok'}">${sp.statusCode}</span>
    `;
    traceHost.appendChild(row);
  }
}

function renderInspector(metric) {
  if (!metric) return;
  const node = state.nodeMap.get(metric.serviceId);
  $('insp-name').textContent = node.displayName;
  $('insp-role').textContent = state.lang === 'tr' ? node.roleTr : node.roleEn;
  $('insp-id').textContent = `${node.id} · ${node.tier}`;
  $('insp-rps').textContent = metric.rps.toFixed(0);
  $('insp-p50').textContent = `${metric.p50Ms.toFixed(1)} ms`;
  $('insp-p99').textContent = `${metric.p99Ms.toFixed(1)} ms`;
  $('insp-err').textContent = `${(metric.errorRate * 100).toFixed(2)}%`;
  $('insp-sat').textContent = `${(metric.saturation * 100).toFixed(0)}%`;
  $('insp-q').textContent = String(metric.queueDepth);

  // Sparkline from last 45 history ticks up to displayed snapshot
  const endIdx = state.replayIndex !== null ? state.replayIndex : state.history.length - 1;
  const slice = state.history.slice(Math.max(0, endIdx - 44), endIdx + 1);
  const vals = slice.map((s) => s.metrics.find((x) => x.serviceId === metric.serviceId)?.p99Ms ?? 0);
  const maxV = Math.max(node.baseP99Ms * 2.5, ...vals, 1);

  const svg = $('insp-spark');
  if (vals.length < 2) { svg.innerHTML = ''; return; }
  const pts = vals.map((v, i) => {
    const x = (i / (vals.length - 1)) * 360;
    const y = 40 - (v / maxV) * 34;
    return `${x.toFixed(1)},${y.toFixed(1)}`;
  }).join(' ');
  const color = metric.healthScore < 0.55 ? '#ef4444' : (metric.healthScore < 0.85 ? '#f59e0b' : '#38bdf8');
  svg.innerHTML = `<polyline fill="none" stroke="${color}" stroke-width="2" points="${pts}"/>`;
}

function renderTimeline() {
  const heat = $('timeline-heat');
  const slider = $('timeline-slider');
  const len = state.history.length;
  slider.max = String(Math.max(0, len - 1));
  if (state.replayIndex === null) slider.value = String(Math.max(0, len - 1));

  heat.innerHTML = '';
  for (let i = 0; i < len; i++) {
    const s = state.history[i];
    const div = document.createElement('div');
    const cls = s.activeIncident ? 'crit' : (s.tickAlerts.length > 0 ? 'warn' : '');
    div.className = 'heat-cell ' + cls;
    heat.appendChild(div);
  }
}

function pushSnapshot(snap) {
  if (state.history.length > 0 && state.history[state.history.length - 1].tick === snap.tick)
    return;
  state.history.push(snap);
  if (state.history.length > 180) {
    state.history.shift();
    if (state.replayIndex !== null) state.replayIndex = Math.max(0, state.replayIndex - 1);
  }
  if (snap.activeFaults && snap.activeFaults.length > 0) {
    state.activeScenarioId = snap.activeFaults[0].scenarioId;
  } else {
    state.activeScenarioId = null;
  }
  renderChaosButtons();
  renderTimeline();
  renderCurrentSnapshot();
}

async function openBenchmark() {
  const dlg = $('bench-dialog');
  const box = $('bench-content');
  box.innerHTML = `<p class="muted">${t('benchRunning')}</p>`;
  dlg.showModal();

  const res = await fetch('/api/benchmark');
  const b = await res.json();
  const misses = b.trials.filter((x) => !x.top1Hit);

  box.innerHTML = `
    <div class="bench-grid">
      <div class="bench-stat"><span class="k">Top-1 Accuracy</span><strong class="mono">${(b.top1Accuracy * 100).toFixed(1)}%</strong><div class="muted mono">${b.top1Hits}/${b.totalTrials}</div></div>
      <div class="bench-stat"><span class="k">Top-3 Accuracy</span><strong class="mono">${(b.top3Accuracy * 100).toFixed(1)}%</strong><div class="muted mono">${b.top3Hits}/${b.totalTrials}</div></div>
      <div class="bench-stat"><span class="k">Mean MTTD</span><strong class="mono">${b.meanMttdTicks.toFixed(2)}s</strong><div class="muted mono">${b.scenariosCount} scenarios</div></div>
      <div class="bench-stat"><span class="k">Noise Cut</span><strong class="mono">${(b.meanCompressionRatio * 100).toFixed(1)}%</strong><div class="muted mono">${b.eventsPerSecond.toLocaleString()} ev/s</div></div>
    </div>
    <table class="bench-table mono">
      <thead><tr><th>Scenario</th><th>Expected</th><th>Predicted</th><th>Conf</th><th>MTTD</th><th>Alerts</th></tr></thead>
      <tbody>
        ${b.trials.filter((x) => x.seed === 0).map((r) => `
          <tr>
            <td>${r.scenarioId}</td>
            <td>${r.expectedRoot}</td>
            <td style="color:${r.top1Hit ? 'var(--ok)' : 'var(--crit)'}">${r.predictedTop1 ?? '—'}</td>
            <td>${(r.top1Confidence * 100).toFixed(0)}%</td>
            <td>${r.mttdTicks}s</td>
            <td>${r.rawAlerts} → 1</td>
          </tr>
        `).join('')}
      </tbody>
    </table>
    ${misses.length ? `<p class="muted">Misses across all 90 trials: ${misses.length}</p>` : ''}
  `;
}

async function boot() {
  const res = await fetch('/api/bootstrap');
  const data = await res.json();
  state.topology = data.topology;
  state.quickChaos = data.quickChaos;
  state.paused = data.paused;
  state.history = data.history || [data.latest];
  for (const n of state.topology.nodes) state.nodeMap.set(n.id, n);

  buildGraphSkeleton();
  applyLanguage();
  renderTimeline();
  renderCurrentSnapshot();

  // Wire controls
  $('btn-heal').addEventListener('click', healAll);
  $('btn-lang').addEventListener('click', () => {
    state.lang = state.lang === 'tr' ? 'en' : 'tr';
    applyLanguage();
  });
  $('btn-pause').addEventListener('click', async () => {
    const r = await fetch('/api/pause', { method: 'POST' });
    if (r.ok) {
      const d = await r.json();
      state.paused = d.paused;
      applyLanguage();
    }
  });
  $('btn-back-live').addEventListener('click', () => {
    state.replayIndex = null;
    renderTimeline();
    renderCurrentSnapshot();
  });
  $('timeline-slider').addEventListener('input', (e) => {
    const val = Number(e.target.value);
    state.replayIndex = val >= state.history.length - 1 ? null : val;
    renderCurrentSnapshot();
  });
  $('btn-copy-pm').addEventListener('click', async () => {
    const text = $('postmortem-text').textContent;
    if (text && navigator.clipboard) {
      await navigator.clipboard.writeText(text);
      $('btn-copy-pm').textContent = t('copied');
      setTimeout(() => { $('btn-copy-pm').textContent = t('copy'); }, 1200);
    }
  });
  $('btn-bench').addEventListener('click', openBenchmark);
  $('btn-close-bench').addEventListener('click', () => $('bench-dialog').close());

  // Live SSE stream
  const es = new EventSource('/api/stream');
  es.onmessage = (ev) => {
    try {
      pushSnapshot(JSON.parse(ev.data));
    } catch { /* ignore malformed frame */ }
  };
}

boot();
