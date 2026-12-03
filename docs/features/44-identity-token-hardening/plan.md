---
id: 44
title: Identity and token hardening
artifact: plan
status: approved         # draft | approved | superseded
owner: chsakell
approved-by: chsakell, 2026-12-03
created: 2026-12-03
spec: ./spec.md
---

# Plan: Identity and token hardening

## Approach

The Api reads one validated `IdentityConfiguration` section (and `InitialAdministrator`) through the options pattern. Validators know the environment, and Program.cs resolves both sections right after `Build()`, so a bad setting stops the Api before migrations run or Kestrel listens. A singleton `ISigningKeyProvider` supplies the key to both the JwtBearer options and `IdentityService`. A shared `TokenValidation.Create(...)` builds the HS256-only, issuer-, audience- and zero-skew parameters for both, so the bearer check and the renewal check cannot drift apart ([ADR 2026-12-03](../../adr/2026-12-03-identity-tokens-and-sessions.md), points 1 and 2).

`OnAuthenticationFailed` stops writing responses. `OnChallenge` alone answers 401: with "The Token is expired." only for a `SecurityTokenExpiredException`, and otherwise with "You are not Authorized.". This fixes the 500 and lets anonymous endpoints ignore bad tokens, keeping ADR 2026-11-27's envelopes.

Sessions are a new `identity.UserSessions` table owned by `HarmonyContext`, with one migration per provider (ADR 2026-11-25). `UserSessionService` (Infrastructure) starts, rotates and expires sessions, using `TimeProvider` so tests can move the clock.

Sign-in checks run in a fixed order inside `IdentityService`: rate limit (a resource filter), then account lookup, lock, password, then status. Lockout is implemented there and ignores `LockoutEnabled`. One password policy (`PasswordPolicy` in Harmony.Shared) feeds an Identity `IPasswordValidator`, the `InitialAdministrator` validator and the client forms.

The client gets a testable `TokenRenewalCoordinator` that shares one renewal task among all waiting requests. The gateway appends `X-Forwarded-For` through an Ocelot delegating handler. Seeding splits by environment. Tests come first: Api behaviour in `Harmony.Api.IntegrationTests` (real startup), the migration in `Harmony.Infrastructure.IntegrationTests` on both providers, and pure logic in unit tests ([testing-strategy ADR](../../adr/2026-11-26-testing-strategy.md)).

### Decisions on the spec's open points

