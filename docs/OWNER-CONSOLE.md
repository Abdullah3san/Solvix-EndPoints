# Owner console (platform administration)

Solvix is invite-only. The platform owner (you) creates every company and controls its subscription by hand.

## Setup
Set `Solvix:Platform:OwnerEmail`, `OwnerPassword`, `OwnerDisplayName` (compose: `SOLVIX_OWNER_*`). On API start the
owner account is created, or an existing account is promoted; an existing password is never overwritten. Leave
empty to have no owner. Sign in at `/platform/login`. Owner tokens last at most 30 minutes, carry no tenant and
cannot call tenant endpoints (and tenant tokens cannot call `/api/v1/platform/*`).

## Day to day
- **Create company**: name, owner e-mail, plan, expiry, optional limits. A 19-character temporary password is shown
  once and not stored; the owner must change it at first sign-in.
- **Reset password**: per member on the company page; issues a new temporary password (shown once). Affects all
  workspaces of that account. Platform owners cannot be reset this way.
- **Subscription**: plans `trial` (10 devices/5 users, 14 days), `starter` (25/5), `business` (100/25),
  `enterprise` and `custom` (unlimited unless set). Limits apply to new devices/users only; nothing enrolled is removed.
- **Expiry**: after the expiry date the company keeps access for the grace period (default 3 days, max 60), then
  sign-in and API calls return `subscription_inactive`. Canceling cuts access immediately. **Suspend** blocks access
  regardless of subscription; **Reactivate** reverses it.
- **Audit**: every owner action is recorded (never passwords).

## Known limitations
- Already-issued JWTs stay valid until they expire (tenant status/subscription is checked on every request, but a
  password reset does not revoke access tokens).
- The audit table is not append-only at database level.
- No e-mail delivery: hand credentials over yourself.
