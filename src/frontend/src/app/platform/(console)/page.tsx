import type { PagedResult } from "@/lib/api/types";
import { platformApi } from "@/lib/platform/server";
import type { PlatformCompanyListItem, PlatformSummary } from "@/lib/platform/types";
import { CompaniesView } from "@/components/features/platform/companies-view";

export default async function PlatformHomePage() {
  const [summary, companies] = await Promise.all([
    platformApi<PlatformSummary>("summary"),
    platformApi<PagedResult<PlatformCompanyListItem>>("tenants?pageSize=25"),
  ]);
  return <CompaniesView summary={summary} initial={companies} />;
}
