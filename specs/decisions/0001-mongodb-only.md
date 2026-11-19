# 0001 — MongoDB as the only infrastructure

- Status: accepted
- Date: 2026-11

## Context

We need message storage, vector search, full-text search, a job queue, distributed locks and change notifications.
Typical stacks add Redis (cache, locks, vectors) and RabbitMQ (queue).

## Decision

Use MongoDB 8.3+ Community with `mongot` for everything:
vector and text search via search indexes, jobs as documents claimed with `findOneAndUpdate`, leases via upsert
with a unique key, change streams for realtime. No Redis, no message broker.

## Consequences

- One service to run, back up and secure; free for dev and self-hosting (Docker images).
- Requires a replica set (transactions, change streams) and `mongot` 1.70+.
- Job throughput is limited to what polling a collection allows — fine for support volumes; revisit if we need thousands of jobs per second.
