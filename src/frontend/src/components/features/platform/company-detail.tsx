"use client";

import * as React from "react";
import Link from "next/link";
import { ArrowLeft, Ban, KeyRound, Pause, Pencil, Play } from "lucide-react";
import { Alert } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Dialog } from "@/components/ui/dialog";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { EmptyRow, Table, TBody, TD, TH, THead, TR } from "@/components/ui/table";
import { useToast } from "@/components/providers/toast-provider";
import type { InvoiceDto, PagedResult, PlanDto, SubscriptionDto } from "@/lib/api/types";
import { formatMoney, invoiceTone, subscriptionTone } from "@/lib/billing";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import { platform } from "@/lib/platform/client";
import { draftFromSubscription, hasEnded, lastSegment, statusLabel, termsFromDraft, timeLeft, type TermsDraft } from "@/lib/platform/format";
import type { PlatformAuditEntry, PlatformCompany, PlatformMember, ResetPasswordResponse } from "@/lib/platform/types";
import { formatDate } from "@/lib/utils";
import { AuditList } from "./audit-list";
import { CredentialsCard } from "./credentials-card";
import { SubscriptionFields } from "./subscription-fields";

type OpenDialog = { kind: "terms" | "suspend" | "end" } | { kind: "reset"; member: PlatformMember } | { kind: "paid"; invoice: InvoiceDto };

interface Props {
  company: PlatformCompany;
  plans: PlanDto[];
  invoices: InvoiceDto[];
  audit: PlatformAuditEntry[];
}

