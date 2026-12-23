"use client";

import * as React from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Building2, KeyRound, LogOut, ScrollText } from "lucide-react";
import { SolvixWordmark } from "@/components/shell/logo";
import { ThemeToggle } from "@/components/shell/theme-toggle";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { useToast } from "@/components/providers/toast-provider";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import { cn } from "@/lib/utils";

const nav = [
  { href: "/platform", label: "Companies", icon: Building2, match: (p: string) => p === "/platform" || p.startsWith("/platform/companies") },
  { href: "/platform/audit", label: "Audit log", icon: ScrollText, match: (p: string) => p.startsWith("/platform/audit") },
];

export function PlatformShell({ user, children }: { user: { email: string; displayName: string }; children: React.ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const [changing, setChanging] = React.useState(false);

  async function signOut() {
    await fetch("/api/platform/logout", { method: "POST" });
    router.replace("/platform/login");
    router.refresh();
  }

  return (
    <div className="min-h-dvh">
      <header className="sticky top-0 z-30 border-b border-border bg-card/95 backdrop-blur">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-6 px-4">
          <Link href="/platform" className="flex items-center gap-3">
            <SolvixWordmark />
            <span className="rounded bg-primary/10 px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-primary">Owner</span>
          </Link>
          <nav className="flex items-center gap-1" aria-label="Owner console">
            {nav.map((item) => (
              <Link
                key={item.href}
                href={item.href}
                aria-current={item.match(pathname) ? "page" : undefined}
                className={cn(
                  "flex items-center gap-2 rounded-md px-3 py-1.5 text-sm font-medium text-muted-foreground hover:bg-muted hover:text-foreground",
                  item.match(pathname) && "bg-muted text-foreground",
                )}
              >
                <item.icon className="h-4 w-4" /> {item.label}
              </Link>
            ))}
          </nav>
          <div className="ml-auto flex items-center gap-2">
            <span className="hidden text-sm text-muted-foreground md:inline">{user.email}</span>
            <ThemeToggle />
            <Button variant="ghost" size="sm" onClick={() => setChanging(true)}>
              <KeyRound className="h-4 w-4" /> Password
            </Button>
            <Button variant="outline" size="sm" onClick={signOut}>
              <LogOut className="h-4 w-4" /> Sign out
            </Button>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-6">{children}</main>
      {changing ? <ChangeOwnPasswordDialog onClose={() => setChanging(false)} /> : null}
    </div>
  );
}

function ChangeOwnPasswordDialog({ onClose }: { onClose: () => void }) {
  const { toast } = useToast();
  const router = useRouter();
  const [draft, setDraft] = React.useState({ currentPassword: "", newPassword: "", confirm: "" });
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (draft.newPassword !== draft.confirm) {
      setErrors({ confirm: "Passwords do not match" });
      return;
    }
    setPending(true);
    setError(null);
    setErrors({});
    try {
      // The API returns a fresh token; the BFF swaps the cookie so the console keeps working.
      const response = await fetch("/api/platform/change-password", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ currentPassword: draft.currentPassword, newPassword: draft.newPassword }),
      });
      if (!response.ok) {
        const problem = (await response.json().catch(() => ({}))) as { detail?: string; title?: string; errors?: Record<string, string[]> };
        setErrors(Object.fromEntries(Object.entries(problem.errors ?? {}).map(([k, v]) => [k, v[0]])));
        setError(problem.detail ?? problem.title ?? "Could not change the password.");
        return;
      }
      toast({ tone: "success", title: "Password changed" });
      onClose();
      router.refresh();
    } catch (e) {
      setErrors(fieldErrorsFrom(e));
      setError(messageFrom(e));
    } finally {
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
      <form id="owner-password-form" onSubmit={submit} className="space-y-4">
        {error ? <Alert tone="error">{error}</Alert> : null}
        <Field label="Current password" htmlFor="op-current" error={errors.currentPassword} required>
          <Input id="op-current" type="password" autoComplete="current-password" value={draft.currentPassword} onChange={(e) => setDraft({ ...draft, currentPassword: e.target.value })} required />
        </Field>
        <Field label="New password" htmlFor="op-new" error={errors.newPassword} hint="At least 10 characters with a letter and a digit." required>
          <Input id="op-new" type="password" autoComplete="new-password" value={draft.newPassword} onChange={(e) => setDraft({ ...draft, newPassword: e.target.value })} required />
        </Field>
        <Field label="Confirm new password" htmlFor="op-confirm" error={errors.confirm} required>
          <Input id="op-confirm" type="password" autoComplete="new-password" value={draft.confirm} onChange={(e) => setDraft({ ...draft, confirm: e.target.value })} required />
        </Field>
      </form>
    </Dialog>
  );
}
