import { Navigate, Route, Routes } from "react-router";
import { TenantLayout } from "@/components/Layout";
import { InboxPage } from "@/features/inbox/InboxPage";
import { JobsPage } from "@/features/jobs/JobsPage";
import { KnowledgePage } from "@/features/knowledge/KnowledgePage";
import { TenantPicker } from "@/features/tenants/TenantPicker";

/** TEN-060, TEN-061: the tenant picker at `/`, each tenant's pages under `/t/{tenantId}`. */
export function App() {
  return (
    <Routes>
      <Route index element={<TenantPicker />} />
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
