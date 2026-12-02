import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import type { ReplyWindow } from "@/api/client";
import { conversation, draft, fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";
import { ConversationView } from "@/features/inbox/ConversationView";

function renderInWindow(replyWindow: ReplyWindow, routes: Parameters<typeof fakeBackend>[0] = {}) {
  const backend = fakeBackend({
    "GET /api/t/perfume/conversations/:id": () => ({ body: { conversation: conversation({ channel: "WhatsApp", replyWindow }), contact: null } }),
    "GET /api/t/perfume/conversations/:id/messages": () => ({ body: [] }),
    "GET /api/t/perfume/conversations/:id/draft": () => ({ status: 204 }),
    ...routes,
  });
  renderWithApi(<ConversationView conversationId="c1" />, backend);
  return backend;
}

describe("reply window", () => {
  it("UI-014.a shows the closed notice and disables the reply box", async () => {
    renderInWindow({ state: "Closed", endsAt: null });

    expect(await screen.findByText(/replies can't be sent until the customer writes again/)).toBeInTheDocument();
    expect(screen.getByLabelText("Reply")).toBeDisabled();
  });

  it("UI-014.b shows the human agent note and keeps the reply box enabled", async () => {
    renderInWindow({ state: "HumanAgent", endsAt: "2026-11-24T10:00:00Z" });

    expect(await screen.findByText(/replies are sent with the human agent tag/)).toBeInTheDocument();
    expect(screen.getByLabelText("Reply")).toBeEnabled();
  });

  it("UI-014.c disables Approve & send for a draft outside the window", async () => {
    renderInWindow(
      { state: "TemplateOnly", endsAt: null },
      {
        "GET /api/t/perfume/conversations/:id/draft": () => ({ body: draft() }),
        "GET /api/t/perfume/channels/whatsapp/templates": () => ({ body: [] }),
      },
    );

    const card = await screen.findByLabelText("AI draft");
    expect(within(card).getByRole("button", { name: /approve & send/i })).toBeDisabled();
    expect(screen.getByLabelText("Reply")).toBeDisabled();
  });

  it("UI-015.a sends the chosen template with its parameters in order", async () => {
    const backend = renderInWindow(
      { state: "TemplateOnly", endsAt: null },
      {
        "GET /api/t/perfume/channels/whatsapp/templates": () => ({
          body: [{ name: "order_update", language: "uk", body: "Hi {{1}}, order {{2}} is on its way", parameterCount: 2 }],
        }),
        "POST /api/t/perfume/conversations/:id/messages/template": () => ({ status: 202, body: {} }),
      },
    );
    const user = userEvent.setup();

    await screen.findByRole("option", { name: "order_update (uk)" });
    await user.selectOptions(screen.getByLabelText("Template"), "order_update|uk");
    const send = screen.getByRole("button", { name: /send template/i });
    expect(send).toBeDisabled();
    await user.type(screen.getByLabelText("Parameter 1"), "Olena");
    await user.type(screen.getByLabelText("Parameter 2"), "#1042");
    await user.click(send);

    await expect
      .poll(() => backend.calls.find((c) => c.path === "/api/t/perfume/conversations/c1/messages/template")?.body)
      .toEqual({ name: "order_update", language: "uk", parameters: ["Olena", "#1042"] });
  });
});
