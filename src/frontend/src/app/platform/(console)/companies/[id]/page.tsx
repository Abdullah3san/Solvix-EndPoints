import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { ApiError } from "@/lib/api/errors";
import type { PagedResult } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import type { AuditEntry, PlatformCompanyDetail, PlatformPlan } from "@/lib/platform/types";
import { CompanyDetail } from "@/components/features/platform/company-detail";

export const metadata: Metadata = { title: "Company" };

export default async function CompanyPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [company, plans, audit] = await Promise.all([
    platformApi<PlatformCompanyDetail>(`tenants/${encodeURIComponent(id)}`).catch(unlessMissing),
    platformApi<PlatformPlan[]>("plans"),
    platformApi<PagedResult<AuditEntry>>(`audit?tenantId=${encodeURIComponent(id)}&pageSize=10`),
  ]);
  return <CompanyDetail initial={company} plans={plans} audit={audit.items} />;
}

/** An unknown (or malformed) company id is a 404 page, anything else is a real error. */
function unlessMissing(error: unknown): never {
  if (error instanceof ApiError && (error.status === 404 || error.status === 400)) notFound();
  throw error;
}
