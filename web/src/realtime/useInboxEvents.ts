import { HubConnectionBuilder, LogLevel, type HubConnection } from "@microsoft/signalr";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { queryKeys } from "@/api/queries";

export type LiveState = "connecting" | "live" | "reconnecting";

/** Payload of the hub's `inboxChanged` event (API-010). */
export type InboxChange = { entity: "conversation" | "message" | "draft"; id: string; conversationId: string | null };

export function applyInboxChange(queryClient: QueryClient, change: InboxChange) {
  void queryClient.invalidateQueries({ queryKey: queryKeys.conversations });
  if (!change.conversationId) {
    return;
  }
  const key =
    change.entity === "message"
      ? queryKeys.messages(change.conversationId)
      : change.entity === "draft"
        ? queryKeys.draft(change.conversationId)
        : queryKeys.conversation(change.conversationId);
  void queryClient.invalidateQueries({ queryKey: key });
}

const maxRetryDelayMs = 30_000;

/** Keeps a SignalR connection to `/hubs/inbox` open and refetches what changed (UI-003). */
export function useInboxEvents(): LiveState {
  const queryClient = useQueryClient();
  const [state, setState] = useState<LiveState>("connecting");

  useEffect(() => {
    let stopped = false;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;

    const connection: HubConnection = new HubConnectionBuilder()
      .withUrl("/hubs/inbox")
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => Math.min(1000 * 2 ** ctx.previousRetryCount, maxRetryDelayMs) })
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on("inboxChanged", (change: InboxChange) => applyInboxChange(queryClient, change));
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
  }, [queryClient]);

  return state;
}
