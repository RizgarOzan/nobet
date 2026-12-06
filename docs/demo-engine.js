// Pure-JS deterministic mirror of Nobet.Core (PCG32, 10-service telecom topology,
// delayed propagation, frozen rolling baselines, graph-first root-cause ranker,
// evidence postmortem, 180-tick ring buffer, and 30-scenario benchmark).
// Powers the serverless GitHub Pages live demo with zero backend required.

export const TOPOLOGY = {
  nodes: [
    { id: 'edge-gateway', displayName: 'Edge Gateway', roleTr: 'Giriş API & WAF', roleEn: 'Ingress API & WAF', tier: 'Edge', baseRps: 1450, baseP50Ms: 8, baseP99Ms: 22, baseErrorRate: 0.002, baseSaturation: 0.28, layoutX: 120, layoutY: 260 },
    { id: 'auth-service', displayName: 'Auth & LDAP', roleTr: 'Kimlik & Oturum Doğrulama', roleEn: 'Identity & LDAP Auth', tier: 'Service', baseRps: 920, baseP50Ms: 11, baseP99Ms: 28, baseErrorRate: 0.001, baseSaturation: 0.24, layoutX: 340, layoutY: 100 },
    { id: 'billing-api', displayName: 'Billing API', roleTr: 'Tarife & Fatura Sorgu', roleEn: 'Tariff & Billing API', tier: 'Service', baseRps: 640, baseP50Ms: 16, baseP99Ms: 42, baseErrorRate: 0.002, baseSaturation: 0.31, layoutX: 340, layoutY: 260 },
    { id: 'order-service', displayName: 'Order Service', roleTr: 'Abonelik & Paket İşleme', roleEn: 'Subscription & Order Core', tier: 'Service', baseRps: 510, baseP50Ms: 19, baseP99Ms: 48, baseErrorRate: 0.002, baseSaturation: 0.34, layoutX: 340, layoutY: 420 },
    { id: 'notif-worker', displayName: 'Notif Worker', roleTr: 'Asenkron Bildirim Kuyruğu', roleEn: 'Async Notification Worker', tier: 'Messaging', baseRps: 430, baseP50Ms: 14, baseP99Ms: 35, baseErrorRate: 0.003, baseSaturation: 0.29, layoutX: 600, layoutY: 460 },
    { id: 'smsc-router', displayName: 'SMSC Router', roleTr: 'Telekom SMS / Push Yönlendirici', roleEn: 'Telecom SMS / Push Router', tier: 'Messaging', baseRps: 390, baseP50Ms: 21, baseP99Ms: 55, baseErrorRate: 0.004, baseSaturation: 0.33, layoutX: 850, layoutY: 460 },
    { id: 'payment-gw', displayName: 'Payment GW', roleTr: 'Ödeme & POS Geçidi', roleEn: 'Payment & Clearing Gateway', tier: 'Service', baseRps: 290, baseP50Ms: 28, baseP99Ms: 72, baseErrorRate: 0.003, baseSaturation: 0.26, layoutX: 600, layoutY: 330 },
    { id: 'redis-cache', displayName: 'Redis Cache', roleTr: 'Oturum & Hız Limiti Önbelleği', roleEn: 'Session & Rate-Limit Cache', tier: 'Data', baseRps: 2100, baseP50Ms: 1.4, baseP99Ms: 4.5, baseErrorRate: 0.0005, baseSaturation: 0.22, layoutX: 600, layoutY: 80 },
    { id: 'pg-replica', displayName: 'Postgres Replica', roleTr: 'Okuma Replikası (RO)', roleEn: 'Read Replica (RO)', tier: 'Data', baseRps: 1180, baseP50Ms: 6, baseP99Ms: 18, baseErrorRate: 0.0008, baseSaturation: 0.30, layoutX: 600, layoutY: 200 },
    { id: 'pg-primary', displayName: 'Postgres Primary', roleTr: 'Ana İşlem Veritabanı (RW)', roleEn: 'Primary Transactional DB (RW)', tier: 'Data', baseRps: 980, baseP50Ms: 7, baseP99Ms: 21, baseErrorRate: 0.0008, baseSaturation: 0.36, layoutX: 850, layoutY: 240 }
  ],
  edges: [
    { from: 'edge-gateway', to: 'auth-service', weight: 0.95, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'edge-gateway', to: 'billing-api', weight: 0.85, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'edge-gateway', to: 'order-service', weight: 0.90, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'edge-gateway', to: 'redis-cache', weight: 0.55, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'auth-service', to: 'redis-cache', weight: 0.90, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'auth-service', to: 'pg-replica', weight: 0.65, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'billing-api', to: 'pg-replica', weight: 0.92, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'billing-api', to: 'pg-primary', weight: 0.65, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'billing-api', to: 'redis-cache', weight: 0.45, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'order-service', to: 'pg-primary', weight: 0.98, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'order-service', to: 'payment-gw', weight: 0.90, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'order-service', to: 'notif-worker', weight: 0.55, mode: 'Async', propagationDelayTicks: 1 },
    { from: 'notif-worker', to: 'smsc-router', weight: 0.95, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'notif-worker', to: 'pg-primary', weight: 0.72, mode: 'Sync', propagationDelayTicks: 1 },
    { from: 'pg-replica', to: 'pg-primary', weight: 0.82, mode: 'Async', propagationDelayTicks: 2 }
  ]
};

