"use client";

import * as React from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import type { ProblemDetails } from "@/lib/api/types";

function safeNext(next: string | null): string {
  return next && next.startsWith("/platform") && !next.startsWith("//") ? next : "/platform";
}

export function PlatformLoginForm() {
  const router = useRouter();
  const params = useSearchParams();
  const [pending, setPending] = React.useState(false);
  const [error, setError] = React.useState<string | null>(null);

  async function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setPending(true);
    const data = Object.fromEntries(new FormData(event.currentTarget)) as Record<string, string>;
    const response = await fetch("/api/platform/login", {
      method: "POST",
      headers: { "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify({ email: data.email, password: data.password }),
    });
    setPending(false);
    if (response.ok) {
      router.replace(safeNext(params.get("next")));
      router.refresh();
      return;
    }
    const problem = (await response.json().catch(() => ({}))) as ProblemDetails;
    setError(problem.detail ?? problem.title ?? "Sign-in failed.");
  }

  return (
    <form onSubmit={onSubmit} className="space-y-5" noValidate>
      <div>
        <h1 className="text-2xl font-semibold">Owner console</h1>
        <p className="mt-1 text-sm text-muted-foreground">Sign in to manage companies, subscriptions and access.</p>
      </div>
      {params.get("reason") === "expired" ? <Alert tone="info">Your session has expired. Please sign in again.</Alert> : null}
      {error ? <Alert tone="error">{error}</Alert> : null}
      <Field label="E-mail" htmlFor="email" required>
        <Input id="email" name="email" type="email" autoComplete="username" required />
      </Field>
      <Field label="Password" htmlFor="password" required>
        <Input id="password" name="password" type="password" autoComplete="current-password" required />
      </Field>
      <Button type="submit" className="w-full" loading={pending}>
        Sign in
      </Button>
    </form>
  );
}
