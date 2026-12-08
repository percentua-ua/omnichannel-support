import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { conversation as conversationFixture, fakeBackend, me, operatorMe, renderWithApi } from "@tests/helpers/fakeApi";
import { ConversationView } from "@/features/inbox/ConversationView";

const conversation = conversationFixture();

function backendWith(routes: Parameters<typeof fakeBackend>[0] = {}) {
  return fakeBackend({
    "GET /api/t/perfume/conversations/:id": () => ({ body: { conversation, contact: null } }),
    "GET /api/t/perfume/conversations/:id/messages": () => ({ body: [] }),
    "GET /api/t/perfume/conversations/:id/draft": () => ({ status: 204 }),
    ...routes,
  });
}

describe("conversation view", () => {
  it("UI-012 sends a manual reply, disabling the input while sending and clearing it on success", async () => {
    let release: () => void = () => {};
    const sent = new Promise<void>((resolve) => (release = resolve));
    const backend = backendWith({ "POST /api/t/perfume/conversations/:id/messages": () => ({ status: 202, body: {} }) });
    const slowFetch: typeof fetch = async (input, init) => {
      const request = input instanceof Request ? input : new Request(input, init);
      if (request.method === "POST") await sent;
      return backend.fetch(request);
    };
    renderWithApi(<ConversationView conversationId="c1" />, { ...backend, fetch: slowFetch });
    const user = userEvent.setup();

    const reply = await screen.findByLabelText("Reply");
    await user.type(reply, "On its way");
    await user.click(screen.getByRole("button", { name: /send/i }));

    await expect.poll(() => (reply as HTMLTextAreaElement).disabled).toBe(true);
    release();
    await expect.poll(() => (reply as HTMLTextAreaElement).value).toBe("");
    expect(reply).not.toBeDisabled();
    expect(backend.calls.find((c) => c.method === "POST")?.body).toEqual({ text: "On its way" });
  });

  it("UI-013 changes the status and closes the conversation", async () => {
    const backend = backendWith({ "POST /api/t/perfume/conversations/:id/status": () => ({ status: 204 }) });
    renderWithApi(<ConversationView conversationId="c1" />, backend);
    const user = userEvent.setup();

    await user.selectOptions(await screen.findByLabelText("Status"), "WaitingCustomer");
    await user.click(screen.getByRole("button", { name: "Close" }));

    await expect
      .poll(() => backend.calls.filter((c) => c.path === "/api/t/perfume/conversations/c1/status").map((c) => c.body))
      .toEqual([{ status: "WaitingCustomer" }, { status: "Closed" }]);
  });

  describe("UI-016 delete chat", () => {
    afterEach(() => vi.restoreAllMocks());

    const inInbox = (
      <Routes>
        <Route path="/t/:tenantId/inbox" element={<p>Conversation list</p>} />
        <Route path="/t/:tenantId/inbox/:conversationId" element={<ConversationView conversationId="c1" />} />
      </Routes>
    );
    const deleted = () => ({ "DELETE /api/t/perfume/conversations/:id": () => ({ status: 204 }) });

    it("UI-016.a deletes the chat after a confirmation that says it is permanent, then shows the list", async () => {
      const confirm = vi.spyOn(window, "confirm").mockReturnValue(true);
      const backend = backendWith(deleted());
      renderWithApi(inInbox, backend, "/t/perfume/inbox/c1", me({ isSuperAdmin: false, tenants: [{ id: "perfume", role: "TenantAdmin" }] }));
      const user = userEvent.setup();

      await user.click(await screen.findByRole("button", { name: "Delete chat" }));

      expect(confirm).toHaveBeenCalledWith(expect.stringMatching(/permanently.*cannot be undone/i));
      expect(await screen.findByText("Conversation list")).toBeInTheDocument();
      expect(backend.calls.filter((c) => c.method === "DELETE").map((c) => c.path)).toEqual(["/api/t/perfume/conversations/c1"]);
    });

    it("UI-016.a keeps the chat when the confirmation is cancelled", async () => {
      vi.spyOn(window, "confirm").mockReturnValue(false);
      const backend = backendWith(deleted());
      renderWithApi(inInbox, backend, "/t/perfume/inbox/c1");
      const user = userEvent.setup();

      await user.click(await screen.findByRole("button", { name: "Delete chat" }));

      expect(screen.getByRole("button", { name: "Delete chat" })).toBeInTheDocument();
      expect(backend.calls.some((c) => c.method === "DELETE")).toBe(false);
    });

    it("UI-016.b hides Delete chat from an Operator", async () => {
      renderWithApi(inInbox, backendWith(), "/t/perfume/inbox/c1", operatorMe);

      expect(await screen.findByRole("button", { name: "Close" })).toBeInTheDocument();
      expect(screen.queryByRole("button", { name: "Delete chat" })).toBeNull();
    });
  });
});
