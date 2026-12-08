import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Job } from "@/api/client";
import { JobsPage } from "@/features/jobs/JobsPage";
import { KnowledgePage } from "@/features/knowledge/KnowledgePage";
import { fakeBackend, me, operatorMe, renderWithApi } from "@tests/helpers/fakeApi";

const deadJob: Job = {
  id: "j1",
  type: "send_reply",
  payload: "{}",
  status: "Dead",
  runAt: "2026-11-19T10:00:00Z",
  attempts: 5,
  maxAttempts: 5,
  lockedBy: null,
  lockedUntil: null,
  lastError: "Channel Viber is not configured",
  createdAt: "2026-11-19T09:00:00Z",
  completedAt: null,
  traceParent: null,
};

const routes = {
  "GET /api/t/perfume/knowledge/status": () => ({ body: { chunkCount: 12, sources: [] } }),
  "GET /api/t/perfume/knowledge/documents": () => ({
    body: [{ id: "d1", fileName: "faq.md", title: "FAQ", sizeBytes: 100, contentHash: "h", createdAt: "2026-11-19T10:00:00Z", updatedAt: "2026-11-19T10:00:00Z" }],
  }),
  "GET /api/t/perfume/jobs": () => ({ body: [deadJob] }),
};

describe("role-aware actions", () => {
  it("AUTH-043.a hides the TenantAdmin actions from an Operator", async () => {
    renderWithApi(<KnowledgePage />, fakeBackend(routes), "/t/perfume/knowledge", operatorMe);

    expect(await screen.findByText("faq.md")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /sync now/i })).toBeNull();
    expect(screen.queryByRole("button", { name: /full re-index/i })).toBeNull();
    expect(screen.queryByRole("button", { name: /upload/i })).toBeNull();
    expect(screen.queryByRole("button", { name: "Delete faq.md" })).toBeNull();
    expect(screen.getByRole("button", { name: "Download faq.md" })).toBeInTheDocument();
  });

  it("AUTH-043.a hides job Retry from an Operator", async () => {
    renderWithApi(<JobsPage />, fakeBackend(routes), "/t/perfume/jobs", operatorMe);

    expect(await screen.findByText("Channel Viber is not configured")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /retry/i })).toBeNull();
  });

  it("AUTH-043.a shows the TenantAdmin actions to a TenantAdmin", async () => {
    const admin = me({ isSuperAdmin: false, tenants: [{ id: "perfume", role: "TenantAdmin" }] });
    renderWithApi(<KnowledgePage />, fakeBackend(routes), "/t/perfume/knowledge", admin);

    expect(await screen.findByText("faq.md")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /sync now/i })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /upload/i })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Delete faq.md" })).toBeInTheDocument();
  });
});
