# ADR 0002 — Graph-first causal ranking instead of LLM-only triage

## Context
Dumping 300 raw alerts into an LLM prompt is expensive, non-deterministic, slow during an outage, and prone to citing services or trace IDs that do not exist.

## Decision
- Perform all anomaly detection, sliding-window alert compression, and root-cause ranking deterministically in C# (`RootCauseRanker.cs`) using four inspectable terms:
  1. `DirectAnomalyScore` (z-score magnitude and distinct failing signal kinds),
  2. `TemporalLeadScore` (earliest onset in the correlation window),
  3. `DownstreamImpactScore` (weighted fraction of callers degraded at or after onset),
  4. `UpstreamPenalty` (penalty when a downstream dependency is already degraded at or before this node) + `cleanBottomBonus`.
- Generate the postmortem text deterministically from the ranked evidence (`EvidencePostmortem.cs`), citing only real `alertId` and `traceId` values present in the window.

## Consequence
The engine operates offline at ~90k samples/sec with zero external API latency or hallucination risk. An LLM can optionally polish the structured evidence downstream without ever owning the root-cause decision.