export const SCENARIOS = [
  { id: 'db-lock-storm', targetServiceId: 'pg-primary', faultKind: 'DbLockContention', intensity: 0.92, durationTicks: 45, isQuickChaos: true, titleTr: 'DB Kilidi Fırtınası', titleEn: 'DB Lock Contention', summaryTr: 'Ana PostgreSQL tablosunda uzun süren kilit sipariş, faturalama ve bildirim işçisini kilitliyor.', summaryEn: 'Long-running lock on primary PostgreSQL stalls orders, billing writes and notification workers.' },
  { id: 'redis-stampede', targetServiceId: 'redis-cache', faultKind: 'CacheStampede', intensity: 0.90, durationTicks: 45, isQuickChaos: true, titleTr: 'Redis Önbellek Çöküşü', titleEn: 'Redis Cache Stampede', summaryTr: 'Oturum ve hız limiti anahtarları aynı anda düşüyor; Auth ve Gateway gecikmesi fırlıyor.', summaryEn: 'Simultaneous key expiry hits Redis; Auth and Edge Gateway latency and misses surge.' },
  { id: 'dns-packet-loss', targetServiceId: 'edge-gateway', faultKind: 'DnsPacketLoss', intensity: 0.85, durationTicks: 40, isQuickChaos: true, titleTr: 'Edge DNS %30 Paket Kaybı', titleEn: 'Edge DNS 30% Packet Loss', summaryTr: 'Giriş geçidinde DNS çözümleme ve paket kaybı doğrudan istemci 5xx oranını yükseltiyor.', summaryEn: 'Ingress DNS failures and packet drops elevate client-facing 5xx responses at the edge.' },
  { id: 'billing-bad-deploy', targetServiceId: 'billing-api', faultKind: 'BadDeployRegression', intensity: 0.88, durationTicks: 45, isQuickChaos: true, titleTr: 'Hatalı Canary Deploy', titleEn: 'Bad Canary Deploy', summaryTr: 'Billing API v2.14 sürümündeki N+1 sorgu regresyonu yüksek hata ve p99 sıçraması üretiyor.', summaryEn: 'Billing API v2.14 introduces an N+1 regression driving 5xx errors and p99 latency spikes.' },
  { id: 'smsc-congestion', targetServiceId: 'smsc-router', faultKind: 'RateLimit429Storm', intensity: 0.92, durationTicks: 45, isQuickChaos: true, titleTr: 'SMSC Operatör Tıkanması', titleEn: 'SMSC Carrier Congestion', summaryTr: 'Telekom SMSC hattı 429 döndürüyor; Notif Worker kuyruğu şişiyor, siparişler yavaşlıyor.', summaryEn: 'Telecom SMSC throttles with HTTP 429; notification queue backs up and impacts order flow.' },
  { id: 'payment-outage', targetServiceId: 'payment-gw', faultKind: 'ProviderOutage503', intensity: 0.95, durationTicks: 45, isQuickChaos: true, titleTr: 'Ödeme Geçidi 503 Kesintisi', titleEn: 'Payment Gateway 503 Outage', summaryTr: 'Harici POS/ödeme geçidi 503 veriyor; Order Service ve Edge hata fırtınasına giriyor.', summaryEn: 'External payment gateway returns 503s; Order Service and Edge Gateway trigger an alert storm.' },
  { id: 'pg-pool-exhaustion', targetServiceId: 'pg-primary', faultKind: 'ConnectionPoolExhaustion', intensity: 0.84, durationTicks: 35, isQuickChaos: false, titleTr: 'DB Havuz Tükendi', titleEn: 'DB Pool Exhaustion', summaryTr: '', summaryEn: '' },
  { id: 'pg-deadlock-burst', targetServiceId: 'pg-primary', faultKind: 'DeadlockBurst', intensity: 0.78, durationTicks: 35, isQuickChaos: false, titleTr: 'DB Deadlock', titleEn: 'DB Deadlock Burst', summaryTr: '', summaryEn: '' },
  { id: 'pg-replica-lag', targetServiceId: 'pg-replica', faultKind: 'ReplicationLag', intensity: 0.86, durationTicks: 40, isQuickChaos: false, titleTr: 'Replika Gecikmesi', titleEn: 'Read Replica Lag', summaryTr: '', summaryEn: '' },
  { id: 'pg-replica-pool', targetServiceId: 'pg-replica', faultKind: 'ConnectionPoolExhaustion', intensity: 0.80, durationTicks: 35, isQuickChaos: false, titleTr: 'Replika Havuzu', titleEn: 'Replica Pool Saturation', summaryTr: '', summaryEn: '' },
  { id: 'pg-replica-oom', targetServiceId: 'pg-replica', faultKind: 'MemoryLeakOom', intensity: 0.76, durationTicks: 35, isQuickChaos: false, titleTr: 'Replika Bellek', titleEn: 'Replica Memory Pressure', summaryTr: '', summaryEn: '' },
  { id: 'redis-oom-eviction', targetServiceId: 'redis-cache', faultKind: 'MemoryLeakOom', intensity: 0.82, durationTicks: 35, isQuickChaos: false, titleTr: 'Redis Taşma', titleEn: 'Redis Eviction Storm', summaryTr: '', summaryEn: '' },
  { id: 'redis-pool-drop', targetServiceId: 'redis-cache', faultKind: 'ConnectionPoolExhaustion', intensity: 0.74, durationTicks: 30, isQuickChaos: false, titleTr: 'Redis Bağlantı', titleEn: 'Redis Connection Cap', summaryTr: '', summaryEn: '' },
  { id: 'auth-tls-expiry', targetServiceId: 'auth-service', faultKind: 'TlsHandshakeFailure', intensity: 0.90, durationTicks: 40, isQuickChaos: false, titleTr: 'Auth TLS Hatası', titleEn: 'Auth TLS Failure', summaryTr: '', summaryEn: '' },
  { id: 'auth-ldap-stall', targetServiceId: 'auth-service', faultKind: 'DbLockContention', intensity: 0.80, durationTicks: 35, isQuickChaos: false, titleTr: 'LDAP Yavaşlama', titleEn: 'LDAP Directory Stall', summaryTr: '', summaryEn: '' },
  { id: 'auth-bad-deploy', targetServiceId: 'auth-service', faultKind: 'BadDeployRegression', intensity: 0.85, durationTicks: 35, isQuickChaos: false, titleTr: 'Auth Regresyon', titleEn: 'Auth Token Regression', summaryTr: '', summaryEn: '' },
  { id: 'billing-oom-leak', targetServiceId: 'billing-api', faultKind: 'MemoryLeakOom', intensity: 0.80, durationTicks: 40, isQuickChaos: false, titleTr: 'Billing Sızıntı', titleEn: 'Billing Memory Leak', summaryTr: '', summaryEn: '' },
  { id: 'billing-rate-burst', targetServiceId: 'billing-api', faultKind: 'FlashSaleOverload', intensity: 0.78, durationTicks: 35, isQuickChaos: false, titleTr: 'Fatura Yükü', titleEn: 'Billing Cycle Surge', summaryTr: '', summaryEn: '' },
  { id: 'order-deadlock', targetServiceId: 'order-service', faultKind: 'DeadlockBurst', intensity: 0.84, durationTicks: 35, isQuickChaos: false, titleTr: 'Sipariş Deadlock', titleEn: 'Order Deadlock', summaryTr: '', summaryEn: '' },
  { id: 'order-bad-deploy', targetServiceId: 'order-service', faultKind: 'BadDeployRegression', intensity: 0.88, durationTicks: 40, isQuickChaos: false, titleTr: 'Order Hatalı Sürüm', titleEn: 'Order Bad Release', summaryTr: '', summaryEn: '' },
  { id: 'order-flash-sale', targetServiceId: 'order-service', faultKind: 'FlashSaleOverload', intensity: 0.82, durationTicks: 35, isQuickChaos: false, titleTr: 'Flash Sale Yükü', titleEn: 'Campaign Flash Sale', summaryTr: '', summaryEn: '' },
  { id: 'notif-worker-oom', targetServiceId: 'notif-worker', faultKind: 'MemoryLeakOom', intensity: 0.86, durationTicks: 40, isQuickChaos: false, titleTr: 'İşçi OOM', titleEn: 'Worker OOM Restarts', summaryTr: '', summaryEn: '' },
  { id: 'notif-poison-pill', targetServiceId: 'notif-worker', faultKind: 'BadDeployRegression', intensity: 0.80, durationTicks: 35, isQuickChaos: false, titleTr: 'Zehirli Mesaj', titleEn: 'Poison-Pill Loop', summaryTr: '', summaryEn: '' },
  { id: 'notif-pool-cap', targetServiceId: 'notif-worker', faultKind: 'ConnectionPoolExhaustion', intensity: 0.76, durationTicks: 30, isQuickChaos: false, titleTr: 'İşçi Havuzu', titleEn: 'Worker Pool Exhausted', summaryTr: '', summaryEn: '' },
  { id: 'smsc-provider-503', targetServiceId: 'smsc-router', faultKind: 'ProviderOutage503', intensity: 0.90, durationTicks: 40, isQuickChaos: false, titleTr: 'SMSC 503', titleEn: 'SMSC 503 Outage', summaryTr: '', summaryEn: '' },
  { id: 'smsc-tls-reset', targetServiceId: 'smsc-router', faultKind: 'TlsHandshakeFailure', intensity: 0.82, durationTicks: 35, isQuickChaos: false, titleTr: 'SMSC TLS', titleEn: 'SMSC TLS Reset', summaryTr: '', summaryEn: '' },
  { id: 'payment-timeout', targetServiceId: 'payment-gw', faultKind: 'DnsPacketLoss', intensity: 0.85, durationTicks: 40, isQuickChaos: false, titleTr: 'Ödeme Gecikme', titleEn: 'Payment Drops', summaryTr: '', summaryEn: '' },
  { id: 'payment-429-cap', targetServiceId: 'payment-gw', faultKind: 'RateLimit429Storm', intensity: 0.82, durationTicks: 35, isQuickChaos: false, titleTr: 'Ödeme 429', titleEn: 'Payment 429 Cap', summaryTr: '', summaryEn: '' },
  { id: 'edge-flash-ddos', targetServiceId: 'edge-gateway', faultKind: 'FlashSaleOverload', intensity: 0.88, durationTicks: 40, isQuickChaos: false, titleTr: 'Edge Trafik Seli', titleEn: 'Edge Traffic Spike', summaryTr: '', summaryEn: '' },
  { id: 'edge-tls-cipher', targetServiceId: 'edge-gateway', faultKind: 'TlsHandshakeFailure', intensity: 0.84, durationTicks: 35, isQuickChaos: false, titleTr: 'Edge TLS', titleEn: 'Edge TLS Regression', summaryTr: '', summaryEn: '' }
];

