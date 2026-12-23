import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { ApiError } from "@/lib/api/errors";
import type { InvoiceDto, PagedResult, PlanDto } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import type { PlatformAuditEntry, PlatformCompany } from "@/lib/platform/types";
import { CompanyDetail } from "@/components/features/platform/company-detail";

export const metadata: Metadata = { title: "Company" };

export default async function CompanyPage({ params }: { params: Promise<{ id: string }> }) {
  const id = encodeURIComponent((await params).id);
  // First on its own: the other requests fail in other ways when there is no such company.
  const company = await platformApi<PlatformCompany>(`tenants/${id}`).catch(unlessMissing);
  const [plans, invoices, audit] = await Promise.all([
    platformApi<PlanDto[]>("plans"),
    platformApi<InvoiceDto[]>(`tenants/${id}/invoices`),
    platformApi<PagedResult<PlatformAuditEntry>>(`audit?tenantId=${id}&pageSize=10`),
  ]);
  return <CompanyDetail key={company.id} company={company} plans={plans} invoices={invoices} audit={audit.items} />;
}

function unlessMissing(error: unknown): never {
  if (error instanceof ApiError && (error.status === 404 || error.status === 400)) notFound();
  throw error;
}
