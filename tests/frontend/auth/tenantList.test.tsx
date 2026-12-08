import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "@/App";
import { fakeBackend, me, renderWithApi, systemStatus, tenant, tenants } from "@tests/helpers/fakeApi";

vi.mock("@/realtime/useInboxEvents", () => ({ useInboxEvents: () => "live" }));

const routes = {
  "GET /api/tenants/:id/icon": () => ({ text: "<svg/>" }),
  "GET /api/t/:tenant/system/status": () => ({ body: systemStatus() }),
  "GET /api/t/:tenant/conversations": () => ({ body: [] }),
};

const manager = me({
  email: "manager@example.test",
  isSuperAdmin: false,
  tenants: [
    { id: "bags", role: "TenantAdmin" },
    { id: "perfume", role: "Operator" },
  ],
});

describe("tenant list after sign-in", () => {
  it("AUTH-045.a lists every tenant with its role and opens its inbox", async () => {
    const backend = fakeBackend({ ...routes, "GET /api/me": () => ({ body: manager }), "GET /api/tenants": () => ({ body: tenants }) });
    renderWithApi(<App />, backend, "/");
    const user = userEvent.setup();

    const perfume = await screen.findByRole("link", { name: /Aroma Lane/ });
    expect(perfume).toHaveTextContent("Operator");
    expect(screen.getByRole("link", { name: /Mira Bags/ })).toHaveTextContent("Tenant admin");
    expect(document.querySelectorAll("img[data-icon-url]")).toHaveLength(2);

    await user.click(screen.getByRole("link", { name: /Mira Bags/ }));
    expect(await screen.findByText("Select a conversation.")).toBeInTheDocument();
    expect(backend.calls.some((c) => c.path === "/api/t/bags/conversations")).toBe(true);
  });

  it("AUTH-045.a still shows the list for a single tenant", async () => {
    const operator = me({ email: "operator@example.test", isSuperAdmin: false, tenants: [{ id: "perfume", role: "Operator" }] });
    const backend = fakeBackend({ ...routes, "GET /api/me": () => ({ body: operator }), "GET /api/tenants": () => ({ body: [tenant()] }) });
    renderWithApi(<App />, backend, "/");

    expect(await screen.findByRole("link", { name: /Aroma Lane/ })).toHaveAttribute("href", "/t/perfume/inbox");
    expect(screen.getByRole("heading", { name: "Your shops" })).toBeInTheDocument();
  });

  it("AUTH-045.a opens a tenant page from the return URL directly", async () => {
    const backend = fakeBackend({ ...routes, "GET /api/me": () => ({ body: manager }), "GET /api/tenants": () => ({ body: tenants }) });
    renderWithApi(<App />, backend, "/t/bags/inbox");

    expect(await screen.findByText("Select a conversation.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Your shops" })).toBeNull();
  });
});
