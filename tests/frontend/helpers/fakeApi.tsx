import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import type { ReactElement, ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { ApiProvider, TenantProvider } from "@/api/ApiProvider";
import { createApi, type ConversationDto, type Draft, type Me, type SystemStatus, type Tenant } from "@/api/client";
import { MeProvider } from "@/auth/MeProvider";

/** `text` sends a plain body (e.g. a Markdown file) instead of JSON. */
type Reply = { status?: number; body?: unknown; text?: string };
type Handler = (request: { url: URL; params: Record<string, string>; body: unknown; headers: Headers }) => Reply;
export type Call = { method: string; path: string; search: URLSearchParams; body: unknown };

/**
 * In-memory backend: routes like `"GET /api/conversations/:id"` → handler. Unmatched routes return 404. Signed in as
 * a SuperAdmin unless `POST /auth/refresh` or `GET /api/me` are overridden.
 */
export function fakeBackend(routes: Record<string, Handler>) {
  const calls: Call[] = [];
  const requests: Request[] = [];
  const compiled = Object.entries({ ...signedIn, ...routes }).map(([key, handler]) => {
    const [method, pattern] = key.split(" ") as [string, string];
    const names: string[] = [];
    const regex = new RegExp(`^${pattern.replace(/:(\w+)/g, (_, name: string) => (names.push(name), "([^/]+)"))}$`);
    return { method, regex, names, handler };
  });

  const fetch = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const request = input instanceof Request ? input : new Request(input, init);
    const url = new URL(request.url);
    requests.push(request.clone());
    const body = await readBody(request);
    calls.push({ method: request.method, path: url.pathname, search: url.searchParams, body });

    for (const route of compiled) {
      const match = route.method === request.method ? route.regex.exec(url.pathname) : null;
      if (match) {
        const params = Object.fromEntries(route.names.map((n, i) => [n, match[i + 1]!]));
        const reply = route.handler({ url, params, body, headers: request.headers });
        const status = reply.status ?? 200;
        if (reply.text !== undefined) {
          return new Response(reply.text, { status, headers: { "Content-Type": "text/markdown; charset=utf-8" } });
        }
        return status === 204 || reply.body === undefined
          ? new Response(null, { status })
          : new Response(JSON.stringify(reply.body), {
              status,
              headers: { "Content-Type": status >= 400 ? "application/problem+json" : "application/json" },
            });
      }
    }
    return new Response(null, { status: 404 });
  };

  return { fetch: fetch as typeof globalThis.fetch, calls, requests };
}

/** JSON bodies are parsed; multipart bodies become `{ field: [file names] }`. */
async function readBody(request: Request): Promise<unknown> {
  if (request.headers.get("Content-Type")?.startsWith("multipart/form-data")) {
    const form = await request.formData();
    const fields: Record<string, string[]> = {};
    form.forEach((value, key) => (fields[key] ??= []).push(typeof value === "string" ? value : value.name));
    return fields;
  }
  const text = await request.text();
  return text ? JSON.parse(text) : undefined;
}

export const me = (overrides: Partial<Me> = {}): Me => ({
  email: "admin@example.test",
  name: "Invented Admin",
  isSuperAdmin: true,
  tenants: [
    { id: "bags", role: "TenantAdmin" },
    { id: "perfume", role: "TenantAdmin" },
  ],
  ...overrides,
});

/** An Operator of `perfume` only. */
export const operatorMe = me({ email: "operator@example.test", isSuperAdmin: false, tenants: [{ id: "perfume", role: "Operator" }] });

const signedIn: Record<string, Handler> = {
  "POST /auth/refresh": () => ({ body: { accessToken: "token-1", expiresAt: "2099-01-01T00:00:00Z" } }),
  "GET /api/me": () => ({ body: me() }),
};

export const tenant = (overrides: Partial<Tenant> = {}): Tenant => ({
  id: "perfume",
  name: "Aroma Lane",
  description: "Online perfume shop",
  iconUrl: "/api/tenants/perfume/icon",
  ...overrides,
});

export const tenants = [tenant(), tenant({ id: "bags", name: "Mira Bags", description: "Online bag shop", iconUrl: "/api/tenants/bags/icon" })];

/** Wraps a component in the given tenant, as the tenant pages do. */
export function inTenant(value: Tenant = tenant()) {
  return ({ children }: { children: ReactNode }) => <TenantProvider tenant={value}>{children}</TenantProvider>;
}

/** Feature components render inside `perfume` (the app shell resolves the tenant itself, from `GET /api/tenants`). */
export function renderWithApi(ui: ReactElement, backend: ReturnType<typeof fakeBackend>, path = "/t/perfume/inbox", user: Me = me()) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const api = createApi(backend.fetch);
  const wrapper = ({ children }: { children: ReactNode }) => (
    <ApiProvider api={api}>
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={[path]}>
          <MeProvider me={user}>
            <TenantProvider tenant={tenant()}>{children}</TenantProvider>
          </MeProvider>
        </MemoryRouter>
      </QueryClientProvider>
    </ApiProvider>
  );
  return render(ui, { wrapper });
}

export const systemStatus = (overrides: Partial<SystemStatus> = {}): SystemStatus => ({
  channels: ["Telegram"],
  ai: { enabled: true, model: "claude-sonnet-5-5", fastModel: "claude-haiku-5-5" },
  embeddings: { enabled: true, model: "voyage-3.5" },
  knowledgeSources: ["markdown"],
  ...overrides,
});

export const conversation = (overrides: Partial<ConversationDto> = {}): ConversationDto => ({
  id: "c1",
  contactId: "p1",
  channel: "Telegram",
  title: "Olena",
  status: "WaitingOperator",
  lastMessageAt: "2026-11-19T10:00:00Z",
  lastMessagePreview: "Where is my order?",
  unreadCount: 0,
  isDrafting: false,
  lastDraftError: null,
  replyWindow: { state: "Open", endsAt: null },
  ...overrides,
});

export const draft = (overrides: Partial<Draft> = {}): Draft => ({
  id: "d1",
  conversationId: "c1",
  triggerMessageIds: [],
  text: "Your order ships tomorrow.",
  confidence: 0.82,
  needsHuman: false,
  reason: "",
  uncovered: "",
  language: "en",
  searchQuery: "shipping time",
  citations: [],
  status: "Pending",
  finalText: null,
  rejectReason: null,
  reviewedAt: null,
  model: "claude-sonnet-5-5",
  usage: { inputTokens: 0, outputTokens: 0, cacheReadTokens: 0, cacheWriteTokens: 0 },
  createdAt: "2026-11-19T10:00:00Z",
  ...overrides,
});
