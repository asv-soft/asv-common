# AGENTS.md

This file provides guidance to Codex (Codex.ai/code) when working with code in this repository.

## Overview

**asv-common** is a multi-package .NET library suite (targeting `net10.0`) published to NuGet. It provides reusable components for reactive, modular applications. All source lives under `src/`; the solution is `src/Asv.Common.slnx`, and shared project settings are in `src/Directory.Build.props`.

## Build Commands

```powershell
# Restore
dotnet restore src/Asv.Common.slnx

# Build (Release)
dotnet build src/Asv.Common.slnx -c Release

# Pack NuGet packages (after build)
dotnet pack src/Asv.Common.slnx -c Release --no-build --no-restore
```

## Testing

```powershell
# Run all tests
dotnet test src/Asv.Common.slnx

# Run tests for one module
dotnet test src/Asv.Modeling.Test

# Run a specific test by name filter
dotnet test src/Asv.Modeling.Test --filter "DisplayName~MyTestName"
```

Tests marked with `[LocalFact]` / `[LocalTheory]` (from **Asv.XUnit**) are skipped when `CI` or `GITHUB_ACTIONS` is `true`. `[ManualFact]` / `[ManualTheory]` are always skipped by their current attribute implementations. Use standard `[Fact]`/`[Theory]` for code that must run everywhere.

## Version Management

All packages share the `ProductVersion` property in `src/Directory.Build.props`. Read its current value from that file rather than copying a version from documentation.

Every `.csproj` inherits `Version`, `PackageVersion`, and `FileVersion` from this property — do not set them per-project.

## Code Quality

- **Nullable reference types** are enabled across all library projects (`<Nullable>enable</Nullable>`).
- **`<LangVersion>latest`** — use current C# features freely.
- Specific warning codes are promoted to errors for non-test projects (see `WarningsAsErrors` in `src/Directory.Build.props`). The most important are nullable violations (`CS8600`–`CS8604`, `CS8625`, `CS8629`, `CS8762`) and obsolete API usage (`CS0618`).
- StyleCop + Roslynator analyzers are active. Rules are configured in `src/CodeStyle.ruleset` — check there before suppressing any analyzer warning.

## Architecture

### Packages and Dependencies

```
Asv.Common          ← base types, R3 reactive helpers, math, CRC, time, units
Asv.Cfg             ← IConfiguration abstraction + JSON/ZIP backends
Asv.IO              ← IDataStream, protocol factories, device microservices
Asv.Composition     ← MEF-based module discovery and dependency sorting
Asv.Modeling        ← behavioral composition (undo, nav, hierarchy, focus, events)
Asv.Store           ← hierarchical persistent storage, ASV package format
Asv.XUnit           ← xUnit helpers (LocalFact, LoggerWrapper)
```

`Asv.Common` has no internal dependencies. `Asv.Cfg`, `Asv.IO`, and `Asv.Modeling` depend on `Asv.Common`. `Asv.Store` depends on `Asv.IO`.

### Reactive Programming (R3)

All observable streams use **R3** (not System.Reactive). Mutable state is exposed through `ReactiveProperty<T>` / `ReadOnlyReactiveProperty<T>`. Subscribe via R3 operators; do not use classic C# events for inter-component communication.

### Modeling Behaviors (Asv.Modeling)

Objects opt into behaviors by implementing support interfaces rather than inheriting a fat base class:

| Interface | Behavior |
|-----------|----------|
| `ISupportChanges` | Tracks unsaved changes; `HasChanges` property |
| `ISupportUndo` / `IHasUndoHistory` | Undo/redo stack |
| `ISupportChildren` / `ISupportParent` | Tree hierarchy |
| `ISupportNavigation` / `INavigationRoot` | NavId/NavPath addressing |
| `ISupportFocus` | Focus state |
| `ISupportRoutedEvents` | Event bubbling/tunneling through the tree |
| `ISupportId` | ULID-based unique identity |

Compose only the interfaces an object needs; do not inherit from a monolithic base.

### Configuration Backends (Asv.Cfg)

