import { Send } from "lucide-react";
import { useState, type FormEvent } from "react";
import type { WhatsAppTemplate } from "@/api/client";
import { useSendTemplate, useWhatsAppTemplates } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

const keyOf = (t: WhatsAppTemplate) => `${t.name}|${t.language}`;

/** UI-015 */
export function TemplatePicker({ conversationId }: { conversationId: string }) {
  const { data: templates = [], isPending } = useWhatsAppTemplates();
  const send = useSendTemplate(conversationId);
  const [selectedKey, setSelectedKey] = useState("");
  const [parameters, setParameters] = useState<string[]>([]);

  const selected = templates.find((t) => keyOf(t) === selectedKey);
  const complete = selected !== undefined && parameters.length === selected.parameterCount && parameters.every((p) => p.trim().length > 0);

  function choose(key: string) {
    setSelectedKey(key);
    setParameters(Array.from({ length: templates.find((t) => keyOf(t) === key)?.parameterCount ?? 0 }, () => ""));
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (!selected || !complete || send.isPending) {
      return;
    }
    send.mutate(
      { name: selected.name, language: selected.language, parameters: parameters.map((p) => p.trim()) },
      { onSuccess: () => choose("") },
    );
  }

  if (!isPending && templates.length === 0) {
    return <p className="text-sm text-muted-foreground">No approved WhatsApp templates.</p>;
  }

  return (
    <form onSubmit={submit} className="space-y-2" aria-label="Template message">
      <select
        aria-label="Template"
        className="h-9 w-full rounded-md border bg-background px-2 text-sm"
        value={selectedKey}
        disabled={send.isPending}
        onChange={(e) => choose(e.target.value)}
      >
        <option value="">Choose a template…</option>
        {templates.map((t) => (
          <option key={keyOf(t)} value={keyOf(t)}>
            {t.name} ({t.language})
          </option>
        ))}
      </select>
      {selected && (
        <>
          <p className="whitespace-pre-wrap rounded-md bg-muted px-3 py-2 text-sm">{selected.body}</p>
          <div className="flex flex-wrap items-end gap-2">
            {parameters.map((value, i) => (
              <Input
                key={i}
                aria-label={`Parameter ${i + 1}`}
                placeholder={`{{${i + 1}}}`}
                value={value}
                disabled={send.isPending}
                onChange={(e) => setParameters((current) => current.map((p, j) => (j === i ? e.target.value : p)))}
                className="w-40"
              />
            ))}
            <Button type="submit" disabled={!complete || send.isPending}>
              <Send />
              Send template
            </Button>
          </div>
        </>
      )}
      {send.error && <p className="text-sm text-destructive">{send.error.message}</p>}
    </form>
  );
}
