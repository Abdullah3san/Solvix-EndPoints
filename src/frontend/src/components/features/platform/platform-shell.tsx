"use client";

import * as React from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Building2, KeyRound, LogOut, ScrollText } from "lucide-react";
import { SolvixWordmark } from "@/components/shell/logo";
import { ThemeToggle } from "@/components/shell/theme-toggle";
import { useToast } from "@/components/providers/toast-provider";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { authPost } from "@/lib/api/client";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import type { PlatformUser } from "@/lib/platform/types";
import { cn } from "@/lib/utils";

const nav = [
  { href: "/platform", label: "Companies", icon: Building2, isActive: (path: string) => path === "/platform" || path.startsWith("/platform/companies") },
  { href: "/platform/audit", label: "Audit log", icon: ScrollText, isActive: (path: string) => path.startsWith("/platform/audit") },
];

export function PlatformShell({ user, children }: { user: PlatformUser; children: React.ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const [changingPassword, setChangingPassword] = React.useState(false);
  const closeDialog = React.useCallback(() => setChangingPassword(false), []);

  async function signOut() {
    await authPost("/api/platform/logout").catch(() => undefined);
    router.replace("/platform/login");
    router.refresh();
  }

  return (
    <div className="min-h-dvh bg-background">
      <header className="sticky top-0 z-30 border-b border-border bg-card/95 backdrop-blur">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-6 gap-y-1 px-4 py-2.5">
          <Link href="/platform" className="flex items-center gap-3">
            <SolvixWordmark />
            <span className="rounded bg-primary/10 px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-primary">Owner</span>
          </Link>
          <nav className="order-last flex w-full items-center gap-1 sm:order-none sm:w-auto" aria-label="Owner console">
            {nav.map((item) => (
              <Link
                key={item.href}
                href={item.href}
                aria-current={item.isActive(pathname) ? "page" : undefined}
                className={cn(
                  "flex items-center gap-2 rounded-md px-3 py-1.5 text-sm font-medium text-muted-foreground hover:bg-muted hover:text-foreground",
                  item.isActive(pathname) && "bg-muted text-foreground",
                )}
              >
                <item.icon className="h-4 w-4" aria-hidden /> {item.label}
              </Link>
            ))}
          </nav>
          <div className="ml-auto flex items-center gap-1">
            <span className="mr-2 hidden max-w-56 truncate text-sm text-muted-foreground lg:inline">{user.email}</span>
            <ThemeToggle />
            <Button variant="ghost" size="sm" onClick={() => setChangingPassword(true)} aria-label="Change password">
              <KeyRound className="h-4 w-4" /> <span className="hidden md:inline">Password</span>
            </Button>
            <Button variant="ghost" size="sm" onClick={signOut} aria-label="Sign out">
              <LogOut className="h-4 w-4" /> <span className="hidden md:inline">Sign out</span>
            </Button>
          </div>
        </div>
      </header>
      <main id="main" className="mx-auto max-w-6xl px-4 py-6">
        {children}
      </main>
      {changingPassword ? <ChangePasswordDialog onClose={closeDialog} /> : null}
    </div>
  );
}

function ChangePasswordDialog({ onClose }: { onClose: () => void }) {
  const { toast } = useToast();
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const newPassword = String(data.get("newPassword") ?? "");
    setError(null);
    if (newPassword !== String(data.get("confirm") ?? "")) {
      setErrors({ confirm: "The passwords do not match." });
      return;
    }
    setErrors({});
    setPending(true);
    try {
      await authPost("/api/platform/change-password", { currentPassword: String(data.get("currentPassword") ?? ""), newPassword });
      toast({ tone: "success", title: "Password changed", description: "Other browsers signed in to this console were signed out." });
      onClose();
    } catch (e) {
      const fields = fieldErrorsFrom(e);
      setErrors(fields);
      if (Object.keys(fields).length === 0) setError(messageFrom(e));
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Change your password"
      footer={
        <>
          <Button variant="outline" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="owner-password-form" loading={pending}>
            Change password
          </Button>
        </>
      }
    >
      <form id="owner-password-form" onSubmit={submit} className="space-y-4 p-0.5" noValidate>
        {error ? <Alert tone="error">{error}</Alert> : null}
        <Field label="Current password" htmlFor="op-current" error={errors.currentPassword} required>
          <Input id="op-current" name="currentPassword" type="password" autoComplete="current-password" required />
        </Field>
        <Field label="New password" htmlFor="op-new" error={errors.newPassword} required>
          <Input id="op-new" name="newPassword" type="password" autoComplete="new-password" required />
        </Field>
        <Field label="Repeat new password" htmlFor="op-confirm" error={errors.confirm} required>
          <Input id="op-confirm" name="confirm" type="password" autoComplete="new-password" required />
        </Field>
      </form>
    </Dialog>
  );
}
