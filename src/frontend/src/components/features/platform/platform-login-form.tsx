"use client";

import * as React from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { authPost } from "@/lib/api/client";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";

/** Only pages of the console are followed after sign-in. */
export function safePlatformNext(next: string | null): string {
  return next && /^\/platform(?:\/(?![/\\])|\?|$)/.test(next) ? next : "/platform";
}

export function PlatformLoginForm() {
  const router = useRouter();
  const params = useSearchParams();
  const [pending, setPending] = React.useState(false);
  const [error, setError] = React.useState<string | null>(null);
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  /** The e-mail and password that were right, while the second factor is still needed. */
  const [verified, setVerified] = React.useState<{ email: string; password: string } | null>(null);
  const [useRecovery, setUseRecovery] = React.useState(false);

  async function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    const value = (name: string) => String(data.get(name) ?? "");
    const credentials = verified ?? { email: value("email").trim(), password: value("password") };
    const code = value("code").trim();
    setError(null);
    setErrors({});
    setPending(true);
    try {
      const result = await authPost<{ mfaRequired: boolean }>("/api/platform/login", {
        ...credentials,
        code: verified && !useRecovery ? code : null,
        recoveryCode: verified && useRecovery ? code : null,
      });
      if (result.mfaRequired) {
        setVerified(credentials);
        return;
      }
      router.replace(safePlatformNext(params.get("next")));
      router.refresh();
    } catch (e) {
      setErrors(fieldErrorsFrom(e));
      setError(messageFrom(e, "Sign-in failed."));
      if (verified) form.reset();
    } finally {
      setPending(false);
    }
  }

  return (
    <form onSubmit={onSubmit} className="space-y-5" noValidate>
      <div>
        <h1 className="text-2xl font-semibold">Owner console</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          {!verified
            ? "Sign in to manage companies, subscriptions and access."
            : useRecovery
              ? "Enter one of your recovery codes. Each code works once."
              : "Enter the 6-digit code from your authenticator app."}
        </p>
      </div>
      {params.get("reason") === "expired" && !error && !verified ? <Alert tone="info">Your session has ended. Please sign in again.</Alert> : null}
      {error ? <Alert tone="error">{error}</Alert> : null}
      {verified ? (
        <Field label={useRecovery ? "Recovery code" : "Authentication code"} htmlFor="code" error={errors.code ?? errors.recoveryCode} required>
          <Input key={String(useRecovery)} id="code" name="code" autoComplete="one-time-code" inputMode={useRecovery ? "text" : "numeric"} autoFocus required />
        </Field>
      ) : (
        <>
          <Field label="E-mail" htmlFor="email" error={errors.email} required>
            <Input id="email" name="email" type="email" autoComplete="username" required />
          </Field>
          <Field label="Password" htmlFor="password" error={errors.password} required>
            <Input id="password" name="password" type="password" autoComplete="current-password" required />
          </Field>
        </>
      )}
      <Button type="submit" className="w-full" loading={pending}>
        {verified ? "Verify" : "Sign in"}
      </Button>
      {verified ? (
        <div className="flex justify-between text-sm">
          <button type="button" className="text-primary hover:underline" onClick={() => setUseRecovery(!useRecovery)}>
            {useRecovery ? "Use authenticator app" : "Use a recovery code"}
          </button>
          <button type="button" className="text-muted-foreground hover:underline" onClick={() => setVerified(null)}>
            Start over
          </button>
        </div>
      ) : null}
    </form>
  );
}
