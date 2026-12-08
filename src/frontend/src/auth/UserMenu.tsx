import { useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router";
import { useRootApi } from "@/api/ApiProvider";
import { Button } from "@/components/ui/button";
import { useMe } from "./MeProvider";

/** AUTH-042, AUTH-046: who is signed in, Sessions for SuperAdmins, Sign out. */
export function UserMenu() {
  const me = useMe();
  const api = useRootApi();
  const queryClient = useQueryClient();
  async function signOut() {
    await api.auth.logout();
    queryClient.clear();
  }
  return (
    <div className="flex items-center gap-3 text-sm">
      {me.isSuperAdmin && (
        <Link to="/sessions" className="text-muted-foreground hover:text-foreground">
          Sessions
        </Link>
      )}
      <span className="text-muted-foreground" title={me.name}>
        {me.email}
      </span>
      <Button variant="outline" size="sm" onClick={() => void signOut()}>
        Sign out
      </Button>
    </div>
  );
}
