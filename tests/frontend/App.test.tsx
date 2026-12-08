import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { conversation, fakeBackend, renderWithApi, systemStatus, tenants } from "@tests/helpers/fakeApi";
import { App } from "@/App";

const hubs = vi.hoisted(() => [] as string[]);
vi.mock("@/realtime/useInboxEvents", () => ({
  useInboxEvents: (tenantId: string) => {
    hubs.push(`/hubs/t/${tenantId}/inbox`);
    return "live";
  },
}));

/** Both tenants with empty pages; `perfume` has one conversation. */
const routes = {
  "GET /api/tenants": () => ({ body: tenants }),
  "GET /api/tenants/:id/icon": () => ({ text: "<svg xmlns='http://www.w3.org/2000/svg'/>" }),
  "GET /api/t/:tenant/system/status": () => ({ body: systemStatus() }),
  "GET /api/t/:tenant/conversations": ({ params }: { params: Record<string, string> }) => ({
    body: params.tenant === "perfume" ? [conversation({ title: "Perfume customer" })] : [],
  }),
  "GET /api/t/:tenant/knowledge/status": () => ({ body: { chunkCount: 12, sources: [] } }),
  "GET /api/t/:tenant/knowledge/documents": () => ({ body: [] }),
  "GET /api/t/:tenant/jobs": () => ({ body: [] }),
};

describe("app shell", () => {
  it("UI-001 opens the inbox by default and reaches Knowledge and Jobs from the navigation", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/t/perfume");
    const user = userEvent.setup();

    expect(await screen.findByText("Select a conversation.")).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Knowledge" }));
    expect(await screen.findByText("12 chunks")).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Jobs" }));
    expect(await screen.findByText("No jobs.")).toBeInTheDocument();
    expect(screen.getByText("Live")).toBeInTheDocument();
  });

  it("UI-002 shows the configuration banner", async () => {
    const backend = fakeBackend({
      ...routes,
      "GET /api/t/:tenant/system/status": () => ({ body: systemStatus({ ai: { enabled: false, model: "", fastModel: "" } }) }),
    });
    renderWithApi(<App />, backend, "/t/perfume/inbox");

    expect(await screen.findByText(/AI drafts are disabled/)).toBeInTheDocument();
  });
});

describe("tenants", () => {
  it("TEN-060.a loads a tenant's page from that tenant's API", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/t/bags/knowledge");

    expect(await screen.findByText("12 chunks")).toBeInTheDocument();
    expect(backend.calls.some((c) => c.path === "/api/t/bags/knowledge/status")).toBe(true);
    expect(backend.calls.some((c) => c.path.startsWith("/api/t/perfume/"))).toBe(false);
  });

  it("TEN-061.a lists every tenant at / and sends old paths there", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/inbox");

    const perfume = await screen.findByRole("link", { name: /Aroma Lane/ });
    expect(perfume).toHaveAttribute("href", "/t/perfume/inbox");
    expect(screen.getByRole("link", { name: /Mira Bags/ })).toHaveTextContent("Online bag shop");
  });

  it("TEN-062.a shows the tenant in the header and tab title and switches to the same page of another tenant", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/t/bags/jobs");
    const user = userEvent.setup();

    expect(await screen.findByText("No jobs.")).toBeInTheDocument();
    expect(screen.getByTitle("Online bag shop")).toHaveTextContent("Mira Bags");
    expect(document.title).toBe("Mira Bags");

    await user.selectOptions(screen.getByLabelText("Switch shop"), "perfume");

    expect(await screen.findByTitle("Online perfume shop")).toHaveTextContent("Aroma Lane");
    expect(document.title).toBe("Aroma Lane");
    await expect.poll(() => backend.calls.some((c) => c.path === "/api/t/perfume/jobs")).toBe(true);
  });

  it("TEN-063.a shows Unknown tenant with the picker and calls no tenant API", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/t/shoes/inbox");

    expect(await screen.findByText("Unknown tenant")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Aroma Lane/ })).toBeInTheDocument();
    expect(backend.calls.some((c) => c.path.startsWith("/api/t/"))).toBe(false);
  });

  it("TEN-064.a shows none of the previous tenant's data after switching and connects to the new tenant's hub", async () => {
    const backend = fakeBackend(routes);
    renderWithApi(<App />, backend, "/t/perfume/inbox");
    const user = userEvent.setup();

    expect(await screen.findByText("Perfume customer")).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText("Switch shop"), "bags");

    expect(await screen.findByText("No conversations.")).toBeInTheDocument();
    expect(screen.queryByText("Perfume customer")).toBeNull();
    expect(hubs).toContain("/hubs/t/bags/inbox");
  });

  it("TEN-065.a shows tenant icons only as images from iconUrl", async () => {
    const backend = fakeBackend(routes);
    const { container } = renderWithApi(<App />, backend, "/");

    await screen.findByRole("link", { name: /Mira Bags/ });
    // Fetched from iconUrl with the access token (AUTH-044) and shown as an image from an object URL.
    const icons = Array.from(container.querySelectorAll("img"));
    expect(icons.map((img) => img.dataset.iconUrl)).toEqual(["/api/tenants/perfume/icon", "/api/tenants/bags/icon"]);
    await vi.waitFor(() => expect(icons.every((img) => img.getAttribute("src")?.startsWith("blob:"))).toBe(true));
    expect(backend.calls.map((c) => c.path)).toEqual(expect.arrayContaining(["/api/tenants/perfume/icon", "/api/tenants/bags/icon"]));
    expect(container.querySelector("svg")).toBeNull();
  });
});