export function CompanyDetail({ company: initialCompany, plans, invoices: initialInvoices, audit: initialAudit }: Props) {
  const { toast } = useToast();
  const [company, setCompany] = React.useState(initialCompany);
  const [invoices, setInvoices] = React.useState(initialInvoices);
  const [audit, setAudit] = React.useState(initialAudit);
  const [dialog, setDialog] = React.useState<OpenDialog | null>(null);
  const [busy, setBusy] = React.useState(false);
  const close = React.useCallback(() => setDialog(null), []);
  const base = `tenants/${company.id}`;
  const sub = company.subscription;
  const suspended = company.status === "Suspended";
  const ended = hasEnded(sub);

  /** Every action can change the invoices, the people and the trail, so all of it is read again. */
  async function reload() {
    try {
      const [current, currentInvoices, entries] = await Promise.all([
        platform.get<PlatformCompany>(base),
        platform.get<InvoiceDto[]>(`${base}/invoices`),
        platform.get<PagedResult<PlatformAuditEntry>>("audit", { tenantId: company.id, pageSize: 10 }),
      ]);
      setCompany(current);
      setInvoices(currentInvoices);
      setAudit(entries.items);
    } catch (e) {
      toast({ tone: "error", title: "Could not refresh this page", description: messageFrom(e) });
    }
  }

  async function run(path: string, done: string) {
    setBusy(true);
    try {
      await platform.post(`${base}/${path}`);
      toast({ tone: "success", title: done });
      setDialog(null);
      await reload();
    } catch (e) {
      toast({ tone: "error", title: "That did not work", description: messageFrom(e) });
    } finally {
      setBusy(false);
    }
  }

  async function saved(message: string) {
    setDialog(null);
    toast({ tone: "success", title: message });
    await reload();
  }

  return (
    <div className="space-y-6">
      <Link href="/platform" className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
        <ArrowLeft className="h-4 w-4" aria-hidden /> Companies
      </Link>

      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold tracking-tight">{company.name}</h1>
            {suspended ? <Badge tone="danger">Suspended</Badge> : null}
          </div>
          <p className="mt-1 text-sm text-muted-foreground">
            Workspace id <span className="font-mono">{company.slug}</span> · created {formatDate(company.createdAtUtc)}
          </p>
        </div>
        {suspended ? (
          <Button onClick={() => run("reactivate", "Company reactivated")} loading={busy}>
            <Play className="h-4 w-4" aria-hidden /> Reactivate
          </Button>
        ) : (
          <Button variant="outline" onClick={() => setDialog({ kind: "suspend" })}>
            <Pause className="h-4 w-4" aria-hidden /> Suspend
          </Button>
        )}
      </div>

      {suspended ? (
        <Alert tone="error" title={`Suspended since ${formatDate(company.suspendedAtUtc)}`}>
          Nobody in this company can sign in and its devices are refused, whatever the subscription says. Nothing is deleted.
        </Alert>
      ) : ended ? (
        <Alert tone="error" title="This company has no running subscription">
          Its people can only open Billing and their own account, and no device can be added. Change the subscription to open it again.
        </Alert>
      ) : null}

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row flex-wrap items-start justify-between gap-2">
            <div>
              <CardTitle>Subscription</CardTitle>
              <CardDescription>Changes apply at once.</CardDescription>
            </div>
            <div className="flex gap-2">
              {!ended ? (
                <Button variant="outline" size="sm" onClick={() => setDialog({ kind: "end" })}>
                  <Ban className="h-3.5 w-3.5" aria-hidden /> End now
                </Button>
              ) : null}
              <Button size="sm" onClick={() => setDialog({ kind: "terms" })}>
                <Pencil className="h-3.5 w-3.5" aria-hidden /> Change
              </Button>
            </div>
          </CardHeader>
          <CardContent>{sub ? <SubscriptionSummary subscription={sub} /> : <p className="text-sm text-muted-foreground">None yet.</p>}</CardContent>
        </Card>
        <Card>
          <CardHeader>
            <CardTitle>Devices</CardTitle>
          </CardHeader>
          <CardContent>
            <DeviceUsage used={company.deviceCount} limit={sub?.deviceLimit ?? null} />
          </CardContent>
        </Card>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>People</CardTitle>
          <CardDescription>When someone is locked out, give them a new temporary password here.</CardDescription>
        </CardHeader>
        <Table>
          <THead>
            <TR>
              <TH>Name</TH>
              <TH>Role</TH>
              <TH>Last sign-in</TH>
              <TH className="text-right">Access</TH>
            </TR>
          </THead>
          <TBody>
            {company.members.length === 0 ? (
              <EmptyRow colSpan={4}>Nobody yet.</EmptyRow>
            ) : (
              company.members.map((member) => (
                <TR key={member.userId}>
                  <TD>
                    <div className="flex flex-wrap items-center gap-1.5 font-medium">
                      {member.displayName}
                      {!member.isActive ? <Badge>Inactive</Badge> : null}
                      {member.mustChangePassword ? <Badge tone="warning">Temporary password</Badge> : null}
                      {member.mfaEnabled ? <Badge tone="success">MFA</Badge> : null}
                    </div>
                    <p className="text-xs text-muted-foreground">{member.email}</p>
                  </TD>
                  <TD className="text-muted-foreground">{member.roles.join(", ") || "—"}</TD>
                  <TD className="text-muted-foreground">{member.lastLoginAtUtc ? formatDate(member.lastLoginAtUtc) : "Never"}</TD>
                  <TD className="text-right">
                    {member.isPlatformAdmin ? (
                      <span className="text-xs text-muted-foreground">Owner console account</span>
                    ) : (
                      <Button variant="outline" size="sm" onClick={() => setDialog({ kind: "reset", member })} aria-label={`Reset password of ${member.displayName}`}>
                        <KeyRound className="h-3.5 w-3.5" aria-hidden /> Reset password
                      </Button>
                    )}
                  </TD>
                </TR>
              ))
            )}
          </TBody>
        </Table>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Invoices</CardTitle>
          <CardDescription>Payments by card are recorded automatically. Mark an invoice as paid when the money arrived another way.</CardDescription>
        </CardHeader>
        <Table>
          <THead>
            <TR>
              <TH>Number</TH>
              <TH>Issued</TH>
              <TH>For</TH>
              <TH>Total</TH>
              <TH>Status</TH>
              <TH className="text-right">Payment</TH>
            </TR>
          </THead>
          <TBody>
            {invoices.length === 0 ? (
              <EmptyRow colSpan={6}>No invoices yet.</EmptyRow>
            ) : (
              invoices.map((invoice) => (
                <TR key={invoice.id}>
                  <TD className="font-mono text-xs">{invoice.number}</TD>
                  <TD className="text-muted-foreground">{new Date(invoice.issuedAtUtc).toLocaleDateString()}</TD>
                  <TD className="text-muted-foreground">
                    {invoice.planCode}, {invoice.interval.toLowerCase()}
                  </TD>
                  <TD>{formatMoney(invoice.totalMinor, invoice.currency)}</TD>
                  <TD>
                    <Badge tone={invoiceTone(invoice.status)}>{invoice.status}</Badge>
                  </TD>
                  <TD className="text-right">
                    {invoice.status === "Open" ? (
                      <Button variant="outline" size="sm" onClick={() => setDialog({ kind: "paid", invoice })} aria-label={`Mark ${invoice.number} as paid`}>
                        Mark as paid
                      </Button>
                    ) : invoice.paidAtUtc ? (
                      <span className="text-xs text-muted-foreground">{new Date(invoice.paidAtUtc).toLocaleDateString()}</span>
                    ) : null}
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
          <CardDescription>What was done to this company from the owner console.</CardDescription>
        </CardHeader>
        <CardContent>
          <AuditList entries={audit} showCompany={false} />
        </CardContent>
      </Card>

      {dialog?.kind === "terms" ? <TermsDialog base={base} current={sub} plans={plans} onClose={close} onSaved={() => saved("Subscription changed")} /> : null}
      {dialog?.kind === "paid" ? <MarkPaidDialog base={base} invoice={dialog.invoice} onClose={close} onSaved={() => saved("Invoice marked as paid")} /> : null}
      {dialog?.kind === "reset" ? <ResetPasswordDialog base={base} member={dialog.member} onClose={close} onReset={reload} /> : null}
      <ConfirmDialog
        open={dialog?.kind === "suspend"}
        title={`Suspend ${company.name}?`}
        confirm="Suspend company"
        busy={busy}
        onClose={close}
        onConfirm={() => run("suspend", "Company suspended")}
      >
        Everyone in this company is shut out at once and its devices are refused until you reactivate it. Nothing is deleted.
      </ConfirmDialog>
      <ConfirmDialog
        open={dialog?.kind === "end"}
        title={`End the subscription of ${company.name}?`}
        confirm="End subscription"
        busy={busy}
        onClose={close}
        onConfirm={() => run("subscription/end", "Subscription ended")}
      >
        Its people keep access to Billing and their own account only. Enrolled devices and all data stay. You can start a new subscription at any time.
      </ConfirmDialog>
    </div>
  );
}

function SubscriptionSummary({ subscription }: { subscription: SubscriptionDto }) {
  const trial = subscription.trialEndsAtUtc !== null && subscription.unitPriceMinor === 0;
  const items: [string, React.ReactNode][] = [
    ["Plan", subscription.planName],
    ["Status", <Badge key="status" tone={subscriptionTone(subscription.status)}>{statusLabel[subscription.status]}</Badge>],
    [
      "Price",
      trial ? "Free trial" : `${formatMoney(subscription.unitPriceMinor, subscription.currency)} per ${subscription.interval === "Monthly" ? "month" : "year"}`,
    ],
    [trial ? "Trial ends" : "Paid until", `${formatDate(subscription.currentPeriodEndUtc)} · ${timeLeft(subscription)}`],
  ];
  if (subscription.graceEndsAtUtc) items.push(["Access ends", `${formatDate(subscription.graceEndsAtUtc)} unless the invoice is paid`]);
  if (subscription.cancelAtPeriodEnd) items.push(["Renewal", "The company cancelled it for the end of the period"]);
  if (subscription.pendingPlanCode) items.push(["Next period", `Changes to ${subscription.pendingPlanCode}`]);
  return (
    <dl className="grid gap-x-8 gap-y-3 text-sm sm:grid-cols-2">
      {items.map(([label, value]) => (
        <div key={label}>
          <dt className="text-xs text-muted-foreground">{label}</dt>
          <dd className="mt-0.5">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

function DeviceUsage({ used, limit }: { used: number; limit: number | null }) {
  const percent = limit ? Math.min(100, Math.round((used / limit) * 100)) : 0;
  const full = limit !== null && used >= limit;
  return (
    <>
      <p className={`text-sm ${full ? "font-medium text-destructive" : ""}`}>
        {used} {limit !== null ? `of ${limit}` : ""} used
      </p>
      {limit !== null ? (
        <div className="mt-2 h-2 overflow-hidden rounded-full bg-muted" role="progressbar" aria-label="Devices used" aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100}>
          <div className={`h-full rounded-full ${full ? "bg-destructive" : "bg-primary"}`} style={{ width: `${percent}%` }} />
        </div>
      ) : null}
    </>
  );
}

function ConfirmDialog({ open, title, confirm, busy, onClose, onConfirm, children }: {
  open: boolean;
  title: string;
  confirm: string;
  busy: boolean;
  onClose: () => void;
  onConfirm: () => void;
  children: React.ReactNode;
}) {
  return (
    <Dialog
      open={open}
      onClose={onClose}
      title={title}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Keep as it is
          </Button>
          <Button variant="destructive" loading={busy} onClick={onConfirm}>
            {confirm}
          </Button>
        </>
      }
    >
      <p className="text-sm text-muted-foreground">{children}</p>
    </Dialog>
  );
}

function TermsDialog({ base, current, plans, onClose, onSaved }: {
  base: string;
  current: SubscriptionDto | null;
  plans: PlanDto[];
  onClose: () => void;
  onSaved: () => Promise<void>;
}) {
  const [draft, setDraft] = React.useState<TermsDraft>(() => {
    const known = current && plans.some((p) => p.code === current.planCode) ? current : null;
    return known ? draftFromSubscription(known) : { planCode: plans[0]?.code ?? "", kind: "paid", interval: "Monthly", deviceLimit: "", price: "", endsOn: "" };
  });
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    const { terms, errors: draftErrors } = termsFromDraft(draft, plans.find((p) => p.code === draft.planCode));
    setError(null);
    setErrors(draftErrors);
    if (Object.keys(draftErrors).length > 0) return;
    setPending(true);
    try {
      await platform.put(`${base}/subscription`, terms);
      await onSaved();
    } catch (e) {
      setErrors(lastSegment(fieldErrorsFrom(e)));
      setError(messageFrom(e));
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Change subscription"
      description="Replaces what the company has now, from today. Devices already enrolled stay, even above a lower limit."
      className="max-w-2xl"
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="terms-form" loading={pending}>
            Save
          </Button>
        </>
      }
    >
      <form id="terms-form" onSubmit={submit} className="space-y-4 p-0.5" noValidate>
        {error ? <Alert tone="error">{error}</Alert> : null}
        <SubscriptionFields plans={plans} draft={draft} onChange={setDraft} errors={errors} extendFrom={current?.currentPeriodEndUtc} />
      </form>
    </Dialog>
  );
}

function MarkPaidDialog({ base, invoice, onClose, onSaved }: { base: string; invoice: InvoiceDto; onClose: () => void; onSaved: () => Promise<void> }) {
  const [reference, setReference] = React.useState("");
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    setError(null);
    setPending(true);
    try {
      await platform.post(`${base}/invoices/${invoice.id}/mark-paid`, { reference: reference.trim() });
      await onSaved();
    } catch (e) {
      setError(fieldErrorsFrom(e).reference ?? messageFrom(e));
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Mark ${invoice.number} as paid`}
      description={`Confirms that you received ${formatMoney(invoice.totalMinor, invoice.currency)}. The company gets what the invoice was for at once.`}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="paid-form" loading={pending} disabled={!reference.trim()}>
            Mark as paid
          </Button>
        </>
      }
    >
      <form id="paid-form" onSubmit={submit} className="p-0.5">
        <Field label="Payment reference" htmlFor="paid-reference" error={error ?? undefined} hint="For example the bank transfer number. It is kept with the invoice." required>
          <Input id="paid-reference" value={reference} onChange={(e) => setReference(e.target.value)} maxLength={200} required autoFocus />
        </Field>
      </form>
    </Dialog>
  );
}

function ResetPasswordDialog({ base, member, onClose, onReset }: { base: string; member: PlatformMember; onClose: () => void; onReset: () => Promise<void> }) {
  const [result, setResult] = React.useState<ResetPasswordResponse | null>(null);
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function reset() {
    setPending(true);
    setError(null);
    try {
      setResult(await platform.post<ResetPasswordResponse>(`${base}/members/${member.userId}/reset-password`));
      void onReset();
    } catch (e) {
      setError(messageFrom(e));
    } finally {
      setPending(false);
    }
  }

  if (result) {
    return (
      <Dialog open onClose={onClose} title={`New password for ${member.displayName}`} footer={<Button onClick={onClose}>Done</Button>}>
        <CredentialsCard email={result.email} password={result.temporaryPassword} />
      </Dialog>
    );
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Reset the password of ${member.displayName}?`}
      description={member.email}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="destructive" loading={pending} onClick={reset}>
            Reset password
          </Button>
        </>
      }
    >
      <div className="space-y-3 text-sm text-muted-foreground">
        {error ? <Alert tone="error">{error}</Alert> : null}
        <p>Their password stops working at once and they are signed out everywhere. You get a temporary password to give them.</p>
        {member.companyCount > 1 ? (
          <Alert tone="info">
            This person also belongs to {member.companyCount - 1} other {member.companyCount === 2 ? "company" : "companies"} with the same account, so the new password applies there too.
          </Alert>
        ) : null}
      </div>
    </Dialog>
  );
}
