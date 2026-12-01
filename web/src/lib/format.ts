import type { ConversationStatus, JobStatus } from "@/api/client";

export const conversationStatusLabels: Record<ConversationStatus, string> = {
  WaitingOperator: "Waiting operator",
  WaitingCustomer: "Waiting customer",
  Closed: "Closed",
};

export const jobStatusLabels: Record<JobStatus, string> = {
  Pending: "Pending",
  Running: "Running",
  Done: "Done",
  Dead: "Dead",
};

const relative = new Intl.RelativeTimeFormat("en", { numeric: "auto", style: "short" });

const steps: [Intl.RelativeTimeFormatUnit, number][] = [
  ["second", 60],
  ["minute", 60],
  ["hour", 24],
  ["day", 7],
  ["week", 4.35],
  ["month", 12],
  ["year", Number.POSITIVE_INFINITY],
];

export function relativeTime(iso: string, now: number = Date.now()): string {
  let value = (new Date(iso).getTime() - now) / 1000;
  for (const [unit, size] of steps) {
    if (Math.abs(value) < size) {
      return relative.format(Math.round(value), unit);
    }
    value /= size;
  }
  return relative.format(Math.round(value), "year");
}

export function dateTime(iso: string | null): string {
  return iso ? new Date(iso).toLocaleString() : "—";
}
