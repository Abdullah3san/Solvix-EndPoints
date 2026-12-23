"use client";

import * as React from "react";
import { Check, Copy } from "lucide-react";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { useToast } from "@/components/providers/toast-provider";

/**
 * The one place a temporary password is shown. The API returns it once and keeps
 * only its hash, so it has to be handed over now; a lost one is reset again.
 */
export function CredentialsCard({ email, password }: { email: string; password: string }) {
  const { toast } = useToast();
  const [copied, setCopied] = React.useState<"password" | "message" | null>(null);
  const message = () =>
    `Sign in at ${window.location.origin}/login\nE-mail: ${email}\nTemporary password: ${password}\nYou will be asked to choose your own password.`;

  async function copy(kind: "password" | "message") {
    try {
      // Not available when the site is opened without HTTPS.
      await navigator.clipboard.writeText(kind === "password" ? password : message());
      setCopied(kind);
      window.setTimeout(() => setCopied(null), 2500);
    } catch {
      toast({ tone: "error", title: "Could not copy", description: "Select the password and copy it by hand." });
    }
  }

  return (
    <div className="space-y-3">
      <Alert tone="success" title="Hand these over now">
        The password is shown only this once and is not stored. They have to choose their own when they first sign in.
      </Alert>
      <dl className="grid gap-x-4 gap-y-3 rounded-md border border-border bg-muted/40 p-4 text-sm sm:grid-cols-[9rem_1fr] sm:items-center">
        <dt className="text-muted-foreground">E-mail</dt>
        <dd className="break-all font-medium">{email}</dd>
        <dt className="text-muted-foreground">Temporary password</dt>
        <dd>
          <code className="select-all rounded bg-card px-2 py-1 font-mono text-base tracking-wider" data-testid="temporary-password">
            {password}
          </code>
        </dd>
      </dl>
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" size="sm" onClick={() => copy("password")}>
          {copied === "password" ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />} Copy password
        </Button>
        <Button variant="outline" size="sm" onClick={() => copy("message")}>
          {copied === "message" ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />} Copy sign-in message
        </Button>
      </div>
    </div>
  );
}
