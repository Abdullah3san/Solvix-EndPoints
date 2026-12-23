"use client";

import * as React from "react";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/field";
import { Input, Select } from "@/components/ui/input";
import type { BillingInterval, PlanDto } from "@/lib/api/types";
import { formatMoney, planPrice } from "@/lib/billing";
import { addDays, type TermsDraft } from "@/lib/platform/format";

const quickEnds = [
  { label: "+14 days", days: 14 },
  { label: "+30 days", days: 30 },
  { label: "+1 year", days: 365 },
];

/** Plan, price and end date: shared by "new company" and "change subscription". */
export function SubscriptionFields({ plans, draft, onChange, errors, extendFrom }: {
  plans: PlanDto[];
  draft: TermsDraft;
  onChange: (draft: TermsDraft) => void;
  errors: Record<string, string>;
  /** The current end date: the quick buttons add to it while it is still ahead, otherwise to today. */
  extendFrom?: string;
}) {
  const id = React.useId();
  const plan = plans.find((p) => p.code === draft.planCode);
  const listPrice = plan ? planPrice(plan, draft.interval) : null;
  const paid = draft.kind === "paid";
  const set = (change: Partial<TermsDraft>) => onChange({ ...draft, ...change });

  function extend(days: number) {
    const now = new Date();
    const end = extendFrom ? new Date(extendFrom) : now;
    set({ endsOn: addDays(end > now ? end : now, days) });
  }

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <Field label="Plan" htmlFor={`${id}-plan`} error={errors.planCode} required>
        {/* The limit and price belong to the plan, so choosing another one goes back to its own values. */}
        <Select id={`${id}-plan`} value={draft.planCode} onChange={(e) => set({ planCode: e.target.value, deviceLimit: "", price: "" })}>
          {plans.map((p) => (
            <option key={p.code} value={p.code}>
              {p.name} {p.deviceLimit ? `(${p.deviceLimit} devices)` : "(custom)"}
            </option>
          ))}
        </Select>
      </Field>
      {/* The end of a trial says nothing about how long a paid period lasts, so the date goes back to its default. */}
      <Field label="Type" htmlFor={`${id}-kind`}>
        <Select id={`${id}-kind`} value={draft.kind} onChange={(e) => set({ kind: e.target.value as TermsDraft["kind"], endsOn: "" })}>
          <option value="trial">Free trial</option>
          <option value="paid">Paid</option>
        </Select>
      </Field>
      <Field label="Device limit" htmlFor={`${id}-devices`} error={errors.deviceLimit} required={!plan?.deviceLimit} hint={plan?.deviceLimit ? `Empty = ${plan.deviceLimit}, as in the plan.` : "This plan has no limit of its own."}>
        <Input id={`${id}-devices`} inputMode="numeric" value={draft.deviceLimit} onChange={(e) => set({ deviceLimit: e.target.value })} aria-invalid={!!errors.deviceLimit} />
      </Field>
      {paid ? (
        <>
          <Field label="Billed" htmlFor={`${id}-interval`}>
            <Select id={`${id}-interval`} value={draft.interval} onChange={(e) => set({ interval: e.target.value as BillingInterval, price: "" })}>
              <option value="Monthly">Every month</option>
              <option value="Annual">Every year</option>
            </Select>
          </Field>
          <Field
            label={`Price per ${draft.interval === "Monthly" ? "month" : "year"} (${plan?.currency ?? "USD"})`}
            htmlFor={`${id}-price`}
            error={errors.unitPriceMinor}
            required={listPrice === null}
            hint={listPrice === null ? "This plan has no price of its own." : `Empty = ${formatMoney(listPrice, plan?.currency)}, the list price.`}
          >
            <Input id={`${id}-price`} inputMode="decimal" value={draft.price} onChange={(e) => set({ price: e.target.value })} aria-invalid={!!errors.unitPriceMinor} />
          </Field>
        </>
      ) : null}
      <Field
        label={paid ? "Paid until" : "Trial ends"}
        htmlFor={`${id}-ends`}
        error={errors.periodEndUtc}
        hint={paid ? `Empty = one ${draft.interval === "Monthly" ? "month" : "year"} from today. The next invoice is issued before this date.` : "Empty = the standard trial length."}
      >
        <Input id={`${id}-ends`} type="date" value={draft.endsOn} onChange={(e) => set({ endsOn: e.target.value })} aria-invalid={!!errors.periodEndUtc} />
      </Field>
      <div className="flex flex-wrap items-center gap-2 sm:col-span-2" role="group" aria-label="Quick end dates">
        <span className="text-xs text-muted-foreground">{extendFrom ? "Extend by" : "Set to"}</span>
        {quickEnds.map((q) => (
          <Button key={q.days} variant="outline" size="sm" onClick={() => extend(q.days)}>
            {q.label}
          </Button>
        ))}
      </div>
    </div>
  );
}
