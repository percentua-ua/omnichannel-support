import { TriangleAlert } from "lucide-react";
import type { SystemStatus } from "@/api/client";
import { useSystemStatus } from "@/api/queries";
import { Alert } from "@/components/ui/alert";

export function configurationWarnings(status: SystemStatus): string[] {
  const warnings: string[] = [];
  if (!status.ai.enabled) warnings.push("AI drafts are disabled (Anthropic:ApiKey is not set).");
  if (!status.embeddings.enabled) warnings.push("Embeddings are disabled (Voyage:ApiKey is not set), so drafts have no knowledge sources.");
  if (status.channels.length === 0) warnings.push("No channel is configured, so no messages will arrive.");
  if (status.knowledgeSources.length === 0) warnings.push("No knowledge source is configured (MarkdownKnowledge or Confluence).");
  return warnings;
}

/** UI-002 */
export function StatusBanner() {
  const { data } = useSystemStatus();
  const warnings = data ? configurationWarnings(data) : [];
  if (warnings.length === 0) {
    return null;
  }
  return (
    <Alert variant="warning" className="rounded-none border-x-0 border-t-0">
      <TriangleAlert />
      <ul className="space-y-0.5">
        {warnings.map((w) => (
          <li key={w}>{w}</li>
        ))}
      </ul>
    </Alert>
  );
}
