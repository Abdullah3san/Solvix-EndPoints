import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import type { SubscriptionState, TenantSubscriptionDto } from "@/lib/api/types";
import { formatDate } from "@/lib/utils";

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

function limit(value: number | null): string {
  return value === null ? "Unlimited" : String(value);
}

/** A company's own plan, read-only: the platform owner changes it. */
export function SubscriptionCard({ subscription, activeMembers }: { subscription: TenantSubscriptionDto; activeMembers?: number }) {
  const days = subscription.daysRemaining;
  return (
    <Card>
      <CardHeader>
        <CardTitle>Subscription</CardTitle>
        <CardDescription>Your plan and its limits. Contact your Solvix account manager to change or renew it.</CardDescription>
      </CardHeader>
      <CardContent className="grid gap-3 text-sm sm:grid-cols-2">
        <Row label="Plan" value={<span className="font-medium">{subscription.planName}</span>} />
        <Row label="Status" value={<Badge tone={stateTone[subscription.state]}>{stateLabel[subscription.state]}</Badge>} />
        <Row
          label="Renews / expires"
          value={
            subscription.expiresAtUtc ? (
              <span>
                {formatDate(subscription.expiresAtUtc)}
                {days !== null ? <span className="ml-2 text-muted-foreground">({days >= 0 ? `${days} days left` : `${-days} days ago`})</span> : null}
              </span>
            ) : (
              <span className="text-muted-foreground">No expiry</span>
            )
          }
        />
        <Row label="Device limit" value={limit(subscription.maxDevices)} />
        <Row label="User limit" value={activeMembers !== undefined && subscription.maxUsers !== null ? `${activeMembers} of ${subscription.maxUsers} used` : limit(subscription.maxUsers)} />
      </CardContent>
    </Card>
  );
}

function Row({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-4 border-b border-border/60 pb-2 last:border-0 sm:[&:nth-last-child(2)]:border-0">
      <span className="text-muted-foreground">{label}</span>
      <span>{value}</span>
    </div>
  );
}
