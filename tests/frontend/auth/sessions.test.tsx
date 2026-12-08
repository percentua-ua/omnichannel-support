import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { Session } from "@/api/client";
import { App } from "@/App";
import { fakeBackend, me, renderWithApi, systemStatus, tenants } from "@tests/helpers/fakeApi";

vi.mock("@/realtime/useInboxEvents", () => ({ useInboxEvents: () => "live" }));

const session = (overrides: Partial<Session>): Session => ({
  id: "s1",
  email: "operator@example.test",
  name: "Invented Operator",
  createdAt: "2026-12-01T09:00:00Z",
  lastUsedAt: "2026-12-01T09:30:00Z",
  expiresAt: "2026-12-08T09:00:00Z",
  userAgent: "Firefox",
  ...overrides,
});

describe("sessions page", () => {
  it("AUTH-046.a lets a SuperAdmin revoke a session or every session of a user", async () => {
    const backend = fakeBackend({
      "GET /api/tenants": () => ({ body: tenants }),
      "GET /api/tenants/:id/icon": () => ({ text: "<svg/>" }),
      "GET /api/auth/sessions": () => ({ body: [session({ id: "s1" }), session({ id: "s2", email: "manager@example.test" })] }),
      "DELETE /api/auth/sessions/:id": () => ({ status: 204 }),
      "POST /api/auth/sessions/revoke-user": () => ({ body: { revoked: 2 } }),
    });
    renderWithApi(<App />, backend, "/");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("link", { name: "Sessions" }));
    expect(await screen.findByText("operator@example.test")).toBeInTheDocument();
    await user.click(screen.getAllByRole("button", { name: "Revoke" })[0]!);
    await user.click(screen.getByRole("button", { name: "Revoke all sessions of manager@example.test" }));

    await expect
      .poll(() => backend.calls.filter((c) => c.path.startsWith("/api/auth/sessions/")).map((c) => `${c.method} ${c.path}?${c.search.toString()}`))
      .toEqual(["DELETE /api/auth/sessions/s1?", "POST /api/auth/sessions/revoke-user?"]);
    expect(backend.calls.find((c) => c.method === "POST" && c.path === "/api/auth/sessions/revoke-user")?.body).toEqual({ email: "manager@example.test" });
  });

  it("AUTH-046.a hides Sessions from everyone else", async () => {
    const backend = fakeBackend({
      "GET /api/me": () => ({ body: me({ isSuperAdmin: false, tenants: [{ id: "perfume", role: "TenantAdmin" }] }) }),
      "GET /api/tenants": () => ({ body: [tenants[0]] }),
      "GET /api/tenants/:id/icon": () => ({ text: "<svg/>" }),
      "GET /api/t/:tenant/system/status": () => ({ body: systemStatus() }),
    });
    renderWithApi(<App />, backend, "/sessions");

    expect(await screen.findByRole("heading", { name: "Your shops" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Sessions" })).toBeNull();
    expect(backend.calls.some((c) => c.path === "/api/auth/sessions")).toBe(false);
  });
});
