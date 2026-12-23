"use client";

import * as React from "react";
import Link from "next/link";
import { Alert } from "@/components/ui/alert";
import { Button, buttonClasses } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from "@/components/ui/card";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import type { PlanDto } from "@/lib/api/types";
import { fieldErrorsFrom, messageFrom } from "@/lib/forms";
import { platform } from "@/lib/platform/client";
import { lastSegment, termsFromDraft, type TermsDraft } from "@/lib/platform/format";
import type { CreateCompanyRequest, CreateCompanyResponse } from "@/lib/platform/types";
import { CredentialsCard } from "./credentials-card";
import { SubscriptionFields } from "./subscription-fields";

export function NewCompanyForm({ plans }: { plans: PlanDto[] }) {
  const [company, setCompany] = React.useState({ companyName: "", slug: "", ownerDisplayName: "", ownerEmail: "" });
  const [draft, setDraft] = React.useState<TermsDraft>({ planCode: plans[0]?.code ?? "", kind: "trial", interval: "Monthly", deviceLimit: "", price: "", endsOn: "" });
  const [errors, setErrors] = React.useState<Record<string, string>>({});
  const [error, setError] = React.useState<string | null>(null);
  const [pending, setPending] = React.useState(false);
  const [created, setCreated] = React.useState<CreateCompanyResponse | null>(null);
  const text = (key: keyof typeof company) => ({
    value: company[key],
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => setCompany({ ...company, [key]: e.target.value }),
    "aria-invalid": !!errors[key],
  });

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    const { terms, errors: draftErrors } = termsFromDraft(draft, plans.find((p) => p.code === draft.planCode));
    setError(null);
    setErrors(draftErrors);
    if (Object.keys(draftErrors).length > 0) return;
    setPending(true);
    const body: CreateCompanyRequest = {
      companyName: company.companyName.trim(),
      slug: company.slug.trim() || null,
      ownerEmail: company.ownerEmail.trim(),
      ownerDisplayName: company.ownerDisplayName.trim(),
      subscription: terms,
    };
    try {
      setCreated(await platform.post<CreateCompanyResponse>("tenants", body));
    } catch (e) {
      setErrors(lastSegment(fieldErrorsFrom(e)));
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
            Workspace <span className="font-mono">{created.company.slug}</span> and its first administrator have been created.
          </CardDescription>
        </CardHeader>
        <CardContent>
          <CredentialsCard email={created.ownerEmail} password={created.temporaryPassword} />
        </CardContent>
        <CardFooter className="justify-end">
          <Link href="/platform" className={buttonClasses({ variant: "outline" })}>
            All companies
          </Link>
          <Link href={`/platform/companies/${created.company.id}`} className={buttonClasses()}>
            Open company
          </Link>
        </CardFooter>
      </Card>
    );
  }

  return (
    <form onSubmit={submit} className="space-y-6">
      {error ? <Alert tone="error">{error}</Alert> : null}
      <Card>
        <CardHeader>
          <CardTitle>Company and administrator</CardTitle>
          <CardDescription>The administrator signs in with a temporary password you give them, and adds everyone else.</CardDescription>
        </CardHeader>
        <CardContent className="grid gap-4 sm:grid-cols-2">
          <Field label="Company name" htmlFor="nc-name" error={errors.companyName} required>
            <Input id="nc-name" {...text("companyName")} maxLength={200} required autoFocus />
          </Field>
          <Field label="Workspace id" htmlFor="nc-slug" error={errors.slug} hint="Lowercase letters, digits and hyphens. Empty = made from the name.">
            <Input id="nc-slug" {...text("slug")} placeholder="acme" autoCapitalize="none" />
          </Field>
          <Field label="Administrator's name" htmlFor="nc-owner-name" error={errors.ownerDisplayName} required>
            <Input id="nc-owner-name" {...text("ownerDisplayName")} maxLength={200} required />
          </Field>
          <Field label="Administrator's e-mail" htmlFor="nc-owner-email" error={errors.ownerEmail} required>
            <Input id="nc-owner-email" type="email" {...text("ownerEmail")} required />
          </Field>
        </CardContent>
      </Card>
      <Card>
        <CardHeader>
          <CardTitle>Subscription</CardTitle>
          <CardDescription>You can change this at any time.</CardDescription>
        </CardHeader>
        <CardContent>
          <SubscriptionFields plans={plans} draft={draft} onChange={setDraft} errors={errors} />
        </CardContent>
        <CardFooter className="justify-end">
          <Link href="/platform" className={buttonClasses({ variant: "outline" })}>
            Cancel
          </Link>
          <Button type="submit" loading={pending}>
            Create company
          </Button>
        </CardFooter>
      </Card>
    </form>
  );
}
