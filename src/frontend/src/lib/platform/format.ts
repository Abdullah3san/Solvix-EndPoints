import type { PlanDto, SubscriptionDto, SubscriptionStatus } from "@/lib/api/types";
import { planPrice } from "@/lib/billing";
import type { SubscriptionTerms } from "./types";

export const statusLabel: Record<SubscriptionStatus, string> = {
  Trialing: "Trial",
  Active: "Active",
  PastDue: "Payment overdue",
  Expired: "Ended",
  Cancelled: "Cancelled",
  Suspended: "Subscription suspended",
};

/** Whether the company is cut down to its billing page. Mirrors the API, which decides. */
export function hasEnded(subscription: SubscriptionDto | null): boolean {
  return !subscription || ["Expired", "Cancelled", "Suspended"].includes(subscription.status);
}

export const auditLabel: Record<string, string> = {
  "platform.login_succeeded": "Signed in to the owner console",
  "platform.login_failed": "Failed owner sign-in",
  "platform.password_changed": "Owner password changed",
  "platform.company_created": "Company created",
  "platform.company_suspended": "Company suspended",
  "platform.company_reactivated": "Company reactivated",
  "platform.subscription_changed": "Subscription changed",
  "platform.subscription_ended": "Subscription ended",
  "platform.subscription_suspended": "Subscription suspended",
  "platform.subscription_reactivated": "Subscription reactivated",
  "platform.tax_rate_changed": "Tax rate changed",
  "platform.invoice_paid": "Invoice marked as paid",
  "platform.member_password_reset": "Password reset",
};

/** "12 days left", "ends today", "ended 3 days ago". */
export function remaining(endUtc: string, now: Date = new Date()): string {
  const days = Math.ceil((new Date(endUtc).getTime() - now.getTime()) / 86_400_000);
  if (days > 1) return `${days} days left`;
  if (days === 1) return "1 day left";
  if (days === 0) return "ended today";
  return days === -1 ? "ended 1 day ago" : `ended ${-days} days ago`;
}

/** The same for a subscription. One that was ended early has days left on paper only. */
export function timeLeft(subscription: SubscriptionDto, now: Date = new Date()): string {
  const early = hasEnded(subscription) && new Date(subscription.currentPeriodEndUtc) > now;
  return early ? "ended early" : remaining(subscription.currentPeriodEndUtc, now);
}

/** `yyyy-mm-dd` for a date input, `days` after `from`. */
export function addDays(from: Date, days: number): string {
  const next = new Date(from.getTime());
  next.setUTCDate(next.getUTCDate() + days);
  return next.toISOString().slice(0, 10);
}

/** What the subscription form holds: text as typed, empty meaning "the plan's own value". */
export interface TermsDraft {
  planCode: string;
  kind: "trial" | "paid";
  interval: SubscriptionTerms["interval"];
  deviceLimit: string;
  price: string;
  endsOn: string;
}

/** Turns "1,250.5" into 125050 without floating point. Null when it is not an amount. */
export function parseMoney(value: string): number | null {
  const match = /^(\d{1,9})(?:\.(\d{1,2}))?$/.exec(value.trim().replace(/,/g, ""));
  return match ? Number(match[1]) * 100 + Number((match[2] ?? "").padEnd(2, "0")) : null;
}

/** The terms to send, or what is wrong with the draft. The API checks again. */
export function termsFromDraft(draft: TermsDraft, plan: PlanDto | undefined): { terms: SubscriptionTerms; errors: Record<string, string> } {
  const errors: Record<string, string> = {};
  const limit = draft.deviceLimit.trim();
  if (limit && !/^[1-9]\d{0,6}$/.test(limit)) errors.deviceLimit = "Enter a whole number above 0.";
  if (!limit && plan?.deviceLimit === null) errors.deviceLimit = "This plan needs a device limit.";
  const paid = draft.kind === "paid";
  if (paid && !draft.price.trim() && plan && planPrice(plan, draft.interval) === null) errors.unitPriceMinor = "This plan needs a price.";
  const price = paid && draft.price.trim() ? parseMoney(draft.price) : null;
  if (paid && draft.price.trim() && price === null) errors.unitPriceMinor = "Enter an amount such as 49 or 49.50.";
  return {
    errors,
    terms: {
      planCode: draft.planCode,
      isTrial: !paid,
      interval: draft.interval,
      deviceLimit: limit ? Number(limit) : null,
      unitPriceMinor: price,
      // The chosen day still belongs to the period.
      periodEndUtc: draft.endsOn ? `${draft.endsOn}T23:59:59Z` : null,
    },
  };
}

/** The form for changing what a company has now. Values that equal "not set" stay empty. */
export function draftFromSubscription(current: SubscriptionDto, now: Date = new Date()): TermsDraft {
  const trial = current.status === "Trialing" || (current.unitPriceMinor === 0 && current.trialEndsAtUtc !== null);
  return {
    planCode: current.planCode,
    kind: trial ? "trial" : "paid",
    interval: current.interval,
    deviceLimit: String(current.deviceLimit),
    price: trial ? "" : `${Math.floor(current.unitPriceMinor / 100)}.${String(current.unitPriceMinor % 100).padStart(2, "0")}`,
    endsOn: new Date(current.currentPeriodEndUtc) > now ? current.currentPeriodEndUtc.slice(0, 10) : "",
  };
}

/** API errors name the field by its path ("subscription.deviceLimit"); the form only knows the last part. */
export function lastSegment(errors: Record<string, string>): Record<string, string> {
  return Object.fromEntries(Object.entries(errors).map(([key, message]) => [key.split(".").at(-1)!, message]));
}
