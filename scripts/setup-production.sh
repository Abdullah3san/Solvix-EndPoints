#!/usr/bin/env bash
# Prepares a server to run Solvix on its own domain with HTTPS. Run as root from the
# repository root; scripts/install-server.sh does this for you on an empty server.
#
#   SOLVIX_DOMAIN=app.example.com SOLVIX_OWNER_EMAIL=you@example.com \
#   SOLVIX_SMTP_HOST=smtp.example.com SOLVIX_SMTP_USERNAME=... SOLVIX_SMTP_PASSWORD=... \
#     ./scripts/setup-production.sh
#
# Also takes SOLVIX_ACME_EMAIL (default: the owner's), SOLVIX_EMAIL_FROM (default:
# no-reply@<domain>), SOLVIX_SMTP_PORT (587) and SOLVIX_SMTP_SECURITY (from the port).
# A value that is not given is kept as it is in .env.production.
#
# It generates the missing secrets, creates the agent PKI, starts Caddy, waits for the
# HTTPS certificate and installs it for the agent endpoint. Start everything afterwards with
# ./scripts/deploy.sh. Safe to run again: existing secrets and keys are never replaced.
# Also moves a server from test mode (setup-test-ip.sh) to its domain.
set -euo pipefail
cd "$(dirname "$0")/.."

ENV_FILE=.env.production
SECRETS_DIR=./secrets
# shellcheck source=scripts/lib/production-env.sh
. ./scripts/lib/production-env.sh

[[ $EUID -eq 0 ]] || { echo "Run as root." >&2; exit 1; }
for tool in openssl docker; do command -v $tool >/dev/null || { echo "$tool is required." >&2; exit 1; }; done

create_env_file
# The sample values of .env.production.example must not pass for real settings.
for key in SOLVIX_DOMAIN SOLVIX_ACME_EMAIL SOLVIX_EMAIL_FROM SOLVIX_SMTP_HOST; do
  [[ "$(get_var $key)" != *example.com ]] || set_var $key ""
done

for key in SOLVIX_DOMAIN SOLVIX_ACME_EMAIL SOLVIX_OWNER_EMAIL SOLVIX_EMAIL_FROM \
           SOLVIX_SMTP_HOST SOLVIX_SMTP_PORT SOLVIX_SMTP_SECURITY SOLVIX_SMTP_USERNAME SOLVIX_SMTP_PASSWORD; do
  [[ -z "${!key:-}" ]] || set_var "$key" "${!key}"
done
if [[ -n ${SOLVIX_SMTP_PORT:-} && -z ${SOLVIX_SMTP_SECURITY:-} ]]; then
  [[ $SOLVIX_SMTP_PORT == 465 ]] && set_var SOLVIX_SMTP_SECURITY SslOnConnect || set_var SOLVIX_SMTP_SECURITY StartTls
fi

domain="$(get_var SOLVIX_DOMAIN)"
if [[ ! $domain =~ ^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$ || $domain =~ ^[0-9.]+$ ]]; then
  echo "SOLVIX_DOMAIN must be a host name in lower case such as app.example.com (now: '$domain')." >&2
  exit 1
fi
owner="$(get_var SOLVIX_OWNER_EMAIL)"
[[ $owner == *@*.* && $owner != *@solvix.local ]] || { echo "SOLVIX_OWNER_EMAIL must be your own e-mail address (now: '$owner')." >&2; exit 1; }
[[ -n "$(get_var SOLVIX_SMTP_HOST)" ]] || { echo "SOLVIX_SMTP_HOST is required: password resets and invitations are sent by e-mail." >&2; exit 1; }
[[ -n "$(get_var SOLVIX_ACME_EMAIL)" ]] || set_var SOLVIX_ACME_EMAIL "$owner"
[[ -n "$(get_var SOLVIX_EMAIL_FROM)" ]] || set_var SOLVIX_EMAIL_FROM "no-reply@$domain"

# These two mark a test-mode server; with them empty, deploy.sh and the workflow use the domain.
set_var SOLVIX_PUBLIC_HOST ""
set_var SOLVIX_AGENT_SERVER_CERT_SHA256 ""

generate_secrets
create_agent_pki

# The agent endpoint uses Caddy's certificate, so Caddy runs on its own until it has one.
echo "==> Requesting the HTTPS certificate for $domain"
compose=(docker compose -f docker-compose.prod.yml --env-file "$ENV_FILE")
"${compose[@]}" up -d --no-deps caddy
for attempt in $(seq 1 "${CERTIFICATE_ATTEMPTS:-36}"); do
  if output="$(./scripts/sync-agent-tls.sh 2>&1)"; then
    printf '%s\n' "$output" | tail -n1
    break
  fi
  if (( attempt == ${CERTIFICATE_ATTEMPTS:-36} )); then
    echo "No certificate for $domain after several minutes. Usual causes: the domain does not point at" >&2
    echo "this server yet, or ports 80 and 443 are closed in the provider's firewall. What Caddy says:" >&2
    "${compose[@]}" logs --no-log-prefix --tail=200 caddy 2>&1 | grep -E '"level":"(error|warn)"' | tail -n 5 | cut -c1-600 >&2 || true
    echo "Correct it, wait a few minutes, then run this again." >&2
    exit 1
  fi
  sleep 5
done
echo "Ready for $domain. Start (or update) everything with ./scripts/deploy.sh"
