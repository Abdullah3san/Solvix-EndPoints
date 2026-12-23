import type { LucideIcon } from "lucide-react";
import {
  Activity,
  AlertTriangle,
  AppWindow,
  BarChart3,
  BookOpen,
  Bot,
  Boxes,
  Bug,
  Building2,
  CalendarClock,
  ClipboardCheck,
  CreditCard,
  FileCheck,
  FileText,
  GitBranch,
  GitMerge,
  KeyRound,
  Laptop,
  LayoutDashboard,
  LifeBuoy,
  Monitor,
  Network,
  Package,
  PackageCheck,
  PackageOpen,
  QrCode,
  Rocket,
  ScrollText,
  Settings2,
  ShieldBan,
  ShieldCheck,
  SlidersHorizontal,
  Smartphone,
  Store,
  Ticket,
  UserRoundCog,
  Users,
  Wrench,
} from "lucide-react";
import type { Permission } from "@/lib/api/types";

export interface NavItem {
  label: string;
  href: string;
  icon: LucideIcon;
  /** Shown only to users holding this permission. The API enforces it regardless. */
  permission?: Permission;
  /** Still listed when the company's subscription has ended. Everything else is closed until it is renewed. */
  whenSubscriptionEnded?: boolean;
}

export interface NavSection {
  title?: string;
  items: NavItem[];
}

export const navigation: NavSection[] = [
  {
    items: [{ label: "Dashboard", href: "/dashboard", icon: LayoutDashboard }],
  },
  {
    title: "Organization",
    items: [
      { label: "Company profile", href: "/organization/company", icon: Building2, permission: "organization.view" },
      { label: "Branches", href: "/organization/branches", icon: GitBranch, permission: "organization.view" },
      { label: "Departments", href: "/organization/departments", icon: Network, permission: "organization.view" },
    ],
  },
  {
    title: "Access",
    items: [
      { label: "Users", href: "/settings/users", icon: Users, permission: "users.view" },
      { label: "Roles", href: "/settings/roles", icon: UserRoundCog, permission: "roles.view" },
      { label: "Security policy", href: "/settings/security", icon: ShieldCheck, permission: "security.view" },
      { label: "Audit log", href: "/settings/audit", icon: ScrollText, permission: "audit.view" },
    ],
  },
  {
    title: "Endpoints",
    items: [
      { label: "Monitoring", href: "/endpoints/monitoring", icon: Activity, permission: "devices.view" },
      { label: "Devices", href: "/endpoints/devices", icon: Monitor, permission: "devices.view" },
      { label: "Device groups", href: "/endpoints/groups", icon: Boxes, permission: "devices.view" },
      { label: "Enrollment", href: "/endpoints/enrollment", icon: KeyRound, permission: "devices.enroll" },
    ],
  },
  {
    title: "Patching & configuration",
    items: [
      { label: "Patches", href: "/endpoints/patches", icon: ShieldCheck, permission: "endpoints.view" },
      { label: "Patch deployments", href: "/endpoints/deployments", icon: Rocket, permission: "endpoints.view" },
      { label: "Maintenance windows", href: "/endpoints/maintenance-windows", icon: CalendarClock, permission: "endpoints.view" },
      { label: "Configuration", href: "/endpoints/configuration", icon: SlidersHorizontal, permission: "endpoints.view" },
    ],
  },
  {
    title: "Software",
    items: [
      { label: "Deployments", href: "/software/deployments", icon: Rocket, permission: "software.view" },
      { label: "Packages", href: "/software/packages", icon: PackageOpen, permission: "software.view" },
      { label: "Inventory", href: "/software/inventory", icon: ClipboardCheck, permission: "software.view" },
      { label: "Policies", href: "/software/policies", icon: ShieldBan, permission: "software.view" },
    ],
  },
  {
    title: "Assets",
    items: [
      { label: "Asset register", href: "/assets", icon: Package, permission: "assets.view" },
      { label: "Endpoint matching", href: "/assets/matching", icon: GitMerge, permission: "assets.view" },
      { label: "Physical audits", href: "/assets/audits", icon: ClipboardCheck, permission: "assets.view" },
      { label: "Maintenance", href: "/assets/maintenance", icon: Wrench, permission: "assets.view" },
      { label: "Vendors", href: "/assets/vendors", icon: Store, permission: "assets.view" },
      { label: "Reports", href: "/assets/reports", icon: BarChart3, permission: "reports.view" },
      { label: "My assets", href: "/my-assets", icon: PackageCheck },
    ],
  },
  {
    title: "AI assistant",
    items: [
      { label: "Assistant", href: "/assistant", icon: Bot, permission: "assistant.use" },
      { label: "Approvals", href: "/assistant/approvals", icon: ShieldCheck, permission: "assistant.use" },
      { label: "Knowledge base", href: "/assistant/knowledge", icon: BookOpen, permission: "assistant.use" },
      { label: "Assistant tickets", href: "/assistant/tickets", icon: Ticket, permission: "assistant.use" },
      { label: "Reports", href: "/assistant/reports", icon: FileText, permission: "assistant.use" },
      { label: "AI audit log", href: "/assistant/audit", icon: ScrollText, permission: "assistant.manage" },
    ],
  },
  {
    title: "Endpoint security",
    items: [
      { label: "Overview", href: "/security", icon: ShieldCheck, permission: "posture.view" },
      { label: "Devices", href: "/security/devices", icon: Laptop, permission: "posture.view" },
      { label: "Findings", href: "/security/findings", icon: Bug, permission: "posture.view" },
      { label: "Alerts", href: "/security/alerts", icon: AlertTriangle, permission: "posture.view" },
      { label: "Approvals", href: "/security/approvals", icon: ClipboardCheck, permission: "posture.approve" },
      { label: "Policies", href: "/security/policies", icon: FileCheck, permission: "posture.view" },
      { label: "Vulnerable software", href: "/security/advisories", icon: ScrollText, permission: "posture.view" },
      { label: "Audit trail", href: "/security/audit", icon: ScrollText, permission: "posture.view" },
      { label: "Rules and scoring", href: "/security/rules", icon: BookOpen, permission: "posture.view" },
    ],
  },
  {
    title: "Mobile devices",
    items: [
      { label: "Phones & tablets", href: "/mobile/devices", icon: Smartphone, permission: "devices.view" },
      { label: "Approvals", href: "/mobile/approvals", icon: ShieldCheck, permission: "mdm.manage" },
      { label: "Policies", href: "/mobile/policies", icon: SlidersHorizontal, permission: "mdm.manage" },
      { label: "Apps", href: "/mobile/apps", icon: AppWindow, permission: "mdm.manage" },
      { label: "Enrollment", href: "/mobile/enrollments", icon: QrCode, permission: "mdm.manage" },
    ],
  },
  {
    title: "Helpdesk",
    items: [
      { label: "Tickets", href: "/helpdesk/tickets", icon: LifeBuoy },
      { label: "Helpdesk settings", href: "/helpdesk/settings", icon: SlidersHorizontal, permission: "helpdesk.manage" },
    ],
  },
  {
    title: "Insights",
    items: [{ label: "Reports", href: "/reports", icon: BarChart3, permission: "reports.view" }],
  },
  {
    title: "Settings",
    items: [
      { label: "Workspace", href: "/settings/workspace", icon: Settings2 },
      { label: "Asset management", href: "/settings/assets", icon: SlidersHorizontal, permission: "assets.edit" },
      { label: "My account", href: "/account/security", icon: KeyRound, whenSubscriptionEnded: true },
      { label: "Billing", href: "/settings/billing", icon: CreditCard, permission: "billing.manage", whenSubscriptionEnded: true },
    ],
  },
];

