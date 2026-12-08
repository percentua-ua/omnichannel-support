import { useTenant } from "@/api/ApiProvider";
import type { TenantRole } from "@/api/client";
import { useMe } from "./MeProvider";

/** The user's role in a tenant (TenantAdmin for a SuperAdmin), or null. */
export function useRoleIn(tenantId: string): TenantRole | null {
  return useMe().tenants.find((t) => t.id === tenantId)?.role ?? null;
}

/** AUTH-043: whether the TenantAdmin-only actions of the current tenant are shown. */
export function useIsTenantAdmin(): boolean {
  return useRoleIn(useTenant().id) === "TenantAdmin";
}
