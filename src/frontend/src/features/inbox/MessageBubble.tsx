import { useState } from "react";
import { ImageOff, Loader2, Paperclip } from "lucide-react";
import { useTenant } from "@/api/ApiProvider";
import type { Message } from "@/api/client";
import { useProtectedUrl } from "@/auth/useProtectedUrl";
import { Badge } from "@/components/ui/badge";
import { cn } from "@/lib/utils";

const authorLabels = { Customer: "Customer", Operator: "Operator", Ai: "AI (approved)" } as const;

type Attachment = Message["attachments"][number];

/** IMG-042: the stored image of an attachment. */
export function attachmentImageUrl(tenantId: string, messageId: string, index: number) {
  return `/api/t/${tenantId}/messages/${messageId}/attachments/${index}/image`;
}

/** UI-011: customer on the left, support on the right, delivery status for outbound messages. */
export function MessageBubble({ message }: { message: Message }) {
  const tenant = useTenant();
  const outbound = message.direction === "Outbound";
  return (
    <div className={cn("flex flex-col gap-1", outbound ? "items-end" : "items-start")} data-direction={message.direction}>
      <div className={cn("max-w-[75%] rounded-lg px-3 py-2 text-sm whitespace-pre-wrap", outbound ? "bg-primary text-primary-foreground" : "bg-muted")}>
        {message.text}
        {message.attachments.length > 0 && (
          <ul className={cn("flex flex-col gap-2 text-xs", message.text && "mt-1")}>
            {message.attachments.map((a, i) => (
              <AttachmentItem key={i} attachment={a} imageUrl={attachmentImageUrl(tenant.id, message.id, i)} />
            ))}
          </ul>
        )}
      </div>
      <div className="flex items-center gap-2 text-xs text-muted-foreground">
        <span>{authorLabels[message.authorType]}</span>
        <time dateTime={message.sentAt}>{new Date(message.sentAt).toLocaleString()}</time>
        {outbound && (
          <Badge variant={message.deliveryStatus === "Failed" ? "destructive" : message.deliveryStatus === "Sent" ? "success" : "secondary"}>
            {message.deliveryStatus}
          </Badge>
        )}
      </div>
      {outbound && message.deliveryStatus === "Failed" && message.deliveryError && (
        <p className="max-w-[75%] text-xs text-destructive">{message.deliveryError}</p>
      )}
    </div>
  );
}

/** IMG-030, IMG-043: the attachment chip, the image thumbnail while it is kept, and the description once it is ready. */
function AttachmentItem({ attachment, imageUrl }: { attachment: Attachment; imageUrl: string }) {
  const [expired, setExpired] = useState(false);
  // AUTH-044: fetched with the access token; a 404 means the stored image expired.
  const image = useProtectedUrl(attachment.hasImage ? imageUrl : null);
  return (
    <li className="flex flex-col gap-1">
      <span className="inline-flex items-center gap-1 opacity-80" title={attachment.describeError ?? undefined}>
        <Paperclip className="size-3" />
        {attachment.fileName ?? attachment.type}
        {attachment.describeStatus === "Pending" && (
          <span className="inline-flex items-center gap-1">
            <Loader2 className="size-3 animate-spin" />
            describing…
          </span>
        )}
      </span>
      {attachment.hasImage &&
        (expired || image.failed ? (
          <span className="inline-flex items-center gap-1 opacity-70">
            <ImageOff className="size-3" />
            Image expired
          </span>
        ) : (
          <a href={image.url ?? undefined} target="_blank" rel="noreferrer" className="w-fit">
            <img
              src={image.url ?? undefined}
              data-image-url={imageUrl}
              alt={attachment.description ?? attachment.type}
              loading="lazy"
              className="max-h-40 max-w-full rounded border object-contain"
              onError={() => setExpired(true)}
            />
          </a>
        ))}
      {attachment.describeStatus === "Done" && attachment.description && (
        <div className="max-w-prose rounded border-l-2 border-current/30 pl-2" data-testid="image-description">
          <p className="italic">{attachment.description}</p>
          {attachment.visibleText && <p className="mt-0.5 opacity-80">Text: “{attachment.visibleText}”</p>}
        </div>
      )}
    </li>
  );
}
