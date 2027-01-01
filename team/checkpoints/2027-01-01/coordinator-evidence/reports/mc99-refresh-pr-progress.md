# MC-99 refresh PR progress

- [x] S0 worktree /tmp/mc99-refresh branch feat/ctrader-primary-token-refresh off origin/main 7974dbd0
- [x] S1 read building blocks (spotware_refresh, pair_transaction, operational_custody, pair_preflight.installation_token, claim_protection, readonly_auth, guard). Design: new module research/owner_primary_token_refresh.py + workflow owner-primary-token-refresh.yml, jobs preflight→intent→claim→refresh→verify→receipt; concurrency mxm-existing-oauth-read-only; source generation from REFRESH secret updated_at metadata; claim tag mxm-oauth-source-generation-<gen>.
- [x] S2 wrote research/owner_primary_token_refresh.py + .github/workflows/owner-primary-token-refresh.yml (uncommitted in /tmp/mc99-refresh)
- [x] S3 tests research/test_owner_primary_token_refresh.py: 30 tests OK locally
- [x] S4 verify.yml step added; registered test in research/common-source-assurance-v1.json github_read_transport (required by static discovery); other failures in that suite locally = native .NET binaries not built (pre-existing, CI builds them)
- [x] S5 fixed intent generation re-derivation bug (found by new test); 34 tests OK; mutant runner at team/mc99_refresh_mutants.py
- [x] S6 mutants: after=55/55 KILLED (team/mc99-mutants-after.json); before run (tests v1) in team/mc99-mutants-before.json
- [x] S7 pushed 0df8cde2 + report commit; report sha in team; PR opened (see above)
- [x] S8 PR #1324 draft, head 9ea66687d6159f1a821c872511aee555b420224d; CI verify run 53125074594 queued; report sha256 03613f56ea7f525d4cf0267e4e4422cf2af419dcfdd346976199432232cf832b. NEXT: wait CI green
- [ ] S9 12:43 DIRECTOR steering: NO real refresh dispatch on old primary token ever in this task; OWNER re-authorizing manually; new pair tested ONCE later by others. Remaining: CI green, PR body plan update, report back.
- [x] S9 CI 53125074594 completed success on 9ea66687; PR body plan updated per 12:43 steering
