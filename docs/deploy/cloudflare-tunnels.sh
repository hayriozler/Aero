#!/bin/sh
# Quick Cloudflare tunnels for the three Aero ports on the server. No account, no login, no service: every tunnel gets a
# random https://....trycloudflare.com address that changes at each start. For testing, not for production.
#
#   cloudflare-tunnels.sh install   download the cloudflared binary into the work folder (once)
#   cloudflare-tunnels.sh start     start a tunnel per app in the background and print the addresses
#   cloudflare-tunnels.sh urls      print the addresses of the running tunnels
#   cloudflare-tunnels.sh status    show which tunnels are running
#   cloudflare-tunnels.sh stop      stop the tunnels started by this script (nothing else)
#
# Ports (the apps compose file publishes them on 127.0.0.1): override with GATEWAY_PORT, FLIGHTWEB_PORT, FIDSWEB_PORT.
# Work folder (binary, logs, pid files): TUNNEL_DIR, default $HOME/aero-tunnels.
set -eu

dir=${TUNNEL_DIR:-$HOME/aero-tunnels}
bin=$dir/cloudflared
gateway_port=${GATEWAY_PORT:-18080}
flightweb_port=${FLIGHTWEB_PORT:-18081}
fidsweb_port=${FIDSWEB_PORT:-18082}

# name:port
apps="flight-web:$flightweb_port fids-web:$fidsweb_port gateway:$gateway_port"

install_binary() {
  if [ -x "$bin" ]; then
    echo "cloudflared is already in $dir"
    return
  fi
  case $(uname -m) in
    x86_64) arch=amd64 ;;
    aarch64 | arm64) arch=arm64 ;;
    *) echo "Unsupported CPU: $(uname -m)" >&2; exit 1 ;;
  esac
  mkdir -p "$dir"
  curl -fsSL -o "$bin" "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-$arch"
  chmod +x "$bin"
  "$bin" --version
}

running() { [ -f "$dir/$1.pid" ] && kill -0 "$(cat "$dir/$1.pid")" 2>/dev/null; }

start_all() {
  [ -x "$bin" ] || install_binary
  for app in $apps; do
    name=${app%%:*}
    port=${app##*:}
    if running "$name"; then
      echo "$name is already running"
      continue
    fi
    : > "$dir/$name.log"
    nohup "$bin" tunnel --no-autoupdate --url "http://127.0.0.1:$port" > "$dir/$name.log" 2>&1 &
    echo $! > "$dir/$name.pid"
  done
  # the address appears in the log a few seconds after the start
  sleep 8
  show_urls
}

show_urls() {
  for app in $apps; do
    name=${app%%:*}
    port=${app##*:}
    url=$(grep -o 'https://[a-z0-9-]*\.trycloudflare\.com' "$dir/$name.log" 2>/dev/null | head -n 1 || true)
    echo "$name (127.0.0.1:$port): ${url:-no address yet, check $dir/$name.log}"
  done
}

show_status() {
  for app in $apps; do
    name=${app%%:*}
    if running "$name"; then echo "$name: running (pid $(cat "$dir/$name.pid"))"; else echo "$name: stopped"; fi
  done
}

stop_all() {
  for app in $apps; do
    name=${app%%:*}
    if running "$name"; then
      kill "$(cat "$dir/$name.pid")"
      echo "$name stopped"
    fi
    rm -f "$dir/$name.pid"
  done
}

case ${1:-} in
  install) install_binary ;;
  start) start_all ;;
  urls) show_urls ;;
  status) show_status ;;
  stop) stop_all ;;
  *) echo "usage: $0 install|start|urls|status|stop" >&2; exit 2 ;;
esac
