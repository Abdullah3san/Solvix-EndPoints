import type { Metadata } from "next";
import { platformApi } from "@/lib/platform/server";
import type { PlatformPlan } from "@/lib/platform/types";
import { PageHeader } from "@/components/ui/page-header";
import { NewCompanyForm } from "@/components/features/platform/new-company-form";

export const metadata: Metadata = { title: "New company" };

export default async function NewCompanyPage() {
  const plans = await platformApi<PlatformPlan[]>("plans");
  return (
    <>
      <PageHeader title="New company" description="Invite-only: create the workspace and its owner, then hand over the temporary password." />
      <NewCompanyForm plans={plans} />
    </>
  );
}
