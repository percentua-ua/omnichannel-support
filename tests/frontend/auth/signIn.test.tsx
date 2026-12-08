import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "@/App";
import { fakeBackend, me, renderWithApi, systemStatus, tenants } from "@tests/helpers/fakeApi";

vi.mock("@/realtime/useInboxEvents", () => ({ useInboxEvents: () => "live" }));

const app = {
  "GET /api/tenants": () => ({ body: tenants }),
  "GET /api/tenants/:id/icon": () => ({ text: "<svg/>" }),
  "GET /api/t/:tenant/system/status": () => ({ body: systemStatus() }),
  "GET /api/t/:tenant/conversations": () => ({ body: [] }),
  "GET /api/t/:tenant/jobs": () => ({ body: [] }),
};

describe("sign-in", () => {
  it("AUTH-040.a shows the sign-in page without a session and returns to the page afterwards", async () => {
    const backend = fakeBackend({ ...app, "POST /auth/refresh": () => ({ status: 401 }) });
    renderWithApi(<App />, backend, "/t/bags/jobs");

    const signIn = await screen.findByRole("link", { name: "Sign in with Google" });
    expect(signIn).toHaveAttribute("href", "/auth/login?returnUrl=%2Ft%2Fbags%2Fjobs");
    expect(backend.calls.some((c) => c.path === "/api/me")).toBe(false);
  });

  it("AUTH-040.a explains a sign-in error", async () => {
    renderWithApi(<App />, fakeBackend(app), "/login?error=google-not-configured");

    expect(await screen.findByRole("alert")).toHaveTextContent("Google sign-in is not configured");
    expect(screen.getByRole("link", { name: "Sign in with Google" })).toHaveAttribute("href", "/auth/login?returnUrl=%2F");
  });

  it("AUTH-041.a tells an unknown account it has no access, without naming it, and offers another account", async () => {
    renderWithApi(<App />, fakeBackend(app), "/no-access?email=stranger%40example.test");

    expect(await screen.findByRole("heading", { name: "No access" })).toBeInTheDocument();
    expect(screen.getByText(/the google account you used has no access/i)).toBeInTheDocument();
    expect(screen.queryByText(/stranger@example\.test/)).toBeNull();
    expect(screen.getByRole("link", { name: "Try another account" })).toHaveAttribute("href", "/auth/login?returnUrl=%2F&selectAccount=true");
  });

  it("AUTH-042.a shows the user in the header and signs out", async () => {
    let signedIn = true;
    const backend = fakeBackend({
      ...app,
      "POST /auth/refresh": () => (signedIn ? { body: { accessToken: "token-1", expiresAt: "2099-01-01T00:00:00Z" } } : { status: 401 }),
      "POST /auth/logout": () => {
        signedIn = false;
        return { status: 204 };
      },
    });
    renderWithApi(<App />, backend, "/t/perfume/jobs");
    const user = userEvent.setup();

    expect(await screen.findByText(me().email)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sign out" }));

    expect(await screen.findByRole("link", { name: "Sign in with Google" })).toBeInTheDocument();
    const logout = backend.requests.find((r) => new URL(r.url).pathname === "/auth/logout");
    expect(logout?.headers.get("X-Requested-With")).toBe("SupportHub");
  });
});
