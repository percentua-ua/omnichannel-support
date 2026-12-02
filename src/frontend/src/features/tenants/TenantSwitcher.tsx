import { useLocation, useNavigate } from "react-router";
import { useTenant } from "@/api/ApiProvider";
import { useTenants } from "@/api/queries";

/** The page within a tenant (inbox, knowledge or jobs), without a conversation. */
function currentPage(pathname: string) {
  return pathname.split("/")[3] || "inbox";
}

/** TEN-062: opens the same page of another tenant. */
export function TenantSwitcher() {
  const tenant = useTenant();
  const { data } = useTenants();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  return (
    <select
      aria-label="Switch shop"
      className="rounded-md border bg-background px-2 py-1 text-sm"
      value={tenant.id}
      onChange={(event) => void navigate(`/t/${event.target.value}/${currentPage(pathname)}`)}
    >
      {(data ?? [tenant]).map((t) => (
        <option key={t.id} value={t.id}>
          {t.name}
        </option>
      ))}
    </select>
  );
}
