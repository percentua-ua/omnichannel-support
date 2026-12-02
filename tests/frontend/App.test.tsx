import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeBackend, renderWithApi, systemStatus } from "@tests/helpers/fakeApi";
import { App } from "@/App";

vi.mock("@/realtime/useInboxEvents", () => ({ useInboxEvents: () => "live" }));

describe("app shell", () => {
  it("UI-001 opens the inbox by default and reaches Knowledge and Jobs from the navigation", async () => {
    const backend = fakeBackend({
      "GET /api/system/status": () => ({ body: systemStatus() }),
      "GET /api/conversations": () => ({ body: [] }),
      "GET /api/knowledge/status": () => ({ body: { chunkCount: 12, sources: [] } }),
      "GET /api/jobs": () => ({ body: [] }),
    });
    renderWithApi(<App />, backend, "/");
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
      "GET /api/system/status": () => ({ body: systemStatus({ ai: { enabled: false, model: "", fastModel: "" } }) }),
      "GET /api/conversations": () => ({ body: [] }),
    });
    renderWithApi(<App />, backend, "/inbox");

    expect(await screen.findByText(/AI drafts are disabled/)).toBeInTheDocument();
  });
});
