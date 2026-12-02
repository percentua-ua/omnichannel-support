import { NavLink } from "react-router";
import { useTenant } from "@/api/ApiProvider";
import type { ConversationDto, ConversationStatus } from "@/api/client";
import { useConversations } from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { conversationStatusLabels, relativeTime } from "@/lib/format";
import { cn } from "@/lib/utils";

const filters: { label: string; status?: ConversationStatus }[] = [
  { label: "All" },
  ...(Object.entries(conversationStatusLabels) as [ConversationStatus, string][]).map(([status, label]) => ({ label, status })),
];

function ConversationItem({ conversation: c }: { conversation: ConversationDto }) {
  const tenant = useTenant();
  return (
    <NavLink
      to={`/t/${tenant.id}/inbox/${c.id}`}
      className={({ isActive }) => cn("block border-b px-4 py-3 hover:bg-accent/60", isActive && "bg-accent")}
    >
      <div className="flex items-center gap-2">
        <span className={cn("truncate text-sm", c.unreadCount > 0 ? "font-semibold" : "font-medium")}>{c.title || "Unknown customer"}</span>
        <Badge variant="outline" className="text-[10px]">
          {c.channel}
        </Badge>
        <time className="ml-auto shrink-0 text-xs text-muted-foreground" dateTime={c.lastMessageAt}>
          {relativeTime(c.lastMessageAt)}
        </time>
      </div>
      <div className="mt-1 flex items-center gap-2">
        <p className="truncate text-sm text-muted-foreground">{c.lastMessagePreview}</p>
        {c.unreadCount > 0 && (
          <Badge className="ml-auto rounded-full px-1.5" aria-label={`${c.unreadCount} unread`}>
            {c.unreadCount}
          </Badge>
        )}
      </div>
      <p className="mt-1 text-xs text-muted-foreground">{conversationStatusLabels[c.status]}</p>
    </NavLink>
  );
}

export function ConversationList({ status, onStatusChange }: { status?: ConversationStatus; onStatusChange: (s?: ConversationStatus) => void }) {
  const { data: conversations = [], isLoading } = useConversations(status);
  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <div className="flex flex-wrap gap-1 border-b px-3 py-2" role="group" aria-label="Filter by status">
        {filters.map((f) => (
          <button
            key={f.label}
            type="button"
            aria-pressed={f.status === status}
            onClick={() => onStatusChange(f.status)}
            className={cn(
              "rounded-md px-2 py-1 text-xs text-muted-foreground hover:text-foreground",
              f.status === status && "bg-accent font-medium text-foreground",
            )}
          >
            {f.label}
          </button>
        ))}
      </div>
      <nav className="min-h-0 flex-1 overflow-y-auto" aria-label="Conversations">
        {!isLoading && conversations.length === 0 && <p className="p-4 text-sm text-muted-foreground">No conversations.</p>}
        {conversations.map((c) => (
          <ConversationItem key={c.id} conversation={c} />
        ))}
      </nav>
    </div>
  );
}