const RUNBOOKS = {
  'pg-primary': {
    tr: [
      'pg_stat_activity ve pg_locks üzerinden uzun bekleyen sorguları ve kilit sahibini kontrol et.',
      'Bağlantı havuzu doygunluğunu doğrula; PgBouncer sınırını ve statement_timeout değerini denetle.',
      'Kilit yaratan toplu işi sonlandır (pg_terminate_backend) ve Order/Billing p99 düşüşünü 60 sn izle.'
    ],
    en: [
      'Inspect pg_stat_activity and pg_locks for blocking PIDs and long-running transactions.',
      'Check connection pool saturation, PgBouncer wait time and statement_timeout.',
      'Terminate the blocking batch PID (pg_terminate_backend) and verify Order/Billing p99 recovery.'
    ]
  },
  'pg-replica': {
    tr: [
      'pg_stat_replication üzerinden WAL gecikmesini (replay_lag) ölç.',
      'Ağır okuma/raporlama sorgularını geçici olarak durdur veya zaman aşımına al.',
      'Billing/Auth kritik okumalarını kısa süreliğine diğer okuma düğümüne yönlendir.'
    ],
    en: [
      'Measure WAL replay_lag via pg_stat_replication on primary and replica.',
      'Cancel or throttle heavy analytical queries saturating the read replica.',
      'Fail over latency-sensitive Billing/Auth reads to standby replica if lag exceeds SLO.'
    ]
  },
  'redis-cache': {
    tr: [
      'INFO stats / memory ile eviction oranını ve maxmemory doluluğunu kontrol et.',
      'Aynı anda düşen oturum/tarife anahtarlarına TTL jitter ve singleflight koruması uygula.',
      'Auth ve Billing devre kesicilerini doğrulayıp DB’yi koru.'
    ],
    en: [
      'Check INFO stats and memory for eviction storms and maxmemory ceiling.',
      'Enable singleflight coalescing and TTL jitter on hot session/tariff keys.',
      'Verify Auth and Billing circuit breakers to stop stampede load reaching Postgres.'
    ]
  },
  'smsc-router': {
    tr: [
      'Operatör SMPP/HTTP 429/503 oranını ve Retry-After başlığını kontrol et.',
      'Kanal hız limitini operatör tavanına çek; düşük öncelikli kampanya SMS’lerini duraklat.',
      'Yedek operatör rotasına trafik kaydır ve Notif Worker kuyruk erimesini izle.'
    ],
    en: [
      'Inspect carrier SMPP/HTTP 429/503 rates and Retry-After headers.',
      'Clamp channel token bucket and pause low-priority marketing traffic to protect OTP/alerts.',
      'Shift outbound traffic to secondary carrier route and monitor Notif Worker queue drain.'
    ]
  },
  'payment-gw': {
    tr: [
      'Harici POS/banka uç noktası gecikme ve 503 oranlarını doğrula.',
      'Order Service tarafında idempotency anahtarıyla güvenli yeniden deneme ve devre kesiciyi aç.',
      'İkincil ödeme sağlayıcıya kademeli (%25 → %100) yönlendirme yap.'
    ],
    en: [
      'Verify acquiring bank / POS endpoint 503s and TCP handshake latency.',
      'Confirm Order Service circuit breaker and idempotency keys prevent double charges.',
      'Shift checkout traffic gradually (25% → 100%) to the standby payment provider.'
    ]
  },
  'edge-gateway': {
    tr: [
      'WAF, DNS çözümleyici ve upstream bağlantı havuzu metriklerini kontrol et.',
      'Anormal kaynak ASN trafiğini hız limitine al; son 30 dakikadaki TLS/yönlendirme değişikliğini geri al.',
      'Sağlıklı edge PoP noktasına DNS ağırlık kaydırması uygula.'
    ],
    en: [
      'Check WAF drop counters, DNS resolver failures and upstream socket pools.',
      'Rate-limit anomalous source ASNs or roll back recent ingress/TLS config changes.',
      'Shift DNS weights toward healthy edge PoPs and verify client 5xx drop.'
    ]
  }
};

