import { Check, ExternalLink, RefreshCw, Sparkles, X } from "lucide-react";
import { useState } from "react";
import { ApiError, type Draft } from "@/api/client";
import { useApproveDraft, useRegenerateDraft, useRejectDraft } from "@/api/queries";
import { Alert } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardFooter, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";

const isConflict = (error: unknown) => error instanceof ApiError && error.status === 409;

type Props = {
  draft: Draft;
  conversationId: string;
  /** Called on 409: another operator approved or rejected the draft first (UI-023). */
  onHandledElsewhere: () => void;
  /** False when the reply window doesn't allow free-form replies (UI-014). */
  canSend: boolean;
};

/** UI-020, UI-021, UI-024. Mount with `key={draft.id}` so edits reset for a new draft. */
export function DraftCard({ draft, conversationId, onHandledElsewhere, canSend }: Props) {
  const [text, setText] = useState(draft.text);
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  const onError = (e: Error) => isConflict(e) && onHandledElsewhere();
  const approve = useApproveDraft(conversationId);
  const reject = useRejectDraft(conversationId);
  const regenerate = useRegenerateDraft(conversationId);

  const busy = approve.isPending || reject.isPending || regenerate.isPending;
  const error = [approve.error, reject.error, regenerate.error].find((e) => e && !isConflict(e));
  const edited = text.trim() !== draft.text.trim();

  return (
    <Card className="gap-3 border-primary/20 bg-secondary/40" aria-label="AI draft">
      <CardHeader>
        <Sparkles className="size-4 text-muted-foreground" />
        <CardTitle className="text-sm">AI draft</CardTitle>
        <Badge variant="outline">Confidence {Math.round(draft.confidence * 100)}%</Badge>
        {draft.needsHuman && <Badge variant="warning">Needs human</Badge>}
      </CardHeader>
      <CardContent className="space-y-3">
        {draft.needsHuman && draft.reason && <p className="text-sm text-muted-foreground">{draft.reason}</p>}
        {draft.uncovered && (
          <p className="text-sm text-muted-foreground" aria-label="Not in knowledge base">
            Not in knowledge base: {draft.uncovered}
          </p>
        )}
        <Textarea aria-label="Draft text" value={text} onChange={(e) => setText(e.target.value)} disabled={busy} className="bg-background" />
        {draft.citations.length > 0 && (
          <ul className="flex flex-wrap gap-x-4 gap-y-1 text-sm" aria-label="Citations">
            {draft.citations.map((c) => (
              <li key={c.chunkId}>
                <a href={c.url} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 text-primary underline-offset-4 hover:underline">
                  {c.title}
                  <ExternalLink className="size-3" />
                </a>
              </li>
            ))}
          </ul>
        )}
        {error && <Alert variant="destructive">{error.message}</Alert>}
      </CardContent>
      <CardFooter>
        {rejecting ? (
          <>
            <Input aria-label="Reject reason" placeholder="Reason (optional)" value={reason} onChange={(e) => setReason(e.target.value)} className="max-w-xs bg-background" />
            <Button variant="destructive" size="sm" disabled={busy} onClick={() => reject.mutate({ draftId: draft.id, reason: reason.trim() || null }, { onError })}>
              Confirm reject
            </Button>
            <Button variant="ghost" size="sm" onClick={() => setRejecting(false)}>
              Cancel
            </Button>
          </>
        ) : (
          <>
            <Button size="sm" disabled={busy || !canSend || text.trim().length === 0} onClick={() => approve.mutate({ draftId: draft.id, finalText: edited ? text : null }, { onError })}>
              <Check />
              Approve & send
            </Button>
            <Button variant="outline" size="sm" disabled={busy} onClick={() => setRejecting(true)}>
              <X />
              Reject
            </Button>
            <Button variant="ghost" size="sm" disabled={busy} onClick={() => regenerate.mutate()}>
              <RefreshCw />
              Regenerate
            </Button>
          </>
        )}
      </CardFooter>
    </Card>
  );
}
