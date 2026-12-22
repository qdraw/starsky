#!/usr/bin/env bash
# One-time dev setup for building the Linux shell inside WSL (Ubuntu 24.04+ / Debian-like).
# Needs sudo for the apt packages; rustup installs into ~/.cargo without root.
set -euo pipefail

sudo apt-get update
sudo apt-get install -y build-essential pkg-config curl \
  libgtk-4-dev libadwaita-1-dev libwebkitgtk-6.0-dev

if ! command -v cargo >/dev/null 2>&1; then
  curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh -s -- -y --profile minimal
fi

echo "Done. Open a new shell (or: source ~/.cargo/env) and run: cargo test -p starsky-core"
