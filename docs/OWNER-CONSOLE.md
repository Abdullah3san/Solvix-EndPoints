# Owner console

Companies cannot sign up for Solvix. The **platform owner** (you) creates every company, decides what it pays and can
shut it out. This is done at `https://<your domain>/platform`.

## First start

Set these in `.env.production` (or `.env` for development) before starting the stack:

| Value | Notes |
|-------|-------|
| `SOLVIX_OWNER_EMAIL` | Your sign-in address. Use one that belongs to no customer |
| `SOLVIX_OWNER_PASSWORD` | At least 10 characters with letters and digits, not based on your name or address. Avoid `$` and quotes: Docker Compose interprets them |
| `SOLVIX_OWNER_DISPLAY_NAME` | Optional |

The account is created when the API starts. The API refuses to start with a password that breaks the rules. A password
you changed later is **never** overwritten by a restart, so `SOLVIX_OWNER_PASSWORD` can be removed after the first sign-in.
If the address already has an account, that account becomes the owner and keeps its password. Without
`SOLVIX_OWNER_EMAIL` everything runs, but nobody can add a company (the API logs a warning, `scripts/deploy.sh` too).

Sign in, then use **Password** at the top right to choose a password that is not written in any file.

## Day to day

| Task | Where | What happens |
|------|-------|--------------|
| **Add a company** | Companies → New company | Creates the workspace, its first administrator and the subscription. A temporary password is shown **once**: hand it over yourself, no e-mail is sent. It has to be replaced at the first sign-in before anything else opens |
| **Start a trial or a paid plan** | Company → Subscription → Change | Applies at once and replaces what the company had. Leave limit, price and date empty to use the plan's own. The *Enterprise* plan has none, so it needs both a device limit and a price |
| **Extend** | Same, with *+14 days / +30 days / +1 year* | Adds to the current end date while it is still ahead, otherwise to today |
| **Record a bank transfer** | Company → Invoices → Mark as paid | The company gets what the invoice was for at once. The payment reference is kept |
| **End a subscription** | Company → End now | Its people can only open Billing and their own account |
| **Suspend a company** | Company → Suspend | Everyone is shut out immediately and its devices are refused, whatever was paid. Nothing is deleted; *Reactivate* reverses it |
| **Someone is locked out** | Company → People → Reset password | Old password and all sign-ins stop working at once; a new temporary password is shown once |
| **Who did what** | Audit log | Every action, sign-in and failed sign-in. Passwords are never recorded |

## What a company can do in each state

| State | People | Devices already enrolled | New devices |
|-------|--------|--------------------------|-------------|
| Trial, Active, Payment overdue (7 days' grace) | Everything their role allows | Work | Up to the limit |
| Ended (expired, cancelled, ended by you) | Billing and their own account only | Keep reporting | Refused |
| Suspended by you | Nothing: they cannot sign in | Refused | Refused |

> **Upgrading an installation that already has customers:** before this version, a company whose trial or subscription had
> ended could still use everything except adding devices. Now it is limited to Billing. Check the *Overdue · ended ·
> suspended* number right after the upgrade and extend the companies that should keep working.

## Security

* The owner's session is separate from company sessions: its own cookie, valid for `Solvix__Platform__SessionMinutes`
  (default 60), no silent renewal. It opens nothing inside a company, and a company session opens nothing here.
* The account and its rights are checked in the database on every request. Changing the password ends every other owner
  session at once.
* Sign-in is rate limited per address, gives the same answer to every failure, and locks the account after repeated wrong
  passwords, like every other account.
* Customers see in their own audit log *what* the owner changed, but not the owner's network address or browser.
* The API itself is not reachable from the internet in the production stack; the console goes through the web server.

## Known limits

* **Two-step sign-in for the owner:** the console asks for a code when the account has it switched on, but there is no
  screen to switch it on for an account that belongs to no company. Use a long, unique password.
* Signing out removes the session from that browser. To cut off a session elsewhere, change the password.
* There is one level of owner access. More owners are made by starting the API with another `SOLVIX_OWNER_EMAIL`; removing
  one needs the database (`UPDATE users SET is_platform_admin = false WHERE normalized_email = '…'`).
* Replacing the subscription does not cancel invoices that are still open. Paying an old one applies what it was for.
* Nothing is e-mailed from the console: you tell customers about passwords, end dates and suspensions yourself.

## For scripts

Everything the console does is available at `/api/v1/platform/*` with the owner's token from
`POST /api/v1/platform/auth/login` (see `API_DOCUMENTATION.md`). The older operator API with a static key
(`BILLING.md`) still works, is switched off unless `SOLVIX_OPERATOR_API_KEY` is set, and is recorded in the same audit log.
