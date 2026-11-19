import { Clock, Lock, Tag } from "lucide-react";
import type { ReplyWindow } from "@/api/client";
import { Alert } from "@/components/ui/alert";
import { dateTime, relativeTime } from "@/lib/format";

/** Free-form replies are possible (CHN-060): `Open` or `HumanAgent`. */
export const allowsFreeForm = (replyWindow: ReplyWindow) => replyWindow.state === "Open" || replyWindow.state === "HumanAgent";

/** UI-014 */
export function ReplyWindowNotice({ replyWindow }: { replyWindow: ReplyWindow }) {
  switch (replyWindow.state) {
    case "Open":
      return replyWindow.endsAt ? (
        <p className="flex items-center gap-1.5 text-xs text-muted-foreground">
          <Clock className="size-3.5" />
          Reply window closes {relativeTime(replyWindow.endsAt)}
        </p>
      ) : null;
    case "HumanAgent":
      return (
        <Alert variant="warning">
          <Tag />
          <span>
            More than 24 hours since the customer's last message: replies are sent with the human agent tag until{" "}
            {dateTime(replyWindow.endsAt)}.
          </span>
        </Alert>
      );
    case "TemplateOnly":
      return (
        <Alert variant="warning">
          <Lock />
          The 24-hour window has closed: only approved WhatsApp templates can be sent.
        </Alert>
      );
    case "Closed":
      return (
        <Alert variant="destructive">
          <Lock />
          The messaging window has closed: replies can't be sent until the customer writes again.
        </Alert>
      );
  }
}
