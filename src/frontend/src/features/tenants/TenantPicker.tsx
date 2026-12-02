import { Link } from "react-router";
import type { Tenant } from "@/api/client";
import { useTenants } from "@/api/queries";

/** The tenant's icon, only ever as an image from `iconUrl`, never as inline SVG markup (TEN-065). */
export function TenantIcon({ tenant, className = "size-6" }: { tenant: Tenant; className?: string }) {
  return <img src={tenant.iconUrl} alt="" className={`${className} shrink-0 rounded`} />;
}

/** TEN-061: every tenant with its icon, name and description, each opening its inbox. */
export function TenantPicker() {
  const { data, isPending, isError } = useTenants();
  if (isPending) {
    return <p className="p-6 text-sm text-muted-foreground">Loading…</p>;
  }
  if (isError) {
    return <p className="p-6 text-sm text-destructive">Could not load the shops.</p>;
  }
  return (
    <ul className="mx-auto flex max-w-md flex-col gap-2 p-6" aria-label="Shops">
      {data.map((tenant) => (
        <li key={tenant.id}>
          <Link to={`/t/${tenant.id}/inbox`} className="flex items-center gap-3 rounded-lg border p-3 hover:bg-accent/60">
            <TenantIcon tenant={tenant} className="size-10" />
            <span className="flex flex-col">
              <span className="font-medium">{tenant.name}</span>
              <span className="text-sm text-muted-foreground">{tenant.description}</span>
            </span>
          </Link>
        </li>
      ))}
    </ul>
  );
}
