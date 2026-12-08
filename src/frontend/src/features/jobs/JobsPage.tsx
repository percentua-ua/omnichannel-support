import { RotateCcw } from "lucide-react";
import { useState } from "react";
import type { JobStatus } from "@/api/client";
import { useJobs, useRetryJob } from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useIsTenantAdmin } from "@/auth/useAccess";
import { dateTime, jobStatusLabels } from "@/lib/format";
import { cn } from "@/lib/utils";

const filters: { label: string; status?: JobStatus }[] = [
  { label: "All" },
  ...(Object.entries(jobStatusLabels) as [JobStatus, string][]).map(([status, label]) => ({ label, status })),
];

const statusVariant = { Pending: "secondary", Running: "outline", Done: "success", Dead: "destructive" } as const;

/** UI-040 */
export function JobsPage() {
  const [status, setStatus] = useState<JobStatus | undefined>();
  const { data: jobs = [], isLoading } = useJobs(status);
  const retry = useRetryJob();
  const isAdmin = useIsTenantAdmin();

  return (
    <div className="mx-auto h-full max-w-6xl space-y-4 overflow-y-auto p-6">
      <div className="flex items-center gap-4">
        <h1 className="text-lg font-semibold">Jobs</h1>
        <div className="flex gap-1" role="group" aria-label="Filter by status">
          {filters.map((f) => (
            <button
              key={f.label}
              type="button"
              aria-pressed={f.status === status}
              onClick={() => setStatus(f.status)}
              className={cn(
                "rounded-md px-2 py-1 text-sm text-muted-foreground hover:text-foreground",
                f.status === status && "bg-accent font-medium text-foreground",
              )}
            >
              {f.label}
            </button>
          ))}
        </div>
      </div>
      {retry.error && <p className="text-sm text-destructive">{retry.error.message}</p>}
      <table className="w-full text-sm">
        <thead className="border-b text-left text-xs text-muted-foreground">
          <tr>
            <th className="py-2 font-medium">Type</th>
            <th className="font-medium">Status</th>
            <th className="font-medium">Attempts</th>
            <th className="font-medium">Run at</th>
            <th className="font-medium">Last error</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {jobs.map((job) => (
            <tr key={job.id} className="border-b align-top">
              <td className="py-2 font-mono text-xs">{job.type}</td>
              <td>
                <Badge variant={statusVariant[job.status]}>{jobStatusLabels[job.status]}</Badge>
              </td>
              <td>
                {job.attempts}/{job.maxAttempts}
              </td>
              <td className="whitespace-nowrap">{dateTime(job.runAt)}</td>
              <td className="max-w-md break-words text-destructive">{job.lastError}</td>
              <td className="text-right">
                {isAdmin && job.status === "Dead" && (
                  <Button variant="outline" size="sm" disabled={retry.isPending} onClick={() => retry.mutate(job.id)}>
                    <RotateCcw />
                    Retry
                  </Button>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {!isLoading && jobs.length === 0 && <p className="text-sm text-muted-foreground">No jobs.</p>}
    </div>
  );
}
