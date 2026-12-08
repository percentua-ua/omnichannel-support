import { Download, Eye, ExternalLink, RefreshCw, Search, Trash2, Upload, X } from "lucide-react";
import { useRef, useState, type ChangeEvent, type FormEvent } from "react";
import { useTenant } from "@/api/ApiProvider";
import type { KnowledgeDocument } from "@/api/client";
import {
  useDeleteKnowledgeDocument,
  useKnowledgeDocumentContent,
  useKnowledgeDocuments,
  useKnowledgeSearch,
  useKnowledgeStatus,
  useSyncKnowledge,
  useUploadKnowledgeDocuments,
} from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { useIsTenantAdmin } from "@/auth/useAccess";
import { useDownload } from "@/auth/useDownload";
import { dateTime } from "@/lib/format";

function SyncStatus() {
  const { data } = useKnowledgeStatus();
  const sync = useSyncKnowledge();
  const isAdmin = useIsTenantAdmin();

  return (
    <Card>
      <CardHeader>
        <CardTitle>Knowledge base</CardTitle>
        <Badge variant="outline">{data?.chunkCount ?? 0} chunks</Badge>
        {isAdmin && (
          <div className="ml-auto flex gap-2">
            <Button size="sm" disabled={sync.isPending} onClick={() => sync.mutate(false)}>
              <RefreshCw />
              Sync now
            </Button>
            <Button size="sm" variant="outline" disabled={sync.isPending} onClick={() => sync.mutate(true)}>
              Full re-index
            </Button>
          </div>
        )}
      </CardHeader>
      <CardContent className="space-y-2">
        {sync.error && <p className="text-sm text-destructive">{sync.error.message}</p>}
        {sync.isSuccess && <p className="text-sm text-muted-foreground">Sync queued.</p>}
        <table className="w-full text-sm">
          <thead className="border-b text-left text-xs text-muted-foreground">
            <tr>
              <th className="py-2 font-medium">Source</th>
              <th className="font-medium">Last run</th>
              <th className="font-medium">Last success</th>
              <th className="font-medium">Seen / changed / deleted</th>
              <th className="font-medium">Chunks written</th>
              <th className="font-medium">Last error</th>
            </tr>
          </thead>
          <tbody>
            {data?.sources.map((s) => (
              <tr key={s.id} className="border-b align-top">
                <td className="py-2 font-mono text-xs">{s.id}</td>
                <td>{dateTime(s.lastRunAt)}</td>
                <td>{dateTime(s.lastSuccessAt)}</td>
                <td>
                  {s.documentsSeen} / {s.documentsChanged} / {s.documentsDeleted}
                </td>
                <td>{s.chunksWritten}</td>
                <td className="max-w-xs break-words text-destructive">{s.lastError}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.sources.length === 0 && <p className="text-sm text-muted-foreground">Not synced yet.</p>}
      </CardContent>
    </Card>
  );
}

function fileSize(bytes: number) {
  return bytes < 1024 ? `${bytes} B` : `${(bytes / 1024).toFixed(1)} KB`;
}

function UploadedDocuments() {
  const tenant = useTenant();
  const isAdmin = useIsTenantAdmin();
  const download = useDownload();
  const { data } = useKnowledgeDocuments();
  const upload = useUploadKnowledgeDocuments();
  const remove = useDeleteKnowledgeDocument();
  const [viewing, setViewing] = useState<KnowledgeDocument | null>(null);
  const content = useKnowledgeDocumentContent(viewing?.id);
  const picker = useRef<HTMLInputElement>(null);

  function onFilesChosen(e: ChangeEvent<HTMLInputElement>) {
    const files = [...(e.target.files ?? [])];
    e.target.value = "";
    if (files.length > 0) {
      upload.mutate(files);
    }
  }

  function onDelete(document: KnowledgeDocument) {
    if (window.confirm(`Delete ${document.fileName}? Its content is removed from search after the next sync.`)) {
      if (viewing?.id === document.id) {
        setViewing(null);
      }
      remove.mutate(document.id);
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>Uploaded files</CardTitle>
        <Badge variant="outline">{data?.length ?? 0} files</Badge>
        {isAdmin && (
          <div className="ml-auto">
            <input
            ref={picker}
            type="file"
            accept=".md,text/markdown"
            multiple
            hidden
            aria-label="Markdown files"
            onChange={onFilesChosen}
          />
          <Button size="sm" disabled={upload.isPending} onClick={() => picker.current?.click()}>
            <Upload />
            Upload .md files
          </Button>
          </div>
        )}
      </CardHeader>
      <CardContent className="space-y-2">
        {upload.error && <p className="text-sm text-destructive">{upload.error.message}</p>}
        {upload.isSuccess && <p className="text-sm text-muted-foreground">Uploaded {upload.data.length} file(s); a sync is queued.</p>}
        {remove.error && <p className="text-sm text-destructive">{remove.error.message}</p>}
        {data && data.length === 0 && <p className="text-sm text-muted-foreground">No uploaded files yet.</p>}
        {data && data.length > 0 && (
          <table className="w-full text-sm">
            <thead className="border-b text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-2 font-medium">File</th>
                <th className="font-medium">Title</th>
                <th className="font-medium">Size</th>
                <th className="font-medium">Uploaded</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {data.map((d) => (
                <tr key={d.id} className="border-b align-middle">
                  <td className="py-2 font-mono text-xs">{d.fileName}</td>
                  <td>{d.title}</td>
                  <td>{fileSize(d.sizeBytes)}</td>
                  <td>{dateTime(d.updatedAt)}</td>
                  <td>
                    <div className="flex justify-end gap-1">
                      <Button size="sm" variant="ghost" aria-label={`View ${d.fileName}`} onClick={() => setViewing(d)}>
                        <Eye />
                      </Button>
                      <Button
                        size="sm"
                        variant="ghost"
                        aria-label={`Download ${d.fileName}`}
                        onClick={() => void download(`/api/t/${tenant.id}/knowledge/documents/${d.id}/content`, d.fileName)}
                      >
                        <Download />
                      </Button>
                      {isAdmin && (
                        <Button
                          size="sm"
                          variant="ghost"
                          aria-label={`Delete ${d.fileName}`}
                          disabled={remove.isPending}
                          onClick={() => onDelete(d)}
                        >
                          <Trash2 />
                        </Button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {viewing && (
          <section aria-label={`Content of ${viewing.fileName}`} className="rounded-md border">
            <div className="flex items-center border-b px-3 py-2">
              <span className="font-mono text-xs">{viewing.fileName}</span>
              <Button size="sm" variant="ghost" className="ml-auto" aria-label="Close" onClick={() => setViewing(null)}>
                <X />
              </Button>
            </div>
            {content.error && <p className="p-3 text-sm text-destructive">{content.error.message}</p>}
            <pre className="max-h-96 overflow-auto p-3 text-xs whitespace-pre-wrap">{content.data ?? "Loading…"}</pre>
          </section>
        )}
      </CardContent>
    </Card>
  );
}

function TestSearch() {
  const [query, setQuery] = useState("");
  const search = useKnowledgeSearch();

  function submit(e: FormEvent) {
    e.preventDefault();
    if (query.trim()) {
      search.mutate(query.trim());
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>Test search</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <form onSubmit={submit} className="flex gap-2">
          <Input aria-label="Search query" placeholder="What would a customer ask?" value={query} onChange={(e) => setQuery(e.target.value)} />
          <Button type="submit" disabled={search.isPending}>
            <Search />
            Search
          </Button>
        </form>
        {search.error && <p className="text-sm text-destructive">{search.error.message}</p>}
        {search.data?.length === 0 && <p className="text-sm text-muted-foreground">No results.</p>}
        <ol className="space-y-3">
          {search.data?.map((hit) => (
            <li key={hit.chunkId} className="rounded-md border p-3">
              <div className="flex items-center gap-2">
                <a href={hit.url} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 font-medium hover:underline">
                  {hit.title}
                  <ExternalLink className="size-3" />
                </a>
                <Badge variant="outline" className="ml-auto">
                  {hit.score.toFixed(3)}
                </Badge>
              </div>
              {hit.headingPath.length > 0 && <p className="text-xs text-muted-foreground">{hit.headingPath.join(" › ")}</p>}
              <p className="mt-2 line-clamp-4 text-sm whitespace-pre-wrap">{hit.text}</p>
            </li>
          ))}
        </ol>
      </CardContent>
    </Card>
  );
}

export function KnowledgePage() {
  return (
    <div className="h-full overflow-y-auto">
      <div className="mx-auto max-w-6xl space-y-6 p-6">
        <SyncStatus />
        <UploadedDocuments />
        <TestSearch />
      </div>
    </div>
  );
}