All backends implement `IConfiguration`. Swap implementations without changing consumers:

- `InMemoryConfiguration` — tests and ephemeral state
- `JsonConfiguration` — one JSON file per key in a folder
- `JsonOneFileConfiguration` — single JSON file
- `JsonPackageConfiguration` / `ZipJsonConfiguration` — ZIP-backed stores

### Composition / Modules (Asv.Composition)

Modules are MEF exports that implement `IModule`. Declare inter-module dependencies with `[ExportDependency("OtherModuleName")]`. `CompositionHostHelper` resolves load order and detects circular or missing dependencies at startup.

### I/O / Device Layer (Asv.IO)

- `IDataStream` — lowest-level send/receive for any byte channel (serial, TCP, etc.)
- `IProtocolFactory` — constructs typed protocol instances from stream pairs
- `IMicroservice` / `IMicroserviceContext` — device-level abstraction; context acts as a scoped DI container

### Serialization

- Binary/zero-allocation: implement `ISizedSpanSerializable` (span-based read/write with fixed size)
- Structured data: MessagePack or MemoryPack

### Naming Conventions

- Interfaces: `IFoo`
- Behavioral/support interfaces: `ISupportFoo`
- Extension/helper statics: `FooHelper` or `FooMixin`
- Internal resource strings: `RS.resx` / `RS.Designer.cs` per project

## Comments and Documentation

- Write all code comments, XML doc, Markdown, and README content in **English only** — no Russian or mixed-language text.
- Use clear English names for types, members, variables, files, modules, and public APIs.
- Keep terminology consistent across code, comments, and documentation.
- Add comments only when they explain intent, constraints, assumptions, tradeoffs, or non-obvious behavior. Do not restate what the code already makes obvious.
- Keep comments concise and up to date — remove or update them when the code changes.

## Design Principles

- Follow SOLID principles. Each class/service has a single, well-defined responsibility.
- Prefer composition over inheritance unless inheritance is clearly justified.
- Minimize coupling; separate domain logic from UI, infrastructure, persistence, and framework concerns.
- Depend on abstractions at system boundaries when this improves testability or extensibility.
- Keep public APIs explicit, stable, and easy to understand.
- Eliminate duplicated logic through extraction rather than copying.
- Avoid god objects, hidden side effects, and unclear ownership of responsibilities.

## Coding Guidelines

**Think before coding:** State assumptions explicitly. If multiple interpretations exist, present them rather than picking silently. If something is unclear, ask before implementing. If a simpler approach exists, say so; push back when warranted.

**Simplicity first:** Write the minimum code that solves the problem. No speculative features, no abstractions for single-use code, no "flexibility" that wasn't requested, no error handling for impossible scenarios.

**Surgical changes:** Touch only what the task requires. Do not improve adjacent code, comments, or formatting. Match existing style. If you notice unrelated dead code, mention it — don't delete it. Remove only imports/variables/functions that *your* changes made unused.

**Goal-driven execution:** For multi-step tasks, state a brief plan with verifiable steps before starting. Define success criteria and loop until the change is verified, for example by adding or running focused tests for bug fixes and validation changes.

<!-- BEGIN ASV AGENT SKILLS -->
### Superpowers Compatibility

- Only when Superpowers skills are available to the current runtime and at least one is used for the task, read and apply [the compatibility policy](.agents/skills/autonomous-development/references/superpowers-compatibility.md) before following the combined workflow. Otherwise, ignore the policy and follow this bundle's original rules. A mention of Superpowers, an old plan, or leftover artifacts does not establish availability. Its numbered rules replace the corresponding conflicting instructions in both bundles, including referenced prompts and scripts. Preserve all other instructions and direct-human authorization boundaries.

### Skill Loading Across Environments

- `$skill-name` denotes the named skill, not a required client command. Use supported native invocation or explicitly read its `SKILL.md` from the installed bundle, then follow the required references relative to each containing file.
- A runtime adapter may map bundle paths, invocation, and required capabilities to supported local tools. It must preserve these shared rules and the original skill policies, including authorization and verification requirements. Missing capabilities use only the fallbacks those policies permit.
- Keep the installed bundle's sibling layout and applicable target-project instructions available. Do not assume native skill discovery also loads shared instructions, or that creating an adapter file establishes its activation.