class Mulberry32 {
  constructor(seed) { this.s = seed >>> 0; }
  nextUInt() {
    let t = (this.s = (this.s + 0x6D2B79F5) >>> 0);
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0);
  }
  nextDouble() { return this.nextUInt() / 4294967296; }
  nextGaussian() {
    const u1 = Math.max(1e-7, this.nextDouble());
    const u2 = this.nextDouble();
    const z = Math.sqrt(-2 * Math.log(u1)) * Math.cos(2 * Math.PI * u2);
    return Math.max(-3.5, Math.min(3.5, z));
  }
  nextHex(n) {
    let out = '';
    while (out.length < n) out += this.nextUInt().toString(16).padStart(8, '0');
    return out.slice(0, n);
  }
}

class RollingStats {
  constructor(cap, mean, minStd) {
    this.cap = cap;
    this.minStd = minStd;
    this.vals = Array(10).fill(mean);
  }
  mean() { return this.vals.reduce((a, b) => a + b, 0) / this.vals.length; }
  std() {
    const m = this.mean();
    const sq = this.vals.reduce((acc, v) => acc + (v - m) ** 2, 0);
    return Math.max(this.minStd, Math.sqrt(sq / Math.max(1, this.vals.length - 1)));
  }
  z(v) { return (v - this.mean()) / this.std(); }
  push(v) { this.vals.push(v); if (this.vals.length > this.cap) this.vals.shift(); }
}

const depsBy = new Map(TOPOLOGY.nodes.map((n) => [n.id, []]));
const callersBy = new Map(TOPOLOGY.nodes.map((n) => [n.id, []]));
const nodeBy = new Map(TOPOLOGY.nodes.map((n) => [n.id, n]));
for (const e of TOPOLOGY.edges) {
  depsBy.get(e.from).push(e);
  callersBy.get(e.to).push(e);
}

