---
id: 44
title: Identity and token hardening
artifact: spec
status: approved            # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-03
created: 2026-12-03
intent: ./intent.md
---

# Spec: Identity and token hardening

## Summary

The Api stops accepting tokens that anyone could mint with the published key, issues short access tokens renewed through per-device sessions, never ships an account with a published password outside Development, and makes password guessing slow and uninformative. The web client renews tokens once at a time and quietly. Operators get a required signing key, an optional first administrator, and upgrade notes in `harmony-docs`. The problem and its business case are in [intent.md](./intent.md).

This is a `sdlc:high-risk` change (intent, Constraints): the tech lead approves every gate.

Requirement IDs start at 301 so their test traits do not collide with the IDs already used by #22 (`FR-0xx`), #25 (`FR-1xx`) and #27 (`FR-2xx`) in the same test projects. IDs from FR-352 were added after the reader test and belong to the story named in their row.

**Terms used in this spec**

- **Access token:** the signed token the client sends on every request (`Authorization: Bearer`).
- **Signed by this install:** an access token whose signature, algorithm (HS256), issuer and audience are valid for this Api's settings.
- **Session:** what one sign-in starts on one device. It holds one current renewal token, records when it started and when it was last used (its sign-in or its latest renewal), and ends when it expires, is replaced (cap) or its account is deactivated.
- **Renewal token:** the opaque value the client exchanges for a new access token (`RefreshToken` in today's contract).
- **Renewal:** `POST api/identity/token/refresh`.
- **Published key:** the value of `AppConfiguration:Secret` committed in `appsettings.json` and `appsettings.Production.json` up to release 3.0.0.
- **Published password:** `UserConstants.DefaultPassword`, the password of the seeded accounts up to release 3.0.0.
- **Demo accounts:** `admin@harmony.com` (Administrator) and `john@harmony.com` (Basic).
- **Upgraded install:** a Harmony database first created by release 3.0.0 or earlier, so it may hold the demo accounts with the published password.
- **Development:** the ASP.NET Core environment named `Development`. Every other name (Production, Staging, `Testing` in the Api tests) is "outside Development".
- **Registered permission:** every permission in `Permissions.GetRegisteredPermissions()`, as the seeder uses today.
- **Anonymous endpoints:** the six REST endpoints marked anonymous today: `POST api/identity/token`, `POST api/identity/token/refresh`, `POST api/identity/user`, `GET api/identity/user/confirm-email`, `POST api/identity/user/forgot-password`, `POST api/identity/user/reset-password`.
- **Client address:** the caller's IP address as defined in FR-331. **Trusted proxy:** an address inside a network listed in `IdentityConfiguration:TrustedProxies`.
- **Fixed window:** consecutive one-minute windows per client address, the first starting at that address's first sign-in request.
- **Generic sign-in failure:** the message in FR-335.
- **Client storage:** the browser local storage where the client keeps its tokens today. **Start page:** the client's `/` route.
- **R-04, R-07 to R-10:** items of [docs/roadmap.md](../../roadmap.md) (R-07 is #25, R-08 is #27).

**Success measures (intent) mapped to requirements**

| Intent success measure | Requirements |
|---|---|
| No signing key or production password in the repository or shipped settings; outside Development the Api refuses to start without a key | FR-301, FR-302, FR-352, FR-308, FR-312, FR-350, FR-351 |
| A token signed with the published key, or with another issuer or audience, is refused | FR-352, FR-305, FR-306 |
| Access token lives for minutes; a deactivated user loses access within one access-token lifetime | FR-320, FR-326 |
| No fresh production install has a published-password account; on upgraded installs the published password is refused outside Development | FR-312, FR-316, FR-317 |
| Lockout after repeated failures; rate limit on sign-in; same answer for unknown account and wrong password | FR-330 to FR-335, NFR-304 |
| Parallel requests renew once and the user stays signed in | FR-340, FR-341, FR-358, NFR-310 |
| `harmony-docs` describes accounts, secrets and upgrade steps; no page tells production operators to sign in with a default user | NFR-309 |

## User stories

Stories are ordered by priority. Each one can be built, tested and demonstrated on its own. US3 and US5 should ship in the same release: short tokens without single-flight renewal make the client's existing race frequent.

### US1 - Only this install can issue tokens it accepts (P1)

As a self-hosting operator, I want the Api to accept only tokens signed with my own secret key and addressed to Harmony, so that nobody can forge a login, including an administrator's, with the key published in the repository.

- **Why this priority:** a forged token bypasses every permission and board rule from R-04, R-07 and R-08. This is the largest exposure and is useful alone.
- **Independent test:** start the Api outside Development without a key (it stops), then with a key; send tokens signed with the published key, with another issuer, with another audience and with `alg: none`; each gets 401, and a token issued by the Api's own sign-in works.

### US2 - No install accepts a published password (P2)

As a self-hosting operator, I want a production install to have no account with a published password, and to create my first administrator from my own secret settings, so that nobody can sign in with credentials copied from the code.

- **Why this priority:** today anyone can sign in as administrator on an install that kept the default; useful alone even with long-lived tokens.
- **Independent test:** start a fresh database outside Development without `InitialAdministrator` (no account exists), then with it (one administrator exists); on an upgraded install, sign in as `admin@harmony.com` with the published password outside Development (refused) and in Development (accepted).

### US3 - A stolen token is useful for minutes (P3)

As a user, I want short access tokens that renew without me noticing, with one session per device, so that a stolen access token stops working within minutes, a lost permission or a deactivation takes effect quickly, and signing in on my phone does not sign me out of my laptop.

- **Why this priority:** shrinks the window of a stolen token and of stale permissions (#25 Flagged concern 4); depends on nothing else.
- **Independent test:** sign in twice as the same user (two sessions); both renew; an access token is refused after 15 minutes; after deactivating the account, the next renewal is refused.

### US4 - Password guessing is slow and tells the attacker nothing (P4)

As a user, I want my account locked for a while after repeated wrong passwords, sign-in rate-limited per caller, identical answers for unknown accounts and wrong passwords, and stronger new passwords, so that guessing my password is impractical.

- **Why this priority:** independent hardening of the sign-in endpoint; most valuable once US2 removes the known passwords.
- **Independent test:** five wrong passwords lock an account for 15 minutes; the eleventh sign-in request in one fixed window from one address gets 429; an unknown email and a wrong password get identical answers; registering with an 11-character password is refused.

### US5 - The web client renews once and quietly (P5)

As a user of the web client, I want an expired token renewed once, without a message, even when many requests need it at the same moment, so that I am not signed out by the client racing itself.

- **Why this priority:** short tokens (US3) turn today's rare race into a frequent one.
- **Independent test:** with an access token one minute from expiry, the board page fires its parallel requests; exactly one renewal request is sent, every request succeeds, no message appears.

## Functional requirements

The Api is `Harmony.Api`; the client is the Blazor WebAssembly client (`Harmony.Client`, `Harmony.Client.Infrastructure`); the gateway is `Harmony.ApiGateway`. Setting names, defaults and ranges are in the [configuration contract](#configuration-contract). Logging of these events is NFR-308.

| ID | Requirement | Story |
|---|---|---|
| FR-301 | While the environment is outside Development, if `IdentityConfiguration:SigningKey` is missing or empty, then the Api shall stop at startup, before it accepts requests, with an error that names `IdentityConfiguration:SigningKey`. | US1 |
| FR-302 | If `IdentityConfiguration:SigningKey` is shorter than 32 bytes in UTF-8, then the Api shall stop at startup with an error that names the setting and the 32-byte minimum, in every environment, without writing the key's value anywhere. | US1 |
| FR-352 | If `IdentityConfiguration:SigningKey` equals the published key, then the Api shall stop at startup with an error that names the setting and says it is the published key, in every environment, without writing the key's value anywhere. | US1 |
| FR-303 | While the environment is Development, if `IdentityConfiguration:SigningKey` is missing or empty, then the Api shall sign and validate with a random 64-byte key generated at startup. | US1 |
| FR-304 | The Aspire AppHost shall generate a signing key of at least 64 characters on first run, keep it in its user secrets as `Parameters:jwt-signing-key`, and pass it to the Api as `IdentityConfiguration__SigningKey`. | US1 |
| FR-305 | When the Api issues an access token, the Api shall set its issuer to `IdentityConfiguration:Issuer` and its audience to `IdentityConfiguration:Audience`, and sign it with HMAC SHA-256. | US1 |
| FR-306 | If a request to an endpoint that requires login carries a bearer token that is not well formed, or whose signature, algorithm (anything but HS256, including `none`), issuer or audience does not match, then the Api shall answer 401 with `["You are not Authorized."]`, also when the token is expired as well. | US1 |
| FR-353 | When the Api refuses a token for any reason, the Api shall include no exception type, message or stack trace in the response, in Debug and Release builds alike. | US1 |
| FR-307 | When an anonymous endpoint receives a request with an invalid or expired bearer token, the Api shall handle the request as anonymous and write only that endpoint's response. | US1 |
| FR-308 | The repository's `src/**/appsettings*.json`, `docker-compose*.yml`, `.env.example` and `.k8s/**` files shall contain no value for the signing key (`IdentityConfiguration:SigningKey`, `AppConfiguration:Secret`, `HARMONY_JWT_SIGNING_KEY`, `jwt-signing-key`). | US1 |
| FR-309 | If `AppConfiguration:Secret` is set at startup, then the Api shall ignore it. | US1 |
| FR-310 | When the Api starts, in every environment, the Api shall create the `Administrator` and `Basic` roles if missing and give `Administrator` every registered permission. | US2 |
| FR-311 | While the environment is Development, when the Api starts and a demo account is missing, the Api shall create it with the published password, as today, without applying the password policy (`admin@harmony.com` as Administrator, `john@harmony.com` as Basic). | US2 |
| FR-312 | While the environment is outside Development, the Api shall create no account with the published password, and shall create a demo account only when `InitialAdministrator:Email` names it (FR-313). | US2 |
| FR-313 | While the environment is outside Development, when the Api starts with `InitialAdministrator:Email` and `InitialAdministrator:Password` both set and no account has that email, the Api shall create an account with that email as both email and username, first name `Harmony`, last name `Administrator`, no phone number, active and email-confirmed, with that password, in the `Administrator` role. | US2 |
| FR-314 | While the environment is outside Development, when the Api starts with `InitialAdministrator` set and the account with that email has the published password, the Api shall replace that password with `InitialAdministrator:Password` and change nothing else on the account; an account with any other password is left unchanged. | US2 |
| FR-315 | While the environment is outside Development, if only one of `InitialAdministrator:Email` and `InitialAdministrator:Password` is set, or the password breaks the password policy (FR-337, FR-338, FR-357), then the Api shall stop at startup with an error that names the setting and the rule broken, without writing the password anywhere. In Development, `InitialAdministrator` is ignored. | US2 |
| FR-316 | While the environment is outside Development, when a sign-in request's password is the published password, the Api shall answer with the generic sign-in failure and count a failed attempt on the account if it exists. | US2 |
| FR-317 | While the environment is outside Development, when the Api starts and a demo account still has the published password after FR-314 has run, the Api shall log a Warning with that account's user ID telling the operator to set `InitialAdministrator` to that email or remove the account. | US2 |
| FR-320 | When the Api issues an access token, the Api shall set it to expire `IdentityConfiguration:AccessTokenMinutes` minutes later. | US3 |
| FR-354 | If an `IdentityConfiguration` number is outside its range in the configuration contract, `SessionIdleDays` is greater than `SessionAbsoluteDays`, or a `TrustedProxies` entry is not an IP address or CIDR network, then the Api shall stop at startup with an error that names the setting. | US3 |
| FR-321 | When a user signs in, the Api shall start a new session and return a renewal token for it, leaving the user's other sessions valid. | US3 |
| FR-322 | When a user signs in, the Api shall first delete the user's expired sessions and then, if `IdentityConfiguration:MaxSessionsPerUser` sessions remain, end the one used least recently. | US3 |
| FR-323 | When a renewal request carries a session's current renewal token and an access token for the same user signed by this install (its expiry ignored), the Api shall return a new access token with the user's current roles and permissions and a new renewal token. | US3 |
| FR-355 | When a session has been renewed, the Api shall refuse the session's previous renewal token. | US3 |
| FR-324 | If a session was last used more than `IdentityConfiguration:SessionIdleDays` days ago, then the Api shall refuse its renewal and end it. | US3 |
| FR-325 | If a session started more than `IdentityConfiguration:SessionAbsoluteDays` days ago, then the Api shall refuse its renewal and end it. | US3 |
| FR-326 | If a renewal request's account is inactive or no longer exists, then the Api shall refuse the renewal and end the session. A locked account or an unconfirmed email does not stop renewal. | US3 |
| FR-327 | If a renewal request is refused for any reason, including a missing, malformed, wrongly signed or other user's access token and an unknown renewal token, then the Api shall answer 200 with `Succeeded: false` and `["Invalid Client Token."]`, never a 5xx status. | US3 |
| FR-328 | When the Api starts, the Api shall delete every session that is past its idle or absolute expiry. | US3 |
| FR-330 | When a client address has sent `IdentityConfiguration:SignInRequestsPerMinute` sign-in requests in its current fixed window, the Api shall answer its further sign-in requests in that window with 429, a `Retry-After` header in whole seconds until the window ends, and `["Too many sign-in attempts. Try again later."]`, without checking the credentials or counting a failed attempt. | US4 |
| FR-331 | When the Api determines a client address, the Api shall start from the connection's remote address and, while that address is a trusted proxy, move to the next address from the right in `X-Forwarded-For`; the first address that is not a trusted proxy is the client address. | US4 |
| FR-332 | When the gateway forwards a request to the Api, the gateway shall append the address the request came from to `X-Forwarded-For`. | US4 |
| FR-333 | When an account reaches `IdentityConfiguration:LockoutAttempts` consecutive failed sign-ins, the Api shall lock it for `IdentityConfiguration:LockoutMinutes` minutes and reset its failed count to 0, whatever the account's stored lockout flag. | US4 |
| FR-334 | While an account is locked, when someone signs in to it, the Api shall answer with the generic sign-in failure without counting a failed attempt and without extending the lock. | US4 |
| FR-335 | When a sign-in names an unknown account, gives a wrong password, or names a locked account, the Api shall answer 200 with `Succeeded: false` and the same body: `["The email or password is incorrect, or the account is temporarily locked after too many failed attempts."]`. | US4 |
| FR-356 | When a sign-in gives the correct password for an account that is not locked, the Api shall reset its failed count to 0. | US4 |
| FR-336 | When a sign-in gives the correct password for an account that is not locked, the Api shall answer `["User Not Active. Please contact the administrator."]` if the account is inactive, `["E-Mail not confirmed."]` if it is active but its email is not confirmed, and tokens otherwise. | US4 |
| FR-337 | When a user registers, changes or resets a password, the Api shall refuse a password shorter than 12 or longer than 128 characters (counted as .NET string length) and shall impose no rule on character classes. | US4 |
| FR-338 | When a user registers, changes or resets a password, the Api shall refuse the published password. | US4 |
| FR-357 | When a user registers, changes or resets a password, the Api shall refuse a password equal to the account's email or username, ignoring case. | US4 |
| FR-339 | When a user signs in with an existing password that breaks FR-337, FR-338 or FR-357, the Api shall accept it, except for the published password outside Development (FR-316). | US4 |
| FR-344 | When sign-in answers 429, the client shall show the response's message on the sign-in page. | US4 |
| FR-345 | When a user types a new password in the client's register, change-password or reset-password form, the client shall require 12 to 128 characters before sending it. | US4 |
| FR-358 | When the client sends a request other than sign-in or renewal while its access token expires within one minute or has expired, the client shall renew first (today's trigger, kept). | US5 |
| FR-340 | When several requests in the client need a renewal at the same time, the client shall send one renewal request and give its result to every waiting request. | US5 |
| FR-341 | If a renewal is refused, then the client shall re-read client storage up to 3 times, 500 ms apart, and if it then holds a renewal token different from the one it sent, use the stored tokens and stay signed in. | US5 |
| FR-342 | If a renewal is refused and FR-341 finds no newer tokens, then the client shall sign the user out once, show `You are Logged Out.` once, and open the start page, however many requests were waiting. | US5 |
| FR-343 | When a renewal succeeds, the client shall show no message. | US5 |
| FR-350 | When `docker compose up` runs, Compose shall run the Api as Production, pass `HARMONY_JWT_SIGNING_KEY` as its signing key, stop with a message naming `HARMONY_JWT_SIGNING_KEY` if it is unset, set `TrustedProxies` to the gateway's fixed address on the Compose network, and pass `HARMONY_ADMIN_EMAIL` and `HARMONY_ADMIN_PASSWORD` when they are set. | US1 |
| FR-351 | When the Kubernetes overlays are applied, Kubernetes shall run the Api as Production with its signing key from the required `harmony-secrets` key `jwt-signing-key` (absent from the committed `secrets.env`), `TrustedProxies` set to the cluster's pod network, and `InitialAdministrator` from the optional keys `admin-email` and `admin-password`. | US1 |

### Acceptance scenarios

- **FR-301** - Given environment `Production` and no signing key, when the Api starts, then it exits before listening and the log names `IdentityConfiguration:SigningKey`.
- **FR-302** - Given a 31-byte key, when the Api starts in Development or Production, then it stops and the error names the setting and the 32-byte minimum, without the key.
- **FR-352** - Given the published key, when the Api starts in Development or Production, then it stops and the error says the key is the published one, without the key.
- **FR-303** - Given Development and no key, when the Api starts, then sign-in works, and a token issued before a restart gets 401 after it.
- **FR-304** - Given a fresh AppHost user-secrets store, when the AppHost runs, then `Parameters:jwt-signing-key` holds a value of at least 64 characters and the Api's `IdentityConfiguration__SigningKey` equals it; on the next run the value is unchanged.
- **FR-305** - Given a successful sign-in, when the access token is decoded, then `iss` equals `IdentityConfiguration:Issuer`, `aud` equals `IdentityConfiguration:Audience` and `alg` is `HS256`.
- **FR-306** - Given tokens (a) signed with the published key, (b) with another issuer, (c) with another audience, (d) with `alg: none`, (e) truncated, (f) expired and signed with another key, when each calls `GET api/identity/account`, then each gets 401 `["You are not Authorized."]`.
- **FR-353** - Given each token of FR-306 and an expired valid token, when each calls `GET api/identity/account` on a Debug build, then no response body contains an exception type name, `Exception` or ` at ` stack frames.
- **FR-307** - Given an expired access token in the `Authorization` header, when `POST api/identity/token/refresh` is sent with valid renewal data, then the response is one well-formed renewal answer (FR-323) and no 401 body precedes it.
- **FR-308** - Given the repository, when a test scans the files named in FR-308, then none sets any of the four names to a non-empty value.
- **FR-309** - Given `AppConfiguration:Secret` and a valid `IdentityConfiguration:SigningKey`, when the Api starts, then a token signed with the `AppConfiguration:Secret` value gets 401.
- **FR-310** - Given an empty database outside Development, when the Api starts, then both roles exist and `Administrator` holds every registered permission.
- **FR-311** - Given an empty database in Development, when the Api starts, then both demo accounts exist and sign in with the published password.
- **FR-312** - Given an empty database outside Development and no `InitialAdministrator`, when the Api starts, then no account exists.
- **FR-313** - Given an empty database outside Development and `InitialAdministrator` set, when the Api starts, then exactly one account exists, with the stated fields, in `Administrator`, and it signs in with the configured password; a second start creates nothing.
- **FR-314** - Given an upgraded install where `admin@harmony.com` has the published password and `InitialAdministrator:Email` is `admin@harmony.com`, when the Api starts, then that account signs in with the configured password and not the published one, and its roles are unchanged. Given the account has another password, then nothing changes.
- **FR-315** - Given only `InitialAdministrator:Email`, or a 10-character `InitialAdministrator:Password`, when the Api starts outside Development, then it stops and the error names the setting, without the password. Given the same in Development, then the Api starts.
- **FR-316** - Given an upgraded install outside Development, when `admin@harmony.com` signs in with the published password, then the answer is the generic sign-in failure and the account's failed count rises by one. Given Development, then the same sign-in succeeds.
- **FR-317** - Given an upgraded install outside Development where `john@harmony.com` has the published password and `InitialAdministrator` names `admin@harmony.com`, when the Api starts, then one Warning names `john@harmony.com`'s user ID and none names `admin@harmony.com`'s.
- **FR-320** - Given the default settings, when a user signs in, then `exp` minus `iat` is 900 seconds, and the token gets 401 `["The Token is expired."]` after it expires.
- **FR-354** - Given `AccessTokenMinutes` 61, `SessionIdleDays` 40 with `SessionAbsoluteDays` 30, or `TrustedProxies` `10.0.0.0/33`, when the Api starts, then it stops and names that setting. Given `AccessTokenMinutes` 5 or 60, then it starts.
- **FR-321** - Given a user signed in on device A, when they sign in on device B, then both renewal tokens renew.
- **FR-322** - Given a user with 10 sessions of which one has expired, when they sign in, then they have 10 sessions and none was ended for the cap. Given 10 live sessions, then the least recently used one's renewal is refused and the other 10 renew.
- **FR-323** - Given a session, when it renews after a permission was granted and another removed, then the new access token carries the granted one and not the removed one, and a new renewal token is returned.
- **FR-355** - Given a session that has renewed once, when the previous renewal token is sent again, then it is refused (FR-327) and the current one still renews.
- **FR-324** - Given a session last used 7 days and 1 minute ago, when it renews, then it is refused, and a later renewal with the same token is refused too.
- **FR-325** - Given a session started 30 days and 1 minute ago and renewed every day, when it renews, then it is refused.
- **FR-326** - Given a signed-in user whose account is then set inactive, when the client renews, then the renewal is refused, and the user's last access token stops working at its expiry (at most 15 minutes after the change). Given a locked account, then renewal succeeds.
- **FR-327** - Given renewal requests with (a) no body, (b) a malformed access token, (c) a token signed with another key, (d) another user's access token, (e) an unknown renewal token, when each is sent, then each answers 200 `["Invalid Client Token."]`.
- **FR-328** - Given a session whose idle expiry has passed and whose user never signs in again, when the Api restarts, then the session no longer exists.
- **FR-330** - Given 10 sign-in requests from one address in its current window, when the 11th arrives, then it gets 429 with `Retry-After` between 1 and 60, and the account's failed count is unchanged; a request from another address is handled normally.
- **FR-331** - Given `TrustedProxies` contains the gateway's network and a connection from the gateway with `X-Forwarded-For: 198.51.100.9, 203.0.113.7`, when the limit is reached, then only 203.0.113.7 is refused. Given a connection from an untrusted address sending `X-Forwarded-For`, then the header is ignored and the connection's address is used.
- **FR-332** - Given a sign-in sent through the gateway from address X with no `X-Forwarded-For`, when it reaches the Api, then `X-Forwarded-For` is X; with `X-Forwarded-For: Y`, then it is `Y, X`.
- **FR-333** - Given an account with 4 failed sign-ins, also one created before the upgrade, when the 5th fails, then the account is locked for 15 minutes and its failed count is 0.
- **FR-334** - Given a locked account, when the correct password is given, then the answer is the generic sign-in failure, the failed count is unchanged, and the lock still ends at its original time.
- **FR-335** - Given an unknown email, a known email with a wrong password, and a locked account, when each signs in, then the three status codes and response bodies are identical.
- **FR-356** - Given an account with 3 failed attempts, when its correct password is given, then its failed count is 0, also when the account is inactive.
- **FR-336** - Given an inactive account, when its correct password is given, then the answer is `["User Not Active. Please contact the administrator."]`; given an active, unconfirmed one, `["E-Mail not confirmed."]`; neither gets tokens.
- **FR-337** - Given registration with an 11-character password, then it is refused with a message naming 12; with a 12-character lowercase-only password, then it succeeds; with 129 characters, then it is refused.
- **FR-338** - Given a password change or reset to the published password, then it is refused with a message saying why.
- **FR-357** - Given a password change to the user's own email in upper case, or to their username, then it is refused with a message saying why.
- **FR-339** - Given an account whose existing password has 8 characters, when it signs in, then it succeeds.
- **FR-344** - Given the sign-in rate limit is reached, when the user presses Sign in, then the page shows `Too many sign-in attempts. Try again later.`
- **FR-345** - Given the register form, when the user types an 11-character password, then the form shows a 12-character minimum and does not send the request.
  - *Note (chsakell, 2026-12-03, plan):* the client has no reset-password form, so FR-345 applies to the register and change-password forms; the server enforces the policy on reset (FR-337, FR-338, FR-357).
- **FR-358** - Given an access token that expires in 50 seconds, when the client loads a board, then a renewal is sent before the board request, and the board request carries the new token.
- **FR-340** - Given 20 requests started together while the access token expires within one minute, when they are sent, then the Api receives exactly one renewal request and all 20 carry the new access token.
- **FR-341** - Given two browser tabs that both start a renewal with the same renewal token, when the second is refused, then that tab uses the tokens the first tab stored and stays signed in.
- **FR-342** - Given 5 waiting requests and a refused renewal with no newer stored token, then the user is signed out once, one `You are Logged Out.` message shows, and the start page opens.
- **FR-343** - Given a successful renewal, then no snackbar appears (today it shows `Refreshed Token.`).
- **FR-350** - Given `.env` without `HARMONY_JWT_SIGNING_KEY`, when `docker compose up` runs, then Compose stops with a message naming the variable. Given it is set, then the Api runs as Production, no demo account is created, and sign-ins through the gateway from two hosts are rate-limited separately.
  - *Note (chsakell, 2026-12-03, review):* `TrustedProxies` is the gateway's fixed address (`HARMONY_GATEWAY_IP`), not the whole network: the network's Docker gateway address is inside the network, and callers on the host, and every caller on Docker Desktop, arrive from it, so trusting the network let them set their own address. On Docker Desktop all callers share that one address and one limit, so the two-hosts check needs a Linux Docker host.
- **FR-351** - Given `harmony-secrets` without `jwt-signing-key`, when the overlay is applied, then the Api pod does not start and its events name the missing key. Given the key, then the Api runs as Production.

## Non-functional requirements

| ID | Category | Requirement (measurable) |
|---|---|---|
| NFR-301 | Security | Tokens follow RFC 8725 (JWT Best Current Practices): an algorithm allow-list of HS256 only, issuer and audience always validated, a key of at least 256 bits, zero clock skew (unchanged). The published key is recognised by its SHA-256 hash, so its value is not committed again. *Note (chsakell, 2026-12-03, review):* production code holds only the hash; one test-only copy of the value (`tests/Harmony.Api.IntegrationTests/Harness/Published.cs`) is allowed, because tests must prove the value is refused and it is public in git history. |
| NFR-302 | Security | Renewal tokens have at least 256 bits from a cryptographic random generator and are stored only as SHA-256 hashes. After the upgrade no renewal token is stored in plain text: the existing `RefreshToken` values are cleared. |
| NFR-303 | Security | No password, access token, renewal token, signing key or the email submitted for an unknown account is written to logs, traces or error responses. Checked by an Api test that captures every log entry (the log capture the Api tests already have, from #27) during sign-in, renewal, refusal and startup-error scenarios. |
| NFR-304 | Security | Every sign-in that ends in the generic sign-in failure (unknown account, wrong password, locked account, published password outside Development) performs exactly one password-hash verification, like a wrong password, so response time does not reveal which case applied. Checked by an Api test that counts hash verifications per request. |
| NFR-305 | Capacity | A user has at most `MaxSessionsPerUser` (10) stored sessions. Expired sessions are deleted at the user's next sign-in (FR-322) and at Api startup (FR-328). |
| NFR-306 | Compatibility | The upgrade runs on SQL Server and PostgreSQL through the startup migrations, keeps every account, role, board and password hash (except a published-password hash that FR-314 replaces), and needs no manual database step. The one forced sign-out (key change) is the only user-visible break. |
| NFR-307 | Regression | The authorization matrix and the role rules of R-04, R-07 and R-08 (`FR-0xx`, `FR-1xx`, `FR-2xx` traits in `tests/Harmony.Api.IntegrationTests`) stay green with no changes to their expectations. The six anonymous endpoints stay the only anonymous REST endpoints. |
| NFR-308 | Observability | The Api logs: each failed sign-in at Information with the user ID or "unknown account"; each lock start at Warning with the user ID; each rate-limit refusal at Information with the client address; each refused published-password sign-in (FR-316) and each password replaced at startup (FR-314) at Warning with the user ID; the random Development key (FR-303) and an ignored `AppConfiguration:Secret` (FR-309) once each at Warning, naming `IdentityConfiguration:SigningKey`; each startup configuration error at Critical before exiting. |
| NFR-309 | Documentation | Before the feature is done, `harmony-docs` is updated: `configuration/before-running.md`, `configuration/aspire.md` (today it says "sign in with one of the default users" at line 52, the only such page a search for "default user", "admin@harmony", "Pa$$w0rd", "sign in" and "login" found), `configuration/deployment.md` and the pages under `configuration/docker`. They name the signing key, `InitialAdministrator` and `TrustedProxies` settings per host (Aspire, Compose, Kubernetes, plain run), say that the demo accounts and the published password exist only in Development (and name them there), and give the upgrade steps of the Rollout section. The same searches repeated at the end find no page telling a production operator to sign in with a default user. `.k8s/README.md` and the header of `docker-compose.yml` give the same upgrade steps. *Note (chsakell, 2026-12-03, review):* NFR-309 concerns the separate harmony-docs repository, so it has no test tag; it is proved by the harmony-docs searches recorded in the plan (T17). |
| NFR-310 | Usability | A user who keeps using the client signs in again only when a session ends (FR-322, FR-324 to FR-326), never because of a renewal race: in the client test of FR-340, 0 sign-outs over 20 parallel requests repeated 10 times. |
| NFR-311 | Configurability | Every token, session, lockout and rate limit in this spec is read from `IdentityConfiguration` with the stated defaults and ranges, so tests and operators can change it without a code change. The password lengths (FR-337) are fixed. |
| NFR-312 | Secrets handling | No key, administrator password or other secret is committed for any host. Aspire generates the key (FR-304) like the database passwords and the GitHub webhook secret; Compose reads it from `.env`; Kubernetes from `harmony-secrets`. `.env.example` lists `HARMONY_JWT_SIGNING_KEY`, `HARMONY_ADMIN_EMAIL` and `HARMONY_ADMIN_PASSWORD` with empty values; `.k8s/base/secrets.env` does not list `jwt-signing-key` (so the pod cannot start without it, FR-351), and `.k8s/README.md` says how to add it. |

## Design

Tokens and sessions are a public contract that R-10 must adopt, so they are recorded in [ADR 2026-12-03 identity tokens and sessions](../../adr/2026-12-03-identity-tokens-and-sessions.md): HS256 key from secrets, issuer and audience, short access tokens, hashed per-device renewal sessions, and the sign-in rate limit in the Api behind the gateway's forwarded address. The ADR must be accepted before the plan is approved. See Flagged concern 1.

### Components affected

See [docs/architecture/overview.md](../../architecture/overview.md) (Cross-cutting concerns, Configuration and secrets).

- **Harmony.Api** (startup): reads and checks `IdentityConfiguration` and `InitialAdministrator`; validates issuer, audience, algorithm and key; answers 401, never 500, to bad tokens; forwarded-headers handling for trusted proxies; a rate-limit policy on `POST api/identity/token`; Identity lockout and password options.
- **Harmony.Infrastructure** (identity service and seeders): sign-in order of checks (rate limit, lock, password, then status), sessions instead of the single `RefreshToken`, renewal checks, seeding by environment, published-password rules.
- **Harmony.Persistence** (+ both migration projects): the session store.
- **Harmony.Application / Harmony.Shared**: configuration contracts, password-policy constants shared with the client, the new messages.
- **Harmony.ApiGateway**: appends `X-Forwarded-For` on the `/core` routes (`ocelot.json` and `ocelot.docker.json`).
- **Harmony.Client.Infrastructure / Harmony.Client**: single-flight renewal, cross-tab check, no renewal snackbar, one sign-out, 429 message, 12-character minimum in forms.
- **Harmony.AppHost**: generated `jwt-signing-key` parameter passed to the Api.
- **docker-compose.yml, docker-compose.postgres.yml, `.env.example`, `.k8s/`**: Api as Production, required key, optional administrator, trusted proxy networks.
- **harmony-docs** (separate repository): NFR-309.
- **Harmony.Notifications** registers Identity only to read users; it sets no passwords and needs no change.

### Configuration contract

New settings. Environment variables use `__` (for example `IdentityConfiguration__SigningKey`). Ranges are inclusive; FR-354 enforces them.

| Setting | Default | Range or rule |
|---|---|---|
| `IdentityConfiguration:SigningKey` | none | Required outside Development (FR-301); at least 32 bytes (FR-302); not the published key (FR-352). Secret. |
| `IdentityConfiguration:Issuer` | `harmony-api` | Non-empty. Written to and required in every token. |
| `IdentityConfiguration:Audience` | `harmony` | Non-empty. Written to and required in every token. |
| `IdentityConfiguration:AccessTokenMinutes` | 15 | 5 to 60. |
| `IdentityConfiguration:SessionIdleDays` | 7 | 1 to 90, not above `SessionAbsoluteDays`. Renewal extends the idle window. |
| `IdentityConfiguration:SessionAbsoluteDays` | 30 | 1 to 365. Renewal never extends it. |
| `IdentityConfiguration:MaxSessionsPerUser` | 10 | 1 to 100. |
| `IdentityConfiguration:LockoutAttempts` | 5 | 3 to 20 consecutive failures. |
| `IdentityConfiguration:LockoutMinutes` | 15 | 1 to 1440. |
| `IdentityConfiguration:SignInRequestsPerMinute` | 10 | 1 to 10000, per client address, fixed window. |
| `IdentityConfiguration:TrustedProxies` | `127.0.0.0/8`, `::1/128` | IP addresses or CIDR networks whose `X-Forwarded-For` is believed. Compose and Kubernetes set their own networks. |
| `InitialAdministrator:Email` / `:Password` | none | Outside Development only (ignored in Development); both or neither; the password meets the password policy (FR-315). Password is secret. |
| `AppConfiguration:Secret` | removed | Ignored (FR-309). |

| Host | Signing key | Administrator | Api environment |
|---|---|---|---|
| Aspire | generated, `Parameters:jwt-signing-key` | demo accounts | Development |
| `dotnet run` of the Api alone | optional; random per start if missing | demo accounts | Development |
| Compose | `HARMONY_JWT_SIGNING_KEY` (required) | `HARMONY_ADMIN_EMAIL`, `HARMONY_ADMIN_PASSWORD` (optional) | Production (other services unchanged) |
| Kubernetes | `harmony-secrets` `jwt-signing-key` (required) | `admin-email`, `admin-password` (optional) | Production (other services unchanged) |

### API contract

No endpoint is added or removed; the authorization matrix is unchanged.

- **`POST api/identity/token`** (anonymous). Request unchanged (`Email` takes an email or a username, `Password`).
  - 200, `Succeeded: true`, `Data` = `{ Token, RefreshToken, UserImageURL }` (unchanged shape; `RefreshToken` is now the session's renewal token).
  - 200, `Succeeded: false`: the generic sign-in failure (FR-335); after a correct password, the inactive or unconfirmed message (FR-336). The status code stays 200 because the client reads `Succeeded`; changing it is out of scope.
  - 429 with `Retry-After` and the envelope `["Too many sign-in attempts. Try again later."]` (FR-330).
- **`POST api/identity/token/refresh`** (anonymous). Request unchanged `{ Token, RefreshToken }`.
  - 200, `Succeeded: true`, `Data` = `{ Token, RefreshToken, RefreshTokenExpiryTime }`, where `RefreshTokenExpiryTime` is the earlier of the session's idle and absolute expiry, in UTC.
  - 200, `Succeeded: false`, `["Invalid Client Token."]` for every refusal (FR-327). Never 5xx.
- **Every endpoint that requires login:** no token, 401 `["You are not Authorized."]` (unchanged, the fallback policy of ADR 2026-11-27); an invalid token, 401 `["You are not Authorized."]` (FR-306, was 500); a valid but expired token, 401 `["The Token is expired."]` (unchanged).
- **`POST api/identity/user`, `PUT api/identity/account/ChangePassword`, `POST api/identity/user/reset-password`:** unchanged shapes; 200 `Succeeded: false` with one message per broken password rule (FR-337, FR-338, FR-357).
- **Access-token claims:** unchanged claim types (name identifier, email, name, surname, mobile phone, roles, permissions), plus `iss`, `aud`, `iat`, `exp`.

### Data model

- **New: user sessions** (one table, both providers, EF Core migration in each migrations project): session ID; user ID (foreign key to the user, cascade delete); SHA-256 hash of the current renewal token (unique index); started, last used, idle-expiry and absolute-expiry times in UTC; index on user ID. No personal data besides the user ID. Retention: a session row is deleted when it ends (FR-322, FR-324 to FR-326), at the user's next sign-in after it expired (FR-322), or at Api startup after it expired (FR-328).
- **Changed: users.** `RefreshToken` and `RefreshTokenExpiryTime` are no longer read or written; the migration clears `RefreshToken`. Dropping the two columns is left to a later release, so a rollback keeps working (Rollout).
- **Lockout:** uses the ASP.NET Identity columns that exist today (`AccessFailedCount`, `LockoutEnd`, `LockoutEnabled`). FR-333 applies to every account whatever `LockoutEnabled` holds; the plan chooses between setting it for existing rows in the migration and ignoring it.
- No change to MongoDB, Redis or the jobs databases.

### Events and integrations

- No broker message is added or changed.
- The gateway appends the caller's address to `X-Forwarded-For` (FR-332). Nothing else outside the Api changes; Automations, SourceControl and SignalR still do not validate tokens (R-10), and when they do they use the same issuer, audience and key (Flagged concern 1).
- The rate limiter's counters are in memory per Api instance (Flagged concern 7).

### UX notes

- **Sign-in page:** shows the server's message for failures, including the generic failure and the 429 message; no new screens.
- **Renewal:** silent. The `Refreshed Token.` snackbar is removed. On a refused renewal: one `You are Logged Out.` snackbar and the start page.
- **Register, change-password and reset-password forms:** the minimum length shown and checked is 12 (was 6), the maximum 128, with helper text "At least 12 characters. Spaces and any characters are allowed."
  - *Note (chsakell, 2026-12-03, review):* the helper text is "12 to 128 characters. Not your email or username.", which states both limits and the FR-357 rule.
- **Messages** use the existing localization resources; new strings are added in every culture the client and Api ship.
- Accessibility: no new controls; existing form validation messages are announced as today.

## Standards and policies applied

- **Organization `dotnet-instructions`:** not installed in this repository (AGENTS.md, Standards). No instruction file or policy skill applies; the spec follows the conventions of the surrounding code, for example the `...Configuration` settings-section names and the `Result` envelope.
- **[ADR 2026-11-27 API authorization model](../../adr/2026-11-27-api-authorization-model.md):** keeps the login-required default, the explicit anonymous list (no new anonymous endpoint) and the envelope messages `["You are not Authorized."]` and `["The Token is expired."]`. Changed: an invalid token now gets the 401 message instead of 500.
- **[ADR 2026-11-30 board and workspace membership authorization](../../adr/2026-11-30-board-and-workspace-membership-authorization.md):** unaffected; NFR-307 keeps its role rules green.
- **[ADR 2026-11-25 SQL Server and PostgreSQL](../../adr/2026-11-25-sql-server-and-postgresql.md):** the session table ships as a migration in both migrations projects (NFR-306).
- **[ADR 2026-11-25 Aspire local orchestration](../../adr/2026-11-25-aspire-local-orchestration.md) and #40:** the signing key is a generated, persisted AppHost parameter, the same way as the database passwords and the GitHub webhook secret (FR-304); Compose and Kubernetes take secrets from `.env` and `harmony-secrets` with no committed value for the new key, as #40 did for the webhook secret.
- **[ADR 2026-11-26 test traceability tags](../../adr/2026-11-26-test-traceability-tags.md):** IDs `FR-301`+ and `NFR-301`+ so trait filters do not collide with #22, #25 and #27 in the same test projects.
- **[ADR 2026-11-26 testing strategy](../../adr/2026-11-26-testing-strategy.md):** the Api behaviours are proven in `tests/Harmony.Api.IntegrationTests` (real startup), the migration in `tests/Harmony.Infrastructure.IntegrationTests` on both providers.
- **External standards:** RFC 8725 (JWT BCP) for NFR-301; OWASP ASVS 4.0.3 V2.1.1, V2.1.2 and V2.1.9 (12-character minimum, at least 64 allowed, no composition rules) and NIST SP 800-63B section 5.1.1.2 (refuse known-compromised passwords) for FR-337, FR-338 and FR-357; ASVS V2.2.1 (anti-automation) for FR-330 to FR-334; ASVS V3.5.3 (stateless tokens signed and validated) for FR-305 and FR-306.
- **Repository memory rule:** documentation-affecting changes also update `harmony-docs` (NFR-309).

## Flagged concerns

| # | Concern | Owner | Resolution |
|---|---|---|---|
| 1 | **Shared symmetric key.** HS256 means every service that validates tokens can also mint them. When R-10 adds token checks to Automations, SourceControl and SignalR, four more services hold a key that can forge an administrator's token. An asymmetric key (RS256 or ES256: the Api signs, the others only verify) avoids that, at the cost of key-pair handling for operators. Switching later forces one more sign-out. | chsakell (tech lead) | Decided 2026-12-03: HS256 now. R-10 either accepts the shared key or supersedes [ADR 2026-12-03](../../adr/2026-12-03-identity-tokens-and-sessions.md) with asymmetric signing before another service holds the key. |
| 2 | **Compose and Kubernetes run the Api as Production.** The gateway's aggregated Swagger loses the core API section in those deployments ([Known issues](../../architecture/overview.md#known-issues-and-technical-debt)), `appsettings.Production.json` is now loaded there, and a local Compose trial needs a key in `.env`. The other services stay Development (roadmap "Later" item). | chsakell | Decided 2026-12-03: the Api runs as Production in Compose and Kubernetes. |
| 3 | **Trusted proxy networks.** Behind the gateway every caller shares the gateway's address, so the per-address limit needs `X-Forwarded-For`. In Compose and Kubernetes the gateway is on a private network; trusting that network lets anything inside it claim any address and evade the per-address limit. Lockout still applies per account. With an ingress or load balancer in front of the gateway, its network must be trusted too, or every caller shares its address. | chsakell (tech lead) | Accepted as proposed (chsakell, 2026-12-03): default loopback only; Compose and Kubernetes trust only their own service network; document the ingress case. |
| 4 | **Installs that do not upgrade stay exposed.** The published key and password remain in git history and in every install that keeps 3.0.0 or older. | chsakell (maintainer) | Accepted as proposed (chsakell, 2026-12-03): publish a GitHub security advisory with the release and put the upgrade steps first in the release notes. |
| 5 | **No self-service recovery for an upgraded demo account.** Outside Development, `john@harmony.com` with the published password can no longer sign in, forgot-password sends no email (TODO in `UserService`), and no endpoint lets an administrator set another user's password. Only the `InitialAdministrator` account is recovered (FR-314). | chsakell | Accepted as proposed (chsakell, 2026-12-03): accept; documented in the upgrade notes. |
| 6 | **No way to deactivate a user in the app.** `IsActive` is set to true at registration and changed nowhere; deactivation (FR-326) needs a database change today. | chsakell | Accepted as proposed (chsakell, 2026-12-03): accept for this feature; add a roadmap item for user deactivation. |
| 7 | **Rate-limit counters are per Api instance.** With N replicas the effective limit is N times the setting. The deployments run one Api replica today. | chsakell (tech lead) | Accepted as proposed (chsakell, 2026-12-03): accept; revisit with Redis-backed counters if several replicas are used. |
| 8 | **Lockout can be abused.** Anyone who knows an email can keep that account locked by failing 5 sign-ins every 15 minutes (the per-address limit slows it). Existing sessions keep renewing (FR-326), so signed-in users are not affected. | chsakell | Accepted as proposed (chsakell, 2026-12-03): accept; ASVS allows soft lockout. |
| 9 | **Registration reveals existing accounts.** `POST api/identity/user` says whether a username, email or phone number is taken. The intent limits generic errors to sign-in. | chsakell | Accepted as proposed (chsakell, 2026-12-03): out of scope; add a roadmap item. |

## Open questions

| Question (from intent or new) | Answer, or "carried forward" | Owner |
|---|---|---|
| How long should access tokens and renewals last, and should a renewal extend the session? | Decided in spec: access tokens 15 minutes; a session ends after 7 days without use (renewal extends this) and 30 days after sign-in (renewal does not extend this). All configurable (NFR-311). | chsakell |
| Lockout threshold and duration; rate limit per caller address or per account; in the Api or the gateway? | Decided in spec: 5 consecutive failures lock for 15 minutes (per account); 10 sign-in requests per fixed window per client address. Enforced in the Api, because the Api is also reachable on its own port (Compose, Kubernetes) and Ocelot's rate limiting keys on a client-supplied header; the gateway forwards the caller's address (FR-331, FR-332). | chsakell |
| Should "inactive" and "email not confirmed" still be shown, but only after a correct password? | Yes, only after a correct password (FR-336). Answered by chsakell, 2026-12-03. | chsakell |
| Keep one renewal token per user, or allow several sessions? | Several sessions, up to 10 per user (FR-321, FR-322). Answered by chsakell, 2026-12-03. | chsakell |
| Should Development generate its key automatically, or keep a development-only key in the development settings? | Generated: Aspire generates and persists it (FR-304); a bare `dotnet run` of the Api in Development uses a random key per start (FR-303). No key is committed (FR-308). | chsakell |
| New: Compose and Kubernetes run as Development; which rules apply there? | The Api runs as Production there (FR-350, FR-351). Answered by chsakell, 2026-12-03. | chsakell |
| New: Is a 12-character minimum acceptable to users? | Assumed: yes (ASVS V2.1.1). Existing shorter passwords keep working (FR-339). | chsakell |

No question is carried forward.

## Out of scope

- Service-to-service authentication (R-09) and token checks in Automations, SourceControl and SignalR (R-10). They adopt the issuer, audience and key from this spec.
- Two-factor sign-in, external logins (Gmail, Facebook), changes to the password-reset email flow, and moving tokens out of browser storage (intent).
- A sign-out endpoint that ends the server session, ending other sessions when the password changes, and detecting reuse of a rotated renewal token.
- A blocklist of common or breached passwords beyond the published password.
- Changing the status code of sign-in and renewal failures from 200 to 4xx.
- User deactivation in the app (Flagged concern 6) and account enumeration through registration (Flagged concern 9).
- Running Automations, Notifications, SignalR, SourceControl and the gateway as Production in Compose and Kubernetes.

## Rollout

- **No feature flag.** The release is a security fix; the Development experience stays as today.
- **Order on upgrade (upgrade notes, NFR-309):**
  1. Generate a key of at least 32 bytes (for example `openssl rand -base64 48`) and set it for the host: `.env` for Compose, `harmony-secrets` for Kubernetes, the environment for other hosts. Aspire generates its own.
  2. Set `InitialAdministrator` to an administrator's email and a new password; if that account still has the published password, the Api replaces it at startup (FR-314).
  3. Behind an ingress or load balancer, add its network to `IdentityConfiguration:TrustedProxies`.
  4. Deploy. The Api applies the session-table migration at startup on SQL Server or PostgreSQL, then refuses tokens signed with the old key: every user signs in once.
  5. Remove `AppConfiguration:Secret` from any custom configuration (it is ignored).
- **Backward compatibility:** the sign-in and renewal request and response shapes are unchanged; an older client still works against the new Api (it keeps its 6-character form check, but the server enforces 12). Existing passwords keep working (FR-339).
- **Rollback:** deploy the previous release with a value for `AppConfiguration:Secret` other than the published key (the previous release's settings contain the published key, so leaving them would reopen forgery). The previous release ignores the session table and the cleared `RefreshToken` column, so users sign in once more. No data is lost.
- **Communication:** release notes lead with the upgrade steps and the forced sign-out; GitHub security advisory per Flagged concern 4; `harmony-docs` published from its `main` at release.
