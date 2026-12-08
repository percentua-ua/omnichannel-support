import { useEffect } from "react";
import { UserMenu } from "@/auth/UserMenu";
import { TenantPicker } from "./TenantPicker";

/** AUTH-045: after sign-in to `/`, the tenants the user may open (shown even when there is only one). */
export function HomePage() {
  useEffect(() => {
    document.title = "SupportHub";
  }, []);
  return (
    <div className="flex min-h-screen flex-col">
      <header className="flex h-12 shrink-0 items-center gap-6 border-b px-4">
        <span className="font-semibold">SupportHub</span>
        <div className="ml-auto">
          <UserMenu />
        </div>
      </header>
      <h1 className="pt-6 text-center font-semibold">Your shops</h1>
      <TenantPicker />
    </div>
  );
}
