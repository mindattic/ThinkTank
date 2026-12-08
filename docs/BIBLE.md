---
codex: 1
project: Think Tank
code: TT
layer: bible
status: living
updated: 2026-12-06
---

# Think Tank — Project Bible
> Single source of truth for what Think Tank IS, is NOT, and the rules that keep it coherent.
> docs/overview.md says how to build/run; this says how to think about the system.

## 1. The one sentence {#TT-§1}
Think Tank convenes the world's frontier LLMs as a panel of advisors that debate, refine, and
vote on a topic in a single browser-native roundtable — every model call routed through
MindAttic.Legion, no vendor lock-in.

## 2. The product promise {#TT-§2}
- **Multi-provider out of the box.** Seats and voting use Legion's default first-party provider set
  (`LlmProviderCatalog.DefaultIds`: Claude, ChatGPT/OpenAI, Gemini, DeepSeek), one UI, zero glue
  code. Legion's catalog knows more providers, but Think Tank does not surface them. Think Tank
  never holds an HTTP endpoint — dispatch leaves through [TT-LAW-1](#TT-LAW-1).
- **Personalities, not prompts.** Each participant is a markdown persona (optionally backed by a
  Legion library persona with a psychometric profile), assignable per seat, AI-generatable.
- **Vote-driven decisions.** A `Call Vote` breaks circular arguments; participants can self-call a
  vote mid-response via `[REQUEST_VOTE: question]`. Voting runs through Legion's `LLMVotingService`.
- **Keys live in Vault.** Provider keys are MindAttic Vault's shared named lists; ThinkTank reads
  the active key, fails over when one is refused, and never stores one (see [TT-LAW-2](#TT-LAW-2)).
- **Signed-in and capped.** Sign-in (MindAttic.Authentication) gates every page, and per-account
  spend limits refuse and record every LLM call.
- **Browser-native, run locally.** ASP.NET Core Blazor Server on .NET 10, SignalR transport,
  started through the shared run menu (`run.ps1`) and deployed flat to `<Release folder>\ThinkTank`
  (`R:\Apps\ThinkTank`). No installer, no native binaries. Logs go to MindAttic.Log. Run multiple
  debates in parallel tabs.

## 3. What it is NOT {#TT-§3}
- **NOT a single-model chat client.** The unit of work is a *panel*, not a 1:1 conversation.
- **NOT a provider SDK or HTTP client.** All transport (URLs, auth headers, retry, timeout) lives
  in MindAttic.Legion's `LlmProviderCatalog`; Think Tank assembles prompts + history only.
- **NOT a credential store.** Keys live in MindAttic Vault; ThinkTank never writes one to
  `Settings.json` or to any file of its own.
- **NOT a multi-tenant product.** It is a single-host local tool with shared global state (chats,
  personas, appearance); sign-in (MindAttic.Authentication, [HOUSE-LAW-7]) only decides who may use
  it, and there is no per-user data, user admin or invites.
- **NOT hosted.** Azure hosting was retired on 2026-11-26 and public hosting is on the spec's
  never list. There is no MAUI shell, installer, or native binary; the only host is the Blazor
  Server web app (`ThinkTank.Blazor`), run from the Release folder on the owner's machine.
- **NOT an adversarial "arena".** The framing is a roundtable of advisors converging on a decision;
  the product is always called "Think Tank".

## 4. Architecture canon {#TT-§4}

```
+--------------------------------------------------------------+
|                         Browser                              |
|   Blazor Server components (Home / Chat / Settings / ...)    |
+------------------------------|-------------------------------+
                               | SignalR (interactive server)
+------------------------------v-------------------------------+
|                ThinkTank.Blazor (ASP.NET Core host)          |
|   Program.cs wires DI: Legion, Vault, services, voting       |
+------------------------------|-------------------------------+
        +----------------------+----------------------+
        v                      v                      v
+---------------+    +-------------------+    +----------------+
| ThinkTank.    |    | ThinkTank.Core    |    | ThinkTank.     |
|   Shared      |    |  (services +      |    |   Blazor       |
| (Razor lib +  |    |   models)         |    |   (host)       |
|   wwwroot)    |    +---------+---------+    +----------------+
+---------------+              |
                               v
                  +--------------------------+
                  |    MindAttic.Legion      |
                  |  LegionClient +          |
                  |  LLMVotingService +      |
                  |  LlmProviderCatalog +    |
                  |  PersonaStore            |
                  +-------------+------------+
                                |
            +-------------+-----+-------+-------------+
            v             v             v             v
         Claude        ChatGPT       Gemini       DeepSeek
```

All services are registered as **singletons** in `ThinkTank.Blazor/Program.cs` for shared global
state across user circuits ([HOUSE-LAW-6] — one engine, one DI graph).

### 4.1 Projects {#TT-§4.1}
| Project | SDK / target | Role |
|---------|--------------|------|
| `ThinkTank.Core` | classlib, net10.0 | Services + models; references MindAttic.Legion 28, MindAttic.Vault 7, MindAttic.Authentication 7 and EF Core (SQL Server). No UI. |
| `ThinkTank.Shared` | Razor SDK, net10.0 | Razor component library + `wwwroot` (CSS, 18 themes, theme.js, vendored Bootstrap). |
| `ThinkTank.Blazor` | Web SDK, net10.0 | ASP.NET Core host (also MindAttic.Log). `Program.cs` is the single composition root; `Hosting/` holds the sign-in gate and pages. |
| `ThinkTank.UnitTests` | NUnit + bUnit, net10.0 | Service, model, component, security, and psychometric tests. |

### 4.2 Domain model — the NOUNS {#TT-§4.2}
Defined in `ThinkTank.Core/Models/`.
- **`ParticipantTemplate`** (`ChatModels.cs`) — reusable seat definition: `ProviderId`,
  `DisplayName`, `PersonalityMarkdown`, optional `AuthOverrideJson`, `IsDefault`, optional
  `PersonaId` (Legion `Persona.Id` for psychometric lookup).
- **`ChatParticipant`** (`ChatModels.cs`) — a template instantiated into one conversation with a
  unique `ParticipantId`; exposes `EffectivePersonaId` (explicit `PersonaId`, else the
  `legion-{id}` `TemplateId` convention).
- **`ChatConversation`** (`ChatModels.cs`) — one tab: `ChatId`, `Title`, observable
  `Participants`, `Topic`, per-conversation `MaxTokens`/`MaxRounds`/`ResponseLength`, `Messages`,
  `StatusEvents`, `Diagnostics`.
- **`SharedTurn` / `ConversationMessage` / `LlmModel`** (`LlmModels.cs`) — the turn log a
  participant sees, a rendered message, and a catalog model entry.
- **`ProviderAuthConfig`** (`ProviderAuthConfig.cs`) — `(ProviderId, Json)` auth blob.
- **Persistence DTOs** (`PersistenceModels.cs`) — `PersistedConversation`, `PersistedParticipant`,
  `PersistedMessage`, `PersistedTurn`, `PersistedStatusEvent`.
- **`ChatLogEntry`** (`ChatLogModels.cs`), **`AppearanceMode`** (`AppearanceMode.cs`),
  **`ResponseLengthPreset`** (`ResponseLengthPreset.cs`).

### 4.3 Key services — the VERBS {#TT-§4.3}
Defined in `ThinkTank.Core/Services/`.
- **`ThinkTankService`** — orchestration engine. Builds per-participant history, applies the
  personality markdown as the system prompt, trims to `MaxContextTurns`, sanitizes self-reference
  prefixes, emits redacted `Diagnostics`. Every model call goes via `LegionClient`.
- **`VotingService`** — maps `ChatParticipant[]` → Legion `VoterProfile[]`
  (`MapToVoterProfiles`), delegates to `LlmVotingService.VoteWithProfilesAsync`.
- **`SettingsService`** + **`ThinkTankSettings`** — personas and conversations persist to
  `%LOCALAPPDATA%\MindAttic\ThinkTank\Settings.json`; app settings live in MindAttic Vault
  (`%APPDATA%\MindAttic\ThinkTank\settings.json`, edited only in MindAttic.Vault.Desktop, there is
  no in-app settings page). `GetKeyForProvider` returns a per-persona override or ThinkTank's
  active Vault key; `ExecuteWithKeyAsync` fails over to the next key when one is refused.
- **`LlmSpendGuard`** — charges each LLM call to the signed-in account, refuses it past the daily
  budget and records it in the `app.LlmUsage` table (SQL, schema `app`; sign-in uses schema `auth`).
- **`PsychometricProfileService`** + **`PsychometricNarrator`** — resolve a participant's Legion
  persona profile and render it as a behavioral brief (OCEAN/HEXACO/MBTI/Enneagram/DISC) appended
  to the system prompt.
- **`AppearanceService`** — 18-theme + control-height/gutter/border-radius state, applied via JS
  interop, persisted via `SettingsService`.
- **`ChatConversationsService`** — tab lifecycle over `ObservableCollection<ChatConversation>`.
- **`ChatLogService`** — in-memory event log with a `Changed` event.
- **`HumanNameService`** / **`NameGeneratorService`** — random + AI-generated participant names.

## 5. The Laws {#TT-§5}
Think Tank **inherits all org-wide laws** from `../MindAttic.HouseRules.md` by reference — do not
restate them here. Most load-bearing for this repo: `[HOUSE-LAW-3]` (Vault credentials),
`[HOUSE-LAW-4]` (Legion provider-agnostic), `[HOUSE-LAW-6]` (one DI graph), `[HOUSE-LAW-8]`
(verified-done). Project-specific laws below.

### {#TT-LAW-1} TT-LAW-1 — Every provider call leaves through Legion
No code path in Think Tank holds a provider HTTP endpoint, SDK, or auth header. All dispatch goes
through `MindAttic.Legion.LegionClient`; the provider catalog, retry, and transport are Legion's.
This is the project-level realization of `[HOUSE-LAW-4]`. *(Guarded by `CallProvider_UnknownProvider_ThrowsArgumentException`, `GenerateFirstName_RoutesThroughLegion_NotDirectly`.)*

### {#TT-LAW-2} TT-LAW-2 — Keys live in Vault and are never persisted by ThinkTank
Provider keys are MindAttic Vault's shared named lists. ThinkTank resolves a key at call time and
**never** writes one to `Settings.json`, the shared `%APPDATA%\MindAttic\LLM\providers.json` or any
other file of its own (there is no on-disk key tier and no runtime key map). Realizes `[HOUSE-LAW-3]`.
*(Guarded by `Construction_DoesNotWriteCredentialsToSharedStore`.)*

### {#TT-LAW-3} TT-LAW-3 — Credential resolution has a fixed precedence
`GetKeyForProvider` returns (1) the explicit per-call override (e.g. a participant's
`AuthOverrideJson` key) when there is one, else (2) ThinkTank's active key for the provider from
Vault (its assigned key, or the shared order, skipping keys Vault has flagged failed). The override
always wins. *(Guarded by `GetKeyForProvider_WithOverride_ReturnsOverride`, `GetKeyForProvider_NullOverride_ReturnsVaultOverride`, `GetKeyForProvider_SkipsAKeyVaultFlaggedAsFailed`.)*

### {#TT-LAW-4} TT-LAW-4 — A vote is a synthetic shared turn, not a side channel
A vote result is injected back into the conversation as one `SharedTurn`
(`[VOTE] Question: … / Decision: … / Summary: …`) so subsequent participants see the decision
identically to any other turn. Auto-votes are triggered by the `[REQUEST_VOTE: question]` marker,
which is stripped from the visible response. *(Guarded by the `VoteMarkerTests` family and
`MapToVoterProfiles_*`.)*

### {#TT-LAW-5} TT-LAW-5 — Persistence must fully reconstruct a conversation
Everything needed to recreate a conversation after restart is persisted: tabs/participants in
`Settings.json` (content only; app settings are in Vault), the append-only turn log in `Conversations/<chatId>/chat.jsonl` (a `chat.json`
array file is converted to `chat.jsonl` on first read or append), and per-participant perspective
markdown. Loading degrades gracefully on missing files/fields. *(Guarded by the
`LoadTurnsAsync_*` and `ChatStorage` families.)*

### {#TT-LAW-6} TT-LAW-6 — Diagnostics and committed files are secret-free
API responses surfaced in the Diagnostics panel are redacted, and no real-looking provider key is
ever committed to the repo. Provider keys live in MindAttic Vault (outside the repo). *(Enforced by `ProviderAuthConfigs_ShouldNotContainRealLookingKeys_InRepoFiles` in
`ThinkTank.UnitTests/Security/NoSecretsCommittedTests.cs`, which scans every git-tracked file for
full-shape Anthropic, OpenAI, Google, GitHub, AWS and Slack keys and private-key blocks;
`KeyPatterns_DetectRealShapes_AndIgnoreOrdinaryText` proves the patterns fire.)*

## 6. Verified state {#TT-§6}
**Build:** `ThinkTank.slnx` builds on the .NET 10 SDK; `run.ps1` builds and deploys the Release copy
to `R:\Apps\ThinkTank` and runs either build against the Development environment.
**Tests:** run only when the owner asks (`/test`); the last full count recorded here (296 passed on
2026-10-03) predates sign-in, spend limits and Vault settings, so it is no longer quoted as current.
The per-story evidence behind every ✅ is in [USER_STORIES.md](USER_STORIES.md).
**Database:** sign-in and the usage table live in the `ThinkTank` database on the shared SQL server
`mindattic-01`, reached through the Vault Databases entry `ThinkTank` (login `app_thinktank`, TT-T172);
there is no LocalDB or Azure SQL fallback.

Proven working (test-backed): multi-provider dispatch routing through Legion; provider-prefix
sanitization; history trimming; Vault key resolution + failover; `ChatParticipant`→
`VoterProfile` mapping; `[REQUEST_VOTE:]` marker parsing/stripping; conversation persistence +
turn replay; the 18-theme appearance service with clamping; psychometric profile rendering;
Razor component rendering (Home, NavMenu, NotFound, ConfirmationDialog, SettingsAppearance); no
real-looking credential in any tracked file.

Not yet test-proven (UI-only / e2e): the live round loop, user chat injection, title generation,
and provider connectivity polling are exercised by Cypress specs (`navigation`, `settings`,
`chat`, `vote-dialog`) which require a running dev server and are not part of the unit run — see
[USER_STORIES.md](USER_STORIES.md) priority backlog.

## 7. Active frontier {#TT-§7}
- **RFC [0001](rfc/0001-auto-vote-after-n-rounds.md)** — auto-vote after N rounds of no
  convergence. Manual `Call Vote` and marker-triggered `[REQUEST_VOTE:]` voting ship today
  ([TT-LAW-4](#TT-LAW-4)); vote types are consensus, free-form, and direction.
- **Epics** (see [USER_STORIES.md](USER_STORIES.md)): A Roundtable · B Personalities · C Voting ·
  D Persistence · E Credentials · F Appearance. Backlog headline: graduate the Cypress e2e flows
  into verified ✅ and land auto-vote.

## 8. Quality bar {#TT-§8}
A feature is **done** only when (per `[HOUSE-LAW-8]`): the solution builds clean; the NUnit/bUnit
suite is green; the change has at least one test that names the behavior; anything user-facing has
a bUnit component test or a Cypress e2e assertion; no secret is committed; and any LLM call still
routes through Legion ([TT-LAW-1](#TT-LAW-1)). Docs mark `✅` only with that evidence; otherwise
`🟡`/`⬜`.

## 9. Glossary {#TT-§9}
- **Participant** — one AI seat at the roundtable (`ChatParticipant`), instantiated from a
  `ParticipantTemplate`.
- **Persona / personality** — the markdown system prompt for a seat; optionally backed by a Legion
  library **Persona** with a **psychometric profile**.
- **Psychometric profile** — OCEAN/HEXACO/MBTI/Enneagram/DISC scores from Legion's `PersonaStore`,
  rendered to prose by `PsychometricNarrator`.
- **Round** — one pass in which every participant speaks once.
- **Shared turn** — one entry in the conversation log (`SharedTurn`) visible to all participants;
  a vote result is a synthetic shared turn.
- **Vote** — a poll of every participant via Legion's `LlmVotingService`; types: consensus,
  free-form, direction. Self-triggered by `[REQUEST_VOTE: question]`.
- **Legion** — `MindAttic.Legion`, the provider-agnostic LLM dispatch + voting + persona library.
- **Vault** — `MindAttic.Vault`, the shared credential lists and app settings store; keys are never
  persisted by ThinkTank ([TT-LAW-2](#TT-LAW-2)).
