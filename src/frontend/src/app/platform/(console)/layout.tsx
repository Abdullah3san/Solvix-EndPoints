import type { Metadata } from "next";
import { PlatformShell } from "@/components/features/platform/platform-shell";
import { platformApi } from "@/lib/platform/server";
import type { PlatformUser } from "@/lib/platform/types";

export const dynamic = "force-dynamic";
export const metadata: Metadata = { title: { default: "Owner console", template: "%s · Owner console" }, robots: { index: false, follow: false } };

export default async function ConsoleLayout({ children }: { children: React.ReactNode }) {
  return <PlatformShell user={await platformApi<PlatformUser>("auth/me")}>{children}</PlatformShell>;
}
