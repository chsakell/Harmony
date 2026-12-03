---
title: The Api issues short-lived HS256 access tokens, signed with a key from secrets, and renews them through hashed per-device sessions
status: proposed         # proposed | accepted | rejected | superseded | deprecated
date: 2026-12-03
deciders: chsakell
work-item: "#44"
supersedes:
superseded-by:
---

# The Api issues short-lived HS256 access tokens, signed with a key from secrets, and renews them through hashed per-device sessions

## Context

Since R-07 and R-08 every permission and board rule rests on the access token ([ADR 2026-11-27](2026-11-27-api-authorization-model.md), [ADR 2026-11-30](2026-11-30-board-and-workspace-membership-authorization.md)). Up to release 3.0.0 the token is easy to forge and reuse ([intent #44](../features/44-identity-token-hardening/intent.md), [spec #44](../features/44-identity-token-hardening/spec.md)):

- The HS256 key (`AppConfiguration:Secret`) is committed, also in `appsettings.Production.json`. Issuer and audience are not checked. Anyone can mint an administrator's token for any install that kept the key.
- Access tokens live two days. Each user has one plain-text refresh token on the user row, valid seven days. Renewal does not check whether the account is still active. A second device ends the first device's renewal.
- Sign-in has no lockout or rate limit. Behind the Ocelot gateway every caller shares the gateway's address, and the Api's own port is also reachable (Compose, Kubernetes).

The forces: Harmony is self-hosted, so the setup must work the same way under Aspire, Compose and Kubernetes, with secrets supplied the way database passwords already are and nothing secret committed. A single forced sign-out at upgrade is acceptable; data loss is not. R-10 (token checks in Automations, SourceControl and SignalR) will adopt whatever is decided here. R-09 (service-to-service authentication) is a separate decision and is not made here.

No `dotnet-instructions` standard is installed, so nothing here departs from one. The token rules follow RFC 8725 (JWT Best Current Practices).

## Decision

User logins use **stateless, short-lived access tokens** and **server-side, per-device renewal sessions**:

1. **Signing.** Access tokens are JWTs signed with HMAC SHA-256 using `IdentityConfiguration:SigningKey`. The key comes only from secrets: generated and persisted by the Aspire AppHost, `.env` in Compose, `harmony-secrets` in Kubernetes. Outside Development the Api refuses to start without it. In every environment it refuses a key under 32 bytes or the published key (recognised by its SHA-256 hash, so the value is not committed again). A bare Development run without a key uses a random key per start. `AppConfiguration:Secret` is ignored.
2. **Validation.** Every token must carry `IdentityConfiguration:Issuer` and `IdentityConfiguration:Audience`. Only HS256 is accepted, and clock skew is zero. Any token that fails validation gets 401, never 500.
3. **Lifetime.** Access tokens live `AccessTokenMinutes` (default 15). Each renewal re-reads the user's roles and permissions. The token is never checked against the database per request, so revocation takes effect within one access-token lifetime.
4. **Sessions.** Each sign-in starts a session on its own row: user, SHA-256 hash of the current renewal token (256 random bits), started, last used, idle expiry and absolute expiry. The renewal token rotates on every renewal, and its previous value is refused. A session ends after `SessionIdleDays` (default 7, renewal extends it) or `SessionAbsoluteDays` (default 30, never extended), when the account is inactive or gone, or when a new sign-in exceeds `MaxSessionsPerUser` (default 10, least recently used ends). The single `RefreshToken` column is cleared and no longer used.
5. **Sign-in abuse.** The Api enforces both limits itself, not the gateway: a fixed-window rate limit per client address (default 10 per minute), and an ASP.NET Identity lockout per account (default 5 failures, 15 minutes). The client address comes from `X-Forwarded-For`, believed only from `IdentityConfiguration:TrustedProxies`. That list is loopback by default, and Compose and Kubernetes set their own service network. The gateway appends the caller's address. Counters are in memory per Api instance.
6. **The contract R-10 inherits.** A service that validates user tokens uses the same algorithm, key, issuer, audience and zero skew. HS256 is kept for now. Before R-10 gives another service the key, R-10 either accepts that every validating service can also mint tokens or supersedes this ADR with an asymmetric algorithm (spec #44, Flagged concern 1).

All numbers are settings with enforced ranges (spec #44, Configuration contract).

## Alternatives considered

| Option | Pros | Cons | Why not chosen |
|---|---|---|---|
| Asymmetric signing (RS256 or ES256) now | Only the Api can mint; other services verify with a public key | Operators handle a key pair per host. No other service validates tokens before R-10. | It protects against a risk that starts with R-10, where it can be decided. Switching later costs one more forced sign-out. |
| Opaque reference tokens checked against the database on every request | Instant revocation | A database read on every request. Every other service would have to call the Api to check a token. | Too costly in load and coupling. A 15-minute window is acceptable. |
| An external identity provider (OpenIddict, Duende IdentityServer, Keycloak) | Standard OAuth 2.0 / OIDC, with key rotation and sessions built in | A new component, or licensing (Duende), for every self-hoster. It would replace the existing sign-in and client flows. | Out of proportion for R-11. It may return with external logins or two-factor sign-in. |
| Keep one refresh token per user and only shorten the lifetimes | Smallest change, no new table | A second device still signs out the first. The renewal token stays in plain text. Short tokens make the parallel-renewal race frequent. | It fails the intent's success measures and the decision on several sessions. |
| Rate limiting in the Ocelot gateway | One place for every service | Ocelot's limiter keys on a client-supplied header. The Api's port can be reached without the gateway. | It can be bypassed. The Api must protect itself, as with authorization in ADR 2026-11-27. |
| A committed development-only key | Tokens survive restarts in a bare `dotnet run` | A committed key gets copied into production, which is how the published key spread. | Aspire already generates and keeps a key, and a bare run tolerates a sign-in per restart. |

## Consequences

- **Positive:**
  - Only an install that holds its key can issue tokens it accepts. The published key and any token for another issuer or audience are refused.
  - A stolen access token works for at most 15 minutes. Lost permissions and deactivated accounts take effect within one lifetime, and a database leak exposes no usable renewal token.
  - Users can stay signed in on up to 10 devices, and signing in on one device does not sign out another.
  - R-10 inherits a fixed, documented token contract.
- **Negative:**
  - Every user signs in once at upgrade, because the key changes.
  - Revocation is not instant. There is no server-side sign-out, and a rotated renewal token that is used again does not end the session (spec #44, Out of scope).
  - HS256 means any future validator can also mint tokens (point 6).
  - Rate-limit counters are per instance, so N replicas allow N times the limit. A trusted network can claim any address and so evade the per-address limit, but lockout still applies per account.
  - Anyone who knows an email can keep that account locked. Existing sessions keep renewing.
- **Follow-up work:**
  - R-10: adopt this contract, or supersede this ADR with asymmetric signing before another service holds the key.
  - Drop the `RefreshToken` and `RefreshTokenExpiryTime` columns in a later release. They are kept so that a rollback works.
  - Use Redis-backed rate-limit counters when the Api runs more than one replica.
  - Roadmap candidates: a sign-out endpoint, ending sessions on password change, and detecting reuse of a rotated renewal token.
