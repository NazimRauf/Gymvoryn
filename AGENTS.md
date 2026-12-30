# Repository collaboration instructions

## Resume and protect

- Before changes, read `docs/roadmap/CURRENT_TASK.md`, `docs/roadmap/PROGRESS.md`, `docs/roadmap/REQUIREMENTS.md`, the phase-specific checklist and `docs/RELEASE_BLOCKERS.md`.
- Preserve the 17 solution projects and 74 device catalog candidates.
- Preserve all existing workspace changes. Never reset, clean, or discard user files. Do not read private login files under `docs/GYMVORYN_USER_LOGINS.*` or include them in fixtures, backups or commits.
- Never push remotely. Review staged filenames and diffs before each local commit; use explicit intended paths, never unrestricted `git add`.
- Use the verified Git executable at `C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe`. Do not depend on PATH inheritance between execution calls.
- Do not change Windows permissions or weaken sandbox security.

## Phases and verification

- Continue the active authorized phase only. Phase 12 is not complete. Do not start Phase 13 until the owner explicitly authorizes it.
- Phase 13 appearance requirements are preserved in `docs/roadmap/THEME_AND_ANIMATION_REQUIREMENTS.md`; documentation alone never closes a feature or blocker.
- Preserve mandatory bidirectional device synchronization in `docs/architecture/BIDIRECTIONAL_DEVICE_SYNC.md`. Physical writes stay disabled until documented and qualified.
- Do not claim a test passed because a build succeeded or because a test was skipped. Report discovered, executed, passed, failed and skipped counts separately. Backend VSTest has a documented host-connection stall; use bounded timeouts and retain diagnostic evidence.
- Do not provision PostgreSQL repeatedly. Use only an approved isolated database and preserve deferred database qualification otherwise.
- Keep synthetic, documented and physically qualified device evidence distinct. Do not invent data, vendor behavior, financial metrics or platform metrics.
- After each verified source increment, update `CURRENT_TASK.md`, `PROGRESS.md`, the phase checklist and completion report, then make a small local checkpoint with reviewed files.
- Preserve tenant/branch isolation, RLS, licensing, MFA, audit, protected credentials, offline-first rules, and all release blockers.
