import { useLocation } from "react-router";
import { Button } from "@/components/ui/button";
import { loginUrl } from "./loginUrl";

const errors: Record<string, string> = {
  "google-not-configured": "Google sign-in is not configured on the server (Auth:Google:ClientId / ClientSecret).",
  "sign-in-failed": "Google sign-in did not complete. Please try again.",
};

/** AUTH-040: shown for `/login` and for any page without a session; signs in and comes back to that page. */
export function LoginPage() {
  const { pathname, search } = useLocation();
  const error = new URLSearchParams(search).get("error");
  const returnUrl = pathname === "/login" ? "/" : `${pathname}${search}`;
  return (
    <div className="mx-auto flex max-w-sm flex-col items-center gap-4 p-10 text-center">
      <h1 className="text-lg font-semibold">SupportHub</h1>
      <p className="text-sm text-muted-foreground">Sign in with your work Google account.</p>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {errors[error] ?? "Sign-in failed."}
        </p>
      )}
      <Button asChild>
        <a href={loginUrl(returnUrl)}>Sign in with Google</a>
      </Button>
    </div>
  );
}
