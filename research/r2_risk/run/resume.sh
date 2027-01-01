#!/bin/bash
# Reluare idempotentă a ablației R2 (A2). Verifică sha-urile și sare peste unitățile terminate.
set -u
ROOT=/workspace/mxm-work/r2-risk
RUN=$ROOT/run
cd "$RUN" || exit 1
exec 9>"$RUN/ablate.lock"
flock -n 9 || { echo "ALREADY_RUNNING"; exit 1; }
log(){ echo "[$(TZ=Europe/Bucharest date '+%F %T %Z')] $*"; }
echo $$ > "$RUN/ablate.supervisor.pid"
child=""
paused=0

cleanup(){
  if [ -n "$child" ] && kill -0 "$child" 2>/dev/null; then
    kill -TERM "$child" 2>/dev/null || true
    kill -CONT "$child" 2>/dev/null || true
    wait "$child" 2>/dev/null || true
  fi
}
trap 'log "SUPERVISOR_STOP"; cleanup; exit 143' TERM INT HUP

reason(){
  local pat='r1-signal' p d cmd comm others=0 arg
  if [ -s "$ROOT/R1_JOB_PATTERN" ]; then pat=$(head -n1 "$ROOT/R1_JOB_PATTERN"); fi
  while read -r p comm; do
    [ "$p" = "$$" ] && continue
    [ -n "$child" ] && [ "$p" = "$child" ] && continue
    d=/proc/$p
    cmd=""
    while IFS= read -r -d '' arg; do cmd+="$arg "; done 2>/dev/null < "$d/cmdline"
    [ -z "$cmd" ] && continue
    case "$comm" in
      dotnet*|MSBuild*|csc*) 
        case "$cmd" in
          *"dotnet build"*|*"dotnet test "*|*"dotnet test"|"dotnet restore"*|*"dotnet publish"*|*"dotnet pack"*) printf 'dotnet pid=%s' "$p"; return;;
        esac;;
    esac
    case "$cmd" in
      *"python3 -m unittest research.test_r1"*|*"python3 research/r1"*|*"r1-signal"*) printf 'R1 pid=%s' "$p"; return;;
    esac
    if [[ "$cmd" =~ $pat ]] && [[ "$comm" == python* || "$comm" == bash || "$comm" == sh ]]; then printf 'R1 pid=%s' "$p"; return; fi
    case "$comm" in
      python*)
        case "$cmd" in
          *sand-exit-watch*|*"sync-chrome-trust-anchors"*|*websockify*|*sand-memory-watch*|*"sysfs_root"*) ;;
          *) others=$((others+1));;
        esac;;
    esac
  done < <(ps -eo pid=,comm=)
  if [ "$others" -ge 3 ]; then printf 'python_limit others=%s' "$others"; fi
}

cd /workspace/mxm-work || exit 1
[ -s "$RUN/ci-approved.json" ] || { log "CI_NOT_APPROVED"; exit 6; }
sha256sum -c "$RUN/ablate.expected.sha256" || { log "HASH_FAIL"; exit 4; }

last=""
while :; do
  if [ -e /workspace/mxm-work/OWNER_SUSPEND.lock ] || [ -e "$ROOT/PAUSE" ]; then
    log "STOP_CLEAN lock or PAUSE"; exit 3
  fi
  r=$(reason)
  [ -z "$r" ] && break
  kind=$(echo "$r" | cut -d' ' -f1)
  if [ "$kind" != "$last" ]; then log "WAIT $r"; last="$kind"; fi
  sleep 5
done

export OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MKL_NUM_THREADS=1 NUMEXPR_NUM_THREADS=1 PYTHONDONTWRITEBYTECODE=1
unset TAU_WEEKS TAU_GAPCORR MQR80_SLIPF R2_RUN_DIR
nice -n 19 python3 -B -u "$RUN/ablate.py" PL0 P1 P2 P3 P4 P5 P6 9>&- &
child=$!
echo "$child" > "$RUN/ablate.pid"
log "START ablate pid=$child nice=19 phases=P1..P6"

while kill -0 "$child" 2>/dev/null; do
  state=""
  read -r _ _ state _ < /proc/$child/stat 2>/dev/null || true
  [ "$state" = "Z" ] && break
  why=$(reason)
  if [ -n "$why" ] && [ "$paused" -eq 0 ]; then
    kill -STOP "$child" 2>/dev/null && paused=1 && log "PAUSE $why"
  elif [ -z "$why" ] && [ "$paused" -eq 1 ]; then
    kill -CONT "$child" 2>/dev/null && paused=0 && log "RESUME"
  fi
  sleep 5
done
wait "$child"
rc=$?
child=""
log "EXIT rc=$rc"
exit "$rc"
