---
id: 46
title: Replace AutoMapper
artifact: intent
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-12-04
source: "#46 (roadmap R-14)"
---

# Intent: Replace AutoMapper

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

Every Harmony build ships a library with known security flaws. The object-mapping library (AutoMapper 14.0.0) has three high-severity denial-of-service advisories: GHSA-rvv3-g6hj-g44x, GHSA-6vhm-j9h7-f9gh and GHSA-gpwp-5797-mjff. The fixes exist only in the commercially licensed releases (15.1.x and 16.x). Harmony is open source and self-hosted, so it can use only open-source libraries and cannot take those releases.

What it costs today:

- **Security exposure:** every service and the browser client ship the vulnerable version, and teams that self-host inherit it.
- **Noisy builds:** 90 of the 675 build warnings are this one audit warning (NU1903). New audit findings are hard to spot among them.
- **A workaround to maintain:** the test projects suppress the three advisories so that warnings-as-errors can stay on.
- **An open decision:** the overview and the testing-strategy ADR both say that AutoMapper and MediatR are pinned at their last open-source releases. No ADR records the licence decision.

## Who is affected

- **Teams that self-host Harmony:** they stop inheriting a known-vulnerable dependency. They don't need to change anything.
- **Harmony contributors:** they write data conversions the new way. Conversion mistakes are caught when the code is built, not when it runs.
- **End users:** nothing they can see changes.

## Desired outcome

Harmony converts data between its layers with a free, open-source mapper that generates the conversion code when the project is built: Mapperly. AutoMapper is gone from the solution. Every screen, API response, broker message and stored record looks exactly as it does today.

### Success measures

- The build reports no NU1903 warning, and the test projects no longer suppress the three advisories.
- No project references AutoMapper, and the central package list no longer contains it.
- The existing mapping tests from R-01 still pass, with the same results, against the new mapper.
- All unit, integration and Api tests pass unchanged.
- An ADR records the mapper and licence decision, including why MediatR stays pinned at 12.5.0.

## Scope

- **In scope:**
  - Every mapping in the solution: the core Application layer, source control, infrastructure (users and roles), the Api, Automations and the Blazor client.
  - Removing the package and the test-project suppressions.
  - Updating the Known issues entry in the architecture overview and the build-warning baseline.
  - The ADR.
- **Out of scope:**
  - Replacing MediatR. The ADR records it as pinned at its last open-source release.
  - Fixing other known defects that mappings expose, such as the unused card-created message mapping, beyond deleting mappings nobody uses.
  - Any change users can see, or any change to API, broker or gRPC contracts.
  - Reducing the code warnings that remain.

## Constraints

- **Licence:** only OSI-licensed libraries (testing-strategy ADR). Mapperly is the chosen replacement, so this is not an open choice.
- **No behaviour change:** what each mapping produces, including the members that are deliberately left unmapped today, must stay the same. The R-01 mapping tests are the safety net and must not be weakened.
- **Browser client:** the client runs in the browser (WebAssembly), so its mapper must work there.
- **Warnings:** the change must not add code warnings above the CI baseline (585).
- **Size:** it must fit in one pull request.

## Affected systems

- **Projects:** the core Application and source-control layers, Infrastructure, Persistence, the Api, the Automations service and the Blazor client.
- **Today's usage:** 8 mapping profiles, 41 mappings and about 70 mapping calls in 76 files.
- **Not involved:** no database, broker or external service, and no other team.

## Open questions

- [ ] Should the ADR record any trigger for revisiting MediatR, such as a future advisory against 12.5.0? (chsakell)
- [ ] Mapping tests from R-01 are written against AutoMapper's configuration. Should they be rewritten to test the same outcomes through the new mapper, while keeping the ratchet on unmapped members? Decide in the spec. (chsakell)
- [ ] The harmony-docs technology page never listed AutoMapper, so nothing there has to change. Should Mapperly be added to its Patterns table? (chsakell)
