import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";
import { KnowledgePage } from "@/features/knowledge/KnowledgePage";

describe("knowledge page", () => {
  it("UI-030 shows sync state per source and triggers a sync and a full re-index", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/knowledge/status": () => ({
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
      "POST /api/t/perfume/knowledge/sync": () => ({ status: 202 }),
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
      .poll(() => backend.calls.filter((c) => c.path === "/api/t/perfume/knowledge/sync").map((c) => c.body))
      .toEqual([{ full: false }, { full: true }]);
  });

  it("UI-031 shows test search results with title, heading path, score, text and link", async () => {
    const backend = fakeBackend({
      "GET /api/t/perfume/knowledge/status": () => ({ body: { chunkCount: 1, sources: [] } }),
      "GET /api/t/perfume/knowledge/search": ({ url }) => ({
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

  it("UI-032 uploads Markdown files, shows a file and deletes it after confirming", async () => {
    let documents = [
      { id: "k1", fileName: "shipping.md", title: "Shipping", sizeBytes: 2048, createdAt: "2026-12-01T09:00:00Z", updatedAt: "2026-12-01T09:00:00Z" },
    ];
    const backend = fakeBackend({
      "GET /api/t/perfume/knowledge/status": () => ({ body: { chunkCount: 1, sources: [] } }),
      "GET /api/t/perfume/knowledge/documents": () => ({ body: documents }),
      "POST /api/t/perfume/knowledge/documents": () => {
        const uploaded = { id: "k2", fileName: "returns.md", title: "Returns", sizeBytes: 100, createdAt: "2026-12-01T10:00:00Z", updatedAt: "2026-12-01T10:00:00Z" };
        documents = [...documents, uploaded];
        return { body: [uploaded] };
      },
      "GET /api/t/perfume/knowledge/documents/:id/content": () => ({ text: "# Shipping\n\nWe ship in 2 days." }),
      "DELETE /api/t/perfume/knowledge/documents/:id": ({ params }) => {
        documents = documents.filter((d) => d.id !== params.id);
        return { status: 204 };
      },
    });
    renderWithApi(<KnowledgePage />, backend);
    const user = userEvent.setup();

    expect(await screen.findByText("shipping.md")).toBeInTheDocument();
    expect(screen.getByText("2.0 KB")).toBeInTheDocument();

    await user.upload(screen.getByLabelText("Markdown files"), new File(["# Returns"], "returns.md", { type: "text/markdown" }));
    expect(await screen.findByText("returns.md")).toBeInTheDocument();
    // One multipart part under `files`. jsdom's File reaches Node's Request as a nameless blob, so the name isn't checked here.
    expect(backend.calls.find((c) => c.method === "POST" && c.path === "/api/t/perfume/knowledge/documents")?.body).toEqual({
      files: [expect.any(String)],
    });

    await user.click(screen.getByRole("button", { name: "View shipping.md" }));
    expect(await screen.findByText(/We ship in 2 days\./)).toBeInTheDocument();

    vi.spyOn(window, "confirm").mockReturnValue(true);
    await user.click(screen.getByRole("button", { name: "Delete shipping.md" }));
    await expect.poll(() => screen.queryByText("shipping.md")).toBeNull();
    expect(backend.calls.some((c) => c.method === "DELETE" && c.path === "/api/t/perfume/knowledge/documents/k1")).toBe(true);
  });
});
