#!/usr/bin/env bash
# Installs Solvix on an EMPTY Ubuntu or Debian server. Run as root:
#
#   curl -fsSLO https://raw.githubusercontent.com/Abdullah3san/Solvix-EndPoints/refs/heads/claude/festive-gates-8sxizd/scripts/install-server.sh
#   bash install-server.sh
#
# It asks for your domain, your e-mail address and your mail provider's SMTP details, then
# installs Docker, downloads Solvix to /opt/solvix, generates every password and key, gets the
# HTTPS certificate, starts everything and schedules nightly backups. Without a domain it
# installs a trial version on the server's IP address (no encryption, no e-mail: test data only).
#
# Safe to run again: an interrupted installation continues, and existing passwords, keys and
# data are never replaced. Later updates: cd /opt/solvix && ./scripts/deploy.sh
#
# Every question can be answered beforehand with the variable of the same name, for example
# SOLVIX_DOMAIN=... SOLVIX_OWNER_EMAIL=... (see scripts/setup-production.sh), or SOLVIX_TRIAL_IP=...
set -euo pipefail

REPOSITORY="${SOLVIX_REPOSITORY:-https://github.com/Abdullah3san/Solvix-EndPoints.git}"
BRANCH="${SOLVIX_BRANCH:-claude/festive-gates-8sxizd}"
TARGET="${SOLVIX_PATH:-/opt/solvix}"

say() { printf '\n==> %s\n' "$*"; }
die() { printf '\n%s\n' "$*" >&2; exit 1; }
interactive() { [[ -t 0 ]]; }
ask() { # <variable> <question> [default]
  local answer=""
  [[ -z ${!1:-} ]] || return 0
  if interactive; then read -r -p "$2${3:+ [$3]}: " answer; fi
  printf -v "$1" '%s' "${answer:-${3:-}}"
}
ask_secret() { # <variable> <question>
  local answer=""
  [[ -z ${!1:-} ]] || return 0
  if interactive; then read -r -s -p "$2 (not shown while typing): " answer; echo; fi
  printf -v "$1" '%s' "$answer"
}

ask_owner() {
  ask SOLVIX_OWNER_EMAIL "Your e-mail address (you sign in to the owner console with it)" "${saved_owner:-}"
  [[ $SOLVIX_OWNER_EMAIL == *@*.* ]] || die "Your e-mail address is required. Nothing was changed."
}

# --- is this a server it can work on? ----------------------------------------------
[[ $EUID -eq 0 ]] || die "Run this as root (sudo -i first)."
command -v apt-get >/dev/null || die "This installer needs Ubuntu or Debian."
if [[ ! -f $TARGET/.env.production ]] && command -v docker >/dev/null \
    && docker volume inspect solvix_postgres-data >/dev/null 2>&1; then
  die "This server already holds a Solvix database, but $TARGET/.env.production with its passwords is
missing. Nothing was changed. Put that file back first, or ask for help before removing any data."
fi
if [[ -d $TARGET && ! -d $TARGET/.git && -n "$(ls -A "$TARGET")" ]]; then
  die "$TARGET exists and holds something else. Nothing was changed."
fi
free_gb=$(df -Pk / | awk 'NR == 2 { print int($4 / 1048576) }')
(( free_gb >= 12 )) || die "Only $free_gb GB of disk space is free; building Solvix needs about 12 GB."

# --- questions ---------------------------------------------------------------------
if [[ -f $TARGET/.env.production ]]; then
  saved_domain="$(grep -E '^SOLVIX_DOMAIN=' "$TARGET/.env.production" | tail -n1 | cut -d= -f2- || true)"
  saved_owner="$(grep -E '^SOLVIX_OWNER_EMAIL=' "$TARGET/.env.production" | tail -n1 | cut -d= -f2- || true)"
  [[ $saved_owner != *@solvix.local ]] || saved_owner=""
  echo "Continuing the installation in $TARGET. Press Enter to keep what is already set."
fi
if [[ -z ${SOLVIX_TRIAL_IP:-} ]]; then
  echo
  echo "The domain customers will open, for example app.yourcompany.com. It must already point at"
  echo "this server. Leave it empty for a trial installation on the IP address."
  [[ ${saved_domain:-} =~ ^[0-9.]*$ || ${saved_domain:-} == *example.com ]] && saved_domain=""
  ask SOLVIX_DOMAIN "Domain" "${saved_domain:-}"
fi
SOLVIX_DOMAIN="$(printf '%s' "${SOLVIX_DOMAIN:-}" | tr 'A-Z' 'a-z' | sed -e 's#^https\?://##' -e 's#/.*$##' -e 's/ //g')"

if [[ -n $SOLVIX_DOMAIN ]]; then
  resolved="$(getent ahosts "$SOLVIX_DOMAIN" | awk '{ print $1 }' | sort -u | xargs || true)"
  [[ -n $resolved ]] || die "$SOLVIX_DOMAIN does not point anywhere yet. Add an A record with this server's IP
