using System.Globalization;
using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Engine;

/// <summary>
/// Deterministic, zero-hallucination evidence postmortem and runbook generator.
/// Every claim cites concrete alert IDs, trace IDs, tick numbers and measured z-scores.
/// Works 100% offline with no LLM dependency; an optional LLM summariser can consume
/// the same structured evidence downstream.
/// </summary>
public static class EvidencePostmortem
{
    public static (string Tr, string En, IReadOnlyList<string> RunbookTr, IReadOnlyList<string> RunbookEn) Build(
        ServiceTopology topology,
        string incidentId,
        int openedTick,
        int updatedTick,
        int totalRawAlerts,
        IReadOnlyList<RawAlert> windowAlerts,
        IReadOnlyList<RootCauseCandidate> candidates)
    {
        if (candidates.Count == 0)
            return ("", "", [], []);

        var top = candidates[0];
        var rootNode = topology.GetNode(top.ServiceId);
        var rootAlerts = windowAlerts.Where(a => a.ServiceId == top.ServiceId).ToList();
        var peakAlert = rootAlerts.OrderByDescending(a => a.ZScore).FirstOrDefault()
                        ?? windowAlerts.OrderByDescending(a => a.ZScore).First();

        string chain = string.Join(" → ", top.CausalPath.Select(id => topology.GetNode(id).DisplayName));
        string traces = top.EvidenceTraceIds.Count > 0 ? string.Join(", ", top.EvidenceTraceIds.Take(3)) : peakAlert.SampleTraceId;
        string alerts = top.SupportingAlertIds.Count > 0 ? string.Join(", ", top.SupportingAlertIds.Take(4)) : peakAlert.AlertId;
        string pct = (top.Confidence * 100.0).ToString("0.0", CultureInfo.InvariantCulture);
        string compression = totalRawAlerts > 1
            ? ((1.0 - 1.0 / totalRawAlerts) * 100.0).ToString("0.0", CultureInfo.InvariantCulture)
            : "0.0";

        string metricTextTr = FormatMetricTr(peakAlert);
        string metricTextEn = FormatMetricEn(peakAlert);

        string tr =
            $"Olay {incidentId} (t={openedTick}..{updatedTick}): {totalRawAlerts} ham alarm tek olaya sıkıştırıldı (%{compression} gürültü azaltma). " +
            $"Birincil kök neden: {rootNode.DisplayName} (güven %{pct}; z-skoru {peakAlert.ZScore.ToString("0.0", CultureInfo.InvariantCulture)}, {metricTextTr}). " +
            $"Yayılım zinciri: {chain}. " +
            $"Kanıt izleri: [{traces}] · destekleyen alarmlar: [{alerts}].";

        string en =
            $"Incident {incidentId} (t={openedTick}..{updatedTick}): {totalRawAlerts} raw alerts compressed into 1 incident ({compression}% noise reduction). " +
            $"Primary root cause: {rootNode.DisplayName} ({pct}% confidence; z={peakAlert.ZScore.ToString("0.0", CultureInfo.InvariantCulture)}, {metricTextEn}). " +
            $"Propagation path: {chain}. " +
            $"Evidence traces: [{traces}] · supporting alerts: [{alerts}].";

        var (rbTr, rbEn) = RunbooksFor(top.ServiceId, rootNode.DisplayName);
        return (tr, en, rbTr, rbEn);
    }

