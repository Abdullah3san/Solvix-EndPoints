"use client";

import * as React from "react";
import { Field } from "@/components/ui/field";
import { Input, Select, Textarea } from "@/components/ui/input";
import { Button } from "@/components/ui/button";
import type { PlatformPlan } from "@/lib/platform/types";
import { addDays, fromDateInput } from "@/lib/platform/format";

export interface SubscriptionDraft {
  planCode: string;
  expiresOn: string;
  graceDays: string;
  maxDevices: string;
  maxUsers: string;
  notes: string;
}

export function intOrNull(value: string): number | null {
  const trimmed = value.trim();
  return trimmed === "" ? null : Number.parseInt(trimmed, 10);
}

export function expiresIso(draft: SubscriptionDraft): string | null {
  return fromDateInput(draft.expiresOn);
}

/** Plan, expiry, grace and limits: shared by "new company" and "edit subscription". */
export function SubscriptionFields({
  plans,
  draft,
  onChange,
  errors,
  idPrefix,
  baseDate,
}: {
  plans: PlatformPlan[];
  draft: SubscriptionDraft;
  onChange: (draft: SubscriptionDraft) => void;
  errors: Record<string, string>;
  idPrefix: string;
  /** Quick-extend buttons add days to this date (the current expiry if still in the future, otherwise today). */
  baseDate?: Date;
}) {
  const plan = plans.find((p) => p.code === draft.planCode);
  const anchor = React.useMemo(() => {
    const now = new Date();
    return baseDate && baseDate > now ? baseDate : now;
  }, [baseDate]);

  function pickPlan(code: string) {
    const chosen = plans.find((p) => p.code === code);
    onChange({
      ...draft,
      planCode: code,
      // A trial gets its standard length when no date was chosen yet.
      expiresOn: draft.expiresOn || (chosen?.defaultDays ? addDays(new Date(), chosen.defaultDays) : ""),
    });
  }

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <Field label="Plan" htmlFor={`${idPrefix}-plan`} error={errors.planCode} required>
        <Select id={`${idPrefix}-plan`} value={draft.planCode} onChange={(e) => pickPlan(e.target.value)}>
          {plans.map((p) => (
            <option key={p.code} value={p.code}>
              {p.name}
            </option>
          ))}
        </Select>
      </Field>
      <Field label="Expires on" htmlFor={`${idPrefix}-expires`} error={errors.expiresAtUtc} hint="Leave empty for no expiry.">
        <Input id={`${idPrefix}-expires`} type="date" value={draft.expiresOn} onChange={(e) => onChange({ ...draft, expiresOn: e.target.value })} />
      </Field>
      <div className="flex flex-wrap items-center gap-2 sm:col-span-2" aria-label="Quick expiry">
        <span className="text-xs text-muted-foreground">Set expiry to</span>
        {[
          { label: "+14 days", days: 14 },
          { label: "+30 days", days: 30 },
          { label: "+1 year", days: 365 },
        ].map((q) => (
          <Button key={q.label} variant="outline" size="sm" onClick={() => onChange({ ...draft, expiresOn: addDays(anchor, q.days) })}>
            {q.label}
          </Button>
        ))}
        <Button variant="ghost" size="sm" onClick={() => onChange({ ...draft, expiresOn: "" })}>
          No expiry
        </Button>
      </div>
      <Field label="Device limit" htmlFor={`${idPrefix}-devices`} error={errors.maxDevices} hint={`Empty = plan default (${plan?.maxDevices ?? "unlimited"}).`}>
        <Input id={`${idPrefix}-devices`} type="number" min={1} inputMode="numeric" value={draft.maxDevices} onChange={(e) => onChange({ ...draft, maxDevices: e.target.value })} />
      </Field>
      <Field label="User limit" htmlFor={`${idPrefix}-users`} error={errors.maxUsers} hint={`Empty = plan default (${plan?.maxUsers ?? "unlimited"}).`}>
        <Input id={`${idPrefix}-users`} type="number" min={1} inputMode="numeric" value={draft.maxUsers} onChange={(e) => onChange({ ...draft, maxUsers: e.target.value })} />
      </Field>
      <Field label="Grace period (days)" htmlFor={`${idPrefix}-grace`} error={errors.graceDays} hint="Access continues this long after expiry, so a late renewal does not cut them off.">
        <Input id={`${idPrefix}-grace`} type="number" min={0} max={60} inputMode="numeric" value={draft.graceDays} onChange={(e) => onChange({ ...draft, graceDays: e.target.value })} />
      </Field>
      <Field label="Internal notes" htmlFor={`${idPrefix}-notes`} error={errors.notes} hint="Only you see this (invoice number, contact, agreement…).">
        <Textarea id={`${idPrefix}-notes`} rows={3} value={draft.notes} onChange={(e) => onChange({ ...draft, notes: e.target.value })} />
      </Field>
    </div>
  );
}
