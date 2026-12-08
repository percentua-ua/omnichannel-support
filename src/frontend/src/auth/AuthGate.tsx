import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, type ReactNode } from "react";
import { useRootApi } from "@/api/ApiProvider";
import { ApiError } from "@/api/client";
import { LoginPage } from "./LoginPage";
import { MeProvider } from "./MeProvider";

export const meKey = ["me"] as const;

/**
 * AUTH-040: on load, exchange the refresh cookie for an access token, then load the user; without a session (or once
 * any call finds it gone) the sign-in page is shown instead of the app.
 */
export function AuthGate({ children }: { children: ReactNode }) {
  const api = useRootApi();
  const queryClient = useQueryClient();
  const me = useQuery({
    queryKey: meKey,
    queryFn: async () => {
      if (!(api.auth.current() ?? (await api.auth.refresh()))) {
        return null;
      }
      try {
        return await api.me();
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) {
          return null;
        }
        throw error;
      }
    },
    staleTime: Infinity,
    retry: false,
  });
  useEffect(() => api.auth.onSignedOut(() => queryClient.setQueryData(meKey, null)), [api, queryClient]);

  if (me.isPending) {
    return <p className="p-6 text-sm text-muted-foreground">Loading…</p>;
  }
  if (me.isError) {
    return <p className="p-6 text-sm text-destructive">Could not load your account: {me.error.message}</p>;
  }
  if (!me.data) {
    return <LoginPage />;
  }
  return <MeProvider me={me.data}>{children}</MeProvider>;
}
