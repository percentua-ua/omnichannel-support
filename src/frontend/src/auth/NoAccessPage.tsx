import { Button } from "@/components/ui/button";
import { loginUrl } from "./loginUrl";

/** AUTH-041: a Google account that is not a configured user. The URL carries no email (AUTH-003). */
export function NoAccessPage() {
  return (
    <div className="mx-auto flex max-w-sm flex-col items-center gap-4 p-10 text-center">
      <h1 className="text-lg font-semibold">No access</h1>
      <p className="text-sm text-muted-foreground">
        The Google account you used has no access to SupportHub. Ask an administrator to add it, or sign in with another account.
      </p>
      <Button asChild>
        <a href={loginUrl("/", true)}>Try another account</a>
      </Button>
    </div>
  );
}