function buildImpactChain(rootId, affectedSet) {
  let best = [rootId];
  const visited = new Set([rootId]);
  function dfs(cur, path) {
    if (path.length > best.length) best = [...path];
    const callers = [...callersBy.get(cur)].sort((a, b) => b.weight - a.weight);
    for (const e of callers) {
      if (!affectedSet.has(e.from) || visited.has(e.from)) continue;
      visited.add(e.from);
      path.push(e.from);
      dfs(e.from, path);
      path.pop();
      visited.delete(e.from);
    }
  }
  dfs(rootId, [rootId]);
  return best;
}

function walkFromEdge(targetId) {
  const q = [['edge-gateway']];
  const seen = new Set(['edge-gateway']);
  while (q.length) {
    const p = q.shift();
    const last = p[p.length - 1];
    if (last === targetId) return p;
    const deps = [...depsBy.get(last)].sort((a, b) => b.weight - a.weight);
    for (const e of deps) {
      if (seen.has(e.to)) continue;
      seen.add(e.to);
      q.push([...p, e.to]);
    }
  }
  return [targetId];
}

export class LocalNobetRuntime {
  constructor(seed = 42, capacity = 180) {
    this.rng = new Mulberry32(seed);
    this.capacity = capacity;
    this.tick = 0;
    this.faults = [];
    this.sevHist = new Map(TOPOLOGY.nodes.map((n) => [n.id, []]));
    this.queues = new Map(TOPOLOGY.nodes.map((n) => [n.id, 0]));
    this.p99Stats = new Map();
    this.errStats = new Map();
    this.satStats = new Map();
    for (const n of TOPOLOGY.nodes) {
      this.p99Stats.set(n.id, new RollingStats(30, n.baseP99Ms, Math.max(1.2, n.baseP99Ms * 0.08)));
      this.errStats.set(n.id, new RollingStats(30, n.baseErrorRate, Math.max(0.0015, n.baseErrorRate * 0.4)));
      this.satStats.set(n.id, new RollingStats(30, n.baseSaturation, 0.025));
    }
    this.alertSeq = 0;
    this.incSeq = 0;
    this.windowAlerts = [];
    this.activeIncident = null;
    this.activeIncId = null;
    this.openedTick = 0;
    this.cumRaw = 0;
    this.quietTicks = 0;
    this.history = [];
    for (let i = 0; i < 15; i++) this.step();
  }

  injectScenario(scenarioId) {
    const sc = SCENARIOS.find((s) => s.id === scenarioId);
    if (!sc) return null;
    this.faults = [{
      faultId: `flt-${this.rng.nextHex(6)}`,
      scenarioId: sc.id,
      targetServiceId: sc.targetServiceId,
      kind: sc.faultKind,
      startTick: this.tick + 1,
      durationTicks: sc.durationTicks,
      intensity: sc.intensity,
      titleTr: sc.titleTr,
      titleEn: sc.titleEn
    }];
    this.step();
    return this.step();
  }

  healAll() {
    this.faults = [];
    return this.step();
  }

