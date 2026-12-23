import type { SubscriptionState } from "@/lib/api/types";

export const stateLabel: Record<SubscriptionState, string> = {
  Trial: "Trial",
  Active: "Active",
  GracePeriod: "Grace period",
  Expired: "Expired",
  Canceled: "Canceled",
};

export const stateTone: Record<SubscriptionState, "brand" | "success" | "warning" | "danger"> = {
  Trial: "brand",
  Active: "success",
  GracePeriod: "warning",
  Expired: "danger",
  Canceled: "danger",
};

export const auditLabel: Record<string, string> = {
  "tenant.created": "Company created",
  "tenant.suspended": "Company suspended",
  "tenant.reactivated": "Company reactivated",
  "subscription.changed": "Subscription changed",
  "user.password_reset": "Password reset",
};

/** "12 days left", "expired 3 days ago", "no expiry". */
export function remaining(daysRemaining: number | null): string {
  if (daysRemaining === null) return "No expiry";
  if (daysRemaining >= 0) return daysRemaining === 1 ? "1 day left" : `${daysRemaining} days left`;
  const ago = -daysRemaining;
  return ago === 1 ? "Expired 1 day ago" : `Expired ${ago} days ago`;
}

export function limitText(value: number | null): string {
  return value === null ? "Unlimited" : String(value);
}

/** `yyyy-mm-dd` for an <input type="date"> from an ISO instant. */
export function toDateInput(iso: string | null): string {
  return iso ? iso.slice(0, 10) : "";
}

/** A date input value to the end of that day, UTC, so "expires on the 31st" includes the 31st. */
export function fromDateInput(value: string): string | null {
  return value ? new Date(`${value}T23:59:59Z`).toISOString() : null;
}

/** Date `days` after `from` (default now), as a date-input value. */
export function addDays(from: Date, days: number): string {
  const next = new Date(from.getTime());
  next.setUTCDate(next.getUTCDate() + days);
  return next.toISOString().slice(0, 10);
}
