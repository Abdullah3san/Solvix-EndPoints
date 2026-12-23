import type { Metadata } from "next";
import type { PlanDto } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import { NewCompanyForm } from "@/components/features/platform/new-company-form";
import { PageHeader } from "@/components/ui/page-header";

export const metadata: Metadata = { title: "New company" };

export default async function NewCompanyPage() {
  return (
    <>
      <PageHeader title="New company" description="Companies cannot sign up by themselves. You create them here." />
      <NewCompanyForm plans={await platformApi<PlanDto[]>("plans")} />
    </>
  );
}
