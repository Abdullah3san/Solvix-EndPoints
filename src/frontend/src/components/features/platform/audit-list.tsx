import Link from "next/link";
import { Badge } from "@/components/ui/badge";
import { auditLabel } from "@/lib/platform/format";
import type { PlatformAuditEntry } from "@/lib/platform/types";
import { formatDate } from "@/lib/utils";

/** What was done from the owner console, newest first. */
export function AuditList({ entries, showCompany = true }: { entries: PlatformAuditEntry[]; showCompany?: boolean }) {
  if (entries.length === 0) return <p className="py-4 text-sm text-muted-foreground">Nothing recorded yet.</p>;
  return (
    <ol className="divide-y divide-border">
      {entries.map((e) => (
        <li key={e.id} className="flex flex-col gap-0.5 py-2.5 text-sm sm:flex-row sm:items-baseline sm:gap-4">
          <time className="w-44 shrink-0 text-xs text-muted-foreground" dateTime={e.occurredAtUtc}>
            {formatDate(e.occurredAtUtc)}
          </time>
          <div className="min-w-0 flex-1">
            <span className="font-medium">{auditLabel[e.action] ?? e.action}</span>
            {e.outcome === "Failure" ? <Badge tone="danger" className="ml-2">Failed</Badge> : null}
            {showCompany && e.tenantId ? (
              <>
                {" · "}
                <Link href={`/platform/companies/${e.tenantId}`} className="hover:underline">
                  {e.companyName ?? "Deleted company"}
                </Link>
              </>
            ) : null}
            {e.targetEmail ? <span className="break-all text-muted-foreground"> · {e.targetEmail}</span> : null}
            {e.detail ? <p className="break-words text-xs text-muted-foreground">{e.action.startsWith("platform.login_") ? e.detail.replaceAll("_", " ") : e.detail}</p> : null}
          </div>
          <span className="shrink-0 text-xs text-muted-foreground">
            {e.actorEmail ? `by ${e.actorEmail}` : e.action.startsWith("platform.login_") ? null : "by operator key"}
            {e.ipAddress ? ` from ${e.ipAddress}` : null}
          </span>
        </li>
      ))}
    </ol>
  );
}
