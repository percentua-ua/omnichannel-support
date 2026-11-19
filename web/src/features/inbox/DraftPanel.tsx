import { Info, LoaderCircle, RefreshCw } from "lucide-react";
import { useState } from "react";
import type { ConversationDto } from "@/api/client";
import { usePendingDraft, useRegenerateDraft } from "@/api/queries";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { DraftCard } from "./DraftCard";
import { allowsFreeForm } from "./ReplyWindowNotice";

export const alreadyHandledMessage = "This draft was already handled";

/** UI-022 drafting state and errors, UI-023 conflicts, otherwise the pending draft (UI-020). Mount with `key={conversation.id}`. */
export function DraftPanel({ conversation }: { conversation: ConversationDto }) {
  const { data: draft } = usePendingDraft(conversation.id);
  const regenerate = useRegenerateDraft(conversation.id);
  const [handledElsewhere, setHandledElsewhere] = useState(false);

  const notice = handledElsewhere && !draft && (
    <Alert>
      <Info />
      {alreadyHandledMessage}
    </Alert>
  );

  if (conversation.isDrafting) {
    return (
      <p className="flex items-center gap-2 text-sm text-muted-foreground">
        <LoaderCircle className="size-4 animate-spin" />
        Drafting…
      </p>
    );
  }
  if (conversation.lastDraftError) {
    return (
      <Alert variant="destructive" className="items-center justify-between">
        <span>Draft failed: {conversation.lastDraftError}</span>
        <Button variant="outline" size="sm" disabled={regenerate.isPending} onClick={() => regenerate.mutate()}>
          <RefreshCw />
          Regenerate
        </Button>
      </Alert>
    );
  }
  return (
    <>
      {notice}
      {draft && (
        <DraftCard
          key={draft.id}
          draft={draft}
          conversationId={conversation.id}
          onHandledElsewhere={() => setHandledElsewhere(true)}
          canSend={allowsFreeForm(conversation.replyWindow)}
        />
      )}
    </>
  );
}
