#!/usr/bin/env bash
# Installs everything needed to build, run and test this project on macOS and Linux.
#
#   0. Linux only: curl, git, ICU and tzdata (the domain needs the Europe/Kyiv time zone)
#   1. .NET SDK 10 or newer   (Microsoft's dotnet-install.sh into ~/.dotnet, no root needed)
#   2. Node.js 24 or newer    (nvm into ~/.nvm, no root needed)
#   3. Docker                 (macOS: Docker Desktop with Homebrew; Linux: get.docker.com, needs sudo)
#   4. dotnet-ef global tool  (to add migrations / produce migration scripts)
#   5. Builds the .NET solution and runs `npm ci` in web/
#   6. Pulls the postgres:17 image used by docker compose and Testcontainers
#
# Anything already installed is detected and skipped, so it is safe to run again.
#
# Usage: scripts/setup.sh [--run-tests] [--skip-docker]
#   --run-tests    run `dotnet test` and the web tests at the end
#   --skip-docker  do not install or check Docker; the API tests then need RESERVATIONS_TEST_DB
#                  or PostgreSQL on localhost:5432

set -euo pipefail

RUN_TESTS=false
SKIP_DOCKER=false
for arg in "$@"; do
  case "$arg" in
    --run-tests) RUN_TESTS=true ;;
    --skip-docker) SKIP_DOCKER=true ;;
    -h|--help) sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown option: $arg (see --help)" >&2; exit 2 ;;
  esac
done

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OS="$(uname -s)"
WARNINGS=()

if [ -t 1 ]; then CYAN=$'\e[36m'; GREEN=$'\e[32m'; YELLOW=$'\e[33m'; RESET=$'\e[0m'; else CYAN=; GREEN=; YELLOW=; RESET=; fi
step() { printf '\n%s==> %s%s\n' "$CYAN" "$1" "$RESET"; }
ok()   { printf '    %s%s%s\n' "$GREEN" "$1" "$RESET"; }
warn() { printf '    %s%s%s\n' "$YELLOW" "$1" "$RESET"; WARNINGS+=("$1"); }
die()  { printf 'ERROR: %s\n' "$1" >&2; exit 1; }
has()  { command -v "$1" >/dev/null 2>&1; }

SUDO=""
if [ "$(id -u)" -ne 0 ]; then SUDO="sudo"; fi

# Adds a line to the user's shell profiles once, so new terminals get the same PATH.
persist() {
  local line="$1" profile
  for profile in "$HOME/.bashrc" "$HOME/.zshrc" "$HOME/.profile"; do
    if [ -f "$profile" ] || [ "$profile" = "$HOME/.profile" ]; then
      grep -qxF "$line" "$profile" 2>/dev/null || printf '\n%s\n' "$line" >>"$profile"
    fi
  done
}

case "$OS" in
  Darwin) has brew || die "Homebrew is required on macOS. Install it from https://brew.sh and run this script again." ;;
  Linux) ;;
  *) die "Unsupported OS '$OS'. On Windows use scripts/setup.ps1." ;;
esac

# --- 0. Base packages (Linux) -------------------------------------------------
if [ "$OS" = Linux ]; then
  step 'Base packages (curl, git, ICU, time zone data)'
  if has apt-get; then
    $SUDO apt-get update -qq
    $SUDO env DEBIAN_FRONTEND=noninteractive apt-get install -y -qq curl ca-certificates git libicu-dev tzdata >/dev/null
  elif has dnf; then
    $SUDO dnf install -y -q curl ca-certificates git libicu tzdata
  elif has pacman; then
    $SUDO pacman -S --needed --noconfirm curl ca-certificates git icu tzdata
  elif has zypper; then
    $SUDO zypper --non-interactive install curl ca-certificates git libicu timezone
  else
    warn 'Unknown package manager: make sure curl, git, ICU (libicu) and time zone data (tzdata) are installed.'
  fi
  ok 'done'
fi
has curl || die "curl is required."

# --- 1. .NET SDK 10+ ----------------------------------------------------------
step '.NET SDK 10+ (the projects target net10.0)'
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$PATH:$DOTNET_ROOT:$HOME/.dotnet/tools"
export DOTNET_CLI_TELEMETRY_OPTOUT="${DOTNET_CLI_TELEMETRY_OPTOUT:-1}"

has_dotnet_sdk() {
  has dotnet || return 1
  dotnet --list-sdks 2>/dev/null | awk -F. '$1 >= 10 { found = 1 } END { exit !found }'
}
if ! has_dotnet_sdk; then
  echo "    Installing .NET SDK 10 into $DOTNET_ROOT..."
  installer="$(mktemp)"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$installer"
  bash "$installer" --channel 10.0 --install-dir "$DOTNET_ROOT"
  rm -f "$installer"
  persist "export DOTNET_ROOT=\"\$HOME/.dotnet\""
  persist "export PATH=\"\$PATH:\$HOME/.dotnet:\$HOME/.dotnet/tools\""
  has_dotnet_sdk || die ".NET SDK 10 is still not found after install."
