import { ExternalLink, RefreshCw, Search } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useKnowledgeSearch, useKnowledgeStatus, useSyncKnowledge } from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { dateTime } from "@/lib/format";

/** UI-030 */
function SyncStatus() {
  const { data } = useKnowledgeStatus();
  const sync = useSyncKnowledge();

  return (
    <Card>
      <CardHeader>
        <CardTitle>Knowledge base</CardTitle>
        <Badge variant="outline">{data?.chunkCount ?? 0} chunks</Badge>
        <div className="ml-auto flex gap-2">
          <Button size="sm" disabled={sync.isPending} onClick={() => sync.mutate(false)}>
            <RefreshCw />
            Sync now
          </Button>
          <Button size="sm" variant="outline" disabled={sync.isPending} onClick={() => sync.mutate(true)}>
            Full re-index
          </Button>
        </div>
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

/** UI-031 */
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
        <TestSearch />
      </div>
    </div>
  );
}
