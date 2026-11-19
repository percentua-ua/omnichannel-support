import { useEffect, useRef } from "react";
import type { ConversationStatus } from "@/api/client";
import { useConversation, useMarkRead, useMessages, useSetStatus } from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { conversationStatusLabels } from "@/lib/format";
import { DraftPanel } from "./DraftPanel";
import { MessageBubble } from "./MessageBubble";
import { ReplyBox } from "./ReplyBox";
import { allowsFreeForm, ReplyWindowNotice } from "./ReplyWindowNotice";
import { TemplatePicker } from "./TemplatePicker";

const statuses = Object.keys(conversationStatusLabels) as ConversationStatus[];

/** UI-011, UI-013 */
export function ConversationView({ conversationId }: { conversationId: string }) {
  const { data: details, isError } = useConversation(conversationId);
  const { data: messages = [] } = useMessages(conversationId);
  const setStatus = useSetStatus(conversationId);
  const markRead = useMarkRead();
  const bottom = useRef<HTMLDivElement>(null);

  const conversation = details?.conversation;
  const unread = conversation?.unreadCount ?? 0;
  const { mutate: markReadMutate } = markRead;

  useEffect(() => {
    if (unread > 0) {
      markReadMutate(conversationId);
    }
  }, [conversationId, unread, markReadMutate]);

  useEffect(() => {
    bottom.current?.scrollIntoView?.({ block: "end" });
  }, [messages.length]);

  if (isError) {
    return <p className="p-6 text-sm text-muted-foreground">Conversation not found.</p>;
  }
  if (!conversation) {
    return null;
  }

  return (
    <section className="flex h-full flex-col" aria-label={conversation.title}>
      <header className="flex flex-wrap items-center gap-3 border-b px-4 py-3">
        <div className="min-w-0">
          <h2 className="truncate font-semibold">{conversation.title || details.contact?.displayName || "Unknown customer"}</h2>
          <p className="text-xs text-muted-foreground">
            {conversation.channel}
            {details.contact?.identities[0]?.username && ` · @${details.contact.identities[0].username}`}
          </p>
        </div>
        <div className="ml-auto flex items-center gap-2">
          <label className="text-xs text-muted-foreground" htmlFor="conversation-status">
            Status
          </label>
          <select
            id="conversation-status"
            className="h-8 rounded-md border bg-background px-2 text-sm"
            value={conversation.status}
            disabled={setStatus.isPending}
            onChange={(e) => setStatus.mutate(e.target.value as ConversationStatus)}
          >
            {statuses.map((s) => (
              <option key={s} value={s}>
                {conversationStatusLabels[s]}
              </option>
            ))}
          </select>
          {conversation.status !== "Closed" ? (
            <Button variant="outline" size="sm" disabled={setStatus.isPending} onClick={() => setStatus.mutate("Closed")}>
              Close
            </Button>
          ) : (
            <Badge variant="secondary">Closed</Badge>
          )}
        </div>
      </header>

      <div className="min-h-0 flex-1 space-y-3 overflow-y-auto px-4 py-4">
        {messages.map((m) => (
          <MessageBubble key={m.id} message={m} />
        ))}
        <div ref={bottom} />
      </div>

      <footer className="space-y-3 border-t px-4 py-3">
        <DraftPanel key={conversation.id} conversation={conversation} />
        <ReplyWindowNotice replyWindow={conversation.replyWindow} />
        {conversation.replyWindow.state === "TemplateOnly" && <TemplatePicker key={conversation.id} conversationId={conversation.id} />}
        <ReplyBox key={conversation.id} conversationId={conversation.id} disabled={!allowsFreeForm(conversation.replyWindow)} />
      </footer>
    </section>
  );
}
