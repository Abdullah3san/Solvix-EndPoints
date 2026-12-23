#!/usr/bin/env bash
# Asks for the company and bank details printed on invoices, saves them in .env.production and
# applies them. Run on the server, as often as you like (Enter keeps what is already set):
#
#   cd /opt/solvix && ./scripts/set-invoice-details.sh
set -euo pipefail
cd "$(dirname "$0")/.."
ENV_FILE="${ENV_FILE:-.env.production}"
# shellcheck source=scripts/lib/production-env.sh
. ./scripts/lib/production-env.sh
[[ -f $ENV_FILE ]] || { echo "Missing $ENV_FILE (on a new server run scripts/install-server.sh first)." >&2; exit 1; }

ask() { # <setting> <question>
  local current answer
  current="$(get_var "$1")"
  while :; do
    read -r -p "$2${current:+ [$current]}: " answer || { echo; exit 1; }
    answer="${answer//\'/’}" # the settings file cannot hold a straight single quote
    if set_var "$1" "${answer:-$current}"; then return; fi
  done
}

echo "Use | to start a new line on the invoice. Press Enter to keep the value in brackets."
ask SOLVIX_SELLER_NAME "Company name"
ask SOLVIX_SELLER_ADDRESS "Address, for example: 1 Example Street | 12345 Example City"
ask SOLVIX_SELLER_TAX_ID "Tax number (empty if you have none)"
ask SOLVIX_SELLER_SUPPORT_EMAIL "E-mail address for questions about invoices"
ask SOLVIX_SELLER_PAYMENT_DETAILS "Bank details, for example: Bank: Example Bank | Account holder: Example Ltd | IBAN: ... | BIC: ..."

echo
echo "Saved. Applying it now; Solvix is unavailable for a few seconds."
exec ./scripts/deploy.sh
