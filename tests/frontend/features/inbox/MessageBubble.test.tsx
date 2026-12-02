import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Message } from "@/api/client";
import { MessageBubble } from "@/features/inbox/MessageBubble";
import { inTenant } from "@tests/helpers/fakeApi";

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
    render(
      <MessageBubble
        message={message([
          attachment({ describeStatus: "Done", description: "Cracked cap of a 30 ml serum bottle", visibleText: "Hydra Serum" }),
        ])}
      />,
      { wrapper: inTenant() },
    );

    expect(screen.getByText("Cracked cap of a 30 ml serum bottle")).toBeInTheDocument();
    expect(screen.getByText(/Hydra Serum/)).toBeInTheDocument();
  });

  it("IMG-030 says the image is being described while it is pending", () => {
    render(<MessageBubble message={message([attachment({ describeStatus: "Pending" })])} />, { wrapper: inTenant() });

    expect(screen.getByText(/describing/)).toBeInTheDocument();
    expect(screen.queryByTestId("image-description")).not.toBeInTheDocument();
  });

  it("IMG-043 shows a thumbnail linking to the stored image, and 'Image expired' once it is gone", () => {
    render(<MessageBubble message={message([attachment({ hasImage: true, describeStatus: "Done", description: "A parcel" })])} />, { wrapper: inTenant() });

    const image = screen.getByRole("img", { name: "A parcel" });
    expect(image).toHaveAttribute("src", "/api/t/perfume/messages/m1/attachments/0/image");
    expect(image.closest("a")).toHaveAttribute("href", "/api/t/perfume/messages/m1/attachments/0/image");

    fireEvent.error(image);

    expect(screen.getByText("Image expired")).toBeInTheDocument();
    expect(screen.queryByRole("img", { name: "A parcel" })).not.toBeInTheDocument();
  });

  it("IMG-043 shows no thumbnail when no image was kept", () => {
    render(<MessageBubble message={message([attachment({ type: "sticker" })])} />, { wrapper: inTenant() });

    expect(screen.queryByRole("img")).not.toBeInTheDocument();
    expect(screen.getByText("sticker")).toBeInTheDocument();
  });
});
