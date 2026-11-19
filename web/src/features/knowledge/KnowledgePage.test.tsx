import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { fakeBackend, renderWithApi } from "@/test/fakeApi";
import { KnowledgePage } from "./KnowledgePage";

describe("knowledge page", () => {
  it("UI-030 shows sync state per source and triggers a sync and a full re-index", async () => {
    const backend = fakeBackend({
      "GET /api/knowledge/status": () => ({
        body: {
          chunkCount: 340,
          sources: [
            {
              id: "markdown:docs",
              lastRunAt: "2026-11-19T10:00:00Z",
              lastSuccessAt: "2026-11-19T10:00:00Z",
              documentsSeen: 40,
              documentsChanged: 3,
              documentsDeleted: 1,
              chunksWritten: 18,
              lastError: "Voyage rate limit",
            },
          ],
        },
      }),
      "POST /api/knowledge/sync": () => ({ status: 202 }),
    });
    renderWithApi(<KnowledgePage />, backend);
    const user = userEvent.setup();

    expect(await screen.findByText("340 chunks")).toBeInTheDocument();
    expect(screen.getByText("markdown:docs")).toBeInTheDocument();
    expect(screen.getByText("40 / 3 / 1")).toBeInTheDocument();
    expect(screen.getByText("Voyage rate limit")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /sync now/i }));
    await user.click(screen.getByRole("button", { name: /full re-index/i }));
    await expect
      .poll(() => backend.calls.filter((c) => c.path === "/api/knowledge/sync").map((c) => c.body))
      .toEqual([{ full: false }, { full: true }]);
  });

  it("UI-031 shows test search results with title, heading path, score, text and link", async () => {
    const backend = fakeBackend({
      "GET /api/knowledge/status": () => ({ body: { chunkCount: 1, sources: [] } }),
      "GET /api/knowledge/search": ({ url }) => ({
        body:
          url.searchParams.get("q") === "refund"
            ? [{ chunkId: "k1", title: "Refund policy", headingPath: ["Orders", "Refunds"], url: "https://kb/refunds", text: "Refunds take 5 days.", score: 0.91234 }]
            : [],
      }),
    });
    renderWithApi(<KnowledgePage />, backend);
    const user = userEvent.setup();

    await user.type(screen.getByLabelText("Search query"), "refund");
    await user.click(screen.getByRole("button", { name: /search/i }));

    const link = await screen.findByRole("link", { name: /refund policy/i });
    expect(link).toHaveAttribute("href", "https://kb/refunds");
    expect(screen.getByText("Orders › Refunds")).toBeInTheDocument();
    expect(screen.getByText("0.912")).toBeInTheDocument();
    expect(screen.getByText("Refunds take 5 days.")).toBeInTheDocument();
  });
});
