import { Link } from "react-router";
import type { Tenant } from "@/api/client";
import { useTenants } from "@/api/queries";
import { useRoleIn } from "@/auth/useAccess";
import { Badge } from "@/components/ui/badge";
import { roleLabels } from "./roleLabels";
import { TenantIcon } from "./TenantIcon";

/** TEN-061, AUTH-045: every tenant the user may open, with its icon, name, description and the user's role. */
export function TenantPicker() {
  const { data, isPending, isError } = useTenants();
  if (isPending) {
    return <p className="p-6 text-sm text-muted-foreground">Loading…</p>;
  }
  if (isError) {
    return <p className="p-6 text-sm text-destructive">Could not load the shops.</p>;
  }
  if (data.length === 0) {
    return <p className="p-6 text-center text-sm text-muted-foreground">You have no shops.</p>;
  }
  return (
    <ul className="mx-auto flex max-w-md flex-col gap-2 p-6" aria-label="Shops">
      {data.map((tenant) => (
        <TenantItem key={tenant.id} tenant={tenant} />
      ))}
    </ul>
  );
}

function TenantItem({ tenant }: { tenant: Tenant }) {
  const role = useRoleIn(tenant.id);
  return (
    <li>
      <Link to={`/t/${tenant.id}/inbox`} className="flex items-center gap-3 rounded-lg border p-3 hover:bg-accent/60">
        <TenantIcon tenant={tenant} className="size-10" />
        <span className="flex flex-1 flex-col">
          <span className="font-medium">{tenant.name}</span>
          <span className="text-sm text-muted-foreground">{tenant.description}</span>
        </span>
        {role && <Badge variant="secondary">{roleLabels[role]}</Badge>}
      </Link>
    </li>
  );
}
