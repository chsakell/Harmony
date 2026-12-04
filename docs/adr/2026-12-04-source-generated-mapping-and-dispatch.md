---
title: Harmony maps objects with Mapperly and dispatches requests with Mediator, two open-source libraries that generate their code at build time
status: accepted         # proposed | accepted | rejected | superseded | deprecated
date: 2026-12-04
deciders: chsakell
work-item: "#46"
supersedes:
superseded-by:
---

# Harmony maps objects with Mapperly and dispatches requests with Mediator, two open-source libraries that generate their code at build time

## Context

- **Both libraries went commercial.** AutoMapper 15 and later, and MediatR 13 and later, are commercially licensed. Harmony pinned their last open-source releases, AutoMapper 14.0.0 and MediatR 12.5.0 ([testing-strategy ADR](2026-11-26-testing-strategy.md), Context).
- **AutoMapper 14.0.0 has three high-severity advisories**: GHSA-rvv3-g6hj-g44x, GHSA-6vhm-j9h7-f9gh and GHSA-gpwp-5797-mjff. They are fixed only in the commercial releases. Every service and the browser client shipped the flaw, and the build reported 90 NU1903 warnings for it.
- **MediatR 12.5.0 will get no fixes.** Every request passes through it, including the board and workspace authorization step ([2026-11-30 ADR](2026-11-30-board-and-workspace-membership-authorization.md)).
- **Licence rule:** Harmony is open source (GPL-3.0) and self-hosted, so it uses only libraries with an OSI-approved licence. That rule is not written down in an ADR. A move of Harmony to MIT is possible, so a dependency must suit both licences.
- **No behaviour change:** every mapping must produce the same output, and every request must reach the same handler after the same authorization step. The browser client runs on WebAssembly, so what it ships must work there.

Spec: [#46](../features/46-replace-automapper/spec.md). Plan: [plan.md](../features/46-replace-automapper/plan.md).

## Decision

**Only OSI-licensed packages.** A package whose new releases leave an OSI licence is replaced, not upgraded. A pinned last open-source release is a stopgap with a roadmap item, not a resting state.

**Mapping: [Riok.Mapperly](https://github.com/riok/mapperly) 4.3.1** (Apache-2.0, a licence expression on the package).
- Each former AutoMapper profile is a static Mapperly mapper in the same project, so dependencies still point inward. No mapper is registered in dependency injection.
- `RequiredMappingStrategy.Target`: a destination member that nothing fills is a build error (RMG012). So is an ignore that names a member that does not exist (RMG004, RMG021); `src/Directory.Build.props` sets this. A member left unmapped on purpose is listed with `[MapperIgnoreTarget]`, so it is visible in code.
- AutoMapper's behaviour is kept where the output depends on it: a null source collection becomes an empty one, and the cyclic card, sprint, board and list graph uses reference handling. Tests recorded AutoMapper's output before it was removed.
- Mappings that nothing called were deleted, not ported (plan, Deviations log).

**Dispatch: [Mediator](https://github.com/martinothamar/Mediator) 3.0.2** (`Mediator.Abstractions` and `Mediator.SourceGenerator`, MIT). It lands in the second pull request of #46.
- Request and handler types keep their names and namespaces. Handlers return `ValueTask` instead of `Task`.
- Each dispatching host (the Api, Automations, the SourceControl host) registers the dispatcher once. Handlers and the authorization step live for one request scope, never as singletons. Mediator's default is singleton, which would carry one caller's database context and user into the next request.
- Only the Api runs the authorization step, as before. A request with no handler in its host fails the build or a unit test, not a call at run time.
- **Licence check (spec, Flagged concern 4):** Mediator's package declares its licence as a file, not a licence expression. The file's text is the MIT licence, the same as the repository's `LICENSE` (checked 2026-12-04). The testing-strategy ADR rejected another package partly for a file licence; here the file was read and accepted.

**Licence compatibility.** Apache-2.0 and MIT code can be used in a GPL-3.0 work. Both are permissive, so they also suit Harmony if it moves to MIT. Apache-2.0 asks that its licence and any NOTICE file go with redistributed copies.

**When to revisit.** Replace either library if it goes 12 months without a release, moves to a licence that is not OSI-approved, or gets an advisory with no fixed open-source release.

## Alternatives considered

| Option | Pros | Cons | Why not chosen |
|---|---|---|---|
| Keep AutoMapper 14.0.0 and MediatR 12.5.0 | No work | Three unfixed advisories; no fixes ever; 90 audit warnings hide new ones | Leaves the security exposure in every host and in the browser |
| Buy the commercial AutoMapper and MediatR licences | Smallest code change | Not OSI; self-hosting teams would need a licence too | Breaks the licence rule |
| Hand-written mapping methods | No dependency; full control | About 40 mappings to write and keep in step by hand; nothing reports a new destination member that is left unset | Mapperly generates the same plain code and turns a forgotten member into a build error |
| Mapster | Open source (MIT); close to AutoMapper's API | Runtime configuration by default; its code generation is a separate tool; unmapped members are not build errors | Weaker compile-time checks than Mapperly |
| An in-house dispatcher | No dependency | Handler discovery, pipeline steps and scoping to write, test and secure ourselves, on the path of every authorized request | More risk than a maintained, source-generated library |
| Wolverine | Open source (MIT); rich messaging | A messaging framework, much larger than request dispatch; different handler model | Out of proportion to the need and a larger migration |

## Consequences

- **Positive:** no NU1903 warning is left. Once both pull requests merge, no dependency is stuck at a last open-source release. Mapping and dispatch mistakes surface at build time. Neither library scans assemblies by reflection at startup, and the client stops scanning all loaded assemblies for mapping profiles.
- **Negative:** generated code is less flexible than AutoMapper's runtime conventions. Every unmapped member must be declared, and a `List<T>` member needs its own list method. Mediator's `ValueTask` handlers must be awaited exactly once. The client still ships `Riok.Mapperly.Abstractions` (20 KB compressed), which only carries attributes.
- **Follow-up work:** the second pull request of #46 replaces MediatR. Then the roadmap's R-14 row is set to `done`, and the 2026-11-30 ADR's "MediatR request pipeline" wording becomes "the request dispatcher's pipeline", without changing that decision.
