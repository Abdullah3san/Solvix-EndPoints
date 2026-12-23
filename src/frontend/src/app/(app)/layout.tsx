import { redirect } from "next/navigation";
import { serverApi } from "@/lib/api/server";
import { ApiError } from "@/lib/api/errors";
import type { CurrentUserDto } from "@/lib/api/types";
import { SessionProvider } from "@/components/providers/session-provider";
import { NotificationsProvider } from "@/components/providers/notifications-provider";
import { AppShell } from "@/components/shell/app-shell";

export const dynamic = "force-dynamic";

/**
 * Authenticated area. The session is validated against the API on every
 * navigation (cheap: tenant + membership are cached server-side), so a
 * revoked membership or suspended tenant is reflected immediately.
 */
export default async function AppLayout({ children }: { children: React.ReactNode }) {
  let session: CurrentUserDto;
  try {
    session = await serverApi<CurrentUserDto>("auth/me");
  } catch (error) {
    // Tell the user why access ended: an expired subscription and a suspension are not a lapsed session.
    if (error instanceof ApiError && error.code === "subscription_inactive") redirect("/login?reason=subscription");
    if (error instanceof ApiError && error.code === "tenant_inactive") redirect("/login?reason=suspended");
    redirect("/login?reason=expired");
  }

  // An operator-issued temporary password must be replaced before anything else is usable.
  if (session.mustChangePassword) redirect("/change-password");

  return (
    <SessionProvider session={session}>
      <NotificationsProvider>
        <AppShell>{children}</AppShell>
      </NotificationsProvider>
    </SessionProvider>
  );
}
