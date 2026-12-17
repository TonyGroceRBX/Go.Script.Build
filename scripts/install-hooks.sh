#!/usr/bin/env bash
# Point this clone's git hooks at scripts/hooks/ (pre-commit secret and log check).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
chmod +x scripts/hooks/* 2>/dev/null || true
git config core.hooksPath scripts/hooks
echo "Git hooks now run from scripts/hooks/."
command -v gitleaks >/dev/null || echo "Install gitleaks so the pre-commit hook can scan for secrets: https://github.com/gitleaks/gitleaks/releases"
