import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { conversation as conversationFixture, fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";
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
});
