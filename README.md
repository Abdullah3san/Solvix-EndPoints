# Solvix EndPoints

Multi-tenant SaaS platform for endpoint management.

Invite-only: the platform owner creates each company and controls its subscription in the
**owner console** (`/platform`), see [`docs/OWNER-CONSOLE.md`](docs/OWNER-CONSOLE.md).

* **Phase 01** – foundation: tenant management, company profiles, branches and
  departments, a Next.js application shell, and tenant isolation enforced in the application *and*
  in PostgreSQL (Row-Level Security). See [`docs/PHASE-01-SUMMARY.md`](docs/PHASE-01-SUMMARY.md).
* **Phase 02** – identity and access management: sign-in with server-side sessions and rotating
  refresh tokens, e-mail verification, password reset, TOTP multi-factor authentication, account
  lockout and rate limiting, configurable password and session policy, tenant-scoped roles with
  permission-based authorization, invitations, user activation/deactivation and an append-only
  authentication audit log. See [`docs/PHASE-02-SUMMARY.md`](docs/PHASE-02-SUMMARY.md).
* **Phase 03** – Windows endpoint management: a .NET Worker Service agent for Windows 10/11 and
  Windows Server 2016–2025, secure enrollment with short-lived tokens and X.509 device certificates
  (mutual TLS), hardware/OS/software/network/disk inventory, agent health and version tracking,
  device groups and assignment. See [`docs/PHASE-03-SUMMARY.md`](docs/PHASE-03-SUMMARY.md) and
  [`src/agent/README.md`](src/agent/README.md).
* **Phase 04** – real-time endpoint monitoring: Online / Warning / Offline from agent heartbeats
  with tenant-configurable thresholds (defaults 2 min / 5 min), separate network-reachability and
  OS-health signals, connection history, uptime/downtime and availability reports, automatic
  offline alerts and recovery notifications, and a live dashboard over SignalR. See
  [`docs/PHASE-04-SUMMARY.md`](docs/PHASE-04-SUMMARY.md).
* **Phase 05** – IT asset management: an asset register for 14 categories (desktops to Zebra
  handhelds and firewalls) with automatic numbering, Code 128 / QR labels, assignment to employees,
  branches and departments, purchase, warranty, vendors, maintenance, transfers, physical audits,
  retirement, disposal, depreciation, reports and CSV export, and reviewed association of physical
  assets with managed Windows endpoints by serial number and manufacturer/model. See
  [`docs/PHASE-05-SUMMARY.md`](docs/PHASE-05-SUMMARY.md).
* **Phase 06** – secure remote endpoint administration. See
  [`docs/PHASE-06-DESIGN.md`](docs/PHASE-06-DESIGN.md).
* **Phase 07** – enterprise software management: software inventory, a validated package repository,
  approved and scheduled MSI/EXE deployments executed as signed commands, version detection, deployment
  groups, reports and restriction policies. See [`docs/PHASE-07-SUMMARY.md`](docs/PHASE-07-SUMMARY.md).
* **Phase 08** – mobile device management for Android and iOS. See
  [`docs/PHASE-08-MOBILE-DEVICE-MANAGEMENT.md`](docs/PHASE-08-MOBILE-DEVICE-MANAGEMENT.md).
* **Phase 10** – endpoint security management. See [`docs/PHASE-10-SECURITY.md`](docs/PHASE-10-SECURITY.md).
* **Phase 11** – AI IT assistant. See [`docs/PHASE-11-SUMMARY.md`](docs/PHASE-11-SUMMARY.md).
* **Phase 12** – helpdesk (tickets incl. e-mail intake, SLA, escalation, technicians, attachments, AI summaries),
  reporting (eight reports + CSV), SaaS commercialization (plans with device limits enforced on the server, subscriptions,
  invoices, payments) and production readiness (security review, monitoring, backup/restore with a tested recovery drill,
  deployment guide, CI). See [`docs/PHASE-12-SUMMARY.md`](docs/PHASE-12-SUMMARY.md) and
  [`docs/PRODUCTION-READINESS.md`](docs/PRODUCTION-READINESS.md).

**Phase 09** adds enterprise patch and configuration management for Windows on top of the
Phase 03 device registry and agent: patch inventory/approval/pilot deployments/restarts/compliance
and versioned configuration policies (services, registry, startup apps, firewall, power, screen
lock, USB) with risk-based approval, drift detection and rollback, plus an append-only audit log.
Installs, enforcement and restarts run as signed commands in the privileged executor.
See `docs/PHASE-09-SUMMARY.md`.

