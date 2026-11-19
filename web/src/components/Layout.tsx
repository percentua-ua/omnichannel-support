import { NavLink, Outlet } from "react-router";
import { cn } from "@/lib/utils";
import { useInboxEvents, type LiveState } from "@/realtime/useInboxEvents";
import { StatusBanner } from "./StatusBanner";

const pages = [
  { to: "/inbox", label: "Inbox" },
  { to: "/knowledge", label: "Knowledge" },
  { to: "/jobs", label: "Jobs" },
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

/** UI-001, UI-003 */
export function Layout() {
  const live = useInboxEvents();
  return (
    <div className="flex h-screen flex-col">
      <header className="flex h-12 shrink-0 items-center gap-6 border-b px-4">
        <span className="font-semibold">SupportHub</span>
        <nav className="flex gap-1">
          {pages.map((p) => (
            <NavLink
              key={p.to}
              to={p.to}
              className={({ isActive }) =>
                cn("rounded-md px-3 py-1.5 text-sm text-muted-foreground hover:text-foreground", isActive && "bg-accent text-foreground")
              }
            >
              {p.label}
            </NavLink>
          ))}
        </nav>
        <div className="ml-auto">
          <LiveIndicator state={live} />
        </div>
      </header>
      <StatusBanner />
      <main className="min-h-0 flex-1">
        <Outlet />
      </main>
    </div>
  );
}
