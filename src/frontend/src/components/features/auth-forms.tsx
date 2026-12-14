"use client";

import * as React from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { z } from "zod";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Field } from "@/components/ui/field";
import { Alert } from "@/components/ui/alert";
import type { ProblemDetails } from "@/lib/api/types";

async function submitJson<T = Record<string, unknown>>(url: string, body: unknown): Promise<{ ok: true; data: T } | { ok: false; problem: ProblemDetails }> {
  const response = await fetch(url, {
    method: "POST",
    headers: { "content-type": "application/json", accept: "application/json" },
    body: JSON.stringify(body),
  });
  if (response.ok) return { ok: true, data: (await response.json().catch(() => ({}))) as T };
  let problem: ProblemDetails = { status: response.status, title: response.statusText };
  try {
    problem = (await response.json()) as ProblemDetails;
  } catch {
    // keep default
  }
  return { ok: false, problem };
}

function useFieldErrors() {
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const apply = (problem: ProblemDetails) => {
    const next: Record<string, string> = {};
    for (const [key, messages] of Object.entries(problem.errors ?? {})) next[key] = messages[0];
    setErrors(next);
  };
  return { errors, setErrors, apply };
}

function safeNext(next: string | null): string {
  return next && next.startsWith("/") && !next.startsWith("//") ? next : "/dashboard";
}

const loginSchema = z.object({
  email: z.email("Enter a valid e-mail address"),
  password: z.string().min(1, "Password is required"),
  tenantSlug: z.string().optional(),
});

export function LoginForm() {
  const router = useRouter();
  const params = useSearchParams();
  const [pending, setPending] = React.useState(false);
  const [formError, setFormError] = React.useState<string | null>(null);
  const { errors, setErrors, apply } = useFieldErrors();
  const reason = params.get("reason");

  async function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    const data = Object.fromEntries(new FormData(event.currentTarget)) as Record<string, string>;
    const parsed = loginSchema.safeParse({ ...data, tenantSlug: data.tenantSlug || undefined });
    if (!parsed.success) {
      const next: Record<string, string> = {};
      for (const issue of parsed.error.issues) next[String(issue.path[0])] = issue.message;
      setErrors(next);
      return;
    }
    setErrors({});
    setPending(true);
    const result = await submitJson<{ mustChangePassword?: boolean }>("/api/auth/login", { ...parsed.data, tenantSlug: parsed.data.tenantSlug ?? null });
    setPending(false);
    if (result.ok) {
      // A temporary password (issued by the platform owner) has to be replaced before anything else.
      router.replace(result.data.mustChangePassword ? "/change-password" : safeNext(params.get("next")));
      router.refresh();
      return;
    }
    apply(result.problem);
    setFormError(result.problem.detail ?? result.problem.title ?? "Sign-in failed.");
  }

  return (
    <form onSubmit={onSubmit} className="space-y-5" noValidate>
      <div>
        <h1 className="text-2xl font-semibold">Sign in</h1>
        <p className="mt-1 text-sm text-muted-foreground">Welcome back. Enter your credentials to continue.</p>
      </div>
      {reason === "expired" ? <Alert tone="info">Your session has expired. Please sign in again.</Alert> : null}
      {reason === "subscription" ? (
        <Alert tone="error" title="Subscription ended">
          The subscription of this workspace is not active. Contact your Solvix account manager to renew it.
        </Alert>
      ) : null}
      {reason === "suspended" ? (
        <Alert tone="error" title="Workspace suspended">
          This workspace has been suspended. Contact your Solvix account manager.
        </Alert>
      ) : null}
      {formError ? <Alert tone="error">{formError}</Alert> : null}
      <Field label="E-mail" htmlFor="email" error={errors.email} required>
        <Input id="email" name="email" type="email" autoComplete="email" required aria-invalid={!!errors.email} />
      </Field>
      <Field label="Password" htmlFor="password" error={errors.password} required>
        <Input id="password" name="password" type="password" autoComplete="current-password" required aria-invalid={!!errors.password} />
      </Field>
      <Field label="Workspace" htmlFor="tenantSlug" error={errors.tenantSlug} hint="Optional. Only needed if you belong to several workspaces.">
        <Input id="tenantSlug" name="tenantSlug" placeholder="acme" autoComplete="organization" />
      </Field>
      <Button type="submit" className="w-full" loading={pending}>
        Sign in
      </Button>
      <p className="text-center text-sm text-muted-foreground">
        Access to Solvix is by invitation. Ask your Solvix account manager to set up your workspace.
      </p>
    </form>
  );
}

const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, "Enter your current password"),
    newPassword: z
      .string()
      .min(10, "At least 10 characters")
      .refine((p) => /[a-zA-Z]/.test(p) && /\d/.test(p), "Must contain a letter and a digit"),
    confirmPassword: z.string(),
  })
  .refine((v) => v.newPassword === v.confirmPassword, { path: ["confirmPassword"], message: "Passwords do not match" })
  .refine((v) => v.newPassword !== v.currentPassword, { path: ["newPassword"], message: "Choose a password different from the current one" });

/** Replaces a temporary (operator-issued) password. The API refuses everything else until this is done. */
export function ChangePasswordForm() {
  const router = useRouter();
  const [pending, setPending] = React.useState(false);
  const [formError, setFormError] = React.useState<string | null>(null);
  const { errors, setErrors, apply } = useFieldErrors();

  async function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    const data = Object.fromEntries(new FormData(event.currentTarget)) as Record<string, string>;
    const parsed = changePasswordSchema.safeParse(data);
    if (!parsed.success) {
      const next: Record<string, string> = {};
      for (const issue of parsed.error.issues) next[String(issue.path[0])] ??= issue.message;
      setErrors(next);
      return;
    }
    setErrors({});
    setPending(true);
    const result = await submitJson("/api/auth/change-password", {
      currentPassword: parsed.data.currentPassword,
      newPassword: parsed.data.newPassword,
    });
    setPending(false);
    if (result.ok) {
      router.replace("/dashboard");
      router.refresh();
      return;
    }
    apply(result.problem);
    setFormError(result.problem.detail ?? result.problem.title ?? "Could not change the password.");
  }

  async function signOut() {
    await fetch("/api/auth/logout", { method: "POST" });
    router.replace("/login");
    router.refresh();
  }

  return (
    <form onSubmit={onSubmit} className="space-y-5" noValidate>
      <div>
        <h1 className="text-2xl font-semibold">Choose a new password</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          You signed in with a temporary password. Set your own to continue.
        </p>
      </div>
      {formError ? <Alert tone="error">{formError}</Alert> : null}
      <Field label="Temporary password" htmlFor="currentPassword" error={errors.currentPassword} required>
        <Input id="currentPassword" name="currentPassword" type="password" autoComplete="current-password" required aria-invalid={!!errors.currentPassword} />
      </Field>
      <Field label="New password" htmlFor="newPassword" error={errors.newPassword} hint="At least 10 characters with a letter and a digit." required>
        <Input id="newPassword" name="newPassword" type="password" autoComplete="new-password" required aria-invalid={!!errors.newPassword} />
      </Field>
      <Field label="Confirm new password" htmlFor="confirmPassword" error={errors.confirmPassword} required>
        <Input id="confirmPassword" name="confirmPassword" type="password" autoComplete="new-password" required aria-invalid={!!errors.confirmPassword} />
      </Field>
      <Button type="submit" className="w-full" loading={pending}>
        Set password and continue
      </Button>
      <p className="text-center text-sm text-muted-foreground">
        <button type="button" onClick={signOut} className="font-medium text-primary hover:underline">
          Sign out
        </button>
      </p>
    </form>
  );
}