| Layer      | Stack                                                                 |
|------------|-----------------------------------------------------------------------|
| Frontend   | Next.js 16 (App Router, TypeScript, Tailwind CSS 4), Vitest           |
| Backend    | ASP.NET Core 10, EF Core 10, Npgsql, Serilog, FluentValidation, Asp.Versioning |
| Data       | PostgreSQL 16 (RLS), Redis 7                                          |
| Agent      | .NET 10 Worker Service (Windows service), WMI/registry, CNG/TPM keys, Serilog |
| Local dev  | Docker Compose                                                        |

## Quick start (Docker)

```bash
cp .env.example .env            # adjust secrets if you like
docker compose up --build
```

| Service   | URL                                   |
|-----------|---------------------------------------|
| Web       | http://localhost:3000                 |
| API       | http://localhost:8080 (Scalar UI at `/scalar/v1`, OpenAPI at `/openapi/v1.json`) |
| Health    | http://localhost:8080/health/ready    |
| Agents    | https://localhost:8443 (mutual TLS; development certificate generated on first start) |
| Mail      | http://localhost:8025 (Mailpit: verification, reset and invitation e-mails) |

`migrator` applies EF Core migrations as the schema-owner role and exits; `api`
only starts once it succeeded. Sign in to the owner console at http://localhost:3000/platform
with `SOLVIX_OWNER_EMAIL` / `SOLVIX_OWNER_PASSWORD` from `.env`, create a company, and use the
temporary password it shows to sign in at http://localhost:3000/login.

## Production (single VPS)

`docker-compose.prod.yml` runs the whole platform on one server behind Caddy (automatic
HTTPS); only ports 80/443 are exposed. Configuration template: `.env.production.example`;
backups: `scripts/backup-db.sh`. An empty Ubuntu or Debian server is set up with one command,
`scripts/install-server.sh`. Step-by-step guide: **`docs/DEPLOYMENT-VPS.md`**.

To enroll a Windows device: under *Endpoints → Enrollment* create a token (optionally pre-assigning a group,
branch and department, e.g. one token per store) and click **Download agent package**. Extract the zip on the
computer and double-click `Solvix.Agent.exe` (approve the administrator prompt): it installs itself and enrolls.
No command line is needed; for deployment tools use `Solvix.Agent.exe install --silent`. The package works out of
the box with the compose stack (development TLS certificate is pinned automatically); see `src/agent/README.md`.

## Running without Docker

Prerequisites: .NET 10 SDK, Node 22, PostgreSQL 16, Redis 7.

```bash
# 1. database + roles (needs a superuser connection)
PGHOST=localhost PGUSER=postgres PGPASSWORD=postgres ./scripts/create-local-db.sh solvix

# 2. API (applies migrations on startup in Development)
dotnet run --project src/backend/Solvix.Api

# 3. Web
cd src/frontend && npm install && npm run dev
```

Development settings live in `src/backend/Solvix.Api/appsettings.Development.json`
(Redis password `solvix_redis_dev`; start Redis with `redis-server --requirepass solvix_redis_dev`
or change the connection string). Without an SMTP server, e-mails (including their
one-time links) are written to the API log in Development only.

## AI assistant (Phase 11)

Natural-language assistant with tool calling, knowledge base, tickets, reports and approval-gated remediation
proposals. Set `ANTHROPIC_API_KEY` in `.env` (and `SOLVIX_ASSISTANT_DEMO_FLEET=true` to try it with a synthetic fleet
until the device modules exist). Design, security model and limitations: [docs/PHASE-11-SUMMARY.md](docs/PHASE-11-SUMMARY.md).

## Endpoint security (Phase 10)

Posture visibility, compliance scoring and approval-gated remediation for Windows devices. It is **not** antivirus or EDR.
See [docs/PHASE-10-SECURITY.md](docs/PHASE-10-SECURITY.md) and [agent/windows/README.md](agent/windows/README.md).

## Repository layout

