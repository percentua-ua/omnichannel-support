import { HubConnectionBuilder, LogLevel, type HubConnection } from "@microsoft/signalr";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useRootApi } from "@/api/ApiProvider";
import { tenantKeys } from "@/api/queries";

export type LiveState = "connecting" | "live" | "reconnecting";

/** Payload of the hub's `inboxChanged` event (API-010). */
export type InboxChange = { entity: "conversation" | "message" | "draft"; id: string; conversationId: string | null };

/** Refetches what changed; the events come from one tenant's hub, so only that tenant's queries are touched. */
export function applyInboxChange(queryClient: QueryClient, tenantId: string, change: InboxChange) {
  const keys = tenantKeys(tenantId);
  void queryClient.invalidateQueries({ queryKey: keys.conversations });
  if (!change.conversationId) {
    return;
  }
  const key =
    change.entity === "message"
      ? keys.messages(change.conversationId)
      : change.entity === "draft"
        ? keys.draft(change.conversationId)
        : keys.conversation(change.conversationId);
  void queryClient.invalidateQueries({ queryKey: key });
}

const maxRetryDelayMs = 30_000;

/**
 * Keeps a SignalR connection to the tenant's hub `/hubs/t/{tenantId}/inbox` open and refetches what changed (UI-003);
 * a new tenant gets a new connection (TEN-064).
 */
export function useInboxEvents(tenantId: string): LiveState {
  const queryClient = useQueryClient();
  const api = useRootApi();
  const [state, setState] = useState<LiveState>("connecting");

  useEffect(() => {
    let stopped = false;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;

    const connection: HubConnection = new HubConnectionBuilder()
      // AUTH-044: the access token, refreshed when needed (WebSockets send it as ?access_token=).
      .withUrl(`/hubs/t/${tenantId}/inbox`, { accessTokenFactory: () => api.auth.accessToken() })
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => Math.min(1000 * 2 ** ctx.previousRetryCount, maxRetryDelayMs) })
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on("inboxChanged", (change: InboxChange) => applyInboxChange(queryClient, tenantId, change));
    connection.onreconnecting(() => setState("reconnecting"));
    connection.onreconnected(() => {
      setState("live");
      void queryClient.invalidateQueries();
    });
    connection.onclose(() => {
      if (!stopped) {
        setState("reconnecting");
        scheduleStart(1);
      }
    });

    function scheduleStart(attempt: number) {
      retryTimer = setTimeout(() => void start(attempt), Math.min(1000 * 2 ** attempt, maxRetryDelayMs));
    }

    async function start(attempt: number) {
      try {
        await connection.start();
        if (stopped) {
          return;
        }
        setState("live");
        if (attempt > 0) {
          void queryClient.invalidateQueries();
        }
      } catch {
        if (!stopped) {
          setState("reconnecting");
          scheduleStart(attempt + 1);
        }
      }
    }

    void start(0);
    return () => {
      stopped = true;
      clearTimeout(retryTimer);
      void connection.stop();
    };
  }, [api, queryClient, tenantId]);

  return state;
}
