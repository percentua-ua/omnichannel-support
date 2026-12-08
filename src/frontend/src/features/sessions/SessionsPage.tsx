import { Link, Navigate } from "react-router";
import { useRevokeSession, useRevokeUserSessions, useSessions } from "@/api/queries";
import { useMe } from "@/auth/MeProvider";
import { UserMenu } from "@/auth/UserMenu";
import { Button } from "@/components/ui/button";
import { dateTime } from "@/lib/format";

/** AUTH-046: SuperAdmins see who is signed in and can end a session, or every session of a user, at once. */
export function SessionsPage() {
  if (!useMe().isSuperAdmin) {
    return <Navigate to="/" replace />;
  }
  return <Sessions />;
}

function Sessions() {
  const { data: sessions = [], isLoading, error } = useSessions();
  const revoke = useRevokeSession();
  const revokeUser = useRevokeUserSessions();
  const failure = error ?? revoke.error ?? revokeUser.error;
  return (
    <div className="flex min-h-screen flex-col">
      <header className="flex h-12 shrink-0 items-center gap-6 border-b px-4">
        <Link to="/" className="font-semibold">
          SupportHub
        </Link>
        <div className="ml-auto">
          <UserMenu />
        </div>
      </header>
      <div className="mx-auto w-full max-w-6xl space-y-4 p-6">
        <h1 className="text-lg font-semibold">Sessions</h1>
        {failure && <p className="text-sm text-destructive">{failure.message}</p>}
        {isLoading && <p className="text-sm text-muted-foreground">Loading…</p>}
        <table className="w-full text-sm">
          <thead className="border-b text-left text-xs text-muted-foreground">
            <tr>
              <th className="py-2 font-medium">User</th>
              <th className="font-medium">Signed in</th>
              <th className="font-medium">Last used</th>
              <th className="font-medium">Expires</th>
              <th className="font-medium">Browser</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {sessions.map((s) => (
              <tr key={s.id} className="border-b align-top">
                <td className="py-2">{s.email}</td>
                <td>{dateTime(s.createdAt)}</td>
                <td>{dateTime(s.lastUsedAt)}</td>
                <td>{dateTime(s.expiresAt)}</td>
                <td className="max-w-xs truncate text-xs text-muted-foreground" title={s.userAgent}>
                  {s.userAgent}
                </td>
                <td className="space-x-2 py-1 text-right whitespace-nowrap">
                  <Button variant="outline" size="sm" disabled={revoke.isPending} onClick={() => revoke.mutate(s.id)}>
                    Revoke
                  </Button>
                  <Button
                    variant="destructive"
                    size="sm"
                    disabled={revokeUser.isPending}
                    onClick={() => revokeUser.mutate(s.email)}
                    aria-label={`Revoke all sessions of ${s.email}`}
                  >
                    Revoke all of this user
                  </Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {!isLoading && sessions.length === 0 && <p className="text-sm text-muted-foreground">No active sessions.</p>}
      </div>
    </div>
  );
}
