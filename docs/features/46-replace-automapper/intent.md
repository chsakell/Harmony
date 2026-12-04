---
id: 46
title: Replace AutoMapper and MediatR
artifact: intent
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-04   # first approved before MediatR moved into scope; re-approved the same day with MediatR in scope
created: 2026-12-04
source: "#46 (roadmap R-14)"
---

# Intent: Replace AutoMapper and MediatR

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

**Amended 2026-12-04 by chsakell:** MediatR also moves into scope. It is no longer only recorded as pinned. The change ships as two pull requests under this issue.

## Problem

Every Harmony build ships a library with known security flaws. The object-mapping library (AutoMapper 14.0.0) has three high-severity denial-of-service advisories: GHSA-rvv3-g6hj-g44x, GHSA-6vhm-j9h7-f9gh and GHSA-gpwp-5797-mjff. The fixes exist only in the commercially licensed releases (15.1.x and 16.x). Harmony is open source and self-hosted, so it can use only open-source libraries and cannot take those releases.

The request-dispatching library (MediatR) is in the same position. Version 12.5.0 is its last open-source release; versions 13 and later are commercial. It has no advisory today, but it will get no fixes. Every request in Harmony passes through it, including the board and workspace authorization check.

What it costs today:

- **Security exposure:** every service and the browser client ship the vulnerable mapper, and teams that self-host inherit it. The dispatcher has no supported upgrade path if a flaw is found.
- **Noisy builds:** 90 of the 675 build warnings are this one audit warning (NU1903). New audit findings are hard to spot among them.
- **A workaround to maintain:** the test projects suppress the three advisories so that warnings-as-errors can stay on.
- **An open decision:** the overview and the testing-strategy ADR both say that AutoMapper and MediatR are pinned at their last open-source releases. No ADR records the licence decision.

## Who is affected

- **Teams that self-host Harmony:** they stop inheriting a known-vulnerable dependency and one with no future fixes. They don't need to change anything.
- **Harmony contributors:** they write data conversions and request handlers the new way. Mistakes such as a missing handler or an unmapped field are caught when the code is built, not when it runs.
- **End users:** nothing they can see changes.

## Desired outcome

Harmony converts data between its layers with Mapperly, and dispatches requests with Mediator (martinothamar/Mediator). Both are free and open source, and both generate their code when the project is built. AutoMapper and MediatR are gone from the solution. Every screen, API response, broker message, stored record and access decision looks exactly as it does today.

### Success measures

- The build reports no NU1903 warning, and the test projects no longer suppress the three advisories.
- No project references AutoMapper or MediatR, and the central package lists contain neither.
- The existing mapping tests from R-01 still pass, with the same results, against the new mapper. The guard on unmapped fields becomes a build check that is at least as strict.
- The authorization rules from #27 still pass unchanged against the new dispatcher.
- All unit, integration and Api tests pass with the same expected results. Only the edits the spec allows are made: type names in stand-ins and the guard above.
- An ADR records the choice of both libraries and the licence decision behind them.

## Scope

- **In scope:**
  - Every mapping in the solution: the core Application layer, source control, infrastructure (users and roles), the Api, Automations, Notifications and the Blazor client.
  - Every request handler in the Api, Automations and SourceControl, and the authorization step that runs before the Api's handlers.
  - Removing both packages and the test-project suppressions.
  - Updating the Known issues entry in the architecture overview and the build-warning baseline.
  - The ADR.
- **Out of scope:**
  - Fixing other known defects that mappings expose, such as the unused card-created message mapping, beyond deleting mappings nobody uses.
  - Any change users can see, or any change to API, broker or gRPC contracts.
  - New dispatcher features, such as in-process notifications or more pipeline steps.
  - Reducing the code warnings that remain.

## Constraints

- **Licence:** only OSI-licensed libraries (testing-strategy ADR). The chosen replacements are Mapperly and Mediator, so this is not an open choice.
- **No behaviour change:** what each mapping produces must stay the same, including the members that are deliberately left unmapped today. Which requests are authorized and refused must stay the same. The R-01 mapping tests and the #27 authorization tests are the safety net and must not be weakened. Any check that only works with AutoMapper is replaced by one at least as strict.
- **Browser client:** the client runs in the browser (WebAssembly), so whatever it ships must work there.
- **Warnings:** the change must not add code warnings above the CI baseline (585).
- **Delivery:** two pull requests under this issue, each reviewed and merged on its own. The first replaces AutoMapper and closes the advisory. The second replaces MediatR.

## Affected systems

- **Projects:** the core Application and source-control layers, Infrastructure, Persistence, the Api, Automations, Notifications, SourceControl and the Blazor client.
- **Mapping today:** 8 mapping profiles, 41 mappings and about 70 mapping calls in 76 files.
- **Dispatching today:** about 100 request handlers, about 110 places that send a request, and one authorization step that runs before every handler.
- **Not involved:** no database, broker or external service, and no other team.

## Open questions

- [ ] Mapping tests from R-01 are written against AutoMapper's configuration. Should they be rewritten to test the same outcomes through the new mapper, while keeping the ratchet on unmapped members? Decide in the spec. (chsakell)
- [ ] The harmony-docs technology page never listed AutoMapper, so nothing there has to change. Should "CQRS MediatR" in its Patterns table become "CQRS Mediator", and should Mapperly be added? (chsakell)
