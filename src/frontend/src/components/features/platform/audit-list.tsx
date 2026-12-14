import Link from "next/link";
import { auditLabel } from "@/lib/platform/format";
import type { AuditEntry } from "@/lib/platform/types";
import { formatDate } from "@/lib/utils";

/** Newest-first trail of what the owner did. Plain markup: no state, usable from server and client components. */
export function AuditList({ entries, showCompany = true }: { entries: AuditEntry[]; showCompany?: boolean }) {
  if (entries.length === 0) {
    return <p className="py-4 text-sm text-muted-foreground">Nothing recorded yet.</p>;
  }
  return (
    <ol className="divide-y divide-border">
      {entries.map((e) => (
        <li key={e.id} className="flex flex-col gap-0.5 py-2.5 text-sm sm:flex-row sm:items-baseline sm:gap-4">
          <time className="w-44 shrink-0 text-xs text-muted-foreground" dateTime={e.atUtc}>
            {formatDate(e.atUtc)}
          </time>
          <div className="min-w-0 flex-1">
            <span className="font-medium">{auditLabel[e.action] ?? e.action}</span>
            {showCompany && e.tenantName ? (
              <>
                {" · "}
                {e.tenantId ? (
                  <Link href={`/platform/companies/${e.tenantId}`} className="hover:underline">
                    {e.tenantName}
                  </Link>
                ) : (
                  e.tenantName
                )}
              </>
            ) : null}
            {e.targetEmail ? <span className="text-muted-foreground"> · {e.targetEmail}</span> : null}
            {e.detail ? <p className="truncate text-xs text-muted-foreground" title={e.detail}>{e.detail}</p> : null}
          </div>
          <span className="shrink-0 text-xs text-muted-foreground">by {e.actorEmail}</span>
        </li>
      ))}
    </ol>
  );
}
