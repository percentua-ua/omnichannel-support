import createClient from "openapi-fetch";
import { createTokenManager, type TokenManager } from "@/auth/tokenManager";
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
export type Tenant = Schemas["TenantDto"];
export type Me = Schemas["MeDto"];
export type TenantRole = Schemas["TenantRole"];
export type Session = Schemas["SessionDto"];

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

function withToken(request: Request, token: string | null) {
  if (!token) {
    return request;
  }
  const headers = new Headers(request.headers);
  headers.set("Authorization", `Bearer ${token}`);
  return new Request(request, { headers });
}

/**
 * AUTH-044: every call carries the access token; a 401 refreshes it once (single-flight) and retries once, and when the
 * refresh fails the app is told to show the sign-in page.
 */
export function createAuthorizedFetch(fetchImpl: typeof fetch, tokens: TokenManager): typeof fetch {
  return async (input, init) => {
    const request = new Request(input, init);
    const retry = request.clone();
    const response = await fetchImpl(withToken(request, tokens.current()));
    if (response.status !== 401) {
      return response;
    }
    const token = await tokens.refresh();
    if (!token) {
      tokens.signOut();
      return response;
    }
    return fetchImpl(withToken(retry, token));
  };
}

/** The API without a tenant: sign-in state, the user, the tenant list, sessions, and a factory for one tenant's API. */
export function createApi(fetchImpl: typeof fetch = (...args) => globalThis.fetch(...args)) {
  const tokens = createTokenManager(fetchImpl);
  const authorizedFetch = createAuthorizedFetch(fetchImpl, tokens);
  const client = createClient<paths>({ baseUrl: window.location.origin, fetch: authorizedFetch });
  return {
    auth: tokens,
    me: async () => unwrap(await client.GET("/api/me")),
    tenants: async () => unwrap(await client.GET("/api/tenants")),
    tenant: (tenantId: string) => createTenantApi(client, authorizedFetch, tenantId),
    /** A protected file (icon, attachment image, knowledge file) as a Blob: `<img>` and links cannot send the token. */
    blob: async (path: string) => {
      const response = await authorizedFetch(new URL(path, window.location.origin));
      if (!response.ok) {
        throw new ApiError(response.status, `Request failed (${response.status})`);
      }
      return response.blob();
    },
    sessions: async () => unwrap(await client.GET("/api/auth/sessions")),
    revokeSession: async (id: string) => unwrap(await client.DELETE("/api/auth/sessions/{id}", { params: { path: { id } } })),
    /** AUTH-027: the email goes in the body, never in the URL. */
    revokeUserSessions: async (email: string) => unwrap(await client.POST("/api/auth/sessions/revoke-user", { body: { email } })),
  };
}

export type RootApi = ReturnType<typeof createApi>;

/** Every call goes to `/api/t/{tenantId}/…` (TEN-060). */
function createTenantApi(client: ReturnType<typeof createClient<paths>>, fetchImpl: typeof fetch, tenantId: string) {
  const tenant = { params: { path: { tenantId } } };
  const id = (value: string) => ({ params: { path: { tenantId, id: value } } });

  return {
    tenantId,
    systemStatus: async () => unwrap(await client.GET("/api/t/{tenantId}/system/status", tenant)),

    conversations: async (status?: ConversationStatus) =>
      unwrap(await client.GET("/api/t/{tenantId}/conversations", { params: { path: { tenantId }, query: { status, limit: 100 } } })),
    conversation: async (conversationId: string) => unwrap(await client.GET("/api/t/{tenantId}/conversations/{id}", id(conversationId))),
    deleteConversation: async (conversationId: string) => unwrap(await client.DELETE("/api/t/{tenantId}/conversations/{id}", id(conversationId))),
    messages: async (conversationId: string) =>
      unwrap(
        await client.GET("/api/t/{tenantId}/conversations/{id}/messages", {
          params: { path: { tenantId, id: conversationId }, query: { limit: 100 } },
        }),
      ),
    draft: async (conversationId: string): Promise<Draft | null> => {
      const result = await client.GET("/api/t/{tenantId}/conversations/{id}/draft", id(conversationId));
      return result.response.status === 204 ? null : unwrap(result);
    },
    sendMessage: async (conversationId: string, text: string) =>
      unwrap(await client.POST("/api/t/{tenantId}/conversations/{id}/messages", { ...id(conversationId), body: { text } })),
    sendTemplate: async (conversationId: string, template: { name: string; language: string; parameters: string[] }) =>
      unwrap(await client.POST("/api/t/{tenantId}/conversations/{id}/messages/template", { ...id(conversationId), body: template })),
    whatsAppTemplates: async () => unwrap(await client.GET("/api/t/{tenantId}/channels/whatsapp/templates", tenant)),
    markRead: async (conversationId: string) => unwrap(await client.POST("/api/t/{tenantId}/conversations/{id}/read", id(conversationId))),
    setStatus: async (conversationId: string, status: ConversationStatus) =>
      unwrap(await client.POST("/api/t/{tenantId}/conversations/{id}/status", { ...id(conversationId), body: { status } })),
    regenerateDraft: async (conversationId: string) =>
      unwrap(await client.POST("/api/t/{tenantId}/conversations/{id}/drafts/regenerate", id(conversationId))),

    approveDraft: async (draftId: string, finalText: string | null) =>
      unwrap(await client.POST("/api/t/{tenantId}/drafts/{id}/approve", { ...id(draftId), body: { finalText } })),
    rejectDraft: async (draftId: string, reason: string | null) =>
      unwrap(await client.POST("/api/t/{tenantId}/drafts/{id}/reject", { ...id(draftId), body: { reason } })),

    knowledgeStatus: async () => unwrap(await client.GET("/api/t/{tenantId}/knowledge/status", tenant)),
    syncKnowledge: async (full: boolean) => unwrap(await client.POST("/api/t/{tenantId}/knowledge/sync", { ...tenant, body: { full } })),
    searchKnowledge: async (q: string) => unwrap(await client.GET("/api/t/{tenantId}/knowledge/search", { params: { path: { tenantId }, query: { q, limit: 5 } } })),
    knowledgeDocuments: async () => unwrap(await client.GET("/api/t/{tenantId}/knowledge/documents", tenant)),
    /** KNW-006: one multipart request with every file under `files`. */
    uploadKnowledgeDocuments: async (files: File[]) => {
      const form = new FormData();
      for (const file of files) {
        form.append("files", file, file.name);
      }
      return unwrap(await client.POST("/api/t/{tenantId}/knowledge/documents", { ...tenant, body: { files: [] }, bodySerializer: () => form }));
    },
    knowledgeDocumentContent: async (documentId: string) =>
      unwrap(await client.GET("/api/t/{tenantId}/knowledge/documents/{id}/content", { ...id(documentId), parseAs: "text" })),
    deleteKnowledgeDocument: async (documentId: string) => unwrap(await client.DELETE("/api/t/{tenantId}/knowledge/documents/{id}", id(documentId))),

    jobs: async (status?: JobStatus) => unwrap(await client.GET("/api/t/{tenantId}/jobs", { params: { path: { tenantId }, query: { status, limit: 100 } } })),
    retryJob: async (jobId: string) => unwrap(await client.POST("/api/t/{tenantId}/jobs/{id}/retry", id(jobId))),

    /** Development-only endpoint, deliberately not in openapi.json (CHN-020). */
    simulateCustomer: async (customerName: string, text: string) => {
      const response = await fetchImpl(
        new Request(new URL(`/api/t/${tenantId}/simulator/messages`, window.location.origin), {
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

export type Api = ReturnType<typeof createTenantApi>;
