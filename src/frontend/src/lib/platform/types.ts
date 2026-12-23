import type { AuditOutcome, BillingInterval, SubscriptionDto, TenantStatus } from "@/lib/api/types";

/** The owner console's own DTOs. Plans, subscriptions and invoices are the same ones the billing page uses. */

export interface PlatformUser {
  id: string;
  email: string;
  displayName: string;
}

/** Token response of the API. Only ever handled by the BFF route handlers, never sent to the browser. */
export interface PlatformSessionDto {
  accessToken: string;
  expiresAtUtc: string;
  user: PlatformUser;
}

export interface PlatformLoginResponse {
  mfaRequired: boolean;
  session: PlatformSessionDto | null;
}

export interface PlatformSummary {
  companies: number;
  active: number;
  onTrial: number;
  pastDue: number;
  ended: number;
  suspended: number;
  endingSoon: number;
  devices: number;
}

export interface PlatformCompanyListItem {
  id: string;
  name: string;
  slug: string;
  status: TenantStatus;
  createdAtUtc: string;
  ownerEmail: string | null;
  subscription: SubscriptionDto | null;
  deviceCount: number;
  memberCount: number;
}

export interface PlatformMember {
  userId: string;
  email: string;
  displayName: string;
  roles: string[];
  isActive: boolean;
  mustChangePassword: boolean;
  mfaEnabled: boolean;
  isPlatformAdmin: boolean;
  lastLoginAtUtc: string | null;
  companyCount: number;
}

export interface PlatformCompany {
  id: string;
  name: string;
  slug: string;
  status: TenantStatus;
  createdAtUtc: string;
  suspendedAtUtc: string | null;
  subscription: SubscriptionDto | null;
  deviceCount: number;
  members: PlatformMember[];
}

/** What was agreed with a company. Null means "use the plan's own value". */
export interface SubscriptionTerms {
  planCode: string;
  isTrial: boolean;
  interval: BillingInterval;
  deviceLimit: number | null;
  unitPriceMinor: number | null;
  periodEndUtc: string | null;
}

export interface CreateCompanyRequest {
  companyName: string;
  slug: string | null;
  ownerEmail: string;
  ownerDisplayName: string;
  subscription: SubscriptionTerms;
}

export interface CreateCompanyResponse {
  company: PlatformCompany;
  ownerEmail: string;
  temporaryPassword: string;
}

export interface ResetPasswordResponse {
  userId: string;
  email: string;
  temporaryPassword: string;
  companyCount: number;
}

export interface PlatformAuditEntry {
  id: string;
  occurredAtUtc: string;
  action: string;
  outcome: AuditOutcome;
  /** Null for actions made with the operator key instead of an account. */
  actorEmail: string | null;
  tenantId: string | null;
  companyName: string | null;
  targetEmail: string | null;
  ipAddress: string | null;
  detail: string | null;
}
