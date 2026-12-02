import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Route, Routes } from "react-router";
import type { ConversationDto } from "@/api/client";
import { conversation as baseConversation, fakeBackend, renderWithApi, systemStatus } from "@tests/helpers/fakeApi";
import { InboxPage } from "@/features/inbox/InboxPage";

const conversation = (overrides: Partial<ConversationDto>) => baseConversation({ unreadCount: 2, ...overrides });

const inbox = (
  <Routes>
    <Route path="/t/:tenantId/inbox/:conversationId?" element={<InboxPage />} />
  </Routes>
);

describe("inbox", () => {
  it("UI-050.a hides the simulator form when the simulator is disabled", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/system/status": () => ({ body: systemStatus({ channels: ["Telegram"] }) }),
      "GET /api/t/perfume/conversations": () => ({ body: [] }),
    });
    renderWithApi(inbox, backend, "/t/perfume/inbox");

    expect(await screen.findByText("No conversations.")).toBeInTheDocument();
    await expect.poll(() => backend.calls.some((c) => c.path === "/api/t/perfume/system/status")).toBe(true);
    expect(screen.queryByLabelText("Simulate customer")).toBeNull();
  });

  it("UI-050 posts simulated customer messages when the simulator is enabled", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/system/status": () => ({ body: systemStatus({ channels: ["Simulator"] }) }),
      "GET /api/t/perfume/conversations": () => ({ body: [] }),
      "POST /api/t/perfume/simulator/messages": () => ({ status: 202, body: { chatId: "x", messageId: "y" } }),
    });
    renderWithApi(inbox, backend, "/t/perfume/inbox");
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText("Customer message"), "Hello");
    await user.click(screen.getByRole("button", { name: "Send" }));

    await expect.poll(() => backend.calls.find((c) => c.path === "/api/t/perfume/simulator/messages")?.body).toEqual({
      customerName: "Test customer",
      text: "Hello",
    });
  });

  it("UI-010 filters conversations by status", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/system/status": () => ({ body: systemStatus() }),
      "GET /api/t/perfume/conversations": ({ url }) => ({
        body: url.searchParams.get("status") === "Closed" ? [conversation({ id: "c2", title: "Taras", status: "Closed" })] : [conversation({})],
      }),
    });
    renderWithApi(inbox, backend, "/t/perfume/inbox");
    const user = userEvent.setup();

    expect(await screen.findByText("Olena")).toBeInTheDocument();
    expect(screen.getByLabelText("2 unread")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Closed" }));

    expect(await screen.findByText("Taras")).toBeInTheDocument();
    expect(screen.queryByText("Olena")).toBeNull();
  });

  it("UI-011 shows messages oldest first with delivery status and marks the conversation read", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/system/status": () => ({ body: systemStatus() }),
      "GET /api/t/perfume/conversations": () => ({ body: [conversation({})] }),
      "GET /api/t/perfume/conversations/:id": () => ({ body: { conversation: conversation({}), contact: null } }),
      "GET /api/t/perfume/conversations/:id/draft": () => ({ status: 204 }),
      "POST /api/t/perfume/conversations/:id/read": () => ({ status: 204 }),
      "GET /api/t/perfume/conversations/:id/messages": () => ({
        body: [
          message({ id: "m2", direction: "Outbound", authorType: "Operator", text: "Tomorrow", deliveryStatus: "Failed", deliveryError: "Blocked by user" }),
          message({ id: "m1", direction: "Inbound", authorType: "Customer", text: "Where is my order?" }),
        ],
      }),
    });
    renderWithApi(inbox, backend, "/t/perfume/inbox/c1");

    const inbound = await screen.findByText("Where is my order?", { selector: "div" });
    const outbound = screen.getByText("Tomorrow", { selector: "div" });
    expect(inbound.compareDocumentPosition(outbound) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getByText("Failed")).toBeInTheDocument();
    expect(screen.getByText("Blocked by user")).toBeInTheDocument();
    await expect.poll(() => backend.calls.some((c) => c.method === "POST" && c.path === "/api/t/perfume/conversations/c1/read")).toBe(true);
  });
});

function message(overrides: Record<string, unknown>) {
  return {
    id: "m",
    conversationId: "c1",
    channel: "Telegram",
    externalId: null,
    direction: "Inbound",
    authorType: "Customer",
    authorId: null,
    text: "",
    attachments: [],
    sentAt: "2026-11-19T10:00:00Z",
    createdAt: "2026-11-19T10:00:00Z",
    deliveryStatus: "Sent",
    deliveryError: null,
    rawEventId: null,
    draftId: null,
    ...overrides,
  };
}
