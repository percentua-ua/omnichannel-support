import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Message } from "@/api/client";
import { MessageBubble } from "@/features/inbox/MessageBubble";
import { fakeBackend, renderWithApi } from "@tests/helpers/fakeApi";

const imagePath = "/api/t/perfume/messages/m1/attachments/0/image";

function renderBubble(value: Message, imageStatus = 200) {
  const backend = fakeBackend({ [`GET ${imagePath}`]: () => (imageStatus === 200 ? { text: "jpeg bytes" } : { status: imageStatus }) });
  return { backend, ...renderWithApi(<MessageBubble message={value} />, backend) };
}

type Attachment = Message["attachments"][number];

function attachment(overrides: Partial<Attachment> = {}): Attachment {
  return {
    type: "photo",
    externalFileId: "f1",
    mimeType: "image/jpeg",
    fileName: null,
    describeStatus: null,
    description: null,
    descriptionLanguage: null,
    visibleText: null,
    imageKind: null,
    describedAt: null,
    describeError: null,
    hasImage: false,
    ...overrides,
  };
}

function message(attachments: Attachment[]): Message {
  return {
    id: "m1",
    conversationId: "c1",
    channel: "Telegram",
    externalId: "1:5",
    direction: "Inbound",
    authorType: "Customer",
    authorId: null,
    text: "it came like this",
    attachments,
    sentAt: "2026-12-01T10:00:00Z",
    createdAt: "2026-12-01T10:00:00Z",
    deliveryStatus: "Sent",
    deliveryError: null,
    rawEventId: null,
    draftId: null,
    template: null,
  };
}

describe("message bubble", () => {
  it("IMG-030 shows the image description and visible text once it is ready", () => {
    renderBubble(message([attachment({ describeStatus: "Done", description: "Cracked cap of a 30 ml serum bottle", visibleText: "Hydra Serum" })]));

    expect(screen.getByText("Cracked cap of a 30 ml serum bottle")).toBeInTheDocument();
    expect(screen.getByText(/Hydra Serum/)).toBeInTheDocument();
  });

  it("IMG-030 says the image is being described while it is pending", () => {
    renderBubble(message([attachment({ describeStatus: "Pending" })]));

    expect(screen.getByText(/describing/)).toBeInTheDocument();
    expect(screen.queryByTestId("image-description")).not.toBeInTheDocument();
  });

  it("IMG-043 shows a thumbnail linking to the stored image, and 'Image expired' once it is gone", async () => {
    const { backend } = renderBubble(message([attachment({ hasImage: true, describeStatus: "Done", description: "A parcel" })]));

    const image = screen.getByRole("img", { name: "A parcel" });
    // AUTH-044: fetched with the access token and shown from an object URL.
    await vi.waitFor(() => expect(image.getAttribute("src")).toMatch(/^blob:/));
    expect(image.closest("a")).toHaveAttribute("href", image.getAttribute("src"));
    expect(backend.calls.map((c) => c.path)).toContain(imagePath);

    fireEvent.error(image);

    expect(screen.getByText("Image expired")).toBeInTheDocument();
    expect(screen.queryByRole("img", { name: "A parcel" })).not.toBeInTheDocument();
  });

  it("IMG-043 shows 'Image expired' when the stored image is gone", async () => {
    renderBubble(message([attachment({ hasImage: true, describeStatus: "Done", description: "A parcel" })]), 404);

    expect(await screen.findByText("Image expired")).toBeInTheDocument();
  });

  it("IMG-043 shows no thumbnail when no image was kept", () => {
    renderBubble(message([attachment({ type: "sticker" })]));

    expect(screen.queryByRole("img")).not.toBeInTheDocument();
    expect(screen.getByText("sticker")).toBeInTheDocument();
  });
});
