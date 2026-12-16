"use client";

import * as React from "react";
import Link from "next/link";
import { ArrowLeft, KeyRound, Pause, Pencil, Play } from "lucide-react";
import { Alert } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Dialog } from "@/components/ui/dialog";
import { Field } from "@/components/ui/field";
import { Select } from "@/components/ui/input";
import { EmptyRow, Table, TBody, TD, TH, THead, TR } from "@/components/ui/table";
import { useToast } from "@/components/providers/toast-provider";
import type { PagedResult } from "@/lib/api/types";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import { platform } from "@/lib/platform/client";
import { limitText, remaining, stateLabel, stateTone, toDateInput } from "@/lib/platform/format";
import type {
  AuditEntry,
  PlatformCompanyDetail,
  PlatformMember,
  PlatformPlan,
  ResetPasswordResponse,
  SubscriptionStatus,
  UpdateSubscriptionRequest,
} from "@/lib/platform/types";
import { formatDate } from "@/lib/utils";
import { AuditList } from "./audit-list";
import { CredentialsCard } from "./credentials-card";
import { SubscriptionFields, expiresIso, intOrNull, type SubscriptionDraft } from "./subscription-fields";

export function CompanyDetail({ initial, plans, audit: initialAudit }: { initial: PlatformCompanyDetail; plans: PlatformPlan[]; audit: AuditEntry[] }) {
  const { toast } = useToast();
  const [company, setCompany] = React.useState(initial);
  const [audit, setAudit] = React.useState(initialAudit);
  const [editing, setEditing] = React.useState(false);
  const [confirmSuspend, setConfirmSuspend] = React.useState(false);
  const [resetTarget, setResetTarget] = React.useState<PlatformMember | null>(null);
  const [busy, setBusy] = React.useState(false);
  const sub = company.subscription;
  const suspended = company.status === "Suspended";

  async function refreshAudit() {
    try {
      setAudit((await platform.get<PagedResult<AuditEntry>>("audit", { tenantId: company.id, pageSize: 10 })).items);
    } catch {
      // The trail is informational; a failed refresh must not hide the action that just succeeded.
    }
  }

  async function toggleSuspension() {
    setBusy(true);
    try {
      setCompany(await platform.post<PlatformCompanyDetail>(`tenants/${company.id}/${suspended ? "reactivate" : "suspend"}`));
      toast({ tone: "success", title: suspended ? "Company reactivated" : "Company suspended" });
      setConfirmSuspend(false);
      await refreshAudit();
    } catch (e) {
      toast({ tone: "error", title: "Action failed", description: messageFrom(e) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6">
      <Link href="/platform" className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
        <ArrowLeft className="h-4 w-4" /> Companies
      </Link>

      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold tracking-tight">{company.name}</h1>
            {sub ? <Badge tone={stateTone[sub.state]}>{stateLabel[sub.state]}</Badge> : null}
            {suspended ? <Badge tone="danger">Suspended</Badge> : null}
          </div>
          <p className="mt-1 text-sm text-muted-foreground">
            Workspace id <span className="font-mono">{company.slug}</span> · created {formatDate(company.createdAtUtc)}
          </p>
        </div>
        <Button variant={suspended ? "primary" : "outline"} onClick={() => (suspended ? toggleSuspension() : setConfirmSuspend(true))} loading={busy && suspended}>
          {suspended ? <Play className="h-4 w-4" /> : <Pause className="h-4 w-4" />} {suspended ? "Reactivate" : "Suspend"}
        </Button>
      </div>

      {suspended ? (
        <Alert tone="error" title="This company is suspended">
          Nobody can sign in and enrolled devices are refused, regardless of the subscription. Data is kept. Suspended {formatDate(company.suspendedAtUtc)}.
        </Alert>
      ) : null}
      {sub && (sub.state === "Expired" || sub.state === "Canceled") ? (
        <Alert tone="error" title={sub.state === "Canceled" ? "Subscription canceled" : "Subscription expired"}>
          Access is cut off until you renew or change the subscription below.
        </Alert>
      ) : null}
      {sub && sub.state === "GracePeriod" ? (
        <Alert tone="info" title="In grace period">
          The paid period ended {remaining(sub.daysRemaining).toLowerCase()}. Access continues for {sub.graceDays} grace days after expiry.
        </Alert>
      ) : null}

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row items-start justify-between">
            <div>
              <CardTitle>Subscription</CardTitle>
              <CardDescription>Managed by hand. Changes take effect immediately.</CardDescription>
            </div>
            <Button variant="outline" size="sm" onClick={() => setEditing(true)}>
              <Pencil className="h-3.5 w-3.5" /> Edit
            </Button>
          </CardHeader>
          <CardContent>
            {sub ? (
              <dl className="grid gap-x-8 gap-y-3 text-sm sm:grid-cols-2">
                <Item label="Plan" value={sub.planName} />
                <Item label="Status" value={<Badge tone={stateTone[sub.state]}>{stateLabel[sub.state]}</Badge>} />
                <Item label="Started" value={formatDate(sub.startsAtUtc)} />
                <Item label="Expires" value={sub.expiresAtUtc ? `${formatDate(sub.expiresAtUtc)} · ${remaining(sub.daysRemaining)}` : "No expiry"} />
                <Item label="Grace period" value={`${sub.graceDays} days`} />
                <Item label="Notes" value={sub.notes ?? <span className="text-muted-foreground">—</span>} />
              </dl>
            ) : (
              <Alert tone="info">This company has no subscription record. Edit it to assign a plan.</Alert>
            )}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Usage</CardTitle>
            <CardDescription>Against the plan limits.</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <Usage label="Devices" used={company.deviceCount} limit={sub?.maxDevices ?? null} />
            <Usage label="Users" used={company.members.filter((m) => m.isActive).length} limit={sub?.maxUsers ?? null} />
            <p className="text-xs text-muted-foreground">{company.branchCount} active branches</p>
          </CardContent>
        </Card>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>People</CardTitle>
          <CardDescription>Reset a password if someone is locked out. They receive a one-time temporary password and must choose their own at next sign-in.</CardDescription>
        </CardHeader>
        <Table>
          <THead>
            <TR>
              <TH>Name</TH>
              <TH>E-mail</TH>
              <TH>Role</TH>
              <TH>Last sign-in</TH>
              <TH className="text-right">Access</TH>
            </TR>
          </THead>
          <TBody>
            {company.members.length === 0 ? (
              <EmptyRow colSpan={5}>No members.</EmptyRow>
            ) : (
              company.members.map((m) => (
                <TR key={m.userId}>
                  <TD className="font-medium">
                    {m.displayName}
                    {m.mustChangePassword ? (
                      <Badge tone="warning" className="ml-2">
                        Temporary password
                      </Badge>
                    ) : null}
                    {!m.isActive ? (
                      <Badge className="ml-2">Inactive</Badge>
                    ) : null}
                  </TD>
                  <TD className="text-muted-foreground">{m.email}</TD>
                  <TD>
                    <Badge tone={m.role === "Owner" ? "brand" : m.role === "Admin" ? "success" : "neutral"}>{m.role}</Badge>
                  </TD>
                  <TD className="text-muted-foreground">{m.lastLoginAtUtc ? formatDate(m.lastLoginAtUtc) : "Never"}</TD>
                  <TD>
                    <div className="flex justify-end">
                      <Button variant="outline" size="sm" onClick={() => setResetTarget(m)} aria-label={`Reset password of ${m.displayName}`}>
                        <KeyRound className="h-3.5 w-3.5" /> Reset password
                      </Button>
                    </div>
                  </TD>
                </TR>
              ))
            )}
          </TBody>
        </Table>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Recent activity</CardTitle>
          <CardDescription>What was done to this company from the console.</CardDescription>
        </CardHeader>
        <CardContent>
          <AuditList entries={audit} showCompany={false} />
        </CardContent>
      </Card>

      {editing ? (
        <EditSubscriptionDialog
          companyId={company.id}
          current={sub}
          plans={plans}
          onClose={() => setEditing(false)}
          onSaved={async (updated) => {
            setCompany(updated);
            setEditing(false);
            toast({ tone: "success", title: "Subscription updated" });
            await refreshAudit();
          }}
        />
      ) : null}

      <Dialog
        open={confirmSuspend}
        onClose={() => setConfirmSuspend(false)}
        title={`Suspend ${company.name}?`}
        description="Everyone in this company is signed out of the API immediately and enrolled devices are refused until you reactivate it. Nothing is deleted."
        footer={
          <>
            <Button variant="outline" onClick={() => setConfirmSuspend(false)}>
              Cancel
            </Button>
            <Button variant="destructive" loading={busy} onClick={toggleSuspension}>
              Suspend company
            </Button>
          </>
        }
      >
        <p className="text-sm text-muted-foreground">To end a subscription instead, set its status to Canceled or let it expire.</p>
      </Dialog>

      {resetTarget ? (
        <ResetPasswordDialog
          companyId={company.id}
          member={resetTarget}
          onClose={async () => {
            setResetTarget(null);
            // The flag "Temporary password" and the audit trail changed behind the dialog.
            try {
              setCompany(await platform.get<PlatformCompanyDetail>(`tenants/${company.id}`));
            } catch {
              // keep the stale view; a reload will fix it
            }
            await refreshAudit();
          }}
        />
      ) : null}
    </div>
  );
}

function Item({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <div>
      <dt className="text-xs uppercase tracking-wide text-muted-foreground">{label}</dt>
      <dd className="mt-0.5">{value}</dd>
    </div>
  );
}

function Usage({ label, used, limit }: { label: string; used: number; limit: number | null }) {
  const ratio = limit ? Math.min(1, used / limit) : 0;
  const full = limit !== null && used >= limit;
  return (
    <div>
      <div className="flex items-baseline justify-between text-sm">
        <span>{label}</span>
        <span className={full ? "font-medium text-destructive" : "text-muted-foreground"}>
          {used} / {limitText(limit)}
        </span>
      </div>
      {limit !== null ? (
        <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-muted" role="progressbar" aria-label={`${label} used`} aria-valuenow={used} aria-valuemin={0} aria-valuemax={limit}>
          <div className={`h-full rounded-full ${full ? "bg-destructive" : "bg-primary"}`} style={{ width: `${ratio * 100}%` }} />
        </div>
      ) : null}
    </div>
  );
}

function EditSubscriptionDialog({
  companyId,
  current,
  plans,
  onClose,
  onSaved,
}: {
  companyId: string;
  current: PlatformCompanyDetail["subscription"];
  plans: PlatformPlan[];
  onClose: () => void;
  onSaved: (company: PlatformCompanyDetail) => Promise<void>;
}) {
  const [status, setStatus] = React.useState<SubscriptionStatus>(current?.status ?? "Active");
  const [draft, setDraft] = React.useState<SubscriptionDraft>({
    planCode: current?.planCode ?? plans[0].code,
    expiresOn: toDateInput(current?.expiresAtUtc ?? null),
    graceDays: String(current?.graceDays ?? 3),
    maxDevices: current?.maxDevices?.toString() ?? "",
    maxUsers: current?.maxUsers?.toString() ?? "",
    notes: current?.notes ?? "",
  });
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    setPending(true);
    setError(null);
    setErrors({});
    const body: UpdateSubscriptionRequest = {
      planCode: draft.planCode,
      status,
      expiresAtUtc: expiresIso(draft),
      graceDays: Number.parseInt(draft.graceDays || "0", 10),
      maxDevices: intOrNull(draft.maxDevices),
      maxUsers: intOrNull(draft.maxUsers),
      notes: draft.notes.trim() || null,
    };
    try {
      await onSaved(await platform.put<PlatformCompanyDetail>(`tenants/${companyId}/subscription`, body));
    } catch (e) {
      setErrors(fieldErrorsFrom(e));
      setError(messageFrom(e));
    } finally {
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Edit subscription"
      description="Plan limits apply to new devices and new users; nothing already enrolled is removed."
      className="max-w-2xl"
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="subscription-form" loading={pending}>
            Save subscription
          </Button>
        </>
      }
    >
      <form id="subscription-form" onSubmit={submit} className="space-y-4">
        {error ? <Alert tone="error">{error}</Alert> : null}
        <Field label="Status" htmlFor="es-status" hint={status === "Canceled" ? "Canceled cuts access off immediately, whatever the dates say." : undefined}>
          <Select id="es-status" value={status} onChange={(e) => setStatus(e.target.value as SubscriptionStatus)}>
            <option value="Trial">Trial</option>
            <option value="Active">Active (paid or granted)</option>
            <option value="Canceled">Canceled (no access)</option>
          </Select>
        </Field>
        <SubscriptionFields
          plans={plans}
          draft={draft}
          onChange={setDraft}
          errors={errors}
          idPrefix="es"
          baseDate={current?.expiresAtUtc ? new Date(current.expiresAtUtc) : undefined}
        />
      </form>
    </Dialog>
  );
}

function ResetPasswordDialog({ companyId, member, onClose }: { companyId: string; member: PlatformMember; onClose: () => void }) {
  const [result, setResult] = React.useState<ResetPasswordResponse | null>(null);
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function reset() {
    setPending(true);
    setError(null);
    try {
      setResult(await platform.post<ResetPasswordResponse>(`tenants/${companyId}/members/${member.userId}/reset-password`));
    } catch (e) {
      setError(messageFrom(e));
    } finally {
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={result ? "Temporary password issued" : `Reset password for ${member.displayName}?`}
      description={result ? undefined : member.email}
      footer={
        result ? (
          <Button onClick={onClose}>Done</Button>
        ) : (
          <>
            <Button variant="outline" onClick={onClose}>
              Cancel
            </Button>
            <Button variant="destructive" loading={pending} onClick={reset}>
              Reset password
            </Button>
          </>
        )
      }
    >
      {result ? (
        <CredentialsCard
          email={result.email}
          password={result.temporaryPassword}
          signInUrl={typeof window === "undefined" ? undefined : `${window.location.origin}/login`}
          intro="Their old password stopped working. They must choose a new one at next sign-in."
        />
      ) : (
        <div className="space-y-3 text-sm text-muted-foreground">
          {error ? <Alert tone="error">{error}</Alert> : null}
          <p>Their current password stops working immediately and a new one-time temporary password is generated for you to hand over.</p>
          {member.workspaceCount > 1 ? (
            <Alert tone="info" title={`Also belongs to ${member.workspaceCount - 1} other workspace${member.workspaceCount > 2 ? "s" : ""}`}>
              Accounts are shared across workspaces, so the new password applies to all of them.
            </Alert>
          ) : null}
        </div>
      )}
    </Dialog>
  );
}
