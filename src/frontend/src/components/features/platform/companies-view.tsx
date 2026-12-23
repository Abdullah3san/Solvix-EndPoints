"use client";

import * as React from "react";
import Link from "next/link";
import { Building2, CalendarClock, Monitor, Plus, Search, ShieldAlert, Users } from "lucide-react";
import { Alert } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button, buttonClasses } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { PageHeader } from "@/components/ui/page-header";
import { EmptyRow, Table, TBody, TD, TH, THead, TR } from "@/components/ui/table";
import type { PagedResult } from "@/lib/api/types";
import { subscriptionTone } from "@/lib/billing";
import { messageFrom } from "@/lib/forms";
import { platform } from "@/lib/platform/client";
import { statusLabel, timeLeft } from "@/lib/platform/format";
import type { PlatformCompanyListItem, PlatformSummary } from "@/lib/platform/types";

const PAGE_SIZE = 25;

export function CompaniesView({ summary, initial }: { summary: PlatformSummary; initial: PagedResult<PlatformCompanyListItem> }) {
  const [query, setQuery] = React.useState({ search: "", page: 1 });
  const [data, setData] = React.useState(initial);
  const [error, setError] = React.useState<string | null>(null);
  const untouched = React.useRef(true);

  React.useEffect(() => {
    // The server already rendered the first page.
    if (untouched.current && query.search === "" && query.page === 1) return;
    untouched.current = false;
    let outdated = false;
    const timer = window.setTimeout(async () => {
      try {
        const result = await platform.get<PagedResult<PlatformCompanyListItem>>("tenants", { ...query, pageSize: PAGE_SIZE });
        if (outdated) return;
        setData(result);
        setError(null);
      } catch (e) {
        if (!outdated) setError(messageFrom(e));
      }
    }, 250);
    return () => {
      outdated = true;
      window.clearTimeout(timer);
    };
  }, [query]);

  const stats = [
    { label: "Companies", value: summary.companies, icon: Building2 },
    { label: "Paying · on trial", value: `${summary.active} · ${summary.onTrial}`, icon: Users },
    { label: "Ending within 14 days", value: summary.endingSoon, icon: CalendarClock, warn: summary.endingSoon > 0 },
    { label: "Overdue · ended · suspended", value: `${summary.pastDue} · ${summary.ended} · ${summary.suspended}`, icon: ShieldAlert, warn: summary.pastDue + summary.ended + summary.suspended > 0 },
    { label: "Devices", value: summary.devices, icon: Monitor },
  ];

  return (
    <>
      <PageHeader
        title="Companies"
        description="Everyone who can use Solvix, with their plan and how much of it they use."
        actions={
          <Link href="/platform/companies/new" className={buttonClasses()}>
            <Plus className="h-4 w-4" aria-hidden /> New company
          </Link>
        }
      />
      <div className="mb-6 grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
        {stats.map((stat) => (
          <Card key={stat.label}>
            <CardContent className="flex items-center gap-3 p-4">
              <span className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-md ${stat.warn ? "bg-warning/15 text-warning" : "bg-secondary text-secondary-foreground"}`}>
                <stat.icon className="h-4 w-4" aria-hidden />
              </span>
              <div>
                <p className="text-xl font-semibold leading-none">{stat.value}</p>
                <p className="mt-1 text-xs text-muted-foreground">{stat.label}</p>
              </div>
            </CardContent>
          </Card>
        ))}
      </div>

      <Card>
        <div className="border-b border-border p-3">
          <div className="relative w-full max-w-sm">
            <Search className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-muted-foreground" aria-hidden />
            <Input
              type="search"
              value={query.search}
              onChange={(e) => setQuery({ search: e.target.value, page: 1 })}
              placeholder="Search by name or workspace id"
              className="pl-8"
              aria-label="Search companies"
            />
          </div>
        </div>
        {error ? <Alert tone="error" className="m-3">{error}</Alert> : null}
        <Table>
          <THead>
            <TR>
              <TH>Company</TH>
              <TH>Plan</TH>
              <TH>Status</TH>
              <TH>Ends</TH>
              <TH>Devices</TH>
              <TH>People</TH>
            </TR>
          </THead>
          <TBody>
            {data.items.length === 0 ? (
              <EmptyRow colSpan={6}>{query.search ? "No company matches your search." : "No companies yet. Create the first one."}</EmptyRow>
            ) : (
              data.items.map((company) => <CompanyRow key={company.id} company={company} />)
            )}
          </TBody>
        </Table>
        {data.totalPages > 1 ? (
          <div className="flex items-center justify-between border-t border-border p-3 text-sm text-muted-foreground">
            <span>
              Page {data.page} of {data.totalPages} · {data.totalCount} companies
            </span>
            <div className="flex gap-2">
              <Button variant="outline" size="sm" disabled={data.page <= 1} onClick={() => setQuery({ ...query, page: data.page - 1 })}>
                Previous
              </Button>
              <Button variant="outline" size="sm" disabled={data.page >= data.totalPages} onClick={() => setQuery({ ...query, page: data.page + 1 })}>
                Next
              </Button>
            </div>
          </div>
        ) : null}
      </Card>
    </>
  );
}

function CompanyRow({ company }: { company: PlatformCompanyListItem }) {
  const sub = company.subscription;
  return (
    <TR>
      <TD>
        <Link href={`/platform/companies/${company.id}`} className="font-medium hover:underline">
          {company.name}
        </Link>
        <p className="text-xs text-muted-foreground">
          <span className="font-mono">{company.slug}</span>
          {company.ownerEmail ? ` · ${company.ownerEmail}` : ""}
        </p>
      </TD>
      <TD>{sub?.planName ?? "—"}</TD>
      <TD>
        <div className="flex flex-wrap items-center gap-1.5">
          {sub ? <Badge tone={subscriptionTone(sub.status)}>{statusLabel[sub.status]}</Badge> : <Badge tone="danger">No subscription</Badge>}
          {company.status === "Suspended" ? <Badge tone="danger">Suspended</Badge> : null}
        </div>
      </TD>
      <TD className="whitespace-nowrap text-muted-foreground">
        {sub ? (
          <>
            {new Date(sub.currentPeriodEndUtc).toLocaleDateString()}
            <p className="text-xs">{timeLeft(sub)}</p>
          </>
        ) : (
          "—"
        )}
      </TD>
      <TD>
        {company.deviceCount}
        {sub ? <span className="text-xs text-muted-foreground"> / {sub.deviceLimit}</span> : null}
      </TD>
      <TD>{company.memberCount}</TD>
    </TR>
  );
}