| Point | Decision |
|---|---|
| **Lockout flag** (Data model) | **Ignore `LockoutEnabled`.** `SignInLockout` (Infrastructure) reads and writes `AccessFailedCount` and `LockoutEnd` directly through `UserManager.UpdateAsync`, using `TimeProvider`. There is no data migration of the flag. A concurrency failure (`ConcurrencyStamp`) on parallel failures is ignored. The rate limit keeps the race rare, and the next failure counts. |
| **Order when locked and published password** | The lock check comes first. A locked account given the published password gets the generic failure **without** a count (FR-334 wins over FR-316). |
| **NFR-304: one hash verification** | Unknown account: verify against a dummy hash computed once at startup from a random value. Locked account and published password: verify the stored hash once and ignore the result. All three go through the registered `IPasswordHasher<HarmonyUser>`. |
| **Rate limiter** | A custom `SignInRateLimiter` singleton (Api) with a fixed window per client address that starts at the address's first request. It uses `TimeProvider`, and expired windows are swept on access. `SignInRateLimitFilter` (`IAsyncResourceFilter`, so it runs before model binding) is applied to `TokenController.Get`. The built-in `AddRateLimiter` was not chosen (see Alternatives). A null remote address (TestServer) is the partition `unknown`. |
| **Forwarded headers** | `UseForwardedHeaders` is the first middleware: `XForwardedFor` only, `ForwardLimit = null`, `KnownProxies` cleared, and `KnownIPNetworks` (`System.Net.IPNetwork`) set from `TrustedProxies`. A single IP becomes /32 or /128. `TrustedProxies` has no initializer, because the configuration binder appends to initialized arrays. A post-configure step applies `127.0.0.0/8` and `::1/128` when the list is empty. |
| **Gateway `X-Forwarded-For`** | `ForwardedForHandler : DelegatingHandler` (gateway) appends `HttpContext.Connection.RemoteIpAddress` to the downstream request's header, or creates the header. It is registered with `.AddOcelot().AddDelegatingHandler<ForwardedForHandler>()` and named in the `/core/{anything}` route's `DelegatingHandlers` in `ocelot.json` and `ocelot.docker.json`. Ocelot's `{RemoteIpAddress}` header transform replaces the header instead of appending, so it fails FR-332. |
| **Password policy** | `Harmony.Shared/Constants/User/PasswordPolicy.cs`: `MinimumLength = 12`, `MaximumLength = 128`, the helper text, and a pure `IReadOnlyList<string> Check(string password, string? email, string? userName)` that returns one message per broken rule (FR-337, FR-338, FR-357). `HarmonyPasswordValidator : IPasswordValidator<HarmonyUser>` maps them to `IdentityError`s. Identity's built-in `RequiredLength` is set to 1, so a short password gets one message, not two. The unused duplicate `AddIdentity` in the Api's `ServiceCollectionExtensions` (L309-325) is deleted. |
| **API contract stays 200 for password rules** | `RegisterRequest.Password` loses `[MinLength(6)]`. Otherwise `[ApiController]` answers 400 before Identity runs. The client's register form moves to a client-only `RegisterModel` with the length rule, mapped to `RegisterRequest`. `UserService.ResetPasswordAsync` returns Identity's error descriptions instead of "An Error has occured!" (FR-338: "saying why"). |
| **Reset-password form** (FR-345) | The client has no reset page. FR-345 applies to the register and change-password forms, and the server enforces the policy on reset. A dated note goes into spec.md (chsakell, 2026-12-03). |
| **Startup errors** (NFR-308) | `app.ValidateIdentitySettings()` (Api extension) resolves both options sections right after `Build()`. On `OptionsValidationException` it logs Critical with the failure messages, which name settings and never values, then rethrows, so the process exits non-zero. |
| **Development key** (FR-303) | `SigningKeyProvider` generates 64 random bytes once per process when the environment is Development and the key is empty, and logs one Warning naming `IdentityConfiguration:SigningKey`. |
| **Published key** (FR-352, NFR-301) | `IdentityConfigurationValidator` compares the SHA-256 hex of the UTF-8 key with the constant `PublishedSigningKeySha256`. The constant is computed once from the value being removed, and the value is not committed again. |
| **`AppConfiguration:Secret`** (FR-309) | The `Secret` property is removed. When the configuration key has a value, one Warning is logged at startup naming `IdentityConfiguration:SigningKey`. The `Secret` entries are removed from `appsettings.json` and `appsettings.Production.json`. |
| **Session storage** | `TokenHash` is the upper-case hex SHA-256 (64 characters) of a 32-byte random token (Base64Url to the client). Rotation is a compare-and-swap, `ExecuteUpdateAsync(... where Id == id && TokenHash == oldHash)`, so two concurrent renewals of one token cannot both succeed (FR-355). Times are UTC `DateTime` columns ending in `Utc`. The Api runs Npgsql's legacy timestamp switch, so they map to `timestamp without time zone` like the rest of the schema. |
| **Startup session cleanup** (FR-328) | `ExpiredSessionCleanup : IDatabaseSeeder` (Order 10) runs after the other seeders. |
| **Seeding** | `DatabaseRolesSeeder` keeps roles and permissions only (FR-310). New `DemoAccountsSeeder` (Development only; it hashes the published password with `IPasswordHasher` so the policy is skipped, FR-311). New `InitialAdministratorSeeder` (outside Development: create, FR-313; replace the published password with `PasswordHash = hasher.HashPassword(...)` + `UpdateAsync`, FR-314; then the Warning per demo account that still has the published password, FR-317). Seeders inject `IHostEnvironment`; if Harmony.Infrastructure does not get `Microsoft.Extensions.Hosting.Abstractions` transitively, T1 adds it (part of the shared framework, not a new third-party package). |
| **EF sensitive data logging** (NFR-303) | `EnableSensitiveDataLogging(true)` in `AddSqlServerDatabase` and `AddPostgreDatabase` would log the submitted email and token hashes as SQL parameters (Serilog `Microsoft` is at Information). It becomes Development-only. |
| **Client renewal** (FR-340 to FR-343, FR-358) | New `TokenRenewalCoordinator` (Client.Infrastructure/Authentication). `EnsureFreshTokenAsync()` returns the current token, a renewed token, or signed out. It holds one in-flight `Task` behind a lock, which every caller awaits. On refusal, the shared task re-reads storage 3 times, 500 ms apart (the delay is an injectable `Func<TimeSpan, Task>`, `Task.Delay` by default). If no newer token turns up, it calls `Logout()`, shows the snackbar and navigates to `/`, all once inside the shared task. `HttpInterceptorManager` becomes a thin caller with no "Refreshed Token." message. It excludes exactly the two token routes. The duplicate `RegisterEvent` in `MainBody.razor.cs` is removed, and `HubSubscriptionManager.StopAsync` gets a null check so `Logout` cannot throw. |
| **Compose network** (FR-350) | The default network gets an explicit subnet, `${HARMONY_SUBNET:-172.30.0.0/24}`, and the Api's `TrustedProxies__0` uses the same variable. The signing key is `${HARMONY_JWT_SIGNING_KEY:?Set HARMONY_JWT_SIGNING_KEY in .env (openssl rand -base64 48)}`. |
| **Kubernetes trusted proxies** (FR-351) | `10.1.0.0/16` (Docker Desktop's pod network) in the Api's env, with a README note on finding a cluster's pod CIDR (kind: `10.244.0.0/16`). `jwt-signing-key` is a required `secretKeyRef`. `admin-email` and `admin-password` are optional. |
| **FR-304 proof** | A source test reads `AppHost.cs` and checks for the persisted secret parameter `jwt-signing-key` with `MinLength >= 64`, passed as `IdentityConfiguration__SigningKey`. The engineer then confirms the stored value and that it is unchanged after a second run. The guard blocks agents from user secrets. |
| **Files agents cannot edit** | The SDLC guard blocks agents from `.env.example`. The engineer edits it in T13, and the FR-308 test proves the result. |
| **Flagged concerns 3-9** | Recorded in spec.md as "Accepted as proposed (chsakell, 2026-12-03)". Follow-ups in T14: overview known issues (3, 4, 7, 8), roadmap rows for user deactivation (6) and registration enumeration (9), upgrade notes (5), and a release-notes and advisory checklist in the PR (4). |
| **New test projects** | `tests/Harmony.Client.Infrastructure.UnitTests` and `tests/Harmony.ApiGateway.UnitTests`, named per the testing-strategy ADR. Each has xUnit v3, NSubstitute, Shouldly, its own `RequirementTagGuardTests`, and is listed in `Harmony.slnx`. No new packages. |
| **Harness tests that change on purpose** | `ApiTestHostTests.Database_HostStarted_UsesNpgsqlAndRunSecret` asserts `AppConfiguration.Secret`, which FR-309 removes. It becomes `..._UsesNpgsqlAndRunSigningKey`, reading `IdentityConfiguration`. `TestTokenTests.UserBoards_TokenSignedWithOtherKey_IsNot2xx`, whose comment says R-11 owns that status, now asserts 401. No `FR-0xx`, `FR-1xx` or `FR-2xx` expectation changes (NFR-307). |

## Files that change

| File | Change | Why |
|---|---|---|
| `src/Core/Harmony.Application/Configurations/IdentityConfiguration.cs`, `InitialAdministratorConfiguration.cs` | new | Settings and defaults (Configuration contract, NFR-311) |
| `src/Core/Harmony.Application/Configurations/AppConfiguration.cs` | modify | Remove `Secret` (FR-309) |
| `src/Core/Harmony.Application/Contracts/Services/Identity/ISigningKeyProvider.cs`, `IUserSessionService.cs` | new | Key and session contracts |
| `src/Core/Harmony.Application/Requests/Identity/RegisterRequest.cs` | modify | Drop `[MinLength(6)]` on `Password` |
| `src/Shared/Harmony.Shared/Constants/User/PasswordPolicy.cs` | new | Lengths, messages, `Check` (FR-337, FR-338, FR-357) |
| `src/Shared/Harmony.Shared/Constants/Identity/IdentityMessages.cs` | new | Generic sign-in failure, 429 message, existing literals in one place |
| `src/Infrastructure/Harmony.Persistence/Identity/UserSession.cs` | new | Session entity |
| `src/Infrastructure/Harmony.Persistence/Configurations/Identity/UserSessionConfiguration.cs` | new | `identity.UserSessions`, unique `TokenHash`, index `UserId`, cascade FK |
| `src/Infrastructure/Harmony.Persistence/DbContext/HarmonyContext.cs` | modify | `DbSet<UserSession> UserSessions` |
| `src/Infrastructure/Harmony.Persistence.Migrations.SqlServer/HarmonyContextMigrations/<ts>_AddUserSessions.cs` (+ designer, snapshot) | new | Table, plus `UPDATE [identity].[Users] SET [RefreshToken] = NULL` (NFR-302, NFR-306) |
| `src/Infrastructure/Harmony.Persistence.Migrations.PostgreSql/HarmonyContextMigrations/<ts>_AddUserSessions.cs` (+ designer, snapshot) | new | Same on PostgreSQL |
| `src/Infrastructure/Harmony.Infrastructure/Services/Identity/IdentityService.cs` | modify | Sign-in order, lockout, sessions, renewal, logging, `TimeProvider` |
| `src/Infrastructure/Harmony.Infrastructure/Services/Identity/SigningKeyProvider.cs`, `TokenValidation.cs`, `UserSessionService.cs`, `SignInLockout.cs`, `HarmonyPasswordValidator.cs` | new | See Decisions |
| `src/Infrastructure/Harmony.Infrastructure/Services/Identity/Options/IdentityConfigurationValidator.cs`, `InitialAdministratorValidator.cs` | new | FR-301, FR-302, FR-352, FR-354, FR-315 |
| `src/Infrastructure/Harmony.Infrastructure/Services/Identity/UserService.cs` | modify | Reset returns Identity errors |
| `src/Infrastructure/Harmony.Infrastructure/Seed/DatabaseRolesSeeder.cs` | modify | Roles and permissions only |
| `src/Infrastructure/Harmony.Infrastructure/Seed/DemoAccountsSeeder.cs`, `InitialAdministratorSeeder.cs`, `ExpiredSessionCleanup.cs` | new | FR-311 to FR-314, FR-317, FR-328 |
| `src/Services/Harmony.Api/Program.cs` | modify | Options, `ValidateIdentitySettings`, `UseForwardedHeaders`, `TimeProvider.System` |
| `src/Services/Harmony.Api/Extensions/ServiceCollectionExtensions.cs` | modify | `AddJwtAuthentication()` from options; events; Identity options; delete dead `AddIdentity`; seeders; sensitive logging only in Development |
| `src/Services/Harmony.Api/Extensions/ApplicationBuilderExtensions.cs` | modify | `ValidateIdentitySettings` |
| `src/Services/Harmony.Api/Identity/SignInRateLimiter.cs`, `SignInRateLimitFilter.cs` | new | FR-330 |
| `src/Services/Harmony.Api/Controllers/Identity/TokenController.cs` | modify | `[ServiceFilter(typeof(SignInRateLimitFilter))]` on `Get` |
| `src/Services/Harmony.Api/appsettings.json`, `appsettings.Production.json` | modify | Remove `Secret`; add `IdentityConfiguration` with non-secret defaults |
| `src/ApiGateways/Harmony.ApiGateway/ForwardedForHandler.cs`, `Program.cs`, `ocelot.json`, `ocelot.docker.json` | new / modify | FR-332 |
| `src/Aspire/Harmony.AppHost/AppHost.cs` | modify | `jwt-signing-key` parameter (MinLength 64) → Api `IdentityConfiguration__SigningKey` (FR-304) |
| `src/Web/Harmony.Client.Infrastructure/Authentication/TokenRenewalCoordinator.cs` | new | FR-340 to FR-343, FR-358 |
| `src/Web/Harmony.Client.Infrastructure/Interceptors/HttpInterceptorManager.cs`, `Managers/Identity/Authentication/AuthenticationManager.cs`, `Managers/SignalR/HubSubscriptionManager.cs` | modify | Use the coordinator; null check |
| `src/Web/Harmony.Client.Infrastructure/Models/Account/ChangePasswordModel.cs`, `Models/Identity/RegisterModel.cs` (new) | modify / new | 12-128 (FR-345) |
| `src/Web/Harmony.Client/Pages/Authentication/Register.razor(.cs)`, `Pages/Identity/Account.razor`, `Shared/MainBody.razor.cs` | modify | Model and helper text; duplicate subscription removed |
| `docker-compose.yml`, `docker-compose.postgres.yml`, `.env.example` (engineer) | modify | FR-350, NFR-312 |
| `.k8s/base/apps/api.yaml`, `.k8s/README.md` | modify | FR-351, NFR-309 |
| `tests/Harmony.Api.IntegrationTests/Harness/HarmonyApiFactory.cs`, `ApiTestHost.cs`, `TestTokens.cs`, `TestClock.cs` (new), `RemoteAddressStartupFilter.cs` (new), `ApiTestHostTests.cs`, `TestTokenTests.cs` | modify / new | Settings and environment per factory, fresh database per factory, issuer and audience, movable clock, client address |
| `tests/Harmony.Api.IntegrationTests/Identity/*Tests.cs` | new | Api requirement tests (see Coverage) |
| `tests/Harmony.Infrastructure.IntegrationTests/Migrations/UserSessionMigrationTests.cs` | new | NFR-306, NFR-302 on both providers |
| `tests/Harmony.Infrastructure.UnitTests/Identity/*Tests.cs` | new | Validators and policy |
| `tests/Harmony.Application.UnitTests/Conventions/CommittedSecretsTests.cs`, `AppHostSigningKeyTests.cs` | new | FR-308, FR-304 (source scans) |
| `tests/Harmony.Client.Infrastructure.UnitTests/**`, `tests/Harmony.ApiGateway.UnitTests/**`, `Harmony.slnx` | new / modify | Client and gateway tests |
| `docs/architecture/overview.md`, `docs/roadmap.md`, `docs/features/44-identity-token-hardening/spec.md` | modify | Docs, concerns, roadmap rows |
| `c:\repos\harmony-docs\configuration\before-running.md`, `aspire.md`, `deployment.md`, `docker\*` | modify | NFR-309 (separate repo and PR) |

## Tasks

Tasks run in order. `[P]` tasks touch no file used by another `[P]` task. Each task starts with a failing test. P1 (US1) is shippable after T5.

**Foundations**

- [x] **T1** Settings, validators and harness - covers FR-301, FR-302, FR-352, FR-354, FR-309, NFR-311 - files: `IdentityConfiguration.cs`, `InitialAdministratorConfiguration.cs`, `AppConfiguration.cs`, `Options/*Validator.cs`, `ApplicationBuilderExtensions.cs`, `Program.cs`, `appsettings*.json`, harness files - proof: `IdentityConfigurationValidatorTests.Validate_KeyMissingOutsideDevelopment_FailsNamingSetting`, `..._Key31Bytes_FailsNaming32ByteMinimum`, `..._PublishedKey_FailsSayingPublished`, `..._NumberOutOfRange_FailsNamingSetting` (theory: AccessTokenMinutes 61, Idle 40 > Absolute 30, `10.0.0.0/33`; 5 and 60 pass); `StartupConfigurationTests.Start_ProductionWithoutKey_StopsBeforeListening` and `Start_ShortOrPublishedKey_StopsInEveryEnvironment` (log Critical, no key value in any log); `ApiTestHostTests.Database_HostStarted_UsesNpgsqlAndRunSigningKey`.
- [x] **T2** Signing key provider, token issue and validation - covers FR-303, FR-305, FR-306, FR-353, FR-307, FR-309, NFR-301 - files: `ISigningKeyProvider.cs`, `SigningKeyProvider.cs`, `TokenValidation.cs`, `IdentityService.cs` (issue only), `ServiceCollectionExtensions.cs` (JWT), `TestTokens.cs`, `TestTokenTests.cs` - proof: `TokenValidationTests.Account_BadToken_Returns401NotAuthorized` (theory a-f of FR-306); `..._BadToken_BodyHasNoExceptionText` (FR-353); `SignInTests.Token_SignIn_HasIssuerAudienceHs256` (FR-305); `AnonymousWithBadTokenTests.Refresh_ExpiredBearer_ReturnsOnlyRenewalAnswer` (FR-307); `DevelopmentKeyTests.Start_DevelopmentWithoutKey_SignsInAndOldTokenRefusedAfterRestart` (FR-303); `LegacySecretTests.Start_WithAppConfigurationSecret_TokenSignedWithItGets401` (FR-309).
- [x] **T3** [P] Committed-secret scan - covers FR-308, NFR-312 - files: `tests/Harmony.Application.UnitTests/Conventions/CommittedSecretsTests.cs` - proof: `CommittedSecretsTests.RepositoryFiles_SetNoSigningKey` (red until T13 removes values and the engineer edits `.env.example`; mark it the last test to turn green).
- [x] **T4** [P] AppHost key - covers FR-304 - files: `AppHost.cs`, `AppHostSigningKeyTests.cs` - proof: `AppHostSigningKeyTests.AppHost_DefinesPersistedJwtKeyOf64_PassedToApi`, plus the manual check in Proof.
- [x] **T5** Regression gate for P1 - covers NFR-307 - files: none new - proof: the full Api test suite (`FR-0xx`, `FR-1xx`, `FR-2xx`) passes with the issuer-and-audience `TestTokens`, unchanged expectations.

**US2 - seeding**

- [x] **T6** Seeding by environment - covers FR-310 to FR-315, FR-317 - files: `DatabaseRolesSeeder.cs`, `DemoAccountsSeeder.cs`, `InitialAdministratorSeeder.cs`, `InitialAdministratorValidator.cs`, `ServiceCollectionExtensions.cs` (seeder registration) - proof: `SeedingTests.Start_EmptyDbOutsideDevelopment_RolesAndAllPermissions` (FR-310); `..._Development_CreatesDemoAccounts` (FR-311); `..._NoInitialAdministrator_NoAccount` (FR-312); `..._InitialAdministrator_CreatesOneAdmin_SecondStartCreatesNothing` (FR-313); `..._UpgradedAdminHasPublishedPassword_ReplacedRolesUnchanged` and `..._OtherPassword_Unchanged` (FR-314); `InitialAdministratorValidatorTests` plus `..._HalfSetOrShortPassword_StopsOutsideDevelopment_StartsInDevelopment` (FR-315); `..._JohnHasPublishedPassword_OneWarningForJohnOnly` (FR-317).

**US3 - sessions**

- [x] **T7** Session table and migration - covers NFR-302 (storage), NFR-306 - files: `UserSession.cs`, `UserSessionConfiguration.cs`, `HarmonyContext.cs`, both migrations (via `dotnet ef migrations add AddUserSessions`, docs/migrations.md) - proof: `UserSessionMigrationTests.Migrate_ExistingUsers_KeepsRowsAndClearsRefreshToken` (`[BothProviders]`); the existing `MigrationTests` (applied in order, no pending model changes) stay green.
- [x] **T8** Sessions on sign-in and renewal - covers FR-320, FR-321 to FR-328, FR-355, NFR-302, NFR-305 - files: `IUserSessionService.cs`, `UserSessionService.cs`, `ExpiredSessionCleanup.cs`, `IdentityService.cs` (renewal), `TestClock.cs` - proof: `SessionTests.SignIn_TokenLifetime900Seconds` (FR-320); `SignIn_TwoDevices_BothRenew` (FR-321); `SignIn_TenWithOneExpired_NoneEndedForCap` and `SignIn_TenLive_LeastRecentlyUsedEnded` (FR-322); `Renew_PermissionChanged_NewTokenReflectsIt` (FR-323); `Renew_PreviousToken_RefusedCurrentStillRenews` (FR-355); `Renew_Idle7DaysPlus1Minute_RefusedAndEnded` (FR-324); `Renew_Absolute30DaysPlus1Minute_Refused` (FR-325); `Renew_InactiveUser_RefusedLockedUserRenews` (FR-326); `Renew_BadInputs_Return200InvalidClientToken` (theory a-e, FR-327); `Restart_ExpiredSession_Deleted` (FR-328); `Session_StoresOnlyHash` (NFR-302).

**US4 - sign-in abuse**

- [x] **T9** Lockout, generic messages, published password - covers FR-316, FR-333 to FR-336, FR-356, FR-339, NFR-304 - files: `SignInLockout.cs`, `IdentityService.cs` (sign-in), `IdentityMessages.cs` - proof: `SignInTests.FifthFailure_LocksFor15MinutesCountZero` (FR-333, also for a user with `LockoutEnabled = false`); `Locked_CorrectPassword_GenericNoCountLockUnchanged` (FR-334); `UnknownWrongLocked_IdenticalAnswers` (FR-335); `CorrectPassword_ResetsCountAlsoWhenInactive` (FR-356); `InactiveOrUnconfirmed_MessagesOnlyAfterCorrectPassword` (FR-336); `ExistingEightCharPassword_SignsIn` (FR-339); `PublishedPasswordOutsideDevelopment_GenericAndCounted` and `..._Development_Succeeds` (FR-316); `GenericFailures_OneHashVerificationEach` through a counting `IPasswordHasher` (NFR-304).
- [x] **T10** Rate limit and forwarded headers - covers FR-330, FR-331, NFR-308 (rate-limit log) - files: `SignInRateLimiter.cs`, `SignInRateLimitFilter.cs`, `TokenController.cs`, `Program.cs`, `RemoteAddressStartupFilter.cs` - proof: `RateLimitTests.EleventhRequest_429RetryAfter1To60_NoCount_OtherAddressServed` (FR-330); `TrustedProxy_UsesFirstUntrustedFromRight` and `UntrustedConnection_IgnoresHeader` (FR-331).
- [x] **T11** [P] Gateway appends `X-Forwarded-For` - covers FR-332 - files: `ForwardedForHandler.cs`, gateway `Program.cs`, `ocelot.json`, `ocelot.docker.json`, `tests/Harmony.ApiGateway.UnitTests/**` - proof: `ForwardedForHandlerTests.Send_NoHeader_SetsRemoteAddress` and `Send_ExistingHeader_Appends`; `OcelotRouteTests.CoreRoute_ListsForwardedForHandler_InBothFiles`.
- [x] **T12** Password policy - covers FR-337, FR-338, FR-357 - files: `PasswordPolicy.cs`, `HarmonyPasswordValidator.cs`, `RegisterRequest.cs`, `UserService.cs`, `ServiceCollectionExtensions.cs` (Identity options) - proof: `PasswordPolicyTests` (unit: 11/12/128/129, published, email in upper case, username); `PasswordRuleTests.Register11Chars_RefusedNaming12_12LowercaseSucceeds_129Refused` (FR-337); `ChangeOrResetToPublished_RefusedWithReason` (FR-338); `ChangeToOwnEmailOrUserName_Refused` (FR-357).

**US1/US2 deployment**

- [x] **T13** Compose, Kubernetes and settings files - covers FR-350, FR-351, FR-308, NFR-312 - files: `docker-compose.yml` (header upgrade steps, Api Production, key, administrator, subnet), `docker-compose.postgres.yml`, `.env.example` (**engineer**: `HARMONY_JWT_SIGNING_KEY=`, `HARMONY_ADMIN_EMAIL=`, `HARMONY_ADMIN_PASSWORD=`, `HARMONY_SUBNET=`), `.k8s/base/apps/api.yaml`, `.k8s/README.md` - proof: `CommittedSecretsTests.RepositoryFiles_SetNoSigningKey` turns green, plus the manual Compose and Kubernetes checks in Proof.

**US4 client, US5**

- [x] **T14** [P] Client renewal - covers FR-358, FR-340 to FR-343, NFR-310 - files: `TokenRenewalCoordinator.cs`, `HttpInterceptorManager.cs`, `AuthenticationManager.cs`, `HubSubscriptionManager.cs`, `MainBody.razor.cs`, `tests/Harmony.Client.Infrastructure.UnitTests/**` - proof: `TokenRenewalCoordinatorTests.ExpiresIn50Seconds_RenewsFirst` and `ExpiresIn2Minutes_DoesNotRenew` (FR-358); `TwentyConcurrent_OneRenewalAllGetNewToken` (FR-340); `TwentyConcurrentRepeatedTen_ZeroSignOuts` (NFR-310); `Refused_StorageHasNewerToken_UsesItStaysSignedIn` (FR-341); `Refused_NoNewerToken_SignsOutOnceOneMessageStartPage` with 5 waiters (FR-342); `Renewed_ShowsNoMessage` (FR-343).
- [x] **T15** [P] Client forms and 429 message - covers FR-344, FR-345 - files: `RegisterModel.cs`, `ChangePasswordModel.cs`, `Register.razor(.cs)`, `Account.razor`, `tests/Harmony.Client.Infrastructure.UnitTests/Models/*Tests.cs`, `.../Managers/AuthenticationManagerLoginTests.cs` - proof: `RegisterModelTests.Password11Chars_Invalid_12Valid_129Invalid` and the same for `ChangePasswordModel` (FR-345); `AuthenticationManagerLoginTests.Login429Envelope_ReturnsServerMessage` (FR-344; `ToResult` already reads a non-2xx envelope).

**Cross-cutting and docs**

- [x] **T16** Logging and secret hygiene - covers NFR-303, NFR-308 - files: `ServiceCollectionExtensions.cs` (sensitive logging Development-only), `IdentityService.cs` (log calls) - proof: `LogHygieneTests.SignInRenewalRefusalStartupError_LogNoSecretsOrUnknownEmail`; `LogEventTests.SignInEvents_LoggedAtStatedLevels` (failed sign-in Information, lock Warning, rate limit Information, published-password sign-in and replacement Warning, Development key and legacy secret Warning).
- [x] **T17** Docs - covers NFR-309 and Flagged concerns 3-9 - files: `docs/architecture/overview.md` (secrets, JWT, known issues, Compose and Kubernetes Api as Production), `docs/roadmap.md` (R-11 notes; new rows: user deactivation, registration enumeration), `spec.md` (concerns accepted; FR-345 note), `harmony-docs` pages (separate PR) - proof: the spec's searches ("default user", "admin@harmony", "Pa$$w0rd", "sign in", "login") over harmony-docs, recorded in the PR, find no production instruction to use a default user.

### Coverage

| Requirement | Task(s) | Test(s) |
|---|---|---|
| FR-301 | T1 | `IdentityConfigurationValidatorTests..._KeyMissingOutsideDevelopment_...`, `StartupConfigurationTests.Start_ProductionWithoutKey_StopsBeforeListening` |
| FR-302 | T1 | `..._Key31Bytes_...`, `Start_ShortOrPublishedKey_StopsInEveryEnvironment` |
| FR-352 | T1 | `..._PublishedKey_...`, `Start_ShortOrPublishedKey_...` |
| FR-303 | T2 | `DevelopmentKeyTests.Start_DevelopmentWithoutKey_...` |
| FR-304 | T4 | `AppHostSigningKeyTests.AppHost_DefinesPersistedJwtKeyOf64_PassedToApi` + manual check |
| FR-305 | T2 | `SignInTests.Token_SignIn_HasIssuerAudienceHs256` |
| FR-306 | T2 | `TokenValidationTests.Account_BadToken_Returns401NotAuthorized` |
| FR-353 | T2 | `TokenValidationTests.Account_BadToken_BodyHasNoExceptionText` |
| FR-307 | T2 | `AnonymousWithBadTokenTests.Refresh_ExpiredBearer_ReturnsOnlyRenewalAnswer` |
| FR-308 | T3, T13 | `CommittedSecretsTests.RepositoryFiles_SetNoSigningKey` |
| FR-309 | T1, T2 | `LegacySecretTests.Start_WithAppConfigurationSecret_TokenSignedWithItGets401` |
| FR-310 to FR-315, FR-317 | T6 | `SeedingTests.*`, `InitialAdministratorValidatorTests.*` |
| FR-316 | T9 | `SignInTests.PublishedPasswordOutsideDevelopment_*`, `..._Development_Succeeds` |
| FR-320 | T8 | `SessionTests.SignIn_TokenLifetime900Seconds`, `LoginRequiredTests` (expired message, existing) |
| FR-354 | T1 | `IdentityConfigurationValidatorTests..._NumberOutOfRange_...` |
| FR-321 to FR-328, FR-355 | T8 | `SessionTests.*` |
| FR-330, FR-331 | T10 | `RateLimitTests.*` |
| FR-332 | T11 | `ForwardedForHandlerTests.*`, `OcelotRouteTests.*` |
| FR-333 to FR-336, FR-356, FR-339 | T9 | `SignInTests.*` |
| FR-337, FR-338, FR-357 | T12 | `PasswordPolicyTests.*`, `PasswordRuleTests.*` |
| FR-344, FR-345 | T15 | `AuthenticationManagerLoginTests.*`, `RegisterModelTests.*`, `ChangePasswordModelTests.*` |
| FR-358, FR-340 to FR-343 | T14 | `TokenRenewalCoordinatorTests.*` |
| FR-350, FR-351 | T13 | `CommittedSecretsTests` + manual Compose and Kubernetes checks (Proof) |
| NFR-301 | T1, T2 | validator and `TokenValidationTests` (alg `none`, other issuer and audience) |
| NFR-302 | T7, T8 | `UserSessionMigrationTests`, `SessionTests.Session_StoresOnlyHash` |
| NFR-303 | T16 | `LogHygieneTests.*` |
| NFR-304 | T9 | `SignInTests.GenericFailures_OneHashVerificationEach` |
| NFR-305 | T8 | `SessionTests.SignIn_TenLive_*`, `Restart_ExpiredSession_Deleted` |
| NFR-306 | T7 | `UserSessionMigrationTests.*` (both providers) |
| NFR-307 | T5 | the full existing Api suite, unchanged expectations |
| NFR-308 | T1, T10, T16 | `StartupConfigurationTests` (Critical), `LogEventTests.*` |
| NFR-309 | T17 | the recorded harmony-docs searches |
| NFR-310 | T14 | `TokenRenewalCoordinatorTests.TwentyConcurrentRepeatedTen_ZeroSignOuts` |
| NFR-311 | T1 | validator range tests; every test factory sets values through settings |
| NFR-312 | T3, T13 | `CommittedSecretsTests.*` |

## Risks and what could break

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| **Riskiest step: T2's JwtBearer change.** Every authorization test rests on token validation. If issuer and audience are missing from `TestTokens`, or the token handler validates lifetime before the signature, the whole matrix turns red, or FR-306(f) shows "expired" instead of "not authorized". | Medium / high | T2 runs the full Api suite before commit (T5). FR-306(f) is a named test. If the handler checks lifetime first, `OnChallenge` re-validates with lifetime off before choosing the message. Log it as a deviation. |
| Existing Api tests sign in more than 10 times a minute from one null address. | High / medium | `ApiTestHost` sets `SignInRequestsPerMinute = 10000`. Rate-limit tests use their own factory. |
| A per-test factory per seeding, clock or rate-limit test (about 15 extra hosts and databases) slows the Api suite. | Medium / low | Seeding and startup-error tests share one class each; non-seeding tests reuse the main database; the time is recorded in the PR against the 8-minute budget (spec #22 NFR-001). |
| Development seeding without the policy breaks if someone uses `UserManager.CreateAsync(user, password)`. | Low / medium | `DemoAccountsSeeder` hashes directly; `SeedingTests..._Development_CreatesDemoAccounts` signs in with the published password. |
| `${HARMONY_JWT_SIGNING_KEY:?}` makes every `docker compose` command (even `down`) fail until `.env` has the key. | Certain / low | Header comment and harmony-docs say so; the spec accepts it. |
| The explicit Compose subnet collides with an existing local network. | Low / medium | `HARMONY_SUBNET` overrides it; documented. |
| Kubernetes `10.1.0.0/16` is wrong for a cluster, so every caller shares one rate-limit bucket, or too much is trusted. | Medium / low | The README explains how to set the pod CIDR; Flagged concern 3 is accepted. |
| Lockout updates race (`ConcurrencyStamp`) under parallel failures. | Low / low | A failed update is ignored; the next failure counts; the rate limit caps attempts. |
| Turning EF sensitive logging off outside Development hides parameter values that operators used to see. | Low / low | Development keeps it; noted in the overview. |
| Client: removing `MainBody`'s subscription leaves a path without renewal. | Low / medium | `MainLayout` wraps `MainBody`, so its subscription covers every signed-in page. A manual check of the board page is in Proof. |
| Older clients keep the 6-character form check. | Certain / low | The server enforces 12 and answers 200 `Succeeded: false` with the message. |

## Alternatives considered

| Option | Why not chosen |
|---|---|
| Built-in `AddRateLimiter` with a fixed-window partition | Its `Retry-After` metadata is always the full window, not the time left (FR-330), and its clock cannot be injected for tests. |
| Ocelot `UpstreamHeaderTransform` `"X-Forwarded-For": "{RemoteIpAddress}"` | It replaces the header instead of appending (FR-332 "Y, X"). |
| Identity's own lockout (`AccessFailedAsync`, `CheckPasswordSignInAsync`) | It does nothing when `LockoutEnabled` is false, so existing rows would need a data migration, and its clock is fixed. |
| Validation with `ValidateOnStart` only | It runs at `app.Run()`, after migrations and seeding. Resolving the options right after `Build()` stops earlier and predictably. |
| `Microsoft.Extensions.TimeProvider.Testing` | A new package; a 10-line `TestClock : TimeProvider` is enough. |
| bUnit for the client | A new package; the logic moves into a plain class (`TokenRenewalCoordinator`) and models that unit tests reach without rendering. |
| A `LockoutEnabled = true` data migration | Ignoring the flag needs no data change and covers accounts created any way. |
| Keeping `[MinLength(12)]` on the shared `RegisterRequest` | `[ApiController]` would answer 400 ProblemDetails, against the spec's 200 `Succeeded: false` contract, and the client would show the generic message. |

## Migration and rollback

- **Migration:** `AddUserSessions` in both migrations projects, generated with `dotnet ef migrations add` (docs/migrations.md), with the snapshot never hand-edited. It creates `identity.UserSessions` (FK to `identity.Users`, cascade) and runs one `UPDATE` that sets `RefreshToken` to NULL; the column is nullable on both providers. It is additive and safe on existing data, and runs at startup through `Database.Migrate()` (NFR-306). The `RefreshToken` and `RefreshTokenExpiryTime` columns stay for rollback; dropping them is a later release (ADR follow-up).
- **No feature flag** (spec Rollout).
- **Rollback:** deploy the previous release with `AppConfiguration:Secret` set to a new value (not the published key). It ignores `UserSessions` and the cleared column; users sign in once more. No down-migration is needed. Running one would drop sessions only.
- **Upgrade steps** (Compose header, `.k8s/README.md`, harmony-docs): the spec's Rollout steps 1-5.

## Proof (definition of done)

- Build: `dotnet build Harmony.slnx` - ends with `0 Error(s)`; code warnings not above `WARNING_BASELINE` (585).
- Test: `dotnet test --solution Harmony.slnx` - all green, including both new unit test projects.
- Integration tests: `dotnet test --project tests/Harmony.Infrastructure.IntegrationTests -p:HarmonyIntegrationTests=true` - all green (T7 changes the data layer).
- Api tests: `dotnet test --project tests/Harmony.Api.IntegrationTests -p:HarmonyIntegrationTests=true` - all green; `--filter-trait "Requirement=FR-0xx/1xx/2xx"` groups unchanged (NFR-307).
- Format: `dotnet format Harmony.slnx --verify-no-changes --include <changed files>` - exit 0.
- Every FR-301 to FR-358 and NFR-301 to NFR-312 ID has at least one passing test tagged `[Trait("Requirement", "<ID>")]`, except the manual parts named below.
- **Manual checks (engineer, evidence in the PR):**
  - Aspire (FR-304): `dotnet run --project src/Aspire/Harmony.AppHost`; user secrets hold `Parameters:jwt-signing-key` (64 characters or more); the Api resource shows `IdentityConfiguration__SigningKey`; a second run keeps the value; signing in as `admin@harmony.com` works.
  - Compose (FR-350): without the key, `docker compose up` stops naming `HARMONY_JWT_SIGNING_KEY`; with it, the Api logs `Production`, no demo account exists, and sign-ins through the gateway from two hosts are limited separately.
  - Kubernetes (FR-351): without `jwt-signing-key`, the Api pod fails with an event naming the key; with it, the Api runs as Production.
  - Client (FR-340, FR-343): with `AccessTokenMinutes = 5`, open a board after the token is near expiry; the browser network tab shows one `token/refresh` call and no snackbar.
- harmony-docs PR open with NFR-309 pages; the search results are recorded.
- The PR checklist includes the release notes leading with upgrade steps and a GitHub security advisory (Flagged concern 4).

## Deviations log

Update this table in the same commit as any change that departs from the plan.

| Date | Task | What changed and why |
|---|---|---|
| 2026-12-03 | T1 | The `IdentityConfiguration` defaults block is added to `appsettings.json` only; `appsettings.Production.json` only loses `Secret`, because Production inherits the block and a second copy could drift. |
| 2026-12-03 | T1 | Harness additions beyond the listed files: `Harness/SeparateHosts.cs` (an xUnit collection, so classes that start their own host never build two hosts at once) and `Harness/Published.cs` (the published key, which tests need to prove it is refused; production code knows only its hash). `ApiTestHost.Secret` is renamed `SigningKey`, and `ApiTestHost` gains `DefaultSettings()`, `CreateFactory(environment, configure)` and `DatabaseExistsAsync(name)`. `HarmonyApiFactory` takes a settings dictionary and an environment instead of the secret. |
| 2026-12-03 | T1 | `IdentityService` and the JwtBearer options read `IdentityConfiguration:SigningKey` until T2 adds `ISigningKeyProvider`. Between the T1 and T2 commits, a Development run with no key starts but cannot issue tokens. `GetApplicationSettings` becomes `AddApplicationSettings`, because nothing reads the returned value once `Secret` is gone. `IdentityService.cs` got whitespace formatting (pre-existing diagnostics), so the format check passes for the file. |
| 2026-12-03 | T1 | Extra validator unit tests beyond the named proof: `Validate_KeyMissingInDevelopment_Succeeds`, `Validate_Key32BytesOfTwoByteCharacters_Succeeds`, `Validate_NumberInRange_Succeeds`, `Defaults_MatchConfigurationContract`. The range theory also covers every other number, `Issuer` and `Audience`. |
| 2026-12-03 | T2 | The riskiest-step mitigation was needed: the token handler checks the lifetime before the issuer and audience, so an expired token with another issuer or audience failed as "expired". New `src/Services/Harmony.Api/Identity/BearerChallenge.cs`: when the failure is `SecurityTokenExpiredException`, `OnChallenge` checks the token again through `TokenValidation.Create(..., validateLifetime: false)` and says "The Token is expired." only if that passes. `TokenValidationTests` adds the cases "other issuer, expired" and "other audience, expired" to FR-306's (a) to (f). |
| 2026-12-03 | T2 | Harness additions: `Harness/IdentityClient.cs` (sign-in and renewal calls), `HarmonyApiFactory.CreateApiClient(token)` (used by `ApiTestHost.CreateClient`), an optional `databaseName` on `ApiTestHost.CreateFactory` (FR-303's restart on the same database), and `TestTokens.Unsigned` for `alg: none`. `TestTokenTests.UserBoards_TokenSignedWithOtherKey_IsNot2xx` is renamed `..._Returns401` and tagged FR-306, as planned. Extra test: `AnonymousWithBadTokenTests.Refresh_InvalidBearer_ReturnsOnlyRenewalAnswer`. |
| 2026-12-03 | T2 | `ISigningKeyProvider.Key` is a `byte[]`, because Harmony.Application does not reference Microsoft.IdentityModel. The renewal check's own `alg` comparison is removed: `ValidAlgorithms = [HS256]` in `TokenValidation` covers it. `ValidateIdentitySettings` also creates the key provider, so the Development-key Warning is logged at startup, and logs the FR-309 Warning when `AppConfiguration:Secret` has a value. Access tokens keep the 2-day lifetime until T8 (FR-320). |
| 2026-12-03 | T3 | `RepositoryFiles_SetNoSigningKey` is green when added, not red until T13: T1 already removed the only committed values (`appsettings*.json`), and no Compose, Kubernetes or `.env.example` file names the key yet. Its red was shown against the pre-T1 `appsettings.json`, restored temporarily from `ade0efc3`, where it reported `AppConfiguration:Secret`. It still guards T13 and the engineer's `.env.example` edit. Two extra tests prove the scanner's own rules: `TextViolations_LiteralValues_AreFoundAndReferencesAreNot` and `JsonViolations_SectionValue_IsFoundAndEmptyIsNot`. |
| 2026-12-03 | T4 | `AddGeneratedSecret` in AppHost.cs gains an optional `minLength` (default 24, as before), and the key is `builder.AddGeneratedSecret("jwt-signing-key", minLength: 64)`, the same persisted secret parameter as the other generated secrets. The FR-304 manual check (stored value, second run unchanged, admin sign-in) is still open for the engineer. |
| 2026-12-03 | T5 | Gate passed at `4d887810`: the full Api suite is green (795 tests), and `git diff origin/develop` shows no change under `tests/Harmony.Api.IntegrationTests/Authorization`, `Membership` or `Cards`. The only changed existing test files are the harness files the plan lists (`ApiTestHost.cs`, `ApiTestHostTests.cs`, `HarmonyApiFactory.cs`, `TestTokens.cs`, `TestTokenTests.cs`). |
| 2026-12-03 | T6 | `PasswordPolicy` (Harmony.Shared) and `PasswordPolicyTests` move forward from T12, because FR-315's `InitialAdministratorValidator` checks the password against the policy. T12 still adds `HarmonyPasswordValidator`, the Identity options, `RegisterRequest`, `UserService` and `PasswordRuleTests`. |
| 2026-12-03 | T6 | `DemoAccountsSeeder` and `InitialAdministratorSeeder` both have `Order = 2`; only one acts per environment. `DemoAccountsSeeder.Accounts` lists the two demo accounts for FR-317. The seeder registrations of the two database providers move into one private `AddSeeders()`. `DatabaseUsersSeeder` and `DatabaseWorkspaceSeeder` are unchanged: both are switched off (`_active = false`). The FR-317 test counts the "still has the published password" Warnings: the FR-314 replacement logs its own Warning with the administrator's ID (NFR-308), which the acceptance scenario's "none names admin's" does not mean. |
| 2026-12-03 | T7 | Migrations `20261203144818_AddUserSessions` (SQL Server) and `20261203144841_AddUserSessions` (PostgreSQL), generated with `dotnet ef migrations add` (tools 10.0.0); the only hand edit is the `migrationBuilder.Sql` `UPDATE` that clears `RefreshToken` in each `Up()`. `UserSessionMigrationTests` migrates to the migration before `*_AddUserSessions`, inserts a user with plain SQL (today's model already has the new table), then migrates to the end. |
| 2026-12-03 | T8 | `TokenController.Refresh` (not in the file list) takes `[FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest?`: with the Api's nullable reference types, an empty body was a 400, and FR-327 (a) needs the 200 "Invalid Client Token.". `Program.cs` registers `TimeProvider.System` with `TryAddSingleton`; `ServiceCollectionExtensions` registers `IUserSessionService` and adds `ExpiredSessionCleanup` (Order 10) to `AddSeeders()`. |
| 2026-12-03 | T8 | `IUserSessionService` returns `IssuedSession(RenewalToken, ExpiresUtc)`; `RotateAsync` is a compare-and-swap on the session ID and the old token hash, so a concurrent renewal with the same token gets null and the same refusal. `IdentityService` no longer writes `HarmonyUser.RefreshToken`/`RefreshTokenExpiryTime` (cleared by T7's migration, the columns stay); `GenerateRefreshToken` is removed. Access tokens carry an `iat` claim added by hand (so `JwtSecurityToken` does not map a second one) and expire `AccessTokenMinutes` after `TimeProvider`'s now. |
| 2026-12-03 | T8 | Harness: `ApiTestHost.CreateFactory` and `HarmonyApiFactory` take an optional `TimeProvider` (`TestClock`), used only by `SessionClockTests` (collection "Separate hosts"). The shared-host `SessionTests` age sessions by editing their `UserSessions` rows instead of moving a clock. |
| 2026-12-03 | T9 | `..._Development_Succeeds` is `DevelopmentSignInTests.PublishedPassword_Development_Succeeds`, a class in the "Separate hosts" collection, so `SignInTests` stays on the shared host. It, `ExistingEightCharPassword_SignsIn` (FR-339) and FR-305's test were green on arrival: they guard behaviour that T9 must keep. Harness: `Harness/PasswordHashCounter.cs` replaces Identity's hasher in every test host and records each verification by account and password, so parallel tests do not count each other's; `ApiTestHost.PasswordHashes` exposes it. |
| 2026-12-03 | T9 | The unknown-account hash is made on the first unknown-account sign-in, not at startup, and kept for the process; that one request also pays for the hash. A locked account's verification and the published password's go through `UserManager.CheckPasswordAsync`, which verifies once (and may rehash). `IdentityService` loses its unused `SignInManager`; `SignInLockout` is registered in `AddApplicationServices`. `IdentityMessages` also holds `InvalidClientToken` and `TooManySignInAttempts` (T10). The renewal check returns early when the token has no user ID, which removes a nullable warning T8 added. |
| 2026-12-03 | T10 | The limiter, the filter and the `ForwardedHeadersOptions` are registered by a new `AddSignInProtection()` in `ServiceCollectionExtensions.cs`, which `Program.cs` calls; the empty-`TrustedProxies` loopback default is applied in the same `Configure` step instead of a separate post-configure. The rate-limit Information log (NFR-308) is written here and checked in `RateLimitTests.EleventhRequest_*`; T16 still adds it to `LogEventTests`. Harness: `RemoteAddressStartupFilter` is registered in every test host and sets the connection address from the `X-Test-Remote-Address` header; `ApiTestHost.DefaultSettings()` sets `SignInRequestsPerMinute` to 10000, and `RateLimitTests` (collection "Separate hosts") removes it. |
| 2026-12-03 | T11 | The new `tests/Harmony.ApiGateway.UnitTests` is added to `Harmony.slnx` and sets `SqlClientVersion` 7.1.2, the gateway's own SqlClient line, because its reference to the gateway brings `MMLib.SwaggerForOcelot` (no new package or version). The gateway also calls `AddHttpContextAccessor()` for the handler. Extra test: `ForwardedForHandlerTests.Send_MappedIPv4_AppendsIPv4`. The red step used a pass-through handler, so the tests failed on behaviour, not on compilation. Checked by starting the gateway: the route files load and `/core` requests go through the handler to the downstream call. |
| 2026-12-03 | T12 | `PasswordRuleTests.Register11Chars_*` also registers a 5-character password and expects 200 with the length message, which proves `[MinLength(6)]` is gone. Change-password needed no code change: `AccountService.ChangePasswordAsync` already returns Identity's error descriptions. `RegisterRequest` is still the client's register model until T15, so the client form loses its 6-character check until T15 adds `RegisterModel`. `UserService.cs` got whitespace formatting (pre-existing diagnostics), so the format check passes for the file. |
| 2026-12-03 | T13 | `docker-compose.postgres.yml` needs no change: Compose merges its `api.environment` with the base file's, so the key, administrator and trusted-proxy settings apply on PostgreSQL too (checked with `docker compose config -q` on both files, with and without the key: without it Compose stops and names `HARMONY_JWT_SIGNING_KEY`). Because Compose interpolates the whole file, every compose command, `build` and `down` included, needs the key; the header says so. The Kubernetes manifest was checked with `kubectl kustomize` on `api.yaml` alone. `CommittedSecretsTests` stays green with the new references. Still open for the engineer: the four empty lines in the env example file (`HARMONY_JWT_SIGNING_KEY`, `HARMONY_ADMIN_EMAIL`, `HARMONY_ADMIN_PASSWORD`, `HARMONY_SUBNET`) and the manual Compose and Kubernetes checks in Proof. |
| 2026-12-03 | T14 | `IAuthenticationManager` loses `RefreshToken`, `TryRefreshToken` and `TryForceRefreshToken` (only the interceptor called them) and gains `RenewAsync(accessToken, renewalToken)`, which sends one renewal, stores the new tokens and returns the new access token, or null when refused. The coordinator's clock and delay are an internal constructor (`InternalsVisibleTo` the new `tests/Harmony.Client.Infrastructure.UnitTests`, added to `Harmony.slnx`); the public one uses `TimeProvider.System` and `Task.Delay`. A started renewal first re-reads storage, so a caller that read the tokens before the previous renewal stored new ones does not renew again. An `HttpRequestException` during renewal counts as a refusal (FR-341, then FR-342), as the old interceptor's catch did. The interceptor now sets the header to the token the coordinator returns, also when it did not renew, and no longer skips paths containing "accounts". `ExpiresIn50Seconds_RenewsFirst` is a theory that also covers an expired token. `HubSubscriptionManager.cs` got whitespace formatting (pre-existing diagnostics). The browser check of FR-358 (board load with a token that expires in 50 seconds) is left for verification. |
| 2026-12-03 | T15 | `RegisterModel` (Client.Infrastructure `Models/Account`) has `ToRequest()`, proved by the extra `RegisterModelTests.ToRequest_CopiesEveryField`; it leaves out `ActivateUser` and `AutoConfirmEmail`, which the form never set and the Api ignores. Both length rules use the policy's messages (`MinLength`/`MaxLength` with `PasswordPolicy.TooShortMessage`/`TooLongMessage`), and both password fields show `PasswordPolicy.HelperText`; `Register.razor` and `Account.razor` add `@using Harmony.Shared.Constants.User`. `AuthenticationManagerLoginTests.Login429Envelope_ReturnsServerMessage` was green on arrival, as the plan expected (`ToResult` already reads a non-2xx envelope); it guards FR-344. The browser check of the forms is left for verification. |
| 2026-12-03 | T16 | `LogEventTests.SignInEvents_LoggedAtStatedLevels` checks the new sign-in events (failed sign-in and unknown account at Information, lock and published-password sign-in at Warning, with the user ID and never the email) and the FR-314 replacement Warning, using `SeedingTests`' upgraded-install helpers (now `internal`). The rate-limit Information, the Development-key Warning and the legacy-secret Warning stay checked in `RateLimitTests`, `DevelopmentKeyTests` and `LegacySecretTests`, which already assert their levels. A sign-in with the published password outside Development logs that Warning instead of the wrong-password Information. `SignInLockout.RecordFailureAsync` returns whether it locked the account, so `IdentityService` logs the lock. The EF contexts read the environment through the `AddDbContext` overload with the service provider; `LogTo` and detailed errors are unchanged. `LogHygieneTests` was red on the unknown email in EF's SQL parameter log, which is what the Development-only sensitive logging fixes. |
| 2026-12-03 | T17 | `spec.md` needed no change: the Flagged concerns were already accepted and the FR-345 note already existed. The roadmap records user deactivation and registration enumeration as bullets under Later ("From R-11"), the form that section uses, instead of numbered rows, and strikes through the sensitive-logging line T16 fixed. `overview.md` also adds Known issues for concerns 3, 4, 5, 7 and 8. harmony-docs is committed locally on its own branch `feature/44-identity-token-hardening` (from `origin/main`), not pushed: `deployment.md` (new section "Accounts, signing key and sign-in": settings, defaults, demo accounts, upgrade, rollback, passwords), `aspire.md`, `before-running.md`, `docker/README.md` and `docker/kubernetes.md`. The searches over its `.md` files find `admin@harmony` and `Pa$$w0rd` only where the page says Development only (`aspire.md`, `before-running.md`, `deployment.md`) or as an example email in the upgrade steps with a new password; "sign in"/"login" also match SQL Server logins, the GitHub and dashboard sign-in and feature lists; "default user" finds nothing. No page tells a production install to use a default user. |
