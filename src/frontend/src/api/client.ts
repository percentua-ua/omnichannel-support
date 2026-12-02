import createClient from "openapi-fetch";
import type { components, paths } from "./schema";

type Schemas = components["schemas"];
export type ConversationDto = Schemas["ConversationDto"];
export type ConversationDetails = Schemas["ConversationDetailsDto"];
export type ConversationStatus = Schemas["ConversationStatus"];
export type ChannelType = Schemas["ChannelType"];
export type Message = Schemas["MessageDto"];
export type Draft = Schemas["DraftDto"];
export type Job = Schemas["JobDto"];
export type JobStatus = Schemas["JobStatus"];
export type KnowledgeStatus = Schemas["KnowledgeStatusDto"];
export type KnowledgeHit = Schemas["KnowledgeHitDto"];
export type KnowledgeDocument = Schemas["KnowledgeDocumentDto"];
export type SyncState = Schemas["SyncStateDto"];
export type SystemStatus = Schemas["SystemStatusDto"];
export type ReplyWindow = Schemas["ReplyWindowDto"];
export type WhatsAppTemplate = Schemas["WhatsAppTemplateDto"];

/** A failed API call; `message` is the problem details `detail` (API-002) when present. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

type Result<T> = { data?: T; error?: unknown; response: Response };

function unwrap<T>({ data, error, response }: Result<T>): T {
  if (!response.ok) {
    const problem = (error ?? {}) as { detail?: string; title?: string };
    throw new ApiError(response.status, problem.detail ?? problem.title ?? `Request failed (${response.status})`);
  }
  return data as T;
}

export function createApi(fetchImpl: typeof fetch = (...args) => globalThis.fetch(...args)) {
  const client = createClient<paths>({ baseUrl: window.location.origin, fetch: fetchImpl });
  const id = (value: string) => ({ params: { path: { id: value } } });

  return {
    systemStatus: async () => unwrap(await client.GET("/api/system/status")),

    conversations: async (status?: ConversationStatus) =>
      unwrap(await client.GET("/api/conversations", { params: { query: { status, limit: 100 } } })),
    conversation: async (conversationId: string) => unwrap(await client.GET("/api/conversations/{id}", id(conversationId))),
    messages: async (conversationId: string) =>
      unwrap(
        await client.GET("/api/conversations/{id}/messages", {
          params: { path: { id: conversationId }, query: { limit: 100 } },
        }),
      ),
    draft: async (conversationId: string): Promise<Draft | null> => {
      const result = await client.GET("/api/conversations/{id}/draft", id(conversationId));
      return result.response.status === 204 ? null : unwrap(result);
    },
    sendMessage: async (conversationId: string, text: string) =>
      unwrap(await client.POST("/api/conversations/{id}/messages", { ...id(conversationId), body: { text } })),
    sendTemplate: async (conversationId: string, template: { name: string; language: string; parameters: string[] }) =>
      unwrap(await client.POST("/api/conversations/{id}/messages/template", { ...id(conversationId), body: template })),
    whatsAppTemplates: async () => unwrap(await client.GET("/api/channels/whatsapp/templates")),
    markRead: async (conversationId: string) => unwrap(await client.POST("/api/conversations/{id}/read", id(conversationId))),
    setStatus: async (conversationId: string, status: ConversationStatus) =>
      unwrap(await client.POST("/api/conversations/{id}/status", { ...id(conversationId), body: { status } })),
    regenerateDraft: async (conversationId: string) =>
      unwrap(await client.POST("/api/conversations/{id}/drafts/regenerate", id(conversationId))),

    approveDraft: async (draftId: string, finalText: string | null) =>
      unwrap(await client.POST("/api/drafts/{id}/approve", { ...id(draftId), body: { finalText } })),
    rejectDraft: async (draftId: string, reason: string | null) =>
      unwrap(await client.POST("/api/drafts/{id}/reject", { ...id(draftId), body: { reason } })),

    knowledgeStatus: async () => unwrap(await client.GET("/api/knowledge/status")),
    syncKnowledge: async (full: boolean) => unwrap(await client.POST("/api/knowledge/sync", { body: { full } })),
    searchKnowledge: async (q: string) => unwrap(await client.GET("/api/knowledge/search", { params: { query: { q, limit: 5 } } })),
    knowledgeDocuments: async () => unwrap(await client.GET("/api/knowledge/documents")),
    /** KNW-006: one multipart request with every file under `files`. */
    uploadKnowledgeDocuments: async (files: File[]) => {
      const form = new FormData();
      for (const file of files) {
        form.append("files", file, file.name);
      }
      return unwrap(await client.POST("/api/knowledge/documents", { body: { files: [] }, bodySerializer: () => form }));
    },
    knowledgeDocumentContent: async (documentId: string) =>
      unwrap(await client.GET("/api/knowledge/documents/{id}/content", { ...id(documentId), parseAs: "text" })),
    deleteKnowledgeDocument: async (documentId: string) => unwrap(await client.DELETE("/api/knowledge/documents/{id}", id(documentId))),

    jobs: async (status?: JobStatus) => unwrap(await client.GET("/api/jobs", { params: { query: { status, limit: 100 } } })),
    retryJob: async (jobId: string) => unwrap(await client.POST("/api/jobs/{id}/retry", id(jobId))),

    /** Development-only endpoint, deliberately not in openapi.json (CHN-020). */
    simulateCustomer: async (customerName: string, text: string) => {
      const response = await fetchImpl(
        new Request(new URL("/api/simulator/messages", window.location.origin), {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ customerName, text }),
        }),
      );
      if (!response.ok) {
        throw new ApiError(response.status, `Simulator request failed (${response.status})`);
      }
    },
  };
}

export type Api = ReturnType<typeof createApi>;
