#!/usr/bin/env bash
# Play random runs and check the money, cargo, garages and saves after every action. See Tools/tests/SeasonSimTests.cs.
#
#   Tools/run-simulation.sh             # ten minutes, from a seed picked by the clock
#   Tools/run-simulation.sh 1 100000    # this many runs, from seed 1
#   Tools/run-simulation.sh 1 600s      # for this long, from seed 1
#   Tools/run-simulation.sh 1234 1      # one run again, such as one that failed
#   Tools/run-simulation.sh balance     # how a made-up crew does against the quotas. See BalanceSim.cs for what it assumes
set -euo pipefail
export DOWNHILL_TESTS=SeasonSimTests
export DOWNHILL_SIM="${1:-$(($(date +%s) % 1000000 * 1000))}:${2:-600s}"
exec "$(dirname "${BASH_SOURCE[0]}")/run-tests.sh"
