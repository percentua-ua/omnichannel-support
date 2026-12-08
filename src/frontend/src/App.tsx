import { Navigate, Route, Routes } from "react-router";
import { AuthGate } from "@/auth/AuthGate";
import { LoginPage } from "@/auth/LoginPage";
import { NoAccessPage } from "@/auth/NoAccessPage";
import { TenantLayout } from "@/components/Layout";
import { InboxPage } from "@/features/inbox/InboxPage";
import { JobsPage } from "@/features/jobs/JobsPage";
import { KnowledgePage } from "@/features/knowledge/KnowledgePage";
import { SessionsPage } from "@/features/sessions/SessionsPage";
import { HomePage } from "@/features/tenants/HomePage";

/**
 * TEN-060, TEN-061, AUTH-040..046: `/login` and `/no-access` without a session; everything else needs one: the tenant
 * list at `/`, each tenant's pages under `/t/{tenantId}`, the SuperAdmin Sessions page.
 */
export function App() {
  return (
    <Routes>
      <Route path="login" element={<LoginPage />} />
      <Route path="no-access" element={<NoAccessPage />} />
      <Route
        path="*"
        element={
          <AuthGate>
            <SignedInRoutes />
          </AuthGate>
        }
      />
    </Routes>
  );
}

function SignedInRoutes() {
  return (
    <Routes>
      <Route index element={<HomePage />} />
      <Route path="sessions" element={<SessionsPage />} />
      <Route path="t/:tenantId" element={<TenantLayout />}>
        <Route index element={<Navigate to="inbox" replace />} />
        <Route path="inbox/:conversationId?" element={<InboxPage />} />
        <Route path="knowledge" element={<KnowledgePage />} />
        <Route path="jobs" element={<JobsPage />} />
        <Route path="*" element={<Navigate to="inbox" replace />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
