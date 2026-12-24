#!/usr/bin/env bash
# Add real network lag between game instances on this machine, using the Linux kernel's
# netem. It only touches UDP traffic to or from the game port on loopback, so the rest of
# the machine is unaffected. Needs sudo (tc changes kernel queueing).
#
#   Tools/lag.sh on [delay_ms] [jitter_ms] [loss_%] [port]   # default 60 10 1 7777
#   Tools/lag.sh off
#   Tools/lag.sh status
#
# Delay applies in each direction, so ping (RTT) is about twice the delay: "on 60" gives
# about 120 ms, a typical cross-country game. Try "on 100 20 3" for a bad connection.
set -euo pipefail

cmd="${1:-status}"
DELAY="${2:-60}"; JITTER="${3:-10}"; LOSS="${4:-1}"; PORT="${5:-7777}"
DEV=lo

PATH="$PATH:/usr/sbin:/sbin" # where Debian keeps tc, and not on a normal user's PATH
command -v tc >/dev/null || { echo "tc not found. Install iproute2 (e.g. sudo apt install iproute2)."; exit 2; }

off() { sudo tc qdisc del dev "$DEV" root 2>/dev/null || true; }

case "$cmd" in
  on)
    off
    # 4-band prio: the default priomap only uses bands 1-3, so band 4 gets only what we filter in.
    sudo tc qdisc add dev "$DEV" root handle 1: prio bands 4
    sudo tc qdisc add dev "$DEV" parent 1:4 handle 40: netem delay "${DELAY}ms" "${JITTER}ms" distribution normal loss "${LOSS}%"
    sudo tc filter add dev "$DEV" parent 1: protocol ip prio 1 u32 match ip protocol 17 0xff match ip dport "$PORT" 0xffff flowid 1:4
    sudo tc filter add dev "$DEV" parent 1: protocol ip prio 1 u32 match ip protocol 17 0xff match ip sport "$PORT" 0xffff flowid 1:4
    echo "Lag on: ${DELAY}±${JITTER} ms each way, ${LOSS}% loss, UDP port $PORT on $DEV (ping about $((DELAY * 2)) ms)."
    ;;
  off)
    off
    echo "Lag off."
    ;;
  status)
    tc qdisc show dev "$DEV"
    ;;
  *)
    echo "usage: $0 on [delay_ms] [jitter_ms] [loss_%] [port] | off | status"; exit 2 ;;
esac
