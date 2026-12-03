---
id: 44
title: Identity and token hardening
artifact: intent
status: draft            # draft | approved | superseded
owner: chsakell
approved-by:             # <name>, <YYYY-MM-DD> - filled in when the sdlc:intent-approved label is added
created: 2026-12-03
source: "#44 (roadmap R-11)"
---

# Intent: Identity and token hardening

> One page at most. Business language only: say what is wrong and what "better" looks like, not how to build it.

## Problem

Sign-in tokens are easier to forge, steal or reuse than they should be, and sign-in is open to password guessing. Since R-07 and R-08, every permission and board rule rests on the token, so a forged or stolen token bypasses all of them.

- **Forgery.** The key that signs tokens is published in the public repository and is the same in the shipped Production settings. Anyone can mint a token for any user, including an administrator, on any install that kept it. The server does not check who issued a token or who it is meant for.
- **Reuse.** A token stays valid for two days. A stolen token works for that long, and a user who loses a permission keeps it until the token expires. A deactivated user can keep renewing their session for up to seven days, because renewal never checks whether the account is still active.
- **Known accounts.** Every install creates `admin@harmony.com` (administrator) and `john@harmony.com` with the same password, which is published in the code. Unless an operator changed it, anyone can sign in as administrator.
- **Guessing.** Sign-in has no lockout and no rate limit. Passwords need only 6 characters. The error messages reveal whether an account exists, is inactive or is unconfirmed.
- **Rough edges.** When several requests find an expired token at once, the web client renews it several times in parallel, and the losers can sign the user out. A renewal sent with an expired or malformed token can answer with a server error.

## Who is affected

- **Self-hosting operators** must supply a signing key and, for a new production install, the first administrator's credentials. After the upgrade they must replace the published passwords. Everyone is signed out once when the key changes.
- **All users** get shorter sessions that renew without them noticing, stronger password rules when they set a new password, and a temporary lockout after repeated failed sign-ins.
- **Developers** keep the two demo accounts and a working local setup with no extra steps.

## Desired outcome

Only the install that owns a key can issue tokens that install accepts. A stolen token is useful for minutes, not days. No install accepts a published password. Password guessing is slow and tells the attacker nothing.

### Success measures

- The repository and the shipped settings contain no signing key and no production password. Outside Development, the Api refuses to start without a key.
- A token signed with the old published key, or carrying another issuer or audience, is refused.
- An access token lives for minutes (the spec sets the number). A deactivated user loses access within one access-token lifetime.
- A fresh production install has no account with a published password. On an upgraded install, signing in with the published password is refused outside Development.
- After a set number of failed attempts the account is locked for a while. The sign-in endpoint refuses callers that exceed its rate limit. An unknown account and a wrong password get the same answer.
- When parallel requests from the web client find an expired token, the client renews it once and the user stays signed in.
- On release, `harmony-docs` describes the default accounts and password, the new secrets and the upgrade steps. No page still tells production operators to sign in with a default user.

## Scope

- **In scope:**
  - The signing key from secrets, and rotating the published key.
  - Checking who issued a token and who it is for. Short access tokens, and renewal that checks the account.
  - Seeded accounts: in Development, both demo accounts as today. Elsewhere, one administrator, only when the operator configures its email and password. The published password is refused on upgraded installs.
  - Sign-in lockout, rate limiting, generic error messages, a stronger password policy for new and changed passwords, one renewal at a time in the web client, and the server error on renewal.
  - Upgrade notes for self-hosters. The `harmony-docs` pages are updated before the feature is done. In particular, they say which accounts exist in Development and with which password, how to configure the first administrator elsewhere, and how to replace the published password after the upgrade.
- **Out of scope:**
  - Service-to-service authentication (R-09).
  - Token checks in Automations, SourceControl and SignalR (R-10). They must adopt the same issuer, audience and key when they arrive.
  - Two-factor sign-in, external logins (Gmail, Facebook), changes to the password-reset email flow, and moving tokens out of browser storage.

## Constraints

- **Security, high-risk:** the tech lead approves every gate (`sdlc:high-risk`).
- **Hosting:** secrets must work under Aspire, Docker Compose and Kubernetes, the way database passwords already do. Nothing secret is committed.
- **Self-hosted upgrades:** no data loss, both database providers (SQL Server and PostgreSQL), and clear steps in the upgrade notes. A single forced sign-out at upgrade is acceptable.
- Existing passwords keep working until changed. The only exception is the published default password outside Development.
- The authorization matrix and the role rules from R-04, R-07 and R-08 must stay green.

## Affected systems

- Core API: sign-in, token renewal, registration and password change, and its startup configuration and seeding.
- Blazor web client: sign-in and token renewal.
- Aspire AppHost, Docker Compose and Kubernetes configuration (new secrets).
- `harmony-docs` (separate repository): `configuration/before-running.md`, `configuration/aspire.md` (which tells readers to "sign in with one of the default users" but names neither the accounts nor the password), `configuration/deployment.md` and the Docker pages under `configuration/docker`, plus any page the spec finds that covers signing in.

## Open questions

- [ ] How long should access tokens and renewals last, and should a renewal extend the session? - chsakell (spec)
- [ ] The lockout threshold and duration, and whether the rate limit applies per caller address or per account. Proposed approach to evaluate in the spec: the rate limit in the Api or in the gateway. - chsakell (spec)
- [ ] Should "inactive" and "email not confirmed" still be shown, but only after a correct password? - chsakell
- [ ] Each user has one renewal token today, so signing in on a second device ends renewal on the first. Keep this, or allow several sessions? - chsakell
- [ ] Should Development generate its key automatically (like the Aspire database passwords), or keep a development-only key in the development settings? - chsakell (spec)
