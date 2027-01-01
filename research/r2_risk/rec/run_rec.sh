#!/bin/sh
# R2 reconciliation REC-1 -> REC-3 -> REC-2; one python process at a time; stop at first FAIL. No .NET build.
cd /workspace/mxm-work/r2-risk/rec
L=/workspace/mxm-work/r2-risk/rec/logs; mkdir -p $L runs
[ -e /workspace/mxm-work/OWNER_SUSPEND.lock ] && { echo LOCK_PRESENT_STOP > $L/STATUS; exit 3; }
[ -e $L/STATUS ] || echo "START $(date '+%F %T %Z')" > $L/STATUS
if grep -q REC1_PASS $L/STATUS; then echo "REC1 already PASS (resume)" >> $L/STATUS; else s=$(date +%s); python3 rec1.py > $L/rec1.log 2>&1 || { echo "REC1_FAIL $(date '+%T')" >> $L/STATUS; exit 1; }; echo "REC1_PASS $(( $(date +%s)-s ))s $(date '+%T')" >> $L/STATUS; fi
s=$(date +%s)
for cfg in "r1_base_d1_l1 D1 1 0.10 BASE" "r2_base_d1_l01 D1 0.1 0.08 BASE" "r3_base_d1_l001 D1 0.01 0.04 BASE" "r4_base_mix_l1 MIX 1 0.15 BASE" "r5_base_mix_l01 MIX 0.1 0.08 BASE" "r6_base_mix_l001 MIX 0.01 0.04 BASE" "r7_b1_mix_l1 MIX 1 0.20 B1%" "r8_base_h4_l01_ic30 H4 0.1 0.30 BASE" "r9_base_mix_l1_ic04 MIX 1 0.04 BASE"; do
  [ -e /workspace/mxm-work/OWNER_SUSPEND.lock ] && { echo LOCK_PRESENT_STOP >> $L/STATUS; exit 3; }
  while pgrep -f 'dotnet build' >/dev/null || pgrep -f 'dotnet test( |$)' >/dev/null; do sleep 20; done
  set -- $cfg; python3 rec3_run.py $1 $2 $3 $4 $5 24 > $L/rec3_$1.log 2>&1 || { echo "REC3_ERROR $1 $(date '+%T')" >> $L/STATUS; exit 1; }
  echo "rec3 $1 done $(date '+%T')" >> $L/STATUS
done
python3 rec3_check.py > $L/rec3_check.log 2>&1 || { echo "REC3_FAIL $(date '+%T')" >> $L/STATUS; exit 1; }; echo "REC3_PASS $(( $(date +%s)-s ))s $(date '+%T')" >> $L/STATUS
s=$(date +%s); python3 rec2.py > $L/rec2.log 2>&1 || { echo "REC2_FAIL $(date '+%T')" >> $L/STATUS; exit 1; }; echo "REC2_PASS $(( $(date +%s)-s ))s $(date '+%T')" >> $L/STATUS
echo "ALLDONE $(date '+%F %T %Z')" >> $L/STATUS