  step() {
    this.tick++;
    const tick = this.tick;
    const activeFaults = this.faults.filter((f) => tick >= f.startTick && tick < f.startTick + f.durationTicks);

    const primarySev = new Map(TOPOLOGY.nodes.map((n) => [n.id, 0]));
    const primaryKind = new Map();
    for (const f of activeFaults) {
      const ramp = Math.min(1, (tick - f.startTick + 1) / 2);
      const rem = (f.startTick + f.durationTicks) - tick;
      const taper = rem <= 3 ? Math.max(0.25, rem / 3) : 1;
      const eff = f.intensity * ramp * taper;
      if (eff > primarySev.get(f.targetServiceId)) {
        primarySev.set(f.targetServiceId, eff);
        primaryKind.set(f.targetServiceId, f.kind);
      }
    }

    const totalSev = new Map();
    const asyncBoost = new Map();
    for (const n of TOPOLOGY.nodes) {
      let prop = 0;
      let asyncP = 0;
      for (const e of depsBy.get(n.id)) {
        const q = this.sevHist.get(e.to);
        const depSev = q.length ? q[Math.max(0, q.length - e.propagationDelayTicks)] : 0;
        if (depSev <= 0.05) continue;
        if (e.mode === 'Sync') prop = Math.max(prop, depSev * e.weight * 0.84);
        else { asyncP += depSev * e.weight; prop = Math.max(prop, depSev * e.weight * 0.42); }
      }
      const p = primarySev.get(n.id);
      totalSev.set(n.id, Math.min(1, Math.max(0, p + prop * (1 - p * 0.4))));
      asyncBoost.set(n.id, asyncP);
    }

    for (const n of TOPOLOGY.nodes) {
      const q = this.sevHist.get(n.id);
      q.push(totalSev.get(n.id));
      if (q.length > 6) q.shift();
    }

    const metrics = [];
    const mById = new Map();
    const diurnal = 1 + 0.04 * Math.sin(tick * 0.07);

    for (const n of TOPOLOGY.nodes) {
      const sev = totalSev.get(n.id);
      const isPrimary = primarySev.get(n.id) > 0.05;
      const kind = primaryKind.get(n.id);
      const noise = this.rng.nextGaussian();

      let rpsF = diurnal * (1 + 0.025 * noise);
      if (isPrimary && kind === 'FlashSaleOverload') rpsF *= 1 + 2.8 * sev;
      else if (sev > 0.35) rpsF *= Math.max(0.45, 1 - 0.35 * sev);

      let latM = 1 + 0.06 * Math.abs(noise);
      let errAdd = 0;
      let satAdd = 0;
      if (sev > 0.02) {
        const latTable = { DbLockContention: 14, ConnectionPoolExhaustion: 12, CacheStampede: 16, ReplicationLag: 11, DnsPacketLoss: 9.5, MemoryLeakOom: 10.5, RateLimit429Storm: 7.5, ProviderOutage503: 6 };
        const errTable = { ProviderOutage503: 0.42, TlsHandshakeFailure: 0.38, RateLimit429Storm: 0.34, BadDeployRegression: 0.28, DnsPacketLoss: 0.26, DeadlockBurst: 0.24 };
        latM += sev * (latTable[kind] ?? 9);
        errAdd = sev * (errTable[kind] ?? 0.19);
        satAdd = sev * (isPrimary ? 0.62 : 0.34);
      }

      const p50 = +(n.baseP50Ms * (1 + (latM - 1) * 0.55) * (1 + 0.02 * noise)).toFixed(2);
      const p99 = +Math.max(p50 * 1.4, n.baseP99Ms * latM * (1 + 0.03 * Math.abs(noise))).toFixed(2);
      const err = +Math.min(0.95, Math.max(0, n.baseErrorRate + errAdd + Math.max(0, 0.0006 * noise))).toFixed(4);
      const sat = +Math.min(0.99, Math.max(0.05, n.baseSaturation + satAdd + 0.015 * noise)).toFixed(3);

      const curQ = this.queues.get(n.id);
      const qDelta = (sev > 0.25 || asyncBoost.get(n.id) > 0.15)
        ? (sev * 180 + asyncBoost.get(n.id) * 240)
        : -Math.max(15, curQ * 0.45);
      const nextQ = Math.min(12000, Math.max(0, curQ + qDelta));
      this.queues.set(n.id, nextQ);
      const health = +Math.min(1, Math.max(0.05, 1 - sev * 0.92 - Math.max(0, err - 0.02) * 0.5)).toFixed(3);

      const sample = { tick, serviceId: n.id, rps: +(Math.max(5, n.baseRps * rpsF)).toFixed(1), p50Ms: p50, p99Ms: p99, errorRate: err, saturation: sat, queueDepth: Math.round(nextQ), healthScore: health };
      metrics.push(sample);
      mById.set(n.id, sample);
    }

    const edgeTraffic = TOPOLOGY.edges.map((e) => {
      const src = mById.get(e.from);
      const dst = mById.get(e.to);
      return { from: e.from, to: e.to, rps: +(src.rps * e.weight * 0.65).toFixed(1), errorRate: +Math.max(dst.errorRate, src.errorRate * 0.5).toFixed(4), latencyMs: +dst.p99Ms.toFixed(1) };
    });

    // Traces
    const hottest = [...TOPOLOGY.nodes].sort((a, b) => totalSev.get(b.id) - totalSev.get(a.id)).slice(0, 2);
    const sampleTraces = [];
    for (const leaf of hottest) {
      const traceId = `tr-${String(tick).padStart(4, '0')}-${this.rng.nextHex(6)}`;
      const chain = walkFromEdge(leaf.id);
      for (let i = 0; i < chain.length; i++) {
        const svc = chain[i];
        const target = i + 1 < chain.length ? chain[i + 1] : null;
        const m = mById.get(svc);
        const statusCode = m.errorRate > 0.08 ? 503 : (m.p99Ms > nodeBy.get(svc).baseP99Ms * 3 ? 504 : 200);
        sampleTraces.push({ traceId, spanId: `sp-${this.rng.nextHex(6)}`, tick, serviceId: svc, targetServiceId: target, durationMs: m.p99Ms, statusCode });
      }
    }

    // Anomaly detection
    const traceBySvc = new Map();
    for (const sp of sampleTraces) if (!traceBySvc.has(sp.serviceId)) traceBySvc.set(sp.serviceId, sp.traceId);
    const tickAlerts = [];
    for (const m of metrics) {
      const n = nodeBy.get(m.serviceId);
      const tid = traceBySvc.get(m.serviceId) ?? `tr-${String(tick).padStart(4, '0')}-${m.serviceId.slice(0, 4)}`;
      const ps = this.p99Stats.get(m.serviceId);
      const es = this.errStats.get(m.serviceId);
      const ss = this.satStats.get(m.serviceId);
      const zp = ps.z(m.p99Ms), ze = es.z(m.errorRate), zs = ss.z(m.saturation);
      let anom = false;
      if (zp >= 4 && m.p99Ms >= n.baseP99Ms * 1.9) { anom = true; tickAlerts.push({ alertId: `al-${String(++this.alertSeq).padStart(5, '0')}`, tick, serviceId: m.serviceId, kind: 'LatencySpike', severity: zp >= 9 ? 'Critical' : 'Warn', metricValue: m.p99Ms, baselineValue: +ps.mean().toFixed(2), zScore: +zp.toFixed(2), sampleTraceId: tid }); }
      if (ze >= 4 && m.errorRate >= Math.max(0.025, n.baseErrorRate * 5)) { anom = true; tickAlerts.push({ alertId: `al-${String(++this.alertSeq).padStart(5, '0')}`, tick, serviceId: m.serviceId, kind: 'ErrorRateBurst', severity: m.errorRate >= 0.08 ? 'Critical' : 'Warn', metricValue: m.errorRate, baselineValue: +es.mean().toFixed(4), zScore: +ze.toFixed(2), sampleTraceId: tid }); }
      if (zs >= 3.8 && m.saturation >= Math.max(0.58, n.baseSaturation + 0.18)) { anom = true; tickAlerts.push({ alertId: `al-${String(++this.alertSeq).padStart(5, '0')}`, tick, serviceId: m.serviceId, kind: 'SaturationHigh', severity: m.saturation >= 0.78 ? 'Critical' : 'Warn', metricValue: m.saturation, baselineValue: +ss.mean().toFixed(3), zScore: +zs.toFixed(2), sampleTraceId: tid }); }
      if (m.queueDepth >= 180) { anom = true; tickAlerts.push({ alertId: `al-${String(++this.alertSeq).padStart(5, '0')}`, tick, serviceId: m.serviceId, kind: 'QueueBacklog', severity: m.queueDepth >= 600 ? 'Critical' : 'Warn', metricValue: m.queueDepth, baselineValue: 15, zScore: +(m.queueDepth / 40).toFixed(2), sampleTraceId: tid }); }
      if (!anom) { ps.push(m.p99Ms); es.push(m.errorRate); ss.push(m.saturation); }
    }

    // Correlation & Root-cause ranking
    this.windowAlerts = this.windowAlerts.filter((a) => tick - a.tick <= 20);
    if (tickAlerts.length > 0) {
      this.quietTicks = 0;
      if (!this.activeIncId) { this.activeIncId = `INC-${String(++this.incSeq).padStart(4, '0')}`; this.openedTick = tick; this.cumRaw = 0; }
      this.windowAlerts.push(...tickAlerts);
      this.cumRaw += tickAlerts.length;
      const candidates = this.rankRootCause(this.windowAlerts);
      const affected = [...new Set(this.windowAlerts.map((a) => a.serviceId))].sort();
      const comp = this.cumRaw > 1 ? +(1 - 1 / this.cumRaw).toFixed(4) : 0;
      const top = candidates[0];
      const rootNode = nodeBy.get(top.serviceId);
      const peak = this.windowAlerts.filter((a) => a.serviceId === top.serviceId).sort((a, b) => b.zScore - a.zScore)[0] || this.windowAlerts[0];
      const chain = top.causalPath.map((id) => nodeBy.get(id).displayName).join(' → ');
      const rb = RUNBOOKS[top.serviceId] || {
        tr: [`${rootNode.displayName} son deploy/konfigürasyon değişikliğini kontrol et.`, `${rootNode.displayName} bellek/CPU profilini al.`, 'Hata oranı %1 altına inene kadar trafik kısıtla.'],
        en: [`Check recent releases/config on ${rootNode.displayName} and roll back if correlated.`, `Capture CPU/heap profile on ${rootNode.displayName}.`, 'Enable bounded load shedding until error rate drops below 1%.']
      };
      this.activeIncident = {
        incidentId: this.activeIncId,
        openedTick: this.openedTick,
        updatedTick: tick,
        isActive: true,
        rawAlertCount: this.cumRaw,
        compressionRatio: comp,
        affectedServices: affected,
        candidates,
        primaryRootCause: top.serviceId,
        postmortemTr: `Olay ${this.activeIncId} (t=${this.openedTick}..${tick}): ${this.cumRaw} ham alarm tek olaya sıkıştırıldı (%${(comp * 100).toFixed(1)} gürültü azaltma). Birincil kök neden: ${rootNode.displayName} (güven %${(top.confidence * 100).toFixed(1)}; z-skoru ${peak.zScore.toFixed(1)}). Yayılım zinciri: ${chain}. Kanıt izleri: [${top.evidenceTraceIds.slice(0, 3).join(', ')}].`,
        postmortemEn: `Incident ${this.activeIncId} (t=${this.openedTick}..${tick}): ${this.cumRaw} raw alerts compressed into 1 incident (${(comp * 100).toFixed(1)}% noise reduction). Primary root cause: ${rootNode.displayName} (${(top.confidence * 100).toFixed(1)}% confidence; z=${peak.zScore.toFixed(1)}). Propagation path: ${chain}. Evidence traces: [${top.evidenceTraceIds.slice(0, 3).join(', ')}].`,
        runbookTr: rb.tr,
        runbookEn: rb.en
      };
    } else if (this.activeIncident) {
      this.quietTicks++;
      if (this.quietTicks >= 6) {
        this.activeIncident = null;
        this.activeIncId = null;
        this.windowAlerts = [];
        this.cumRaw = 0;
      }
    }

    const hash = this.hashState(tick, metrics, tickAlerts, this.activeIncident);
    const snap = { tick, metrics, edgeTraffic, tickAlerts, sampleTraces, activeFaults, activeIncident: this.activeIncident, stateHash: hash };
    this.history.push(snap);
    if (this.history.length > this.capacity) this.history.shift();
    return snap;
  }

