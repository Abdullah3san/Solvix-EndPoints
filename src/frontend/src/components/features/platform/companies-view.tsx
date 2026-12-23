"use client";

import * as React from "react";
import Link from "next/link";
import { Building2, CalendarClock, Monitor, Plus, Search, ShieldAlert, Users } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Alert } from "@/components/ui/alert";
import { EmptyRow, Table, TBody, TD, TH, THead, TR } from "@/components/ui/table";
import type { PagedResult } from "@/lib/api/types";
import { platform } from "@/lib/platform/client";
import { limitText, remaining, stateLabel, stateTone } from "@/lib/platform/format";
import type { PlatformCompanyListItem, PlatformSummary } from "@/lib/platform/types";
import { messageFrom } from "@/lib/forms";
import { formatDate } from "@/lib/utils";

export function CompaniesView({ summary, initial }: { summary: PlatformSummary; initial: PagedResult<PlatformCompanyListItem> }) {
  const [search, setSearch] = React.useState("");
  const [page, setPage] = React.useState(initial.page);
  const [data, setData] = React.useState(initial);
  const [loading, setLoading] = React.useState(false);
  const [error, setError] = React.useState<string | null>(null);
  const first = React.useRef(true);

  React.useEffect(() => {
    // The server already rendered the first page of the unfiltered list.
    if (first.current) {
      first.current = false;
      return;
    }
    const handle = window.setTimeout(async () => {
      setLoading(true);
      setError(null);
      try {
        setData(await platform.get<PagedResult<PlatformCompanyListItem>>("tenants", { search, page, pageSize: 25 }));
      } catch (e) {
        setError(messageFrom(e));
      } finally {
        setLoading(false);
      }
    }, 250);
    return () => window.clearTimeout(handle);
  }, [search, page]);

  const stats = [
    { label: "Companies", value: summary.companies, icon: Building2 },
    { label: "Active · trial", value: `${summary.active} · ${summary.onTrial}`, icon: Users },
    { label: "Expiring in 14 days", value: summary.expiringWithin14Days, icon: CalendarClock, warn: summary.expiringWithin14Days > 0 },
    { label: "Lapsed · suspended", value: `${summary.expired + summary.inGracePeriod + summary.canceled} · ${summary.suspended}`, icon: ShieldAlert, warn: summary.expired + summary.suspended > 0 },
    { label: "Enrolled devices", value: summary.devices, icon: Monitor },
  ];

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">Companies</h1>
          <p className="mt-1 text-sm text-muted-foreground">Everyone with access to Solvix, their plan and how much of it they use.</p>
        </div>
        <Link href="/platform/companies/new">
          <Button>
            <Plus className="h-4 w-4" /> New company
          </Button>
        </Link>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
        {stats.map((stat) => (
          <Card key={stat.label}>
            <CardContent className="flex items-center gap-3 p-4">
              <span className={`flex h-9 w-9 items-center justify-center rounded-md ${stat.warn ? "bg-warning/15 text-warning" : "bg-secondary text-secondary-foreground"}`}>
                <stat.icon className="h-4 w-4" />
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
        <div className="flex items-center gap-2 border-b border-border p-3">
          <div className="relative w-full max-w-sm">
            <Search className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-muted-foreground" />
            <Input
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
              placeholder="Search by company name or workspace id"
              className="pl-8"
              aria-label="Search companies"
            />
          </div>
          {loading ? <span className="text-xs text-muted-foreground">Loading…</span> : null}
        </div>
        {error ? <Alert tone="error" className="m-3">{error}</Alert> : null}
        <Table>
          <THead>
            <TR>
              <TH>Company</TH>
              <TH>Plan</TH>
              <TH>Status</TH>
              <TH>Expires</TH>
              <TH>Devices</TH>
              <TH>Users</TH>
            </TR>
          </THead>
          <TBody>
            {data.items.length === 0 ? (
              <EmptyRow colSpan={6}>{search ? "No company matches your search." : "No companies yet. Create the first one."}</EmptyRow>
            ) : (
              data.items.map((c) => <CompanyRow key={c.id} company={c} />)
            )}
          </TBody>
        </Table>
        {data.totalPages > 1 ? (
          <div className="flex items-center justify-between border-t border-border p-3 text-sm text-muted-foreground">
            <span>
              Page {data.page} of {data.totalPages} · {data.totalCount} companies
            </span>
            <div className="flex gap-2">
              <Button variant="outline" size="sm" disabled={data.page <= 1} onClick={() => setPage(data.page - 1)}>
                Previous
              </Button>
              <Button variant="outline" size="sm" disabled={data.page >= data.totalPages} onClick={() => setPage(data.page + 1)}>
                Next
              </Button>
            </div>
          </div>
        ) : null}
      </Card>
    </div>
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
      <TD>{sub ? sub.planName : <span className="text-muted-foreground">—</span>}</TD>
      <TD>
        <div className="flex flex-wrap items-center gap-1.5">
          {sub ? <Badge tone={stateTone[sub.state]}>{stateLabel[sub.state]}</Badge> : <Badge>No plan</Badge>}
          {company.status === "Suspended" ? <Badge tone="danger">Suspended</Badge> : null}
        </div>
      </TD>
      <TD className="text-muted-foreground">
        {sub?.expiresAtUtc ? (
          <>
            {formatDate(sub.expiresAtUtc).split(",")[0]}
            <p className="text-xs">{remaining(sub.daysRemaining)}</p>
          </>
        ) : (
          "No expiry"
        )}
      </TD>
      <TD>
        {company.deviceCount}
        <span className="text-xs text-muted-foreground"> / {limitText(sub?.maxDevices ?? null)}</span>
      </TD>
      <TD>
        {company.memberCount}
        <span className="text-xs text-muted-foreground"> / {limitText(sub?.maxUsers ?? null)}</span>
      </TD>
    </TR>
  );
}
