"use client";

import * as React from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Alert } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from "@/components/ui/card";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import { platform } from "@/lib/platform/client";
import { addDays } from "@/lib/platform/format";
import type { CreateCompanyRequest, CreateCompanyResponse, PlatformPlan } from "@/lib/platform/types";
import { CredentialsCard } from "./credentials-card";
import { SubscriptionFields, expiresIso, intOrNull, type SubscriptionDraft } from "./subscription-fields";

export function NewCompanyForm({ plans }: { plans: PlatformPlan[] }) {
  const router = useRouter();
  const defaultPlan = plans.find((p) => p.code === "trial") ?? plans[0];
  const [company, setCompany] = React.useState({ companyName: "", slug: "", ownerDisplayName: "", ownerEmail: "" });
  const [sub, setSub] = React.useState<SubscriptionDraft>({
    planCode: defaultPlan.code,
    expiresOn: defaultPlan.defaultDays ? addDays(new Date(), defaultPlan.defaultDays) : "",
    graceDays: "3",
    maxDevices: "",
    maxUsers: "",
    notes: "",
  });
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);
  const [created, setCreated] = React.useState<CreateCompanyResponse | null>(null);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    setPending(true);
    setError(null);
    setErrors({});
    const body: CreateCompanyRequest = {
      companyName: company.companyName.trim(),
      slug: company.slug.trim() || null,
      ownerEmail: company.ownerEmail.trim(),
      ownerDisplayName: company.ownerDisplayName.trim(),
      planCode: sub.planCode,
      expiresAtUtc: expiresIso(sub),
      maxDevices: intOrNull(sub.maxDevices),
      maxUsers: intOrNull(sub.maxUsers),
      notes: sub.notes.trim() || null,
    };
    try {
      setCreated(await platform.post<CreateCompanyResponse>("tenants", body));
    } catch (e) {
      setErrors(fieldErrorsFrom(e));
      setError(messageFrom(e));
    } finally {
      setPending(false);
    }
  }

  if (created) {
    return (
      <Card>
        <CardHeader>
          <CardTitle>{created.company.name} is ready</CardTitle>
          <CardDescription>
            The workspace <span className="font-mono">{created.company.slug}</span> exists with its owner account. Hand the credentials over now.
          </CardDescription>
        </CardHeader>
        <CardContent>
          <CredentialsCard
            email={created.ownerEmail}
            password={created.temporaryPassword}
            signInUrl={typeof window === "undefined" ? undefined : `${window.location.origin}/login`}
            intro="The owner signs in with this temporary password and is asked to choose their own."
          />
        </CardContent>
        <CardFooter className="justify-between">
          <Link href="/platform" className="text-sm text-muted-foreground hover:underline">
            Back to companies
          </Link>
          <Button
            onClick={() => {
              router.push(`/platform/companies/${created.company.id}`);
              router.refresh();
            }}
          >
            Open company
          </Button>
        </CardFooter>
      </Card>
    );
  }

  return (
    <form onSubmit={submit} className="space-y-6">
      {error ? <Alert tone="error">{error}</Alert> : null}
      <Card>
        <CardHeader>
          <CardTitle>Company and owner</CardTitle>
          <CardDescription>Creates the workspace, a headquarters branch and the owner account. No sign-up link is needed: the owner gets a temporary password from you.</CardDescription>
        </CardHeader>
        <CardContent className="grid gap-4 sm:grid-cols-2">
          <Field label="Company name" htmlFor="nc-name" error={errors.companyName} required>
            <Input id="nc-name" value={company.companyName} onChange={(e) => setCompany({ ...company, companyName: e.target.value })} required autoFocus />
          </Field>
          <Field label="Workspace id" htmlFor="nc-slug" error={errors.slug} hint="Lowercase letters, digits and hyphens. Empty = derived from the name. Cannot be changed later.">
            <Input id="nc-slug" value={company.slug} onChange={(e) => setCompany({ ...company, slug: e.target.value })} placeholder="acme" />
          </Field>
          <Field label="Owner name" htmlFor="nc-owner-name" error={errors.ownerDisplayName} required>
            <Input id="nc-owner-name" value={company.ownerDisplayName} onChange={(e) => setCompany({ ...company, ownerDisplayName: e.target.value })} required />
          </Field>
          <Field label="Owner e-mail" htmlFor="nc-owner-email" error={errors.ownerEmail} required>
            <Input id="nc-owner-email" type="email" value={company.ownerEmail} onChange={(e) => setCompany({ ...company, ownerEmail: e.target.value })} required />
          </Field>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Subscription</CardTitle>
          <CardDescription>Plans are managed by hand: choose the plan and the date it runs until. You can change both at any time.</CardDescription>
        </CardHeader>
        <CardContent>
          <SubscriptionFields plans={plans} draft={sub} onChange={setSub} errors={errors} idPrefix="nc" />
        </CardContent>
        <CardFooter className="justify-end gap-2">
          <Link href="/platform">
            <Button variant="outline">Cancel</Button>
          </Link>
          <Button type="submit" loading={pending}>
            Create company
          </Button>
        </CardFooter>
      </Card>
    </form>
  );
}
