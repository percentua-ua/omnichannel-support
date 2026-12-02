---
title: Jobs and coordination
prefix: JOB
status: implemented
version: 6
---

# Jobs and coordination

## Purpose

Durable background work and cross-instance coordination on MongoDB, without a message broker.

## Requirements

### Jobs

- **JOB-001** A job shall be stored with type, JSON payload, status (`Pending`, `Running`, `Done`, `Dead`), run time, attempts and max attempts. It can be enqueued inside the caller's transaction.
- **JOB-002** Workers shall claim the oldest due job atomically; a `Running` job whose lock expired (crashed worker) can be claimed again.
- **JOB-003** On failure, a job shall be retried after `5 s × 2^(attempt−1)`, capped at 10 minutes. When attempts reach max attempts, or the handler reports a permanent failure (CHN-064), it becomes `Dead` and the handler's dead-letter callback runs once.
- **JOB-004** Each handler declares a timeout; an attempt exceeding it counts as a failure. Each job's lock lasts its own handler's timeout + 30 s, set right after the claim, so a crashed short job is retried soon.
- **JOB-005** `Done` jobs shall be deleted after 7 days; `Dead` jobs are kept until retried.
- **JOB-006** A `Dead` job shall be retryable (status `Pending`, attempts reset).
- **JOB-007** Jobs shall be queued in, claimed from and processed within one tenant's database; the worker runs one loop per tenant, so one tenant's long jobs never hold up another's; the jobs API (`/api/t/{tenantId}/jobs`) lists and retries only that tenant's jobs ([TEN-050](../tenancy/spec.md)).

### Locks

- **JOB-010** A named lock shall be acquired or renewed atomically by its owner and fail while another owner holds an unexpired lock. Locks live in the tenant's database, so each tenant has its own lock of a given name. Used by: `knowledge-sync-startup`.

## Acceptance criteria

- **JOB-003.a** Attempts 1, 2, 3, 20 back off 5 s, 10 s, 20 s, 600 s.
- **JOB-003.b** Given max attempts 5, when the 5th attempt fails, then status is `Dead` and `OnDeadAsync` ran once.
- **JOB-004.a** Given handlers with timeouts 60 s (`send_reply`) and 30 min (`knowledge_sync`), when a `send_reply` job is claimed, then it runs with a lock that ends 90 s after the claim.
- **JOB-007.a** Given a dead job in `bags`, then `GET /api/t/perfume/jobs?status=Dead` doesn't list it and `POST /api/t/perfume/jobs/{id}/retry` returns 409 (as for any job that isn't a dead job of this tenant) while the job stays `Dead` in `bags`.
- **JOB-010.a** Given owner A holds lock L for 60 s, when owner B tries to acquire L, then it fails; after expiry B succeeds.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| JOB-001..006 | `Jobs/JobQueue.cs`, `Jobs/JobWorker.cs`, `Jobs/IJobHandler.cs` | `JobQueueTests` (backoff) |
| JOB-007 | `Core/Jobs/JobWorker.cs` (one loop per tenant), `DataLayer/Mongo/MongoContext.cs`, `Api/Controllers/JobsController.cs` | `TenancyTests.Another_tenant_neither_lists_nor_retries_a_dead_job`, `JobWorkerTenantTests.A_slow_job_of_one_tenant_does_not_block_another_tenant` |
| JOB-010 | `DataLayer/Repositories/LockRepository.cs` (`ILockRepository`) | `LockRepositoryTests` |

## Open questions

- Integration tests against `mongodb-atlas-local` (Testcontainers) for claim/lock races.
