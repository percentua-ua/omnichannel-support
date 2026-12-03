import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { conversation as conversationFixture, draft, fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";
import { DraftPanel } from "@/features/inbox/DraftPanel";

const conversation = conversationFixture({ unreadCount: 1 });

describe("draft review", () => {
  it("UI-020.a shows the needs-human badge, the reason and citation links", async () => {
    const pending = draft({
      needsHuman: true,
      reason: "Customer asks for a refund",
      citations: [
        { chunkId: "k1", title: "Refund policy", url: "https://kb/refunds" },
        { chunkId: "k2", title: "Shipping", url: "https://kb/shipping" },
      ],
    });
    renderWithApi(<DraftPanel conversation={conversation} />, fakeBackend({ "GET /api/t/perfume/conversations/:id/draft": () => ({ body: pending }) }));

    const card = await screen.findByLabelText("AI draft");
    expect(within(card).getByText("Needs human")).toBeInTheDocument();
    expect(within(card).getByText("Customer asks for a refund")).toBeInTheDocument();
    const links = within(within(card).getByLabelText("Citations")).getAllByRole("link");
    expect(links.map((l) => [l.textContent, l.getAttribute("href")])).toEqual([
      ["Refund policy", "https://kb/refunds"],
      ["Shipping", "https://kb/shipping"],
    ]);
  });

  it("UI-024.a shows what the knowledge base doesn't cover, also when no human is needed", async () => {
    const pending = draft({ needsHuman: false, uncovered: "Where the leather comes from" });
    renderWithApi(<DraftPanel conversation={conversation} />, fakeBackend({ "GET /api/t/perfume/conversations/:id/draft": () => ({ body: pending }) }));

    const card = await screen.findByLabelText("AI draft");
    expect(within(card).getByLabelText("Not in knowledge base")).toHaveTextContent("Not in knowledge base: Where the leather comes from");
  });

  it("UI-024 shows no knowledge-base gap line when nothing is uncovered", async () => {
    renderWithApi(<DraftPanel conversation={conversation} />, fakeBackend({ "GET /api/t/perfume/conversations/:id/draft": () => ({ body: draft() }) }));

    const card = await screen.findByLabelText("AI draft");
    expect(within(card).queryByLabelText("Not in knowledge base")).toBeNull();
  });

  it("UI-021.a approves with the edited text as finalText", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/conversations/:id/draft": () => ({ body: draft() }),
      "POST /api/t/perfume/drafts/:id/approve": () => ({ status: 202, body: {} }),
    });
    renderWithApi(<DraftPanel conversation={conversation} />, backend);
    const user = userEvent.setup();

    const text = await screen.findByLabelText("Draft text");
    await user.clear(text);
    await user.type(text, "Your order ships on Monday.");
    await user.click(screen.getByRole("button", { name: /approve & send/i }));

    await expect.poll(() => backend.calls.find((c) => c.path === "/api/t/perfume/drafts/d1/approve")?.body).toEqual({
      finalText: "Your order ships on Monday.",
    });
  });

  it("UI-021 approves an unchanged draft with finalText null", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/conversations/:id/draft": () => ({ body: draft() }),
      "POST /api/t/perfume/drafts/:id/approve": () => ({ status: 202, body: {} }),
    });
    renderWithApi(<DraftPanel conversation={conversation} />, backend);

    await userEvent.click(await screen.findByRole("button", { name: /approve & send/i }));

    await expect.poll(() => backend.calls.find((c) => c.path === "/api/t/perfume/drafts/d1/approve")?.body).toEqual({ finalText: null });
  });

  it("UI-023.a tells the operator when another operator already handled the draft", async () => {
    let handled = false;
    const backend = fakeBackend({
      "GET /api/t/perfume/conversations/:id/draft": () => (handled ? { status: 204 } : { body: draft() }),
      "POST /api/t/perfume/drafts/:id/approve": () => {
        handled = true;
        return { status: 409, body: { title: "Conflict", detail: "The draft was already reviewed or is obsolete." } };
      },
    });
    renderWithApi(<DraftPanel conversation={conversation} />, backend);

    await userEvent.click(await screen.findByRole("button", { name: /approve & send/i }));

    expect(await screen.findByText("This draft was already handled")).toBeInTheDocument();
    await expect.poll(() => screen.queryByLabelText("AI draft")).toBeNull();
  });

  it("UI-022 shows Drafting… while a draft is generated and the error with Regenerate after a failure", async () => {
    const backend = fakeBackend({ "GET /api/t/perfume/conversations/:id/draft": () => ({ status: 204 }) });
    const { rerender } = renderWithApi(<DraftPanel conversation={{ ...conversation, isDrafting: true }} />, backend);
    expect(screen.getByText("Drafting…")).toBeInTheDocument();

    rerender(<DraftPanel conversation={{ ...conversation, lastDraftError: "Anthropic timeout" }} />);
    expect(screen.getByText(/Anthropic timeout/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /regenerate/i })).toBeInTheDocument();
  });
});
