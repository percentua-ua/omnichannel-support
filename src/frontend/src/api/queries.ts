import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { ConversationStatus, JobStatus } from "./client";
import { useApi } from "./ApiProvider";

export const queryKeys = {
  system: ["system"] as const,
  conversations: ["conversations"] as const,
  conversationList: (status?: ConversationStatus) => ["conversations", status ?? "all"] as const,
  conversation: (id: string) => ["conversation", id] as const,
  messages: (id: string) => ["messages", id] as const,
  draft: (id: string) => ["draft", id] as const,
  whatsAppTemplates: ["whatsapp-templates"] as const,
  knowledge: ["knowledge"] as const,
  knowledgeDocuments: ["knowledge-documents"] as const,
  knowledgeDocument: (id: string) => ["knowledge-document", id] as const,
  jobs: ["jobs"] as const,
  jobList: (status?: JobStatus) => ["jobs", status ?? "all"] as const,
};

export function useSystemStatus() {
  const api = useApi();
  return useQuery({ queryKey: queryKeys.system, queryFn: api.systemStatus, staleTime: 60_000 });
}

export function useConversations(status?: ConversationStatus) {
  const api = useApi();
  return useQuery({ queryKey: queryKeys.conversationList(status), queryFn: () => api.conversations(status) });
}

export function useConversation(id: string) {
  const api = useApi();
  return useQuery({ queryKey: queryKeys.conversation(id), queryFn: () => api.conversation(id) });
}

export function useMessages(id: string) {
  const api = useApi();
  return useQuery({
    queryKey: queryKeys.messages(id),
    queryFn: async () => (await api.messages(id)).slice().reverse(),
  });
}

export function usePendingDraft(id: string) {
  const api = useApi();
  return useQuery({ queryKey: queryKeys.draft(id), queryFn: () => api.draft(id) });
}

/** Refreshes everything that a reply or draft review can change for one conversation. */
function useInvalidateConversation() {
  const queryClient = useQueryClient();
  return (id: string) =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: queryKeys.conversations }),
      queryClient.invalidateQueries({ queryKey: queryKeys.conversation(id) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.messages(id) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.draft(id) }),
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
  const api = useApi();
  return useQuery({ queryKey: queryKeys.whatsAppTemplates, queryFn: api.whatsAppTemplates, staleTime: 5 * 60_000 });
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
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (conversationId: string) => api.markRead(conversationId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.conversations }),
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
  const api = useApi();
  return useQuery({ queryKey: queryKeys.knowledge, queryFn: api.knowledgeStatus, refetchInterval: 10_000 });
}

export function useSyncKnowledge() {
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (full: boolean) => api.syncKnowledge(full),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.knowledge }),
  });
}

/** UI-032 */
export function useKnowledgeDocuments() {
  const api = useApi();
  return useQuery({ queryKey: queryKeys.knowledgeDocuments, queryFn: api.knowledgeDocuments });
}

export function useKnowledgeDocumentContent(documentId: string | undefined) {
  const api = useApi();
  return useQuery({
    queryKey: queryKeys.knowledgeDocument(documentId ?? ""),
    queryFn: () => api.knowledgeDocumentContent(documentId!),
    enabled: documentId !== undefined,
  });
}

/** Uploads and deletes change the documents and queue a sync (KNW-007), so both lists refresh. */
function useKnowledgeDocumentMutation<TValue, TResult>(mutationFn: (value: TValue) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.knowledgeDocuments });
      await queryClient.invalidateQueries({ queryKey: queryKeys.knowledge });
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
  const api = useApi();
  return useQuery({ queryKey: queryKeys.jobList(status), queryFn: () => api.jobs(status), refetchInterval: 10_000 });
}

export function useRetryJob() {
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (jobId: string) => api.retryJob(jobId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.jobs }),
  });
}

export function useSimulateCustomer() {
  const api = useApi();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ customerName, text }: { customerName: string; text: string }) => api.simulateCustomer(customerName, text),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.conversations }),
  });
}
