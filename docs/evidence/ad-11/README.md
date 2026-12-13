# AD-11 — Evidence dossier

Trạng thái: PLANNED / NOT_STARTED (source khảo sát ban đầu). [Execution plan](../../superpowers/plans/2026-12-13-ad-11-backend-sdk.md). [Issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21).

## Source observation 2026-12-13

Client base `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`; backend active pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`; candidate `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a`. [VPS PR #79](https://github.com/chung6a8m/MyDmsVn-Vps/pull/79) merged; [candidate Host lock](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/src/MyDmsVn.Server.AspNetCoreHost/packages.vps06b.lock.json) reports Microsoft.Bcl.Cryptography 10.0.16. [Candidate SDK](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/src/MyDmsVn.Server.AspNetCoreHost/global.json) 10.0.405. Comparison of the old receipt's 187 source paths to candidate Git tree: 185 identical blob IDs, 2 modified (AuthController and SecurityWriteProtocol), 0 missing. Full allowlist and behavioral qualification remain pending.

## Gate status

| Gate | Result |
| --- | --- |
| AD11-01 | SOURCE_OBSERVED; actual audit/restore and full review NOT_RUN |
| AD11-02 | NOT_RUN |
| AD11-03 | NOT_RUN; client SDK still 10.0.404 in planning commit |
| AD11-04 | NOT_RUN |
| AD11-05 | NOT_RUN |
| AD11-06 | NOT_RUN |
| AD11-07 | NOT_STARTED |

No local .NET SDK or direct Git transport in planning environment; do not claim local execution. No new capture or import receipt generated. Preserve historical AD-10 one-time CI exception; it does not satisfy AD-11. Record tested full client/backend SHA, commands, environment, raw reports, audit results, package and corpus/capture hashes, actual CI links and limitations in subsequent implementation commits. B NOT_REQUESTED.
