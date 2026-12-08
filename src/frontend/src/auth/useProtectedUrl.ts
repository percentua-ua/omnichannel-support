import { useEffect, useState } from "react";
import { useRootApi } from "@/api/ApiProvider";

/**
 * AUTH-044: `<img src>` and links cannot send the bearer token, so protected files are fetched with it and shown from an
 * object URL. Null while loading, and when the browser has no object URLs (tests), the error is `failed`.
 */
export function useProtectedUrl(path: string | null): { url: string | null; failed: boolean } {
  const api = useRootApi();
  const [state, setState] = useState<{ url: string | null; failed: boolean }>({ url: null, failed: false });
  useEffect(() => {
    if (!path || typeof URL.createObjectURL !== "function") {
      return;
    }
    let url: string | null = null;
    let cancelled = false;
    api
      .blob(path)
      .then((blob) => {
        if (!cancelled) {
          url = URL.createObjectURL(blob);
          setState({ url, failed: false });
        }
      })
      .catch(() => !cancelled && setState({ url: null, failed: true }));
    return () => {
      cancelled = true;
      if (url) {
        URL.revokeObjectURL(url);
      }
    };
  }, [api, path]);
  return state;
}
