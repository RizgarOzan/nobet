namespace Nobet.Core.Telemetry;

public enum AlertKind
{
    LatencySpike,
    ErrorRateBurst,
    SaturationHigh,
    QueueBacklog
}

public enum AlertSeverity
{
    Warn,
    Critical
}

public enum FaultKind
{
    DbLockContention,
    ConnectionPoolExhaustion,
    CacheStampede,
    DnsPacketLoss,
    BadDeployRegression,
    ProviderOutage503,
    RateLimit429Storm,
    MemoryLeakOom,
    ReplicationLag,
    TlsHandshakeFailure,
    DeadlockBurst,
    FlashSaleOverload
}

public sealed record ServiceMetricSample(
    int Tick,
    DateTimeOffset TimestampUtc,
    string ServiceId,
    double Rps,
    double P50Ms,
    double P99Ms,
    double ErrorRate,
    double Saturation,
    int QueueDepth,
    double HealthScore);

public sealed record TraceSpan(
    string TraceId,
    string SpanId,
    string? ParentSpanId,
    int Tick,
    string ServiceId,
    string? TargetServiceId,
    double DurationMs,
    int StatusCode,
    string? ErrorReason);

public sealed record RawAlert(
    string AlertId,
    int Tick,
    string ServiceId,
    AlertKind Kind,
    AlertSeverity Severity,
    double MetricValue,
    double BaselineValue,
    double ZScore,
    string SampleTraceId);

public sealed record FaultInjection(
    string FaultId,
    string ScenarioId,
    string TargetServiceId,
    FaultKind Kind,
    int StartTick,
    int DurationTicks,
    double Intensity,
    string TitleTr,
    string TitleEn)
{
    public bool IsActiveAt(int tick) => tick >= StartTick && tick < StartTick + DurationTicks;
}

public sealed record RootCauseCandidate(
    string ServiceId,
    double Confidence,
    double DirectAnomalyScore,
    double UpstreamPenalty,
    double DownstreamImpactScore,
    double TemporalLeadScore,
    IReadOnlyList<string> CausalPath,
    IReadOnlyList<string> SupportingAlertIds,
    IReadOnlyList<string> EvidenceTraceIds);

public sealed record CorrelatedIncident(
    string IncidentId,
    int OpenedTick,
    int UpdatedTick,
    bool IsActive,
    int RawAlertCount,
    double CompressionRatio,
    IReadOnlyList<string> AffectedServices,
    IReadOnlyList<RootCauseCandidate> Candidates,
    string PrimaryRootCause,
    string PostmortemTr,
    string PostmortemEn,
    IReadOnlyList<string> RunbookTr,
    IReadOnlyList<string> RunbookEn);

public sealed record EdgeTrafficSample(
    string From,
    string To,
    double Rps,
    double ErrorRate,
    double LatencyMs);

public sealed record TickSnapshot(
    int Tick,
    DateTimeOffset TimestampUtc,
    IReadOnlyList<ServiceMetricSample> Metrics,
    IReadOnlyList<EdgeTrafficSample> EdgeTraffic,
    IReadOnlyList<RawAlert> TickAlerts,
    IReadOnlyList<TraceSpan> SampleTraces,
    IReadOnlyList<FaultInjection> ActiveFaults,
    CorrelatedIncident? ActiveIncident,
    ulong StateHash);
