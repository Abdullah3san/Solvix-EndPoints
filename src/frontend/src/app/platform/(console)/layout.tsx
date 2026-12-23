import type { Metadata } from "next";
import { platformApi } from "@/lib/platform/server";
import type { PlatformUser } from "@/lib/platform/types";
import { PlatformShell } from "@/components/features/platform/platform-shell";

export const dynamic = "force-dynamic";
export const metadata: Metadata = { title: { default: "Owner console", template: "%s · Owner console" }, robots: { index: false, follow: false } };

/** Validates the owner's session against the API on every navigation, so a revoked owner is shut out at once. */
export default async function ConsoleLayout({ children }: { children: React.ReactNode }) {
  const user = await platformApi<PlatformUser>("auth/me");
  return <PlatformShell user={user}>{children}</PlatformShell>;
}
