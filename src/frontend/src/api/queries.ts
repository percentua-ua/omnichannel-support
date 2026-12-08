import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { ConversationStatus, JobStatus } from "./client";
import { useApi, useRootApi, useTenant } from "./ApiProvider";

/** Query keys of one tenant: each starts with the tenant id, so tenants never share cached data (TEN-064). */
export function tenantKeys(tenantId: string) {
  return {
    system: [tenantId, "system"] as const,
    conversations: [tenantId, "conversations"] as const,
    conversationList: (status?: ConversationStatus) => [tenantId, "conversations", status ?? "all"] as const,
    conversation: (id: string) => [tenantId, "conversation", id] as const,
    messages: (id: string) => [tenantId, "messages", id] as const,
    draft: (id: string) => [tenantId, "draft", id] as const,
    whatsAppTemplates: [tenantId, "whatsapp-templates"] as const,
    knowledge: [tenantId, "knowledge"] as const,
    knowledgeDocuments: [tenantId, "knowledge-documents"] as const,
    knowledgeDocument: (id: string) => [tenantId, "knowledge-document", id] as const,
    jobs: [tenantId, "jobs"] as const,
    jobList: (status?: JobStatus) => [tenantId, "jobs", status ?? "all"] as const,
  };
}

/** The current tenant's query keys. */
function useKeys() {
  return tenantKeys(useTenant().id);
}

/** Every configured tenant, for the picker, the switcher and resolving the tenant in the path (TEN-061). */
export function useTenants() {
  const api = useRootApi();
  return useQuery({ queryKey: ["tenants"], queryFn: api.tenants, staleTime: 5 * 60_000 });
}

export function useSystemStatus() {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.system, queryFn: api.systemStatus, staleTime: 60_000 });
}

export function useConversations(status?: ConversationStatus) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.conversationList(status), queryFn: () => api.conversations(status) });
}

export function useConversation(id: string) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.conversation(id), queryFn: () => api.conversation(id) });
}

export function useMessages(id: string) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({
    queryKey: keys.messages(id),
    queryFn: async () => (await api.messages(id)).slice().reverse(),
  });
}

export function usePendingDraft(id: string) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.draft(id), queryFn: () => api.draft(id) });
}

/** Refreshes everything that a reply or draft review can change for one conversation. */
function useInvalidateConversation() {
  const keys = useKeys();
  const queryClient = useQueryClient();
  return (id: string) =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: keys.conversations }),
      queryClient.invalidateQueries({ queryKey: keys.conversation(id) }),
      queryClient.invalidateQueries({ queryKey: keys.messages(id) }),
      queryClient.invalidateQueries({ queryKey: keys.draft(id) }),
    ]);
}

export function useSendMessage(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: (text: string) => api.sendMessage(conversationId, text),
    onSettled: () => invalidate(conversationId),
  });
}

export function useWhatsAppTemplates() {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.whatsAppTemplates, queryFn: api.whatsAppTemplates, staleTime: 5 * 60_000 });
}

export function useSendTemplate(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: (template: { name: string; language: string; parameters: string[] }) => api.sendTemplate(conversationId, template),
    onSettled: () => invalidate(conversationId),
  });
}

export function useMarkRead() {
  const keys = useKeys();
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (conversationId: string) => api.markRead(conversationId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: keys.conversations }),
  });
}

export function useSetStatus(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: (status: ConversationStatus) => api.setStatus(conversationId, status),
    onSettled: () => invalidate(conversationId),
  });
}

/** INB-030, UI-016: permanent; the cached conversation is dropped and the list refreshed. */
export function useDeleteConversation(conversationId: string) {
  const keys = useKeys();
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.deleteConversation(conversationId),
    onSuccess: () => {
      for (const key of [keys.conversation(conversationId), keys.messages(conversationId), keys.draft(conversationId)]) {
        queryClient.removeQueries({ queryKey: key });
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.conversations }),
  });
}

export function useRegenerateDraft(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: () => api.regenerateDraft(conversationId),
    onSettled: () => invalidate(conversationId),
  });
}

export function useApproveDraft(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: ({ draftId, finalText }: { draftId: string; finalText: string | null }) => api.approveDraft(draftId, finalText),
    onSettled: () => invalidate(conversationId),
  });
}

export function useRejectDraft(conversationId: string) {
  const api = useApi();
  const invalidate = useInvalidateConversation();
  return useMutation({
    mutationFn: ({ draftId, reason }: { draftId: string; reason: string | null }) => api.rejectDraft(draftId, reason),
    onSettled: () => invalidate(conversationId),
  });
}

export function useKnowledgeStatus() {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.knowledge, queryFn: api.knowledgeStatus, refetchInterval: 10_000 });
}

export function useSyncKnowledge() {
  const keys = useKeys();
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (full: boolean) => api.syncKnowledge(full),
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.knowledge }),
  });
}

export function useKnowledgeDocuments() {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.knowledgeDocuments, queryFn: api.knowledgeDocuments });
}

export function useKnowledgeDocumentContent(documentId: string | undefined) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({
    queryKey: keys.knowledgeDocument(documentId ?? ""),
    queryFn: () => api.knowledgeDocumentContent(documentId!),
    enabled: documentId !== undefined,
  });
}

/** Uploads and deletes change the documents and queue a sync (KNW-007), so both lists refresh. */
function useKnowledgeDocumentMutation<TValue, TResult>(mutationFn: (value: TValue) => Promise<TResult>) {
  const keys = useKeys();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: async () => {
      await queryClient.invalidateQueries({ queryKey: keys.knowledgeDocuments });
      await queryClient.invalidateQueries({ queryKey: keys.knowledge });
    },
  });
}

export function useUploadKnowledgeDocuments() {
  const api = useApi();
  return useKnowledgeDocumentMutation((files: File[]) => api.uploadKnowledgeDocuments(files));
}

export function useDeleteKnowledgeDocument() {
  const api = useApi();
  return useKnowledgeDocumentMutation((documentId: string) => api.deleteKnowledgeDocument(documentId));
}

export function useKnowledgeSearch() {
  const api = useApi();
  return useMutation({ mutationFn: (q: string) => api.searchKnowledge(q) });
}

export function useJobs(status?: JobStatus) {
  const keys = useKeys();
  const api = useApi();
  return useQuery({ queryKey: keys.jobList(status), queryFn: () => api.jobs(status), refetchInterval: 10_000 });
}

export function useRetryJob() {
  const keys = useKeys();
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (jobId: string) => api.retryJob(jobId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.jobs }),
  });
}

export function useSimulateCustomer() {
  const keys = useKeys();
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ customerName, text }: { customerName: string; text: string }) => api.simulateCustomer(customerName, text),
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.conversations }),
  });
}

const sessionsKey = ["sessions"] as const;

/** AUTH-046: active sign-in sessions (SuperAdmin). */
export function useSessions() {
  const api = useRootApi();
  return useQuery({ queryKey: sessionsKey, queryFn: api.sessions });
}

export function useRevokeSession() {
  const api = useRootApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => api.revokeSession(id),
    onSettled: () => queryClient.invalidateQueries({ queryKey: sessionsKey }),
  });
}

export function useRevokeUserSessions() {
  const api = useRootApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (email: string) => api.revokeUserSessions(email),
    onSettled: () => queryClient.invalidateQueries({ queryKey: sessionsKey }),
  });
}
