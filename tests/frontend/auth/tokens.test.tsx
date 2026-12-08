import { screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { App } from "@/App";
import { createAuthorizedFetch } from "@/api/client";
import { createTokenManager } from "@/auth/tokenManager";
import { fakeBackend, renderWithApi, systemStatus, tenants } from "@tests/helpers/fakeApi";

vi.mock("@/realtime/useInboxEvents", () => ({ useInboxEvents: () => "live" }));

const token = (value: string) => ({ body: { accessToken: value, expiresAt: "2099-01-01T00:00:00Z" } });

const pathOf = (request: Request) => new URL(request.url).pathname;

describe("access tokens", () => {
  it("AUTH-044.a sends the token, refreshes once on a 401 and retries with the new token", async () => {
    let refreshes = 0;
    const backend = fakeBackend({
      "POST /auth/refresh": () => token(`token-${++refreshes}`),
      "GET /api/tenants": () => ({ body: tenants }),
      "GET /api/tenants/:id/icon": () => ({ text: "<svg/>" }),
      "GET /api/t/:tenant/system/status": () => ({ body: systemStatus() }),
      // The first token has "expired" on the server.
      "GET /api/t/:tenant/jobs": ({ headers }) => (headers.get("Authorization") === "Bearer token-1" ? { status: 401 } : { body: [] }),
    });
    renderWithApi(<App />, backend, "/t/perfume/jobs");

    expect(await screen.findByText("No jobs.")).toBeInTheDocument();
    const jobs = backend.requests.filter((r) => pathOf(r) === "/api/t/perfume/jobs").map((r) => r.headers.get("Authorization"));
    expect(jobs).toEqual(["Bearer token-1", "Bearer token-2"]);
    expect(backend.requests.find((r) => pathOf(r) === "/api/me")?.headers.get("Authorization")).toBe("Bearer token-1");
    const refresh = backend.requests.find((r) => pathOf(r) === "/auth/refresh");
    expect(refresh?.headers.get("X-Requested-With")).toBe("SupportHub");
    expect(refresh?.headers.get("Authorization")).toBeNull();
  });

  it("AUTH-044.a shows the sign-in page when the refresh fails", async () => {
    let refreshes = 0;
    const backend = fakeBackend({
      "POST /auth/refresh": () => (++refreshes === 1 ? token("token-1") : { status: 401 }),
      "GET /api/tenants": () => ({ status: 401 }),
    });
    renderWithApi(<App />, backend, "/");

    expect(await screen.findByRole("link", { name: "Sign in with Google" })).toBeInTheDocument();
  });

  it("AUTH-044.a refreshes a minute before the access token expires", async () => {
    vi.useFakeTimers({ now: new Date("2026-12-01T09:00:00Z"), toFake: ["setTimeout", "clearTimeout", "Date"] });
    try {
      let refreshes = 0;
      const backend = fakeBackend({
        "POST /auth/refresh": () => ({ body: { accessToken: `token-${++refreshes}`, expiresAt: new Date(Date.now() + 15 * 60_000).toISOString() } }),
      });
      const tokens = createTokenManager(backend.fetch);

      await tokens.refresh();
      await vi.advanceTimersByTimeAsync(13 * 60_000);
      expect(refreshes).toBe(1);
      await vi.advanceTimersByTimeAsync(60_000 + 1);

      expect(refreshes).toBe(2);
      expect(tokens.current()).toBe("token-2");
    } finally {
      vi.useRealTimers();
    }
  });

  it("AUTH-044.a refreshes once for concurrent 401s in one tab", async () => {
    let refreshes = 0;
    const backend = fakeBackend({
      "POST /auth/refresh": () => token(`token-${++refreshes}`),
      "GET /api/me": ({ headers }) => (headers.get("Authorization") === "Bearer token-1" ? { body: {} } : { status: 401 }),
    });
    const tokens = createTokenManager(backend.fetch);
    const authorizedFetch = createAuthorizedFetch(backend.fetch, tokens);

    const responses = await Promise.all([1, 2, 3].map(() => authorizedFetch(new URL("/api/me", window.location.origin))));

    expect(responses.map((r) => r.status)).toEqual([200, 200, 200]);
    expect(refreshes).toBe(1);
    expect(tokens.current()).toBe("token-1");
  });
});
