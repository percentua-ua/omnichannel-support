---
title: Jobs and coordination
prefix: JOB
status: implemented
version: 2
---

# Jobs and coordination

## Purpose

Durable background work and cross-instance coordination on MongoDB, without a message broker.

## Requirements

### Jobs

- **JOB-001** A job shall be stored with type, JSON payload, status (`Pending`, `Running`, `Done`, `Dead`), run time, attempts and max attempts. It can be enqueued inside the caller's transaction.
- **JOB-002** Workers shall claim the oldest due job atomically; a `Running` job whose lease expired (crashed worker) can be claimed again.
- **JOB-003** On failure, a job shall be retried after `5 s × 2^(attempt−1)`, capped at 10 minutes. When attempts reach max attempts, or the handler reports a permanent failure (CHN-064), it becomes `Dead` and the handler's dead-letter callback runs once.
- **JOB-004** Each handler declares a timeout; an attempt exceeding it counts as a failure. The lease is the longest handler timeout + 30 s.
- **JOB-005** `Done` jobs shall be deleted after 7 days; `Dead` jobs are kept until retried.
- **JOB-006** A `Dead` job shall be retryable (status `Pending`, attempts reset).

### Leases

- **JOB-010** A named lease shall be acquired or renewed atomically by its owner and fail while another owner holds an unexpired lease. Used by: `telegram-poller`, `knowledge-sync-scheduler`.

## Acceptance criteria

- **JOB-003.a** Attempts 1, 2, 3, 20 back off 5 s, 10 s, 20 s, 600 s.
- **JOB-003.b** Given max attempts 5, when the 5th attempt fails, then status is `Dead` and `OnDeadAsync` ran once.
- **JOB-010.a** Given owner A holds lease L for 60 s, when owner B tries to acquire L, then it fails; after expiry B succeeds.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| JOB-001..006 | `Jobs/JobQueue.cs`, `Jobs/JobWorker.cs`, `Jobs/IJobHandler.cs` | `JobQueueTests` (backoff) |
| JOB-010 | `DataLayer/Repositories/LeaseRepository.cs` (`ILeaseRepository`) | — |

## Open questions

- Integration tests against `mongodb-atlas-local` (Testcontainers) for claim/lease races.
