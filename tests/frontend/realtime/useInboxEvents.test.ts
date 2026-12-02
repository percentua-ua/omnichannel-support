import { QueryClient } from "@tanstack/react-query";
import { describe, expect, it, vi } from "vitest";
import { applyInboxChange } from "@/realtime/useInboxEvents";

describe("inbox events", () => {
  it("UI-003 refetches the conversation list and the changed conversation's messages", () => {
    const queryClient = new QueryClient();
    const invalidate = vi.spyOn(queryClient, "invalidateQueries");

    applyInboxChange(queryClient, "perfume", { entity: "message", id: "m1", conversationId: "c1" });

    expect(invalidate.mock.calls.map(([filters]) => filters?.queryKey)).toEqual([["perfume", "conversations"], ["perfume", "messages", "c1"]]);
  });

  it("UI-003 refetches the pending draft on draft changes", () => {
    const queryClient = new QueryClient();
    const invalidate = vi.spyOn(queryClient, "invalidateQueries");

    applyInboxChange(queryClient, "perfume", { entity: "draft", id: "d1", conversationId: "c1" });

    expect(invalidate.mock.calls.map(([filters]) => filters?.queryKey)).toContainEqual(["perfume", "draft", "c1"]);
  });
});