  rankRootCause(alerts) {
    const bySvc = new Map();
    for (const a of alerts) { if (!bySvc.has(a.serviceId)) bySvc.set(a.serviceId, []); bySvc.get(a.serviceId).push(a); }
    const affected = new Set(bySvc.keys());
    const earliest = Math.min(...alerts.map((a) => a.tick));
    const firstTick = new Map();
    const direct = new Map();
    for (const [svc, list] of bySvc) {
      firstTick.set(svc, Math.min(...list.map((a) => a.tick)));
      const peakZ = Math.max(...list.map((a) => a.zScore));
      const avgZ = list.reduce((s, a) => s + a.zScore, 0) / list.length;
      const crits = list.filter((a) => a.severity === 'Critical').length;
      const kinds = new Set(list.map((a) => a.kind)).size;
      direct.set(svc, Math.tanh(peakZ / 22) * 0.45 + Math.tanh(avgZ / 14) * 0.25 + Math.min(1, crits / 6) * 0.15 + (kinds / 4) * 0.15);
    }
    const raw = [];
    for (const [svc, list] of bySvc) {
      const mf = firstTick.get(svc), md = direct.get(svc);
      const lead = mf === earliest ? 1 : Math.exp(-(mf - earliest) * 0.75);
      const deps = depsBy.get(svc);
      let upPen = 0;
      for (const d of deps) {
        if (!affected.has(d.to)) continue;
        const df = firstTick.get(d.to), dd = direct.get(d.to);
        if (df < mf) upPen = Math.max(upPen, 0.85 * d.weight + 0.15 * dd);
        else if (df === mf) {
          const ratio = dd / Math.max(0.05, md);
          if (ratio >= 0.75) upPen = Math.max(upPen, 0.65 * d.weight * Math.min(1.2, ratio));
        }
      }
      const callers = callersBy.get(svc);
      const totW = callers.reduce((s, c) => s + c.weight, 0);
      let affW = 0;
      for (const c of callers) {
        if (!affected.has(c.from)) continue;
        affW += firstTick.get(c.from) >= mf ? c.weight : c.weight * 0.35;
      }
      const impact = totW > 0 ? affW / totW : 0.35;
      const cleanBottom = deps.every((d) => !affected.has(d.to)) ? 0.28 : 0;
      const score = Math.max(0.01, 0.30 * md + 0.32 * lead + 0.24 * impact + cleanBottom - 0.62 * upPen);
      raw.push({ svc, score, md, upPen, impact, lead, list });
    }
    raw.sort((a, b) => b.score - a.score || firstTick.get(a.svc) - firstTick.get(b.svc));
    const top3 = raw.slice(0, 3);
    const maxS = top3[0].score;
    const exps = top3.map((c) => Math.exp((c.score - maxS) * 4.5));
    const sumE = exps.reduce((a, b) => a + b, 0);
    return top3.map((c, i) => ({
      serviceId: c.svc,
      confidence: +Math.min(0.99, Math.max(0.01, exps[i] / sumE)).toFixed(3),
      directAnomalyScore: +c.md.toFixed(3),
      upstreamPenalty: +c.upPen.toFixed(3),
      downstreamImpactScore: +c.impact.toFixed(3),
      temporalLeadScore: +c.lead.toFixed(3),
      causalPath: buildImpactChain(c.svc, affected),
      supportingAlertIds: c.list.slice(0, 6).map((a) => a.alertId),
      evidenceTraceIds: [...new Set(c.list.map((a) => a.sampleTraceId))].slice(0, 4)
    }));
  }

