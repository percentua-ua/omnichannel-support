import { useState } from "react";
import { useParams } from "react-router";
import type { ConversationStatus } from "@/api/client";
import { useSystemStatus } from "@/api/queries";
import { useIsTenantAdmin } from "@/auth/useAccess";
import { ConversationList } from "./ConversationList";
import { ConversationView } from "./ConversationView";
import { SimulatorForm } from "./SimulatorForm";

export function InboxPage() {
  const { conversationId } = useParams();
  const [status, setStatus] = useState<ConversationStatus | undefined>();
  const { data: system } = useSystemStatus();
  // AUTH-043: the simulator is a TenantAdmin action.
  const isAdmin = useIsTenantAdmin();
  const simulator = isAdmin && (system?.channels.includes("Simulator") ?? false);

  return (
    <div className="grid h-full grid-cols-[22rem_1fr]">
      <aside className="flex min-h-0 flex-col border-r">
        {simulator && <SimulatorForm />}
        <ConversationList status={status} onStatusChange={setStatus} />
      </aside>
      <div className="min-h-0">
        {conversationId ? (
          <ConversationView key={conversationId} conversationId={conversationId} />
        ) : (
          <p className="p-6 text-sm text-muted-foreground">Select a conversation.</p>
        )}
      </div>
    </div>
  );
}
