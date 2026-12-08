import { useEffect } from "react";
import { NavLink, Outlet, useParams } from "react-router";
import { TenantProvider, useTenant } from "@/api/ApiProvider";
import { useTenants } from "@/api/queries";
import { UserMenu } from "@/auth/UserMenu";
import { TenantIcon } from "@/features/tenants/TenantIcon";
import { TenantPicker } from "@/features/tenants/TenantPicker";
import { TenantSwitcher } from "@/features/tenants/TenantSwitcher";
import { cn } from "@/lib/utils";
import { useInboxEvents, type LiveState } from "@/realtime/useInboxEvents";
import { StatusBanner } from "./StatusBanner";

const pages = [
  { page: "inbox", label: "Inbox" },
  { page: "knowledge", label: "Knowledge" },
  { page: "jobs", label: "Jobs" },
];

function LiveIndicator({ state }: { state: LiveState }) {
  const live = state === "live";
  return (
    <span className="flex items-center gap-1.5 text-xs text-muted-foreground" aria-live="polite">
      <span className={cn("size-2 rounded-full", live ? "bg-success" : "animate-pulse bg-warning")} />
      {live ? "Live" : state === "connecting" ? "Connecting…" : "Reconnecting…"}
    </span>
  );
}

/**
 * The pages of the tenant in the path (TEN-060). An unknown tenant gets the picker and no tenant-scoped calls (TEN-063);
 * a new tenant remounts everything below, so no state of the previous one survives (TEN-064).
 */
export function TenantLayout() {
  const { tenantId } = useParams();
  const { data, isPending, isError } = useTenants();
  if (isPending) {
    return <p className="p-6 text-sm text-muted-foreground">Loading…</p>;
  }
  const tenant = data?.find((t) => t.id === tenantId);
  if (!tenant) {
    return (
      <div className="p-6">
        <h1 className="text-center font-semibold">{isError ? "Could not load the shops" : "Unknown tenant"}</h1>
        <TenantPicker />
      </div>
    );
  }
  return (
    <TenantProvider key={tenant.id} tenant={tenant}>
      <Layout />
    </TenantProvider>
  );
}

function Layout() {
  const tenant = useTenant();
  const live = useInboxEvents(tenant.id);
  useEffect(() => {
    document.title = tenant.name;
  }, [tenant.name]);
  return (
    <div className="flex h-screen flex-col">
      <header className="flex h-12 shrink-0 items-center gap-6 border-b px-4">
        <span className="flex shrink-0 items-center gap-2 whitespace-nowrap font-semibold" title={tenant.description}>
          <TenantIcon tenant={tenant} />
          {tenant.name}
        </span>
        <nav className="flex gap-1">
          {pages.map((p) => (
            <NavLink
              key={p.page}
              to={`/t/${tenant.id}/${p.page}`}
              className={({ isActive }) =>
                cn("rounded-md px-3 py-1.5 text-sm text-muted-foreground hover:text-foreground", isActive && "bg-accent text-foreground")
              }
            >
              {p.label}
            </NavLink>
          ))}
        </nav>
        <div className="ml-auto flex items-center gap-4">
          <TenantSwitcher />
          <LiveIndicator state={live} />
          <UserMenu />
        </div>
      </header>
      <StatusBanner />
      <main className="min-h-0 flex-1">
        <Outlet />
      </main>
    </div>
  );
}