  hashState(tick, metrics, alerts, inc) {
    let h = 2166136261n;
    const mix = (n) => { h ^= BigInt(Math.trunc(n) & 0xFFFFFFFF); h = (h * 16777619n) & 0xFFFFFFFFFFFFn; };
    mix(tick);
    for (const m of metrics) { mix(m.p99Ms * 100); mix(m.errorRate * 10000); mix(m.queueDepth); }
    mix(alerts.length);
    if (inc) mix(inc.rawAlertCount);
    return h.toString();
  }
}

export function runClientBenchmark(seedsPerScenario = 3) {
  const t0 = performance.now();
  const trials = [];
  let totalSamples = 0;
  let totalRawAlerts = 0;

  for (const sc of SCENARIOS) {
    for (let s = 0; s < seedsPerScenario; s++) {
      const rt = new LocalNobetRuntime(1000 + s * 7919 + sc.id.length * 31, 60);
      const startTick = rt.tick + 1;
      rt.faults = [{ faultId: 'b', scenarioId: sc.id, targetServiceId: sc.targetServiceId, kind: sc.faultKind, startTick, durationTicks: sc.durationTicks, intensity: sc.intensity, titleTr: sc.titleTr, titleEn: sc.titleEn }];
      let firstDet = null;
      let finalInc = null;
      for (let i = 0; i < 25; i++) {
        const snap = rt.step();
        totalSamples += snap.metrics.length + snap.edgeTraffic.length + snap.sampleTraces.length;
        if (snap.activeIncident) { if (firstDet === null) firstDet = snap.tick; finalInc = snap.activeIncident; }
      }
      const top1 = finalInc?.primaryRootCause ?? null;
      const top1Hit = top1 === sc.targetServiceId;
      const top3Hit = !!(finalInc && finalInc.candidates.some((c) => c.serviceId === sc.targetServiceId));
      const rawAlerts = finalInc?.rawAlertCount ?? 0;
      totalRawAlerts += rawAlerts;
      trials.push({
        scenarioId: sc.id,
        expectedRoot: sc.targetServiceId,
        seed: s,
        top1Hit,
        top3Hit,
        predictedTop1: top1,
        top1Confidence: finalInc?.candidates[0]?.confidence ?? 0,
        mttdTicks: firstDet !== null ? Math.max(0, firstDet - startTick) : 25,
        rawAlerts,
        compressionRatio: finalInc?.compressionRatio ?? 0
      });
    }
  }
  const elapsed = Math.max(0.001, (performance.now() - t0) / 1000);
  const top1Hits = trials.filter((t) => t.top1Hit).length;
  const top3Hits = trials.filter((t) => t.top3Hit).length;
  return {
    scenariosCount: SCENARIOS.length,
    seedsPerScenario,
    totalTrials: trials.length,
    top1Hits,
    top3Hits,
    top1Accuracy: top1Hits / trials.length,
    top3Accuracy: top3Hits / trials.length,
    meanMttdTicks: trials.reduce((a, b) => a + b.mttdTicks, 0) / trials.length,
    meanCompressionRatio: trials.reduce((a, b) => a + b.compressionRatio, 0) / trials.length,
    totalRawAlerts,
    eventsPerSecond: Math.round(totalSamples / elapsed),
    trials
  };
}
