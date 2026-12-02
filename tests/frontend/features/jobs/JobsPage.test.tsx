import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import type { Job } from "@/api/client";
import { fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";
import { JobsPage } from "@/features/jobs/JobsPage";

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

describe("jobs page", () => {
  it("UI-040.a removes a retried dead job from the Dead filter", async () => {
    let retried = false;
    const backend = fakeBackend({
      "GET /api/t/perfume/jobs": ({ url }) => {
        const job = { ...deadJob, status: retried ? ("Pending" as const) : ("Dead" as const) };
        const status = url.searchParams.get("status");
        return { body: !status || status === job.status ? [job] : [] };
      },
      "POST /api/t/perfume/jobs/:id/retry": () => {
        retried = true;
        return { status: 202 };
      },
    });
    renderWithApi(<JobsPage />, backend);
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: "Dead" }));
    expect(await screen.findByText("Channel Viber is not configured")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /retry/i }));

    await expect.poll(() => screen.queryByText("send_reply")).toBeNull();
    expect(backend.calls.some((c) => c.method === "POST" && c.path === "/api/t/perfume/jobs/j1/retry")).toBe(true);
  });
});
