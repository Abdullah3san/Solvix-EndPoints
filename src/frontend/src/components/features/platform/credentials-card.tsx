"use client";

import * as React from "react";
import { Check, Copy, KeyRound } from "lucide-react";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";

/**
 * The one place a temporary password is shown. The API returns it exactly once and never stores it, so the
 * owner has to hand it over now; closing this card discards it.
 */
export function CredentialsCard({ email, password, signInUrl, intro }: { email: string; password: string; signInUrl?: string; intro: string }) {
  const [copied, setCopied] = React.useState<"password" | "all" | null>(null);

  async function copy(kind: "password" | "all") {
    const text = kind === "password" ? password : `Sign in: ${signInUrl ?? ""}\nE-mail: ${email}\nTemporary password: ${password}\nYou will be asked to choose your own password at first sign-in.`;
    await navigator.clipboard.writeText(text);
    setCopied(kind);
    window.setTimeout(() => setCopied(null), 2500);
  }

  return (
    <div className="space-y-3" data-testid="credentials">
      <Alert tone="success" title="Share these credentials securely">
        {intro} They are shown only once and are not stored anywhere.
      </Alert>
      <dl className="grid gap-3 rounded-md border border-border bg-muted/40 p-4 text-sm sm:grid-cols-[8rem_1fr]">
        <dt className="text-muted-foreground">E-mail</dt>
        <dd className="break-all font-medium">{email}</dd>
        <dt className="text-muted-foreground">Temporary password</dt>
        <dd className="flex flex-wrap items-center gap-2">
          <code className="rounded bg-card px-2 py-1 font-mono text-base tracking-wider" data-testid="temporary-password">
            {password}
          </code>
          <Button variant="outline" size="sm" onClick={() => copy("password")}>
            {copied === "password" ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />} Copy
          </Button>
        </dd>
      </dl>
      <div className="flex flex-wrap items-center gap-2">
        <Button variant="secondary" size="sm" onClick={() => copy("all")}>
          {copied === "all" ? <Check className="h-3.5 w-3.5" /> : <KeyRound className="h-3.5 w-3.5" />} Copy sign-in message
        </Button>
        <span className="text-xs text-muted-foreground">They must choose their own password at first sign-in.</span>
      </div>
    </div>
  );
}