fi
ok "dotnet $(dotnet --version)"

# --- 2. Node.js 24+ -----------------------------------------------------------
step 'Node.js 24+'
node_major() { has node && node --version | sed 's/^v//; s/\..*//' || echo 0; }
export NVM_DIR="${NVM_DIR:-$HOME/.nvm}"
if [ "$(node_major)" -lt 24 ]; then
  if [ ! -s "$NVM_DIR/nvm.sh" ]; then
    echo "    Installing nvm into $NVM_DIR..."
    curl -fsSL https://raw.githubusercontent.com/nvm-sh/nvm/v0.40.3/install.sh | bash >/dev/null
  fi
  set +u  # nvm.sh reads unset variables
  # shellcheck source=/dev/null
  . "$NVM_DIR/nvm.sh"
  nvm install 24 >/dev/null
  nvm alias default 24 >/dev/null
  set -u
  [ "$(node_major)" -ge 24 ] || die "Node.js 24 or newer is still not found after install."
fi
ok "node $(node --version), npm $(npm --version)"

# --- 3. Docker ----------------------------------------------------------------
DOCKER_RUNNING=false
DOCKER="docker"
if [ "$SKIP_DOCKER" = false ]; then
  step 'Docker'
  if ! has docker; then
    if [ "$OS" = Darwin ]; then
      echo "    Installing Docker Desktop with Homebrew..."
      brew install --cask docker-desktop || brew install --cask docker
    else
      echo "    Installing Docker Engine with get.docker.com (needs sudo)..."
      installer="$(mktemp)"
      curl -fsSL https://get.docker.com -o "$installer"
      $SUDO sh "$installer"
      rm -f "$installer"
      if has systemctl && [ -d /run/systemd/system ]; then $SUDO systemctl enable --now docker; fi
      if [ -n "$SUDO" ]; then
        $SUDO usermod -aG docker "$USER"
        warn "Added $USER to the 'docker' group. Log out and back in so Docker (and the Testcontainers API tests) work without sudo."
      fi
    fi
  fi

  if [ "$OS" = Darwin ] && ! docker info >/dev/null 2>&1; then
    echo "    Starting Docker Desktop (waiting up to 2 minutes)..."
    open -a Docker || true
    for _ in $(seq 1 60); do docker info >/dev/null 2>&1 && break; sleep 2; done
  fi

  if docker info >/dev/null 2>&1; then
    DOCKER_RUNNING=true
  elif [ -n "$SUDO" ] && $SUDO -n docker info >/dev/null 2>&1; then
    DOCKER_RUNNING=true
    DOCKER="$SUDO docker"
  fi

  if [ "$DOCKER_RUNNING" = true ]; then
    ok "$(docker --version)"
  else
    warn 'Docker is installed but not running or not reachable. Start it (macOS: open Docker Desktop; Linux: sudo systemctl start docker) and run this script again.'
  fi
fi

# --- 4. dotnet-ef -------------------------------------------------------------
step 'dotnet-ef tool'
if dotnet tool list --global | grep -q '^dotnet-ef '; then
  dotnet tool update --global dotnet-ef --version '10.*'
else
  dotnet tool install --global dotnet-ef --version '10.*'
fi
ok 'dotnet-ef installed'

# --- 5. Project dependencies --------------------------------------------------
step 'Restoring and building the .NET solution'
(cd "$ROOT" && dotnet build RestaurantReservations.sln)
ok 'Solution built'

step 'Installing web UI packages (npm ci)'
(cd "$ROOT/web" && npm ci)
ok 'web/node_modules ready'

# --- 6. PostgreSQL image ------------------------------------------------------
if [ "$DOCKER_RUNNING" = true ]; then
  step 'Pulling postgres:17'
  $DOCKER pull postgres:17
  ok 'postgres:17 ready'
fi

# --- Optional: tests ----------------------------------------------------------
if [ "$RUN_TESTS" = true ]; then
  step 'Running .NET tests'
  # Fail rather than skip the API tests when no database is reachable, so a pass means they ran.
  (cd "$ROOT" && RESERVATIONS_TEST_REQUIRE_DB=true dotnet test RestaurantReservations.sln --no-build)

  step 'Running web tests'
  (cd "$ROOT/web" && npm test)
fi

# --- Summary ------------------------------------------------------------------
echo
if [ "${#WARNINGS[@]}" -gt 0 ]; then
  printf '%sSetup finished with warnings:%s\n' "$YELLOW" "$RESET"
  for w in "${WARNINGS[@]}"; do printf '%s  - %s%s\n' "$YELLOW" "$w" "$RESET"; done
else
  printf '%sSetup complete.%s\n' "$GREEN" "$RESET"
fi
cat <<'EOF'

Open a new terminal (or `source ~/.bashrc` / `~/.zshrc`) so dotnet and node are on your PATH, then:
  docker compose up --build    # whole stack: http://localhost:3000, API http://localhost:8080/swagger
  dotnet test                  # all .NET tests
  (cd web && npm test)         # web UI tests
EOF
