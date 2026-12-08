---
id: 35
title: A board always keeps an Admin, even when member changes happen at the same time
artifact: intent
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-12-08
source: "#35"
---

# Intent: A board always keeps an Admin, even when member changes happen at the same time

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

Since spec #27, a board must always keep at least one Admin. Harmony refuses to remove the last Admin, to change the last Admin's role, and to remove a workspace member who is the only Admin of one of the workspace's boards. Each refusal works when requests arrive one after the other, but not when they arrive at the same time. Harmony checks "is there another Admin?" first and makes the change afterwards as a separate step. Two requests that arrive together can therefore both see another Admin and both go ahead. The board is then left with no Admin.

Example (from #35): a board has two Admins, A and B. A demotes B while B demotes A. Both requests see two Admins, both succeed, and the board has no Admin. After that, only a server administrator can manage the board's members.

Evidence: found in the review of #28 (spec #27) and filed as #35, by reading the code. No user has reported it yet. It needs two Admins acting within moments of each other, so it is rare. But when it happens, the board's team cannot manage their own board, and nothing tells anyone.

## Who is affected

- **Board Admins** who change members or roles while another Admin does the same.
- **Workspace creators** who remove members while a board Admin changes that board's members.
- **Board members** whose board ends up without an Admin: nobody on the board can add members or change roles.
- **Server administrators** of self-hosted installs, who must step in to fix such a board.

Nobody has to change how they work.

## Desired outcome

No combination of member changes leaves a board without an Admin, whatever their timing. When two changes compete and only one can go ahead, one succeeds. The other is refused with today's message ("last Admin", or "N boards would be left without an Admin") and changes nothing, exactly as if it had arrived second. Changes that do not compete behave as they do today.

The way Harmony enforces this rule is recorded as an architecture decision, so that later rules that count stored data before writing can follow it.

### Success measures

- An automated test starts each pair of competing changes at the same moment, on both SQL Server and PostgreSQL. It checks every pair below and always ends with at least one Admin on the board:
  - two Admins demote each other;
  - two Admins remove each other;
  - one Admin demotes the other while the other removes them;
  - a workspace member is removed from the workspace while a board Admin demotes or removes the board's other Admin;
  - the board's two Admins are removed from the workspace at the same time.
- The test triggers the timing on purpose. It does not depend on luck or on waits, and it passes on every run in CI.
- The existing last-Admin tests (FR-225, FR-234) and the refused-requests-change-nothing tests (FR-214) still pass unchanged.

## Scope

- **In scope:** the three changes that can take away a board's Admin: removing a board member, changing a board member's role, and removing a workspace member together with their board memberships. Both database providers. An ADR that records how this rule is enforced against concurrent requests.
- **Out of scope:**
  - Boards that already have no Admin. A server administrator can still manage them, as today. This is a possible follow-up.
  - The general unit of work and transaction convention for all commands, and the outbox. Those stay with R-23 (Reliable messaging and transactions), which may revise this feature's ADR.
  - Other rules that check stored data and then write in a separate step, for example "a board member must be a workspace member" (FR-224, FR-226) while that member is removed from the workspace. These can be filed separately.
  - Any change to the messages, response codes or client screens.

## Constraints

- It must work the same way on SQL Server and on PostgreSQL, the two providers Harmony supports (ADR 2026-11-25).
- A refused request changes nothing and sends no email or real-time message (spec #27, FR-214).
- Proof needs two requests running at the same time against a real database (the Docker-based integration or Api tests), with the timing made certain rather than left to chance.

## Affected systems

- Harmony Api: board member and workspace member changes.
- The Harmony database, on SQL Server and PostgreSQL.
- `Harmony.Infrastructure.IntegrationTests` and/or `Harmony.Api.IntegrationTests` (CI's Docker jobs).
- harmony-docs: no change expected, because user-visible behaviour does not change. To be confirmed at spec.

## Open questions

- [ ] Proposed approaches to evaluate in the spec (from #35): run the check and the change together so that no other change can slip in between them (a transaction at a strict enough isolation level, or a lock on the board's Admin rows); or make the change itself conditional ("remove or demote only if another Admin remains"). Choose one, and record it in the ADR - spec author, with chsakell
- [ ] Does the decision need a database schema change (and so a migration that self-hosters apply on upgrade)? - spec author, at spec review
- [ ] Should the similar "workspace member" race (FR-224/FR-226 against removing someone from the workspace) be filed as its own issue now? - chsakell
