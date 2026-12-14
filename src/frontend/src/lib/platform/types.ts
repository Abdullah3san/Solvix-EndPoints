import type { SubscriptionState, TenantRole, TenantStatus } from "@/lib/api/types";

export type SubscriptionStatus = "Trial" | "Active" | "Canceled";

export interface PlatformSubscription {
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  state: SubscriptionState;
  startsAtUtc: string;
  expiresAtUtc: string | null;
  graceDays: number;
  maxDevices: number | null;
  maxUsers: number | null;
  notes: string | null;
  daysRemaining: number | null;
}

export interface PlatformPlan {
  code: string;
  name: string;
  maxDevices: number | null;
  maxUsers: number | null;
  defaultDays: number | null;
}

export interface PlatformSummary {
  companies: number;
  active: number;
  onTrial: number;
  inGracePeriod: number;
  expired: number;
  canceled: number;
  suspended: number;
  expiringWithin14Days: number;
  devices: number;
}

export interface PlatformCompanyListItem {
  id: string;
  name: string;
  slug: string;
  status: TenantStatus;
  createdAtUtc: string;
  ownerEmail: string | null;
  subscription: PlatformSubscription | null;
  deviceCount: number;
  memberCount: number;
}

export interface PlatformMember {
  userId: string;
  email: string;
  displayName: string;
  role: TenantRole;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAtUtc: string | null;
  workspaceCount: number;
}

export interface PlatformCompanyDetail {
  id: string;
  name: string;
  slug: string;
  status: TenantStatus;
  createdAtUtc: string;
  suspendedAtUtc: string | null;
  subscription: PlatformSubscription | null;
  deviceCount: number;
  branchCount: number;
  members: PlatformMember[];
}

export interface CreateCompanyRequest {
  companyName: string;
  slug: string | null;
  ownerEmail: string;
  ownerDisplayName: string;
  planCode: string;
  expiresAtUtc: string | null;
  maxDevices: number | null;
  maxUsers: number | null;
  notes: string | null;
}

export interface CreateCompanyResponse {
  company: PlatformCompanyDetail;
  ownerEmail: string;
  temporaryPassword: string;
}

export interface UpdateSubscriptionRequest {
  planCode: string;
  status: SubscriptionStatus;
  expiresAtUtc: string | null;
  graceDays: number;
  maxDevices: number | null;
  maxUsers: number | null;
  notes: string | null;
}

export interface ResetPasswordResponse {
  userId: string;
  email: string;
  temporaryPassword: string;
  workspaceCount: number;
}

export interface AuditEntry {
  id: string;
  atUtc: string;
  actorEmail: string;
  action: string;
  tenantId: string | null;
  tenantName: string | null;
  targetEmail: string | null;
  detail: string | null;
}

export interface PlatformUser {
  id: string;
  email: string;
  displayName: string;
}

export interface PlatformLoginResponse {
  expiresAtUtc: string;
  user: PlatformUser;
}