/** Human-readable labels for breadcrumb segments that are not navigation items. */
export const segmentLabels: Record<string, string> = {
  dashboard: "Dashboard",
  organization: "Organization",
  company: "Company profile",
  branches: "Branches",
  departments: "Departments",
  mobile: "Mobile devices",
  devices: "Devices",
  approvals: "Approvals",
  policies: "Policies",
  apps: "Apps",
  enrollments: "Enrollment",
  settings: "Settings",
  workspace: "Workspace",
  endpoints: "Endpoints",
  groups: "Device groups",
  enrollment: "Enrollment",
  monitoring: "Monitoring",
  availability: "Availability",
  users: "Users",
  roles: "Roles",
  security: "Security",
  audit: "Audit log",
  account: "My account",
  software: "Software",
  packages: "Packages",
  deployments: "Deployments",
  inventory: "Inventory",
  new: "New",
  assets: "Assets",
  matching: "Endpoint matching",
  audits: "Physical audits",
  maintenance: "Maintenance",
  vendors: "Vendors",
  reports: "Reports",
  labels: "Labels",
  "my-assets": "My assets",
  assistant: "AI assistant",
  knowledge: "Knowledge base",
  tickets: "Tickets",
  findings: "Findings",
  alerts: "Alerts",
  advisories: "Vulnerable software",
  rules: "Rules and scoring",
  helpdesk: "Helpdesk",
  billing: "Billing",
  patches: "Patches",
  "maintenance-windows": "Maintenance windows",
  configuration: "Configuration",
};

/** Hrefs that are parents of other nav items must match exactly, or they would always look active. */
const exactOnly = new Set(["/security"]);

export function isActivePath(pathname: string, href: string): boolean {
  if (exactOnly.has(href)) return pathname === href;
  return pathname === href || pathname.startsWith(`${href}/`);
}

/**
 * The navigation href that best matches the path: the longest matching one,
 * so /assets/matching highlights "Endpoint matching" and not also "Asset register".
 */
export function activeHref(pathname: string, sections: NavSection[] = navigation): string | null {
  let best: string | null = null;
  for (const item of sections.flatMap((s) => s.items)) {
    if (isActivePath(pathname, item.href) && (best === null || item.href.length > best.length)) best = item.href;
  }
  return best;
}
