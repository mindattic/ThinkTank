# ThinkTank

Blazor Server web app that seats Claude, ChatGPT, Gemini and DeepSeek at one table to debate your topic, with personas, parallel debates, mid-discussion interjections and LLM-driven votes.

**Scope.** The complete product, every epic, feature and story built or still to build through ThinkTank 3.0, is [SPEC.md](SPEC.md); the current finish line (milestone MS-19, ThinkTank local 1.0) is [RELEASE.md](RELEASE.md). ThinkTank is a local app: it runs from `<Release folder>\ThinkTank` (`R:\Apps\ThinkTank` here) through the shared run menu, `run.ps1`. It is not hosted anywhere; Azure hosting was retired on 2026-11-26.

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/) [![Blazor Server](https://img.shields.io/badge/Blazor-Server-5C2D91)](https://learn.microsoft.com/aspnet/core/blazor/) [![C#](https://img.shields.io/badge/language-C%23-239120)](https://learn.microsoft.com/dotnet/csharp/) [![Tests](https://img.shields.io/badge/tests-NUnit%20%2B%20bUnit-2E7D32)](BIBLE.md) [![License](https://img.shields.io/badge/license-all%20rights%20reserved-lightgrey)](#license)

```text
                       you: "Should we rewrite the billing service in Rust?"
                                          |
          +---------------+---------------+---------------+---------------+
          |               |               |               |               |
     [Claude]        [ChatGPT]        [Gemini]       [DeepSeek]      [you, any time]
     persona A       persona B        persona C       persona D       pause + interject
          |               |               |               |               |
          +---------------+-------+-------+---------------+---------------+
                                  |
                 round 1 .. round N   (shared history, one reply per seat per round)
                                  |
                 "Call Vote"  or  a seat emits [REQUEST_VOTE: question]
                                  |
             [VOTE] Question: ...  Decision: ... (80% agreement)  Summary: ...
```

ThinkTank runs locally through `run.ps1`; there is no hosted demo.

## Why

- Stop arguing with one AI. Put four frontier models in the same room and watch where they agree and where they split.
- Give each seat a point of view: a markdown personality, or a Legion persona with a full psychometric profile.
- Break a stalemate on demand: call a vote and get a decision, an agreement percentage and a summary injected back into the debate.
- Steer without starting over: pause, type your own message into the room, and the round loop picks up again.
- Run several debates side by side in tabs, and come back to every one of them after a restart.
- Keys stay in MindAttic Vault: ThinkTank reads each provider's active key from Vault's shared key lists, fails over to the next key when one is refused, and never stores a key in its own files.
- Sign-in required: nothing that spends a key is reachable without a signed-in account, and per-account spend limits cap what a run can cost.

## Features

### Roundtable debates

- Four seats out of the box, one per default provider in MindAttic.Legion's catalog: Claude (Anthropic), ChatGPT (OpenAI), Gemini (Google) and DeepSeek. Every call routes through `MindAttic.Legion`; ThinkTank never talks to a provider directly (`TT-LAW-1`).
- Setup panel with a topic box, a "Random topic" button that asks a model of your choice for a topic, a participant pill grid, and a Start button that needs at least two seats.
- Live round loop: each round calls every participant once with its personality, the shared history, the topic and the response-length preset, up to Max Rounds. An interrupted conversation resumes from its last incomplete round.
- User injection: pause, type in the bottom chat bar, and the loop resumes with your message in the shared history.
- Chat title generation: after round 1 every participant suggests a title in the background and one participant picks the best.

### Personas and personalities

- Each seat is a markdown personality template, editable on the Personas page (`/personas`), with an AI "Generate" button for custom seats.
- "Add persona from Legion library" dialog, searchable by name and personality text. A Legion persona's OCEAN, HEXACO, MBTI, Enneagram and DISC profile is rendered into a behavioural brief appended to the system prompt.
- Self-reference prefixes such as a leading `[Claude]:` are stripped from replies.

### Voting

- A Call Vote dialog with three vote types: Consensus (yes or no), Free-form conclusion, and Direction (your own comma-separated options).
- Any participant can trigger a vote itself by emitting `[REQUEST_VOTE: question]`; the marker is detected and removed from the visible reply.
- The aggregated result is injected into the shared history as a synthetic `[VOTE]` turn, so later rounds argue from the decision (`TT-LAW-4`).

### Workspace

- Conversation tabs with a right-click menu to rename or close; tabs persist across restarts.
- Member sidebar with animated typing indicators, per-conversation Max Tokens, Max Rounds and Response Length overrides, a Claude-only fallback toggle, Pause and Resume, and Export transcript to Markdown.
- Collapsible status log with Perspective, Context and Diagnostics tabs. Per-participant perspective files are kept per conversation; background faults (title generation, auto-vote) land in Diagnostics instead of vanishing.
- 18 themes: dark, light, spring, summer, autumn, winter, matrix, ice, sunset, neon, dracula, solarized, midnight, aurora, ember, ocean, forest and mono, plus control height (28-60 px), gutter (0-30 px) and border radius (0-24 px) sliders.

## Quick start

Prerequisites: the .NET 10 SDK, the MindAttic workspace (`run.ps1` finds the shared `deploy-lib.ps1` in `MindAttic.Agency` beside this repo), at least one provider key in MindAttic Vault (add it in MindAttic.Vault.Desktop), and a reachable SQL database for sign-in and spend limits (see Configuration).

```powershell
cd ThinkTank
.\run.ps1                          # the menu: 1) Redeploy  2) Run Debug  3) Run Release
.\run.ps1 -RunDebug                # build Debug and run it from bin (Debug is never deployed)
.\run.ps1 -Redeploy -RunRelease    # build Release into R:\Apps\ThinkTank, then run that copy
```

Both runs use the Development environment and listen on `https://localhost:7100` and `http://localhost:5100`. The deployed copy is flat, `<Release folder>\ThinkTank` (`R:\Apps\ThinkTank`), with `ThinkTank.Blazor.exe` as its entry point.

1. Sign in at `/login`. The first account is seeded from the Vault `Security` bootstrap token and is made to enrol two-factor and change its password at first sign-in.
2. Add a key for each provider you want in MindAttic Vault, and tune ThinkTank's settings there (the Settings cog in the menu opens Vault at ThinkTank's tab).
3. Open Conversations (`/thinktank`), enter a topic, pick at least two participants and click Start.
4. Interject, call a vote, or open a new tab for a second debate.

## How it works

```text
                          Browser
     Blazor Server components (Home / Chat / Personas / ...)
                             |  SignalR (interactive server)
                             v
              ThinkTank.Blazor (ASP.NET Core host)
        Program.cs wires DI: Legion, Vault, services, voting
                             |
        +--------------------+--------------------+
        v                    v                     v
  ThinkTank.Shared     ThinkTank.Core         ThinkTank.Blazor
  (Razor lib +         (services + models)     (host)
   wwwroot)                   |
                              v
                    MindAttic.Legion
              LegionClient + LLMVotingService +
              LlmProviderCatalog + PersonaStore
                              |
        +-------------+-------+-------+-------------+
        v             v               v             v
     Claude        ChatGPT         Gemini       DeepSeek
```

ThinkTank is an ASP.NET Core Blazor Server web app (.NET 10, SignalR, no WebAssembly, no native shell). The unit of work is a panel, not a one-to-one chat. Legion owns the provider catalog, HTTP transport, retries and voting; ThinkTank assembles prompts, history and personas. It is a single-host local tool: chats, personas and appearance are shared by every browser signed in to the same server, and sign-in (MindAttic.Authentication) gates access.

All services are registered as singletons in `ThinkTank.Blazor/Program.cs`, one DI graph across every Blazor circuit (`HOUSE-LAW-6`). There is no desktop or native shell; the Blazor Server app is the only host (`docs/BIBLE.md` §3).

| Project | SDK and target | Role |
| --- | --- | --- |
| `ThinkTank.Core` | classlib, net10.0 | Services and models. References `MindAttic.Legion` 28.0.0, `MindAttic.Vault` 7.0.0 and `MindAttic.Authentication` 7.0.0 from NuGet, plus EF Core for SQL Server. No UI. |
| `ThinkTank.Shared` | Razor SDK, net10.0 | Razor component library plus `wwwroot` (CSS, 18 themes, `theme.js`, vendored Bootstrap CSS). |
| `ThinkTank.Blazor` | Web SDK, net10.0 | ASP.NET Core host. `Program.cs` is the single composition root. References `MindAttic.Log` 4.0.0. |
| `ThinkTank.UnitTests` | NUnit 4 and bUnit, net10.0 | Service, model, component, security and psychometric tests. |

None of the four `.csproj` files carries a `<Version>`: ThinkTank is run through `run.ps1`, not packaged.

### The host

`ThinkTank.Blazor` holds `Program.cs`, `Components/App.razor`, `Routes.razor`, `_Imports.razor`, the `Error` page, `Hosting/` (transport headers, the sign-in gate and sign-in pages, `ThinkTankLog`) and `Properties/launchSettings.json`. `Program.cs`:

1. `ThinkTankLog.Start` points Serilog at MindAttic.Log (the Vault-assigned `MindAttic.Log.db`), tagged with the entry point (`Web` or `SettingsManifest`); `ILogger<T>` is bridged in and startup failures are logged as Fatal.
2. `--write-settings-manifest` seeds ThinkTank's Vault settings and writes the manifest MindAttic.Vault.Desktop renders, then exits.
3. `AddMindAtticVaultFiles()` layers configuration (the `LLM`, `Security` and `Notifications` buckets) over `appsettings.json`, with environment variables on top.
4. `AddRazorComponents().AddInteractiveServerComponents()` selects Blazor Server render mode; `AddLegionClient()` registers MindAttic.Legion.
5. App settings are opened from Vault (`ThinkTankSettingsSource`, `ThinkTankSettings`), and `SettingsService` is built over them with Vault's key selector (`CreateKeySelector`).
6. Registers `ChatLogService`, `AppearanceService`, `ChatConversationsService`, `HumanNameService`, `NameGeneratorService`, `PsychometricProfileService`, `ThinkTankService`, `AddLLMVoting` (allowed providers: `LlmProviderCatalog.DefaultIds`) and `VotingService`, all as singletons.
7. Resolves the SQL connection string (`ThinkTankDatabase`), registers the sign-in database (schema `auth`), the usage database (schema `app`), `LlmSpendGuard` and the sign-in gate. It refuses to start (exit 78) if sign-in cannot be registered or the auth or usage schema cannot be read or migrated.
8. Pipeline: transport headers, exception handler outside Development, the sign-in gate, `UseStaticFiles`, `UseAntiforgery`, `MapRazorComponents<App>()` with the `ThinkTank.Shared` assembly added, then the sign-in pages (`/login`, `/mfa`, `/account`, `/_ma-auth/*`, `/healthz`, `/healthz/db`).

### Services and models

`ThinkTank.Core/Models`:

| File | Types |
| --- | --- |
| `ChatModels.cs` | `ParticipantTemplate` (seat definition: provider, display name, personality markdown, optional auth override, default flag, optional persona id), `ChatParticipant` (an instantiated seat), `ChatConversation` (one tab: id, title, participants, topic, per-tab max tokens, max rounds and response length, messages, status events, diagnostics) |
| `LlmModels.cs` | `SharedTurn`, `ConversationMessage`, `LlmModel` |
| `PersistenceModels.cs` | `PersistedConversation`, `PersistedParticipant`, `PersistedMessage`, `PersistedTurn`, `PersistedStatusEvent` |
| `ProviderAuthConfig.cs` | `(ProviderId, Json)` auth blob |
| `ChatLogModels.cs`, `AppearanceMode.cs`, `ResponseLengthPreset.cs` | Log entries, the 18 theme modes, response-length presets |

`ThinkTank.Core/Services`:

| Service | Responsibility |
| --- | --- |
| `ThinkTankService` | Orchestration: builds per-participant history, applies the personality as system prompt, trims to `MaxContextTurns`, strips self-reference prefixes, emits redacted diagnostics. Every call goes through `LegionClient`. |
| `VotingService` | Maps participants to Legion `VoterProfile`s and delegates to `LlmVotingService.VoteWithProfilesAsync`. |
| `SettingsService` and `ThinkTankSettings` | Persist personas and conversations to `Settings.json`; read app settings from Vault; `GetKeyForProvider` returns an explicit per-persona override or ThinkTank's active Vault key, and `ExecuteWithKeyAsync` fails over to the next key when one is refused. |
| `LlmSpendGuard` | Charges every LLM call to the signed-in account, refuses it past the daily budget and records it in the `app.LlmUsage` table. |
| `PsychometricProfileService` and `PsychometricNarrator` | Resolve a seat's Legion persona and render its psychometric profile as a behavioural brief. |
| `AppearanceService` | Theme, control height, gutter and border radius, clamped, applied through JS interop and persisted. |
| `ChatConversationsService` | Tab lifecycle: `NewId`, `CreateConversation`, `SetActive`, `CloseConversation`. |
| `ChatLogService` | Event log with a `Changed` event and per-conversation storage. |
| `HumanNameService` and `NameGeneratorService` | Random and AI-generated participant names (falls back to "Alex" on empty output). |

### Pages and components

`ThinkTank.Shared` is a Razor class library with hand-rolled `wwwroot/app.css` and vendored Bootstrap CSS; there is no component library.

| Page or component | Route | What it does |
| --- | --- | --- |
| `Home.razor` | `/` | Landing page with links to Conversations and Personas. |
| `Chat.razor` | `/thinktank` | The debate workspace (about 1,800 lines): setup panel, tabs, round loop, voting, status log. |
| `Personas.razor` | `/personas` | Edit persona templates: name, provider, model override, personality markdown, optional per-persona key override. |
| `NotFound.razor` | fallback | 404 page. |
| `Shared/ConfirmationDialog.razor` | embedded | Reusable confirm and cancel dialog. |
| `Layout/MainLayout.razor`, `Layout/NavMenu.razor` | layout | App shell and navigation, with the Settings cog that opens MindAttic Vault at ThinkTank's tab and the Account link. |

There is no in-app settings page: ThinkTank's settings (theme and sizing, conversation defaults, input and spend limits, sign-in, provider models) are edited only in MindAttic.Vault.Desktop.

## Configuration

### Settings

App settings live in MindAttic Vault (`%APPDATA%\MindAttic\ThinkTank\settings.json`) and are edited in MindAttic.Vault.Desktop (the Settings cog opens it at ThinkTank's tab). Groups: Appearance (theme, control height 28-60 px, gutter 0-30 px, border radius 0-24 px), Conversation defaults (max tokens, max rounds, context turns, response length, Claude fallback), Input limits, Spend limits, Sign-in, Hosting and Providers (provider models). Values from before Vault were imported once from `Settings.json`.

### Keys

- Provider keys live only in MindAttic Vault's shared named lists. ThinkTank uses its assigned key for a provider, else the shared order, and skips keys Vault has flagged.
- When a provider refuses a key (401, 403, quota, 429), ThinkTank flags it in Vault and retries with the next key. With none left the error names the provider and points at Vault, never a key value.
- A persona's optional auth override JSON can carry its own key; that explicit key wins for that seat.
- ThinkTank never writes a key to `Settings.json` or to any file of its own (`TT-LAW-2`).

### Persona auth override

A persona's optional override is a JSON blob:

```json
{ "type": "bearer", "apiKey": "sk-...", "model": "gpt-4o", "maxTokens": 2048 }
```

`type` is `bearer` (OpenAI-compatible), `anthropic` or `google`.

### Sign-in and database

Sign-in is MindAttic.Authentication over ThinkTank's SQL database: schema `auth` for accounts, schema `app` for the `LlmUsage` table behind the spend limits. Both are migrated at startup. The database is `ThinkTank` on the shared SQL server `mindattic-01`, from the MindAttic Vault Databases entry `ThinkTank` (`%APPDATA%\MindAttic\Databases\providers.json`, login `app_thinktank`, TT-T172); a missing entry stops the start (exit 78) with one line naming it. `ConnectionStrings__ThinkTank` (environment) or `ConnectionStrings:ThinkTank` still wins when set, and a hosted run must use one. There is no LocalDB or Azure SQL fallback. The first account is seeded from the Vault `Security` bootstrap token.

### Claude fallback

The Claude fallback mode setting (also a toggle on the chat page) routes every participant through the Anthropic API when other providers are rate-limited or down. Each seat keeps its own personality prompt; only the Claude key is used.

### Appearance

Theme (18 options), control height, gutter and border radius, clamped in `AppearanceService` and persisted through Vault settings.

## Voting

Call Vote polls every participant through Legion's `LLMVotingService` and injects the result into shared history as a synthetic turn:

```text
[VOTE] Question: <question>
Decision: <consensus> (<percentage> agreement)
Summary: <narrativeSummary>
```

Vote types are Consensus (yes or no), Free-form, and Direction (custom options). Every participant's system prompt ends with an instruction (`VoteRequestInstruction` in `Chat.razor`) allowing it to emit `[REQUEST_VOTE: question]` to trigger a vote immediately. Automatic voting after N rounds without convergence is designed but not built: see [docs/rfc/0001-auto-vote-after-n-rounds.md](rfc/0001-auto-vote-after-n-rounds.md).

## Data persistence

Persistence must fully rebuild a conversation after a restart (`TT-LAW-5`):

```text
%LOCALAPPDATA%\MindAttic\ThinkTank\
  Settings.json            Content only: persona templates and conversations (app settings are in Vault)
  Personalities\           Personality markdown (seeded: ChatGPT.md, Claude.md, Gemini.md, DeepSeek.md)
  Conversations\
    {chatId}\
      chat.jsonl           Append-only event log, one JSON entry per line
      {modelId}.md         Per-participant perspective file
```

A legacy `chat.json` array file is migrated to `chat.jsonl` on first read or append. Accounts and LLM usage rows live in the SQL database, not in these files. Logs go to MindAttic.Log (`MindAttic.Log.db`; browse it with MindAttic.Log.Reader).

## Testing

The pre-commit hook (`.githooks/pre-commit`) builds `ThinkTank.slnx` and blocks a commit that doesn't compile. A commit
that only touches `docs/`, Markdown files or `.githooks/` skips the build, which takes over 15 minutes (TT-T165). Tests
never run on commit; they run when the owner asks for them.

`ThinkTank.UnitTests` uses NUnit 4.4.0 and bUnit 1.31.3 on net10.0, with `Microsoft.Extensions.Caching.Memory` pinned to 10.0.5 to override a vulnerable preview dependency (NU1903, GHSA-qj66-m88j-hmgj), and `AngleSharp` pinned to 1.8.3 to override bUnit's vulnerable 1.1.2 (GHSA-pgww-w46g-26qg).

```powershell
dotnet test ThinkTank.UnitTests/ThinkTank.UnitTests.csproj
```

Tests run only when the owner asks for them (`/test`). The test files:

| Area | Files |
| --- | --- |
| Services | `AppearanceServiceTests`, `ChatConversationsServiceTests`, `ChatLogServiceTests`, `HumanNameServiceTests`, `NameGeneratorServiceTests`, `SettingsServiceTests`, `ThinkTankServiceTests`, `VotingServiceTests`, `RunCancellationTests`, `SpendGuardTests` |
| Hosting and sign-in | `HostingTests`, `SignInTests` |
| Vault settings | `Lamp/ThinkTankLampTests`, `Lamp/ThinkTankSettingTests`, `Lamp/ThinkTankLimitSettingTests`, `Lamp/ThinkTankSpendSettingTests`, `TestLamp` |
| Models and parsing | `ModelTests`, `ProviderAuthConfigParsingTests`, `VoteMarkerTests` |
| Persistence | `ChatStorageTests` |
| Psychometrics | `PsychometricsTests` |
| bUnit components | `ConfirmationDialogComponentTests`, `HomePageComponentTests`, `NavMenuComponentTests`, `NotFoundPageComponentTests` |
| Security | `Security/NoSecretsCommittedTests`: scans every git-tracked file for real-looking provider keys (`TT-LAW-6`) |
| Setup | `TestAssemblySetup` |

### End-to-end tests

Cypress specs live in `cypress/e2e/` and need the app running on port 5100 and a signed-in account:

```powershell
.\run.ps1 -RunDebug      # in one console
npm install
npx cypress run
```

Use `npx cypress open` for the interactive runner, or `npm run e2e:nav` for navigation only. `cypress.config.js` sets `baseUrl` to `http://localhost:5100` (override with `CYPRESS_BASE_URL`), a 1600x900 viewport, a 15 s command timeout, 60 s page-load and response timeouts, screenshots on failure, no video, and `chromeWebSecurity: false`.

| Spec | Coverage |
| --- | --- |
| `navigation.cy.js` | Routing between pages. |
| `personas.cy.js` | The Personas page. |
| `chat.cy.js` | Tab strip, new-tab creation, right-click rename and close. Does not trigger live LLM calls. |
| `vote-dialog.cy.js` | Participant pills and Start button, pill toggling, opening Call Vote, the three vote types, the Direction options field, Cancel. Does not submit a vote. |

`chat.cy.js` and `vote-dialog.cy.js` use a `blazorClick` helper that dispatches a raw `MouseEvent` to get past Cypress actionability checks on Blazor Server `@onclick` elements, and wait about 2.5 s after each visit for the SignalR circuit. These flows are UI-tested only; moving the round loop and vote dialog under unit tests is an open item in [docs/USER%5FSTORIES.md](USER%5FSTORIES.md).

## Project layout

```text
ThinkTank/
  ThinkTank.slnx            Solution (XML .slnx format), four projects
  ThinkTank.Core/           Services + models class library (no UI)
  ThinkTank.Shared/         Razor class library: pages, components, wwwroot
  ThinkTank.Blazor/         ASP.NET Core host, Program.cs composition root
  ThinkTank.UnitTests/      NUnit 4 + bUnit
  cypress/e2e/              Cypress specs
  cypress.config.js
  docs/                     Codex canon: BIBLE, USER_STORIES, pending decisions, digest, rfc
  package.json              Cypress scripts
  tools/codex.ps1           Docs digest and doctor
  run.ps1, run.bat          The shared run menu (redeploy, run Debug, run Release)
```

## Limitations

- Only the four default Legion providers (Claude, ChatGPT, Gemini, DeepSeek) are exposed as seats. Legion's catalog knows more, but ThinkTank does not surface them.
- Single host: every signed-in browser shares one state (chats, personas, appearance); there is no per-user data and no public hosting.
- Automatic voting after N stalled rounds is design-only (RFC 0001).

## Documentation

ThinkTank follows the MindAttic Codex standard: each fact lives in one layer, linked by a stable ID.

- [docs/BIBLE.md](BIBLE.md) - what ThinkTank is and is not, architecture, the Laws (`TT-LAW-n`), verified test state, glossary.
- [docs/AMENDMENTS.md](AMENDMENTS.md) - decisions not yet folded into the Bible (normally empty).
- [User stories](USER_STORIES.md) - stories `TT-US-<Epic><n>`, each done story citing the test that proves it.
- [docs/rfc/](rfc/) - design notes not yet in the canon.
- [docs/BIBLE.digest.md](BIBLE.digest.md) - generated by `tools/codex.ps1 digest`; never hand-edit.
- [AGENTS.md](../AGENTS.md) - instructions for coding agents working in this repo.

```powershell
powershell -File tools/codex.ps1 digest    # regenerate docs/BIBLE.digest.md
powershell -File tools/codex.ps1 doctor    # validate IDs, links, cited tests and paths, digest freshness
```

## License

This repository has no LICENSE file. All rights reserved.

---

Part of [MindAttic](https://mindattic.com) — see more projects at [github.com/mindattic](https://github.com/mindattic). Related: [MindAttic.Legion](https://github.com/mindattic/MindAttic.Legion) (LLM dispatch, voting and personas), [MindAttic.Vault](https://github.com/mindattic/MindAttic.Vault) (credentials).
