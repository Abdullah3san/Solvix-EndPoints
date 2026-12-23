import { Suspense } from "react";
import type { Metadata } from "next";
import { SolvixWordmark } from "@/components/shell/logo";
import { ThemeToggle } from "@/components/shell/theme-toggle";
import { PlatformLoginForm } from "@/components/features/platform/platform-login-form";

export const metadata: Metadata = { title: "Owner sign in", robots: { index: false, follow: false } };

export default function PlatformLoginPage() {
  return (
    <div className="flex min-h-dvh flex-col">
      <div className="flex items-center justify-between p-4">
        <SolvixWordmark />
        <ThemeToggle />
      </div>
      <main className="flex flex-1 items-center justify-center p-6">
        <div className="w-full max-w-md">
          <Suspense>
            <PlatformLoginForm />
          </Suspense>
        </div>
      </main>
    </div>
  );
}
