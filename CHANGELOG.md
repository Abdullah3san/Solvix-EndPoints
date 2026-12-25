# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow SemVer once
releases begin.

## [Unreleased]

### Added
- Owner console (`/platform`): the platform owner creates companies, sets, extends and ends their
  subscriptions, records payments, suspends companies, resets passwords and sees an audit log.
  Configure it with `SOLVIX_OWNER_EMAIL` and `SOLVIX_OWNER_PASSWORD`. See `docs/OWNER-CONSOLE.md`.
- Temporary passwords have to be replaced at the first sign-in.
- `scripts/install-server.sh` installs Solvix on an empty Ubuntu or Debian server after a few questions, and
  `scripts/setup-production.sh` prepares a server for its own domain. See `docs/DEPLOYMENT-VPS.md`.
- Bank details on invoices with a payment reference that names the customer. `scripts/set-invoice-details.sh` asks for them.

### Changed
- **A company whose subscription has ended can only open Billing and its own account pages.** Before,
  it could use everything except adding devices. Enrolled devices keep reporting.

### Removed
- Public sign-up (`/register`, `POST /api/v1/tenant/register`) and `Billing:TrialPlanCode`.

### Fixed
- The recovery drill did not start since Phase 02, and restore verification reported a false failure for
  append-only tables.
- The *Deploy to VPS* workflow reported a failure on a server with a domain even when the update had worked, and
  gave no hint when Solvix was not installed on the server yet.
- The deployment guide cloned the default branch, which is an older version.
- *Pay* on an invoice showed an error when online payment is not connected; it now explains the bank transfer.
- *Bill to* on an invoice was empty until the customer had entered billing details; it now shows the company name.
- `scripts/backup-db.sh` failed with "could not open output file" after the `backups` folder had been moved or deleted
  while the database was running. It now also reads the whole dump back, and only root can read the dumps.
- `scripts/deploy.sh` stops before changing anything when key files in `secrets` are missing.

### Documentation
- Added `docs/ARCHITECTURE-CONFORMANCE.md`: Phase 02 alignment gaps (RLS bypass
  removal, MSP tenancy, ES256 tokens, scoped roles, audit module, command permissions,
  module schemas) and conformance gates for Phases 03–10.
- Finalized the target architecture for review before Phase 04, based on the product
  decisions of 2026-11-12: `docs/DECISIONS.md` (ADRs, challenges, risks, assumptions,
  open decisions), `docs/DATABASE.md` (MSP tenancy and device data model, partitioning,
  retention, GDPR), `docs/SECURITY.md`, `docs/DEVICE_PLATFORM.md`,
  `docs/INFRASTRUCTURE.md`, `docs/API_DOCUMENTATION.md`, `docs/DEVELOPMENT_ROADMAP.md`.
- `docs/ARCHITECTURE.md` now distinguishes implemented and target architecture.
- Removed `docs/ARCHITECTURE-PROPOSAL.md`; its content is superseded by the documents
  above (notably, mTLS device authentication was replaced by ADR-006).

## Phase 01 – Platform foundation
- Multi-tenant foundation: tenant registration and management, company profile,
  branches, departments, JWT authentication via Next.js BFF, four-layer tenant isolation
  including PostgreSQL Row-Level Security, Docker Compose. See `docs/PHASE-01-SUMMARY.md`.
