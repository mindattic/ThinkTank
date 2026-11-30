---
layer: release
status: living
---
# ThinkTank — Release charter

> The one finish line this repo is working toward. Every open ticket in this repo sits under one of the epics
> below, and every epic is part of the milestone. Work that does not fit is out of scope until this milestone is
> reached (owner, 2026-11-27, MAT-T319).

## 1. What this is
A Blazor Server app that seats Claude, ChatGPT, Gemini and DeepSeek at one table to debate a topic as personas,
with interjections and LLM-driven votes, every call routed through MindAttic.Legion; an internal tool for the owner.

## 2. The milestone: ThinkTank local 1.0 {#milestone}
- **Milestone:** MS-19, "ThinkTank local 1.0"
- **Published means:** an internal tool on `R:\MindAttic\Apps\ThinkTank\{Debug,Release}`, run through the shared
  run menu (`run.ps1`) against local SQL. Not hosted publicly.
- **The natural stopping point:** ThinkTank gained sign-in, spend limits and an Azure deploy in November 2026, then
  Azure was decommissioned (2026-11-26). Once the Azure leftovers are gone, both builds run from R:, it is on Legion
  28, it logs to MindAttic.Log, its core LLM call path is tested and the docs describe the local app, it is a
  complete, coherent local tool.

## 3. Done when (acceptance checks)
Each line is also a `tickets milestone check` on MS-19.
1. build — `ThinkTank.slnx` builds clean on main.
2. exists — `R:\MindAttic\Apps\ThinkTank\Release`.
3. signoff — the owner signs in locally, runs a four-seat debate, interjects and calls a vote end to end.

## 4. Epics, in priority order
| Priority | Epic (ticket) | What it delivers | Features |
|---|---|---|---|
| 900 | TT-T82 Runs locally on the platform | Runs locally from R: on local SQL and Legion 28, no Azure, docs that match | TT-T84 Cloud-free codebase (990), TT-T85 Installed like every app (980), TT-T86 On the current Legion (970), TT-T87 Docs describe the local app (960) |
| 800 | TT-T83 Observable and proven core | MindAttic.Log logging and tests on the core LLM call path | TT-T17 MindAttic.Log logging (890), TT-T88 Core call path proven (880) |

Tasks: TT-T80 under T84; TT-T81 under T85 (also part of the cross-repo MAT-T290); TT-T89 under T86; TT-T16 (after
T80 and T81) under T87; TT-T62 → T63 → T64 under T17; TT-T3, TT-T4, TT-T8 under T88.

The whole product, including what is built and the two milestones after this one, is in [SPEC.md](SPEC.md):
MS-145 "ThinkTank 2.0: live debates with verdicts" (epics TT-T127 700, TT-T135 600, TT-T141 500) and MS-147
"ThinkTank 3.0: finished" (epics TT-T146 400, TT-T151 300, TT-T158 200).

## 5. Out of scope (not before this milestone)
- Streaming replies, the server-side runner, cost/progress, verdicts and auto-vote (RFC 0001), persona cards and
  starter debates wait for MS-145.
- The MindAttic.Components UI, accessibility and phone layout, export/search/archive, more providers, long-debate
  performance and further tests wait for MS-147.
- Permanent exclusions (public hosting, multi-tenant data, user admin and invites, scale-out, public share links,
  repeat sweeps) are on the spec's **Never in the product** list (SPEC.md §2.2).

## 6. Current verified state
- Sign-in (TT-T46), spend limits and usage table (TT-T47), hosted transport hardening (TT-T45), error page and input
  limits (TT-T44), cancellation of runs (TT-T43) are in the code.
- MAT-T306 (6731e99) put ThinkTank on the shared run menu with both runs on Development against LocalDB;
  `R:\MindAttic\Apps\ThinkTank` did not exist yet on 2026-11-27.
- Still present: `.github/workflows/azure-deploy.yml` and the Azure Identity / Data Protection packages (TT-T80).
- `docs/plans/thinktank-improvement-plan.md` (TT-T41, 7d09ea2) is the audit this charter draws on; its Phase 1
  (Azure hosting) is superseded by the decommission.

## 7. Decision record
- 2026-11-27 — charter drafted from README/BIBLE/improvement plan/git log/tickets; Legion vote: **Approve**, 9 of 9
  (Plurality, quorum reached), no dissent.
- Triage (M.LEGN-T61): 21 open → done 1 (TT-T41), duplicate 0, wont-do 10, kept 9 tasks + TT-T17 kept as a
  feature; new: 2 epics, 5 features, 1 task (TT-T89).
- 2026-11-30 — MAT-T360 consolidation (MAT-T384): 10 open tasks → done 0, superseded 0, wont-do 0, kept 10 (TT-T16
  retargeted at docs/overview.md); spec: built 28 (22 from USER_STORIES, 6 from closed plan tickets TT-T42..T47),
  active 10 tasks, next milestones 16 stories (MS-145: 8, MS-147: 8).
- 2026-11-30 — MAT-T462 source-to-sea pass (MAT-T469): epics and features renamed to outcomes and capabilities; see SPEC.md section 8.