    private static string FormatMetricTr(RawAlert a) => a.Kind switch
    {
        AlertKind.LatencySpike => string.Create(CultureInfo.InvariantCulture, $"p99 gecikme {a.MetricValue:0.0} ms (taban {a.BaselineValue:0.0} ms)"),
        AlertKind.ErrorRateBurst => string.Create(CultureInfo.InvariantCulture, $"hata oranı %{(a.MetricValue * 100):0.0} (taban %{(a.BaselineValue * 100):0.00})"),
        AlertKind.SaturationHigh => string.Create(CultureInfo.InvariantCulture, $"doygunluk %{(a.MetricValue * 100):0} (taban %{(a.BaselineValue * 100):0})"),
        AlertKind.QueueBacklog => string.Create(CultureInfo.InvariantCulture, $"kuyruk birikimi {a.MetricValue:0} iş"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{a.Kind} = {a.MetricValue}")
    };

    private static string FormatMetricEn(RawAlert a) => a.Kind switch
    {
        AlertKind.LatencySpike => string.Create(CultureInfo.InvariantCulture, $"p99 latency {a.MetricValue:0.0} ms (baseline {a.BaselineValue:0.0} ms)"),
        AlertKind.ErrorRateBurst => string.Create(CultureInfo.InvariantCulture, $"error rate {(a.MetricValue * 100):0.0}% (baseline {(a.BaselineValue * 100):0.00}%)"),
        AlertKind.SaturationHigh => string.Create(CultureInfo.InvariantCulture, $"saturation {(a.MetricValue * 100):0}% (baseline {(a.BaselineValue * 100):0}%)"),
        AlertKind.QueueBacklog => string.Create(CultureInfo.InvariantCulture, $"queue depth {a.MetricValue:0} jobs"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{a.Kind} = {a.MetricValue}")
    };

    private static (IReadOnlyList<string> Tr, IReadOnlyList<string> En) RunbooksFor(string serviceId, string displayName) => serviceId switch
    {
        "pg-primary" => (
            [
                "pg_stat_activity ve pg_locks üzerinden uzun bekleyen sorguları ve kilit sahibini kontrol et.",
                "Bağlantı havuzu doygunluğunu doğrula; PgBouncer/havuz sınırını ve statement_timeout değerini denetle.",
                "Kilit yaratan toplu işi sonlandır (pg_terminate_backend) ve Order/Billing p99 düşüşünü 60 sn izle."
            ],
            [
                "Inspect pg_stat_activity and pg_locks for blocking PIDs and long-running transactions.",
                "Check connection pool saturation, PgBouncer queue wait time and statement_timeout.",
                "Terminate the blocking batch PID (pg_terminate_backend) and verify Order/Billing p99 recovery."
            ]),
        "pg-replica" => (
            [
                "pg_stat_replication üzerinden WAL gecikmesini (replay_lag) ölç.",
                "Ağır okuma/raporlama sorgularını geçici olarak durdur veya zaman aşımına al.",
                "Gerekirse Billing/Auth kritik okumalarını kısa süreliğine diğer okuma düğümüne yönlendir."
            ],
            [
                "Measure WAL replay_lag via pg_stat_replication on primary and replica.",
                "Cancel or throttle heavy analytical queries saturating the read replica.",
                "Fail over latency-sensitive Billing/Auth reads to standby replica if lag exceeds SLO."
            ]),
        "redis-cache" => (
            [
                "INFO stats / memory ile eviction oranını ve maxmemory doluluğunu kontrol et.",
                "Aynı anda düşen oturum/tarife anahtarlarına TTL jitter ve singleflight koruması uygula.",
                "Auth ve Billing için devre kesici (circuit breaker) eşiklerini doğrulayıp DB'yi koru."
            ],
            [
                "Check INFO stats and memory for eviction storms and maxmemory ceiling.",
                "Enable singleflight coalescing and TTL jitter on hot session/tariff keys.",
                "Verify Auth and Billing circuit breakers to stop stampede load reaching Postgres."
            ]),
        "smsc-router" => (
            [
                "Operatör SMPP/HTTP yanıtlarında 429/503 oranını ve Retry-After başlığını kontrol et.",
                "Kanal hız limitini operatör tavanına çek; düşük öncelikli kampanya SMS'lerini duraklat.",
                "Yedek operatör rotasına (failover carrier) trafik kaydır ve Notif Worker kuyruk erimesini izle."
            ],
            [
                "Inspect carrier SMPP/HTTP 429/503 rates and Retry-After headers.",
                "Clamp channel token bucket and pause low-priority marketing traffic to protect OTP/alerts.",
                "Shift outbound traffic to secondary carrier route and monitor Notif Worker queue drain."
            ]),
        "payment-gw" => (
            [
                "Harici POS/banka uç noktası gecikme ve 503 oranlarını sağlık panosundan doğrula.",
                "Order Service tarafında idempotency anahtarıyla güvenli yeniden deneme ve devre kesiciyi aç.",
                "İkincil ödeme sağlayıcıya kademeli (%25 → %100) yönlendirme yap."
            ],
            [
                "Verify acquiring bank / POS endpoint 503s and TCP handshake latency.",
                "Confirm Order Service circuit breaker and idempotency keys prevent double charges.",
                "Shift checkout traffic gradually (25% → 100%) to the standby payment provider."
            ]),
        "edge-gateway" => (
            [
                "WAF, DNS çözümleyici ve upstream bağlantı havuzu metriklerini kontrol et.",
                "Anormal kaynak IP / ASN trafiğini hız limitine al; son 30 dakikadaki yönlendirme/TLS değişikliğini geri al.",
                "Sağlıklı bölgeye (edge PoP) DNS ağırlık kaydırması uygula."
            ],
            [
                "Check WAF drop counters, DNS resolver failures and upstream socket pools.",
                "Rate-limit anomalous source ASNs or roll back recent ingress/TLS config changes.",
                "Shift DNS weights toward healthy edge PoPs and verify client 5xx drop."
            ]),
        _ => (
            [
                $"{displayName} son deploy/konfigürasyon değişikliğini kontrol et; regresyon varsa canary sürümü geri al.",
                $"{displayName} bellek, CPU ve thread havuzu profilini al; dış bağımlılık zaman aşımlarını doğrula.",
                "Trafiği kademeli kısıp (load shedding) hata oranı %1 altına inene kadar izle."
            ],
            [
                $"Check recent releases/config changes on {displayName} and roll back canary if correlated.",
                $"Capture heap/CPU/thread profile on {displayName} and verify downstream timeouts.",
                "Enable bounded load shedding until error rate returns below 1%."
            ])
    };
}
