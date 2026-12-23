import type { Metadata } from "next";
import Link from "next/link";
import type { PagedResult } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import type { AuditEntry } from "@/lib/platform/types";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { PageHeader } from "@/components/ui/page-header";
import { AuditList } from "@/components/features/platform/audit-list";

export const metadata: Metadata = { title: "Audit log" };

export default async function AuditPage({ searchParams }: { searchParams: Promise<{ page?: string }> }) {
  const page = Math.max(1, Number.parseInt((await searchParams).page ?? "1", 10) || 1);
  const audit = await platformApi<PagedResult<AuditEntry>>(`audit?page=${page}&pageSize=25`);
  return (
    <>
      <PageHeader title="Audit log" description="Every company created, plan changed, suspension and password reset, newest first. Passwords are never recorded." />
      <Card>
        <CardContent className="pt-5">
          <AuditList entries={audit.items} />
        </CardContent>
        {audit.totalPages > 1 ? (
          <div className="flex items-center justify-between border-t border-border p-3 text-sm text-muted-foreground">
            <span>
              Page {audit.page} of {audit.totalPages}
            </span>
            <div className="flex gap-2">
              <Link href={`/platform/audit?page=${page - 1}`} aria-disabled={page <= 1} className={page <= 1 ? "pointer-events-none opacity-50" : ""}>
                <Button variant="outline" size="sm">Previous</Button>
              </Link>
              <Link href={`/platform/audit?page=${page + 1}`} aria-disabled={page >= audit.totalPages} className={page >= audit.totalPages ? "pointer-events-none opacity-50" : ""}>
                <Button variant="outline" size="sm">Next</Button>
              </Link>
            </div>
          </div>
        ) : null}
      </Card>
    </>
  );
}
