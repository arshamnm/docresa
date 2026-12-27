#!/usr/bin/env bash
set -euo pipefail
source_root=${1:?Windows workspace mount path required}
base="$HOME/.local/share/docresa"
tools="$base/tools"
workspace="$base/importer"
sync_only=${2:-}
mkdir -p "$tools" "$workspace"

if [[ ! -x "$tools/node/bin/node" ]]; then
  archive="node-v24.24.0-linux-x64.tar.xz"
  temp=$(mktemp -d)
  trap 'rm -rf "$temp"' EXIT
  curl -fsSL "https://nodejs.org/dist/v24.24.0/$archive" -o "$temp/$archive"
  curl -fsSL "https://nodejs.org/dist/v24.24.0/SHASUMS256.txt" -o "$temp/SHASUMS256.txt"
  (cd "$temp"; grep "  $archive\$" SHASUMS256.txt | sha256sum -c -)
  mkdir -p "$tools/node"
  tar -xJf "$temp/$archive" -C "$tools/node" --strip-components=1
fi
export PATH="$tools/node/bin:$tools/pnpm/node_modules/.bin:$PATH"
if [[ ! -x "$tools/pnpm/node_modules/.bin/pnpm" ]]; then
  npm install --prefix "$tools/pnpm" --no-audit --no-fund pnpm@10.34.10
fi
lock_changed=0
if ! cmp -s "$source_root/pnpm-lock.yaml" "$workspace/.installed-lock.yaml"; then lock_changed=1; fi
cp "$source_root/package.json" "$source_root/pnpm-workspace.yaml" "$source_root/pnpm-lock.yaml" "$source_root/.npmrc" "$workspace/"
for manifest in "$source_root"/apps/*/package.json "$source_root"/packages/*/package.json; do
  relative=${manifest#"$source_root/"}
  mkdir -p "$workspace/$(dirname "$relative")"
  cp "$manifest" "$workspace/$relative"
done
mkdir -p "$workspace/packages/design-importer"
cp -R "$source_root/packages/design-importer/src" "$source_root/packages/design-importer/test" "$workspace/packages/design-importer/"
cd "$workspace"
if [[ "$sync_only" != "--sync-only" || "$lock_changed" == 1 ]]; then
  pnpm install --filter @docresa/design-importer --frozen-lockfile
  cp "$source_root/pnpm-lock.yaml" "$workspace/.installed-lock.yaml"
fi
if [[ "$sync_only" == "--sync-only" ]]; then exit 0; fi
node --test packages/design-importer/test/*.test.mjs
printf '\nDOCRESA_WSL_HOME=%s\n' "$base"
