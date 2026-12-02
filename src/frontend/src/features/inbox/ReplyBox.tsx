import { Send } from "lucide-react";
import { useState, type FormEvent, type KeyboardEvent } from "react";
import { useSendMessage } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";

/** UI-012; `disabled` when the reply window doesn't allow free-form replies (UI-014). */
export function ReplyBox({ conversationId, disabled = false }: { conversationId: string; disabled?: boolean }) {
  const [text, setText] = useState("");
  const send = useSendMessage(conversationId);

  function submit(e?: FormEvent) {
    e?.preventDefault();
    if (text.trim().length === 0 || send.isPending || disabled) {
      return;
    }
    send.mutate(text, { onSuccess: () => setText("") });
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) {
      submit();
    }
  }

  return (
    <form onSubmit={submit} className="space-y-1">
      <div className="flex items-end gap-2">
        <Textarea
          aria-label="Reply"
          placeholder="Write a reply… (Ctrl+Enter to send)"
          value={text}
          onChange={(e) => setText(e.target.value)}
          onKeyDown={onKeyDown}
          disabled={send.isPending || disabled}
          className="max-h-48"
        />
        <Button type="submit" disabled={send.isPending || disabled || text.trim().length === 0}>
          <Send />
          Send
        </Button>
      </div>
      {send.error && <p className="text-sm text-destructive">{send.error.message}</p>}
    </form>
  );
}
