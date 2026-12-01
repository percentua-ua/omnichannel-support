import { Paperclip } from "lucide-react";
import type { Message } from "@/api/client";
import { Badge } from "@/components/ui/badge";
import { cn } from "@/lib/utils";

const authorLabels = { Customer: "Customer", Operator: "Operator", Ai: "AI (approved)" } as const;

/** UI-011: customer on the left, support on the right, delivery status for outbound messages. */
export function MessageBubble({ message }: { message: Message }) {
  const outbound = message.direction === "Outbound";
  return (
    <div className={cn("flex flex-col gap-1", outbound ? "items-end" : "items-start")} data-direction={message.direction}>
      <div className={cn("max-w-[75%] rounded-lg px-3 py-2 text-sm whitespace-pre-wrap", outbound ? "bg-primary text-primary-foreground" : "bg-muted")}>
        {message.text}
        {message.attachments.length > 0 && (
          <ul className={cn("flex flex-wrap gap-2 text-xs opacity-80", message.text && "mt-1")}>
            {message.attachments.map((a, i) => (
              <li key={i} className="inline-flex items-center gap-1">
                <Paperclip className="size-3" />
                {a.fileName ?? a.type}
              </li>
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
