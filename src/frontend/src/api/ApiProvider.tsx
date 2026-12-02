import { createContext, useContext, useMemo, useState, type ReactNode } from "react";
import { createApi, type Api, type RootApi, type Tenant } from "./client";

const ApiContext = createContext<RootApi | null>(null);
const TenantContext = createContext<Tenant | null>(null);

export function ApiProvider({ api, children }: { api?: RootApi; children: ReactNode }) {
  const [value] = useState(() => api ?? createApi());
  return <ApiContext.Provider value={value}>{children}</ApiContext.Provider>;
}

/** The tenant whose pages are shown; every tenant-scoped call below it uses this tenant (TEN-060). */
export function TenantProvider({ tenant, children }: { tenant: Tenant; children: ReactNode }) {
  return <TenantContext.Provider value={tenant}>{children}</TenantContext.Provider>;
}

export function useRootApi(): RootApi {
  const api = useContext(ApiContext);
  if (!api) {
    throw new Error("useApi must be used inside <ApiProvider>");
  }
  return api;
}

export function useTenant(): Tenant {
  const tenant = useContext(TenantContext);
  if (!tenant) {
    throw new Error("useTenant must be used inside <TenantProvider>");
  }
  return tenant;
}

/** The current tenant's API. */
export function useApi(): Api {
  const root = useRootApi();
  const { id } = useTenant();
  return useMemo(() => root.tenant(id), [root, id]);
}