```
src/backend/
  Solvix.SharedKernel/        base entities, tenant context, exceptions, module contract
  Solvix.Infrastructure/      EF Core context, interceptors, migrations, RLS, Redis, tenant resolution
  Modules/
    Solvix.Modules.Tenancy/      tenant entity, owner console (companies), management, tenant directory
    Solvix.Modules.Identity/     users, sessions, MFA, roles & permissions, invitations, audit
    Solvix.Modules.Organization/ company profile, branches, departments
    Solvix.Modules.Software/     packages, deployments, approvals, inventory, restriction policies
    Solvix.Modules.Devices/      devices, enrollment, device CA, mTLS device auth, inventory, groups
    Solvix.Modules.Assets/       asset register, lifecycle, audits, depreciation, labels, endpoint matching
    Solvix.Modules.Assistant/    AI assistant: tools, knowledge base, proposals, tickets, reports, audit
    Solvix.Modules.Security/     Phase 10: endpoint security posture, findings, policy, approvals, audit
    Solvix.Modules.Mdm/          mobile device management: Android Enterprise + Apple MDM (Phase 08)
    Solvix.Modules.Billing/      plans, subscriptions, device-limit entitlements, invoices, payments, renewal worker
    Solvix.Modules.Helpdesk/     tickets, categories, SLA, escalation, technicians, e-mail intake, AI summaries
    Solvix.Modules.Reporting/    read-only operational reports + CSV export
  Solvix.Api/                 host: DI, Serilog, problem details, versioning, auth, OpenAPI, health
  Solvix.Migrator/            one-shot migration runner (Docker init container)
src/shared/Solvix.Agent.Contracts/  wire contracts shared by agent and API
src/agent/                    Windows agent: Core (portable), Windows (WMI, CNG, Authenticode), host, installer
    Solvix.Modules.Audit/        append-only audit trail
    Solvix.Modules.Devices/      devices, device groups, enrolment, agent authentication
    Solvix.Modules.EndpointManagement/ patches, deployments, maintenance windows, configuration policies
  Solvix.Api/                 host: DI, Serilog, problem details, versioning, auth, OpenAPI, health
  Solvix.Migrator/            one-shot migration runner (Docker init container)
src/shared/Solvix.Endpoint.Contracts/  setting model, risk classifier, agent wire contracts
src/agent/
  Solvix.Agent.Core/          platform-neutral agent logic (tested on any OS)
  Solvix.Agent.Windows/       Windows service (WUA, SCM, registry, firewall, power providers)
deploy/windows/               Install-/Uninstall-SolvixAgent.ps1
src/frontend/                 Next.js app (BFF proxy, app shell, feature pages)
tests/
  Solvix.UnitTests/           domain + interceptor + naming tests (in-memory)
  Solvix.IntegrationTests/    real PostgreSQL + Redis: migrations, RLS, API isolation, jobs, devices, mTLS, agent end-to-end
  Solvix.Agent.Tests/         agent runtime, enrollment, backoff, renewal, updates, inventory
docker/postgres/init/         creates the migrator and runtime roles
docs/                         architecture and phase summaries (Phase 08: docs/PHASE-08-MOBILE-DEVICE-MANAGEMENT.md)
docker/monitoring/            OpenTelemetry collector, Prometheus rules/alerts, blackbox, Grafana dashboard
scripts/ops/                  backup, restore, verify-restore and the end-to-end recovery drill
docs/                         architecture, phase summaries, deployment, operations, security review, billing/helpdesk/reporting
```

## Documentation

| Document | Purpose |
|----------|---------|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | System architecture (implemented vs. target) |
| [docs/DECISIONS.md](docs/DECISIONS.md) | ADRs, risks, assumptions, open decisions |
| [docs/DATABASE.md](docs/DATABASE.md) | Data model, MSP tenancy, partitioning, retention |
| [docs/SECURITY.md](docs/SECURITY.md) | Security architecture |
| [docs/DEVICE_PLATFORM.md](docs/DEVICE_PLATFORM.md) | Windows agent, gateway, heartbeat at 10k devices |
| [docs/INFRASTRUCTURE.md](docs/INFRASTRUCTURE.md) | Production deployment |
| [docs/API_DOCUMENTATION.md](docs/API_DOCUMENTATION.md) | API surfaces and endpoints |
| [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md) | Phases and exit criteria |
| [docs/ARCHITECTURE-CONFORMANCE.md](docs/ARCHITECTURE-CONFORMANCE.md) | Per-phase conformance gates and open Phase 02 gaps |
| [docs/PHASE-02-SUMMARY.md](docs/PHASE-02-SUMMARY.md) | What Phase 02 (identity and access) delivered |
| [docs/DEPLOYMENT-VPS.md](docs/DEPLOYMENT-VPS.md) | Step-by-step single-VPS deployment guide |
| [CHANGELOG.md](CHANGELOG.md) | Change history |

## Tests

```bash
dotnet test                                           # unit + integration + agent
cd src/frontend && npm run check                      # typecheck + lint + vitest
```

Integration tests need a PostgreSQL superuser connection and a Redis instance:

| Variable               | Default                                                                 |
|------------------------|-------------------------------------------------------------------------|
| `SOLVIX_TEST_PG_ADMIN` | `Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres` |
| `SOLVIX_TEST_REDIS`    | `localhost:6379`                                                        |

