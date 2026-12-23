# shellcheck shell=bash
# Shared by setup-production.sh and setup-test-ip.sh (sourced, from the repository root).
# Reads and writes $ENV_FILE and creates everything both modes need. Existing values,
# keys and certificates are never replaced, so every function is safe to run again.

# Raw value of a setting, without the quotes set_var may have added.
get_var() { grep -E "^$1=" "$ENV_FILE" | tail -n1 | cut -d= -f2- | sed -e "s/^'\(.*\)'\$/\1/" || true; }

# Writes a setting. Docker Compose interprets $, # and quotes in plain values, so anything
# unusual (an SMTP password, say) is written in single quotes, which it takes literally.
set_var() {
  local value="$2"
  if [[ $value == *"'"* || $value == *$'\n'* || $value == *\\* ]]; then
    echo "$1 must not contain a single quote, a backslash or a line break." >&2
    return 1
  fi
  [[ $value =~ ^[A-Za-z0-9_@%+=:,./-]*$ ]] || value="'$value'"
  if grep -qE "^$1=" "$ENV_FILE"; then
    ( umask 077; LINE="$1=$value" KEY="$1=" awk 'index($0, ENVIRON["KEY"]) == 1 { print ENVIRON["LINE"]; next } { print }' "$ENV_FILE" > "$ENV_FILE.new" )
    mv "$ENV_FILE.new" "$ENV_FILE"
  else
    printf '%s=%s\n' "$1" "$value" >> "$ENV_FILE"
  fi
}

create_env_file() {
  [[ -f $ENV_FILE ]] || ( umask 077; cp .env.production.example "$ENV_FILE" )
  chmod 600 "$ENV_FILE"
}

# Generated once and never replaced: database passwords only apply when the data volume
# is created, and the MFA, device CA and MDM keys must never change.
generate_secrets() {
  local key
  for key in POSTGRES_PASSWORD SOLVIX_DB_MIGRATOR_PASSWORD SOLVIX_DB_APP_PASSWORD REDIS_PASSWORD \
             SOLVIX_JWT_SIGNING_KEY SOLVIX_IDENTITY_DATA_PROTECTION_KEY SOLVIX_DEVICE_CA_PASSWORD; do
    [[ -n "$(get_var "$key")" ]] || set_var "$key" "$(openssl rand -hex 32)"
  done
  [[ -n "$(get_var SOLVIX_MDM_SECRET_KEY)" ]] || set_var SOLVIX_MDM_SECRET_KEY "$(openssl rand -base64 32)"
  # The platform owner is the only account that can create companies. This password is only
  # used on the first start; afterwards it is changed in the console itself.
  [[ -n "$(get_var SOLVIX_OWNER_PASSWORD)" ]] || set_var SOLVIX_OWNER_PASSWORD "$(openssl rand -hex 12)a1"
}

# Device CA and command signing keys (once), and the public half of the standby key.
create_agent_pki() {
  local standby="$SECRETS_DIR/command-signing-standby.pem"
  ENV_FILE="$ENV_FILE" SOLVIX_SECRETS_DIR="$SECRETS_DIR" ./scripts/init-agent-pki.sh
  if [[ -f $standby && -z "$(get_var SOLVIX_COMMAND_STANDBY_PUBLIC_KEY)" ]]; then
    set_var SOLVIX_COMMAND_STANDBY_PUBLIC_KEY "$(openssl pkey -in "$standby" -pubout -outform DER | base64 | tr -d '\n')"
  fi
}
