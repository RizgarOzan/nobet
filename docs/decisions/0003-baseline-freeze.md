# ADR 0003 — Freezing rolling baselines during active anomalies

## Context
A naive 30-second sliding average/standard-deviation detector adapts to a sustained outage: after 15–20 seconds of elevated latency, the abnormal state becomes the "new normal", z-scores drop below threshold, and the incident closes prematurely while the system is still broken.

## Decision
In `AnomalyDetector.cs`, a service's rolling baseline windows (`p99`, `errorRate`, `saturation`) only call `Push(value)` when the current tick did **not** trigger an anomaly on that service.

## Consequence
Prolonged outages stay pinned as active incidents until the service genuinely recovers back toward its healthy baseline. The trade-off is that a deliberate permanent shift (e.g. a permanent traffic doubling) would require an explicit baseline reset or slow-drift detector in production.