Each run creates and drops its own database (`solvix_test_*`), using the same
two-role layout as production so Row-Level Security is really exercised.

Production operations: `docker-compose.prod.yml` (hardened overlay with daily encrypted backups) and
`docker-compose.monitoring.yml` (metrics, alerts, dashboards). Rehearse recovery any time with
`PGHOST=… PGUSER=postgres PGPASSWORD=… ./scripts/ops/dr-drill.sh`. See `docs/DEPLOYMENT.md` and `docs/OPERATIONS.md`.

## Database migrations

```bash
dotnet tool install -g dotnet-ef
dotnet ef migrations add <Name> \
  --project src/backend/Solvix.Infrastructure \
  --startup-project src/backend/Solvix.Infrastructure \
  --output-dir Persistence/Migrations
```

Every new tenant-owned table (any entity implementing `ITenantScoped`) must be protected
in a migration with `RowLevelSecurity.EnableTenantIsolation` and listed in
`RowLevelSecurity.AllTenantTables`. The integration test
`MigrationTests.Every_tenant_scoped_table_has_forced_rls_policy` fails otherwise.

## Adding a protected endpoint

Add a permission to `SharedKernel/Authorization/Permissions.cs` and `PermissionCatalog`
(and to the built-in roles that should hold it, with a migration updating existing
tenants), then annotate the action with `[RequirePermission(Permissions.X.Y)]`. Every
action must carry `[AllowAnonymous]`, `[RequirePermission]` or `[AuthenticatedOnly]`;
the API refuses to start otherwise, and `PrivilegeEscalationTests` probes every route.
Every new tenant-owned table (Phase 09 tables are listed in
`EndpointManagementSecurityMigration.TenantTables`) (any entity implementing `ITenantScoped`) must be added
to `RowLevelSecurityMigration.TenantTables` (or protected in its own migration with
`RowLevelSecurity.EnableTenantIsolation`). The integration test
`MigrationTests.Every_tenant_scoped_table_has_forced_rls_policy` fails otherwise.

## Windows agent

```bash
dotnet publish src/agent/Solvix.Agent.Windows -c Release -o publish/agent
```

Copy `publish/agent` and `deploy/windows/Install-SolvixAgent.ps1` to the device (or
package them for Intune/ConfigMgr), create an enrolment token under
*Endpoints › Devices*, then in an elevated PowerShell:

```powershell
.\Install-SolvixAgent.ps1 -ServerUrl https://solvix.example.com -EnrollmentToken sxe_... -SourcePath .\agent
```

The agent runs as the `SolvixAgent` service (LocalSystem) and keeps its DPAPI-protected
credential, snapshots and journal in `%ProgramData%\Solvix\Agent`. Settings:
`Solvix:Agent:*` in `appsettings.json` (`ScanIntervalHours`, `ConfigurationEvaluationMinutes`,
`MaxAllowedRisk` – a local ceiling on what policies may change).

## Configuration

All settings can be supplied as environment variables (`Section__Key`). Required in
production: `ConnectionStrings__Postgres`, `ConnectionStrings__Redis`,
`Solvix__Jwt__SigningKey` (≥ 32 chars), `Solvix__Identity__DataProtectionKey` (≥ 32 chars,
stable, different from the JWT key), `Solvix__Identity__WebBaseUrl`, SMTP settings
(`Solvix__Email__Smtp__*`) and `Solvix__Network__TrustedProxies__*`; on the web container
`SOLVIX_WEB_ORIGIN` and `SOLVIX_COOKIE_SECURE=true` behind HTTPS. For device management: a device
CA bundle (`Solvix__Devices__CertificateAuthority__PfxPath`/`PfxBase64` + `PfxPassword`) and a TLS
certificate for the `Kestrel__Endpoints__Agents` endpoint; for remote management a command signing
key (`Solvix__RemoteManagement__CommandSigning__KeyPath`/`KeyPem`). See `.env.example`,
`docs/ARCHITECTURE.md` and `docs/PHASE-02-SUMMARY.md`; `docker-compose.prod.yml` wires all of them
from file secrets (`docs/DEPLOYMENT-VPS.md`).

Monitoring (`Solvix__Devices__Monitoring__*`): default thresholds, sweep/flush intervals, outage
grace, retention, and `RedisBackplane=true` when more than one API node serves the SignalR hub.
Users holding `devices.manage` change thresholds, heartbeat interval and notifications under
*Endpoints → Monitoring → Settings*.
