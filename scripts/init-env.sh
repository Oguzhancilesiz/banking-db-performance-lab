#!/usr/bin/env bash
# Writes .env with random passwords. Nothing secret is ever committed: .env is in .gitignore.
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ -e .env ]]; then
  echo ".env already exists; leaving it unchanged."
  exit 0
fi

# "Aa1_" satisfies the complexity rules of both engines; the 40 hex characters carry the entropy (160 bits).
# Oracle allows at most 30 bytes, so its passwords use 24 hex characters (96 bits).
random() { openssl rand -hex "$1"; }

umask 077
cat > .env <<EOF
MSSQL_SA_PASSWORD=Aa1_$(random 20)
ORACLE_PASSWORD=Aa1_$(random 12)
LAB_DB_PASSWORD=Aa1_$(random 12)
EOF
echo "Created .env"
