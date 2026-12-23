import type { Metadata } from "next";
import Link from "next/link";
import type { PagedResult } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import type { PlatformAuditEntry } from "@/lib/platform/types";
import { AuditList } from "@/components/features/platform/audit-list";
import { buttonClasses } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { PageHeader } from "@/components/ui/page-header";

export const metadata: Metadata = { title: "Audit log" };

export default async function AuditPage({ searchParams }: { searchParams: Promise<{ page?: string }> }) {
  const page = Math.max(1, Number.parseInt((await searchParams).page ?? "1", 10) || 1);
  const audit = await platformApi<PagedResult<PlatformAuditEntry>>(`audit?page=${page}&pageSize=50`);
  const link = buttonClasses({ variant: "outline", size: "sm" });
  return (
    <>
      <PageHeader title="Audit log" description="Everything done from this console, newest first. Passwords are never recorded." />
      <Card>
        <CardContent className="pt-5">
          <AuditList entries={audit.items} />
        </CardContent>
        {audit.totalPages > 1 ? (
          <nav className="flex items-center justify-between border-t border-border p-3 text-sm text-muted-foreground" aria-label="Pages">
            <span>
              Page {audit.page} of {audit.totalPages}
            </span>
            <div className="flex gap-2">
              {audit.page > 1 ? (
                <Link href={`/platform/audit?page=${audit.page - 1}`} className={link}>
                  Newer
                </Link>
              ) : null}
              {audit.page < audit.totalPages ? (
                <Link href={`/platform/audit?page=${audit.page + 1}`} className={link}>
                  Older
                </Link>
              ) : null}
            </div>
          </nav>
        ) : null}
      </Card>
    </>
  );
}