### Skill Routing

- Follow the effort rules below across skills. Read [$reasoning-effort](.agents/skills/reasoning-effort/SKILL.md) for analysis depth, cloud effort preferences, supported-level mapping, or scoped `ultra` permission; reuse it when combining skills.
- Apply `$autonomous-development` for a manual autonomous task run or its requester settings, including local tracker intake with cloud execution, repository work, and standalone deliverables.
- Apply `$task-workflow` for configured tracker access, board/sprint/workflow discovery, local intake evidence, authorized task-start transitions, and later tracker reconciliation.
- Apply `$code-hosting` for configured hosting discovery and authorized task PR/MR publication with agent attribution.
- Apply `$code-review` for code/change reviews and final verification of repository changes before implementation completion, including task-owned staged, unstaged, and untracked files.
- Apply `$pr-review` for requested PR/branch context and committed-change review through `$code-review`.
- Apply `$repository-workflow` for repository discovery, restore, build, test, formatting, application startup, configuration, packaging, Git operations, or handoff preparation.
- Apply `$avalonia-r3` for AXAML, bindings, view models, controls, navigation, reactive state, commands, subscriptions, UI-thread transitions, cancellation, ownership, or disposal.
- Apply `$domain-integrity-review` when behavior can affect business invariants, authorization, persistence, transactions, versioning, audit, files, interchange, backup, restore, or generated outputs.
- Apply `$code-testing-agent` whenever the user asks to add, generate, or expand tests.
- Apply `$modern-csharp-coding-standards` for non-trivial C# implementation or API design while preserving the repository's established architecture.
- Apply `$source-driven-development` when a decision depends on version-specific framework, library, runtime, or platform behavior.
- Combine skills when a change crosses their boundaries.

### Shared Selection Exceptions

- Use [the shared selection-exception policy](.agents/skills/autonomous-development/references/selection-exceptions.md) when a task filter is waived or an eligibility check consumes such a waiver. All skills use the same confirmed run-journal entries; an exception affects only its named task and filter and does not waive completion or authorization guards.

### Local Intake and Cloud Execution

- Use [the shared cloud handoff policy](.agents/skills/autonomous-development/references/cloud-handoff.md) only for an explicitly selected `local_intake_cloud` run. Obtain tasks from the configured provider through `$task-workflow` and the supported local computer/browser, then transfer the accepted batch and pinned skill bundle to a verified cloud environment. Discover the actual OS and capabilities; do not assume macOS or that local paths work remotely.
- Preserve manual collection scope, original human authority, one coordinator, and one execution owner per task. Verified cloud acceptance permits the mode's snapshot-based tracker checks, not arbitrary new tasks or stale Git/hosting checks. Actual tracker mutations always require live access. Keep required runtime state outside repositories and available independently of the local computer.

### Parallel Task Execution

- Follow [parallel-execution.md](.agents/skills/autonomous-development/references/parallel-execution.md) for concurrent independent tasks in an authorized autonomous run. Use isolated workers/workspaces, task-scoped waiting decisions, and a single journal writer; confirmations block only affected tasks and their dependents.

### Reasoning Effort and Token Use

- Keep analysis and verification proportionate to task complexity. Most PR/branch reviews need deep analysis; limited, low-risk changes may need less. This is not an instruction to change a runtime setting.
- Automatic effort selection is optional and cloud-launch-only. Follow `$reasoning-effort` for the token-use warning, `ask_each_chat` or remembered enabled/disabled preference, actual supported-level mapping, and launch verification. Missing consent leaves management disabled.
- Preserve local chat settings and running contexts. Assess planning and implementation independently without switching effort between phases in the same context or creating extra workers for that purpose.
- Never select or dispatch `ultra` automatically; require scoped direct-human permission under `$reasoning-effort`. A remembered preference or general run approval does not supply that permission. Isolated launch settings must leave the parent/default unchanged.
- Effort instructions are not runtime controls or exact token budgets. If controls or a reliable mapping are unavailable, retain existing settings, disclose the limitation, and continue otherwise authorized work.

