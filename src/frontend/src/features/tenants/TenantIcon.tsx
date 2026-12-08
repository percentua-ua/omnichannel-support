import type { Tenant } from "@/api/client";
import { useProtectedUrl } from "@/auth/useProtectedUrl";

/**
 * The tenant's icon, only ever as an image from `iconUrl`, never as inline SVG markup (TEN-065); fetched with the access
 * token and shown from an object URL (AUTH-044).
 */
export function TenantIcon({ tenant, className = "size-6" }: { tenant: Tenant; className?: string }) {
  const { url } = useProtectedUrl(tenant.iconUrl);
  return <img src={url ?? undefined} alt="" data-icon-url={tenant.iconUrl} className={`${className} shrink-0 rounded`} />;
}