address at your domain provider, wait a few minutes, then run this again. Nothing was changed."
  mine=" $(hostname -I) 127.0.0.1 ::1 "
  match=0; for address in $resolved; do [[ $mine != *" $address "* ]] || match=1; done
  if (( ! match )); then
    echo "Note: $SOLVIX_DOMAIN points at $resolved, and this server's own addresses are $(hostname -I)."
    echo "That is normal with some cloud providers. If it is a different server, stop with Ctrl+C."
  fi
  if ! grep -qE '^SOLVIX_SMTP_HOST=.+' "$TARGET/.env.production" 2>/dev/null \
      || grep -qE '^SOLVIX_SMTP_HOST=.*example\.com' "$TARGET/.env.production"; then
    ask_owner
    echo "Mail provider (SMTP), used for password resets and invitations:"
    ask SOLVIX_SMTP_HOST "  Server, for example smtp.postmarkapp.com"
    ask SOLVIX_SMTP_PORT "  Port" 587
    ask SOLVIX_SMTP_USERNAME "  User name"
    ask_secret SOLVIX_SMTP_PASSWORD "  Password"
    ask SOLVIX_EMAIL_FROM "  Sender address" "no-reply@$SOLVIX_DOMAIN"
    [[ -n $SOLVIX_SMTP_HOST ]] || die "The SMTP server is required. Nothing was changed."
  fi
else
  ask SOLVIX_TRIAL_IP "Public IP address of this server" "$(hostname -I | tr ' ' '\n' | awk '/^[0-9.]+$/ && !n++')"
  [[ $SOLVIX_TRIAL_IP =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || die "'$SOLVIX_TRIAL_IP' is not an IPv4 address. Nothing was changed."
  ask_owner
fi

# --- software ----------------------------------------------------------------------
missing=(); for tool in git curl openssl cron; do command -v $tool >/dev/null || missing+=("$tool"); done
if (( ${#missing[@]} )); then
  say "Installing ${missing[*]}"
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq ca-certificates "${missing[@]}"
fi
if ! docker compose version >/dev/null 2>&1; then
  say "Installing Docker"
  curl -fsSL https://get.docker.com -o /tmp/get-docker.sh
  sh /tmp/get-docker.sh
  rm -f /tmp/get-docker.sh
fi
# The images are built here and need about 3 GB of memory for a few minutes.
if (( $(awk '/^(MemTotal|SwapTotal)/ { kb += $2 } END { print int(kb / 1024) }' /proc/meminfo) < 3800 )) && [[ ! -e /swapfile ]]; then
  say "Adding 2 GB of swap space, because this server has little memory"
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile
  echo "/swapfile none swap sw 0 0" >> /etc/fstab
fi

# --- Solvix ------------------------------------------------------------------------
if [[ ! -d $TARGET/.git ]]; then
  say "Downloading Solvix to $TARGET"
  git clone --quiet --branch "$BRANCH" "$REPOSITORY" "$TARGET"
  cd "$TARGET"
else
  cd "$TARGET"
  git pull --quiet --ff-only || die "Could not update $TARGET. Check the message above, then run this again."
fi
if [[ -n $SOLVIX_DOMAIN ]]; then
  export SOLVIX_DOMAIN SOLVIX_OWNER_EMAIL SOLVIX_SMTP_HOST SOLVIX_SMTP_PORT SOLVIX_SMTP_USERNAME SOLVIX_SMTP_PASSWORD SOLVIX_EMAIL_FROM
  say "Preparing passwords, keys and the certificate"
  ./scripts/setup-production.sh
  address="https://$SOLVIX_DOMAIN"
else
  say "Preparing passwords and keys (trial version)"
  SOLVIX_OWNER_EMAIL="$SOLVIX_OWNER_EMAIL" ./scripts/setup-test-ip.sh "$SOLVIX_TRIAL_IP"
  address="http://$SOLVIX_TRIAL_IP:${SOLVIX_HTTP_PORT:-8080}"
fi
unset SOLVIX_SMTP_PASSWORD

say "Building and starting Solvix (10 to 20 minutes the first time)"
./scripts/deploy.sh

{
  echo "# Solvix: nightly database backup (kept 14 days in $TARGET/backups) and certificate renewal."
  echo "PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
  echo "15 3 * * * root cd $TARGET && ./scripts/backup-db.sh >> /var/log/solvix-backup.log 2>&1"
  [[ -z $SOLVIX_DOMAIN ]] || echo "20 4 * * * root cd $TARGET && ./scripts/sync-agent-tls.sh >> /var/log/solvix-agent-tls.log 2>&1"
} > /etc/cron.d/solvix
chmod 644 /etc/cron.d/solvix

owner="$(grep -E '^SOLVIX_OWNER_EMAIL=' .env.production | tail -n1 | cut -d= -f2-)"
cat <<DONE

Solvix is running.

  Owner console   $address/platform    (you: create companies here)
  Sign in as      $owner
  First password  show it with:  grep ^SOLVIX_OWNER_PASSWORD $TARGET/.env.production
                  Change it right after signing in, with "Password" at the top right.
  Customers       $address/login

Do this today:
  1. Copy (do not move) these to a safe place off the server (without them a backup cannot be used and every
     device must be enrolled again):
       $TARGET/.env.production
       $TARGET/secrets/device-ca.pfx
       $TARGET/secrets/command-signing.pem
  2. Move $TARGET/secrets/command-signing-standby.pem off the server: it must not stay here.
  3. Copy $TARGET/backups to another place regularly.
DONE