### Language and Documentation

- Follow the language already established by the repository and the user's explicit request.
- When no convention exists, use English for code comments and developer-facing documentation.
- Write commit messages and pull request titles and descriptions in English.
- Keep terminology and identifiers consistent across code, tests, configuration, and documentation.
- Prefer self-explanatory code. Add comments only for intent, constraints, assumptions, tradeoffs, or non-obvious behavior.
- Update or remove comments when behavior changes so documentation does not become misleading.

### Architecture and Design

- Apply [the shared design principles](.agents/skills/code-review/references/design-principles.md) during development and review: SOLID, YAGNI, GRASP, DRY, KISS, and the related boundary and contract principles. Use concrete requirements and consequences to resolve tradeoffs.
- Keep responsibilities cohesive and boundaries explicit.
- Ask before making a meaningful architecture decision when several reasonable directions exist.
- Prefer composition over inheritance unless inheritance is clearly justified.
- Separate domain behavior from presentation, persistence, infrastructure, and framework mechanics.
- Depend on abstractions at boundaries when this materially improves testability or clarity.
- Keep public APIs deliberate, stable, and easy to understand.
- Avoid duplicated behavior, hidden side effects, unclear ownership, and oversized components.
- Follow existing naming and persistence conventions rather than introducing a parallel scheme.

### Working Method

- Inspect the current checkout and applicable instructions before editing.
- State assumptions and surface ambiguity or tradeoffs early.
- Prefer the smallest change that satisfies the request; do not add speculative flexibility.
- Keep edits surgical and preserve unrelated user changes, staging, and formatting.
- For tasks that do not require repository changes, keep deliverables and generated runtime files outside Git repositories and worktrees, including ignored directories. Do not stage or copy those files into a checkout.
- Remove only imports, variables, functions, files, or references made obsolete by the current change.
- Turn the request into observable success criteria and verify them with proportionate checks.
- For a bug, reproduce the failure when practical; for a behavior change, add or update focused tests.
- Commit, rewrite history, push, publish, create releases, or open pull requests only within scope explicitly authorized by the user, including instructions of an automation or skill the user explicitly invokes.
- Follow the [team Git conventions](.agents/skills/repository-workflow/references/git-workflow.md) when preparing branches, commit messages, history rewrites, and pull requests.

## Code Review Rules

- Apply [code-review](.agents/skills/code-review/SKILL.md) and its [review guidelines](.agents/skills/code-review/references/review-guidelines.md) for common review rules. Use [pr-review](.agents/skills/pr-review/SKILL.md) for PR/branch context; select the correct mode under [review-scope.md](.agents/skills/code-review/references/review-scope.md) instead of using a commit diff for pending working-copy changes.
- Follow its [fresh-reviewer policy](.agents/skills/code-review/SKILL.md#use-a-fresh-reviewer) when the implementation history is in context. Pass requirements and the precise code snapshot without the author's conversation or self-review conclusions; disclose when independent execution is unavailable.
- Require its [final-verification gate](.agents/skills/code-review/SKILL.md#require-final-verification-and-rework) before treating repository changes as complete or ready. Confirmed material defects return the solution to authorized implementation and independent re-review; unavailable verification leaves completion pending. Review-only requests remain read-only.
- Remain read-only unless the user requests fixes. Implementation requirements to add tests do not authorize edits during review. Publishing reviews, submitting GitHub approval, and merging require explicit user authorization, including authorization in an automation's instructions.
- Prioritize consequential correctness, security, compatibility, and data-integrity issues. Report concrete triggers, consequences, and evidence; separate optional suggestions and unrelated existing defects.
- State the review mode, agreed base, reviewed SHA or working-copy snapshot, scope and exclusions, validation results, and material gaps. Passing tests or an incomplete review must not be presented as proof of correctness or approval.

<!-- END ASV AGENT SKILLS -->
