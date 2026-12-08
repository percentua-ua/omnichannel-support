/** Sent on /auth/refresh and /auth/logout (AUTH-025). */
export const requestedWith = { "X-Requested-With": "SupportHub" } as const;

/** How long before expiry the access token is refreshed proactively. */
const refreshAheadMs = 60_000;

export type TokenManager = ReturnType<typeof createTokenManager>;

/**
 * AUTH-044: the access token lives only in this closure (never in storage). The refresh token is an HttpOnly cookie the
 * browser sends to /auth/refresh by itself. One refresh at a time per tab; other tabs refresh on their own (AUTH-007).
 */
export function createTokenManager(fetchImpl: typeof fetch) {
  let token: string | null = null;
  let inflight: Promise<string | null> | null = null;
  let timer: ReturnType<typeof setTimeout> | undefined;
  const signedOutListeners = new Set<() => void>();

  function set(value: string | null, expiresAt?: string) {
    token = value;
    clearTimeout(timer);
    if (value && expiresAt) {
      // setTimeout fires at once for delays beyond 2^31-1 ms, so long lifetimes are capped.
      const delay = Math.min(Math.max(new Date(expiresAt).getTime() - Date.now() - refreshAheadMs, 5_000), 2 ** 31 - 1);
      timer = setTimeout(() => void refresh(), delay);
    }
  }

  async function doRefresh(): Promise<string | null> {
    try {
      const response = await fetchImpl(
        new Request(new URL("/auth/refresh", window.location.origin), { method: "POST", headers: requestedWith, credentials: "same-origin" }),
      );
      if (!response.ok) {
        set(null);
        return null;
      }
      const body = (await response.json()) as { accessToken: string; expiresAt: string };
      set(body.accessToken, body.expiresAt);
      return body.accessToken;
    } catch {
      set(null);
      return null;
    }
  }

  /** Single-flight: concurrent callers share one request. */
  function refresh(): Promise<string | null> {
    inflight ??= doRefresh().finally(() => {
      inflight = null;
    });
    return inflight;
  }

  function signOut() {
    set(null);
    signedOutListeners.forEach((listener) => listener());
  }

  return {
    current: () => token,
    refresh,
    /** For SignalR's accessTokenFactory: the current token, or a fresh one. */
    accessToken: async () => token ?? (await refresh()) ?? "",
    /** The session is gone: forget the token and tell the app to show the sign-in page. */
    signOut,
    onSignedOut(listener: () => void) {
      signedOutListeners.add(listener);
      return () => void signedOutListeners.delete(listener);
    },
    async logout() {
      await fetchImpl(
        new Request(new URL("/auth/logout", window.location.origin), { method: "POST", headers: requestedWith, credentials: "same-origin" }),
      ).catch(() => undefined);
      signOut();
    },
  };
}
