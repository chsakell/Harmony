# Changelog

All notable changes to Harmony are recorded in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and Harmony follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Releases before 3.0.0 are listed only on the [GitHub releases page](https://github.com/chsakell/Harmony/releases).

## [Unreleased]

## [3.2.0] - 2026-12-28

This release adds sprint lifecycle rules and lets you delete an Idle sprint. It also fixes races that could leave a board without an Admin or move a sprint's issues halfway, and updates packages with high-severity advisories. The bundled client needs no change from you. An integration that completes sprints through the Api must read **Upgrading from 3.1.0** first.

### Upgrading from 3.1.0

1. **Update sprint completion calls.** Change any script or integration that calls `POST api/Sprints/{id}/complete` directly. When it has unfinished issues, it must name exactly one destination. To move them to a new sprint, it must also send `NewSprintStartDate` and `NewSprintEndDate`. The Harmony client already does this. (#56)
2. **Deploy the Api and the client together.** The Api migrates the database at startup, on SQL Server or PostgreSQL, to store when a sprint was completed.

### Added

- An Idle sprint can be deleted, in the Api (`DELETE api/Sprints/{id}`) and from the Sprints and Sprint views. Its issues move to the backlog; archived issues and a linked retrospective stay, without the sprint. The confirmation says how many issues will move. (#56)
- A completed sprint records when it was completed (`DateCompleted` in `SprintDto` and `SprintSummary`). Sprints completed before this release have no completion time. (#56)

### Changed

- **Breaking:** "Move to a new sprint" when completing a sprint needs the new sprint's start and end dates (`NewSprintStartDate` and `NewSprintEndDate`). A request without them is refused. The complete dialog asks for them, pre-filled with today and the completing sprint's length. (#56)
- Completing a sprint that has unfinished issues needs exactly one destination: the backlog, an open sprint of the same board, or a new sprint. Without one the Api answers 409; with more than one it refuses the request. The complete dialog keeps Complete disabled until one is chosen. (#56)
- The Api enforces the sprint lifecycle: only an Idle sprint with both dates can be started, only an Active sprint can be completed, a Completed sprint keeps its dates and a running sprint keeps its start date. A refused action answers 409 with the reason, which the client shows before it reloads the page. (#56)
- A board opened without a chosen sprint shows the Active sprint that starts first (empty start dates last, then by name), and lists its Active sprints in that order. (#56)

### Fixed

- Completing a sprint brought archived issues back and moved finished ones. Only unfinished issues move now; archived and finished issues stay in the completed sprint. (#56)
- A completion whose "create new sprint" step failed crashed the request, and a failure halfway through left issues half-moved. Each start, completion, edit and delete now runs in one transaction under a board lock, so two users acting on the same board's sprints at once cannot both succeed. (#56)
- Completing a sprint into another sprint put the moved issues in whichever list the database returned first. They now go to the open TODO or IN_PROGRESS list with the lowest position, at its end, in their previous order. (#56)
- Two member changes made at the same moment could leave a board without an Admin, for example two Admins demoting each other. Competing changes now run one after the other. The second is refused with the usual "last Admin" message and changes nothing. (#35)
- Renaming an inactive workspace, changing its status or reading its info answered 200 as if the workspace were found. The Api now answers 404, as it does for the workspace's other calls. (#38)
- GitHub activity was not linked to a card when its key sat next to `.` or `,`, as in `feature/harm-10.support-github-integration`. It was also missed when the same key appeared earlier in the name as part of a longer word. Both are found now. (#7)

### Security

- ASP.NET Core and EF Core are updated to 10.0.16. Transitive packages are pinned to fixed versions for these high-severity advisories: Microsoft.AspNetCore.Identity (GHSA-47j5-f64q-w7xc, GHSA-fq9x-gv3c-8fxr), Microsoft.Bcl.Cryptography (GHSA-jhxf-6qff-p2jg), Microsoft.AspNetCore.Mvc.NewtonsoftJson through Ocelot (GHSA-ffhp-5cmr-mj35) and YamlDotNet through the Aspire AppHost (GHSA-r5w3-c3gf-w53h). (#57)

## [3.1.0] - 2026-12-04

This release hardens sign-in and tokens, and removes a mapping library with known security flaws. A self-hosted server needs a signing key before it upgrades: read **Upgrading from 3.0.0** first. Everyone is signed out once after the upgrade.

### Upgrading from 3.0.0

1. **Set a signing key.** Generate a key of at least 32 bytes, for example with `openssl rand -base64 48`. Outside Development, the Api does not start without one. (#44)
   - Docker Compose: `HARMONY_JWT_SIGNING_KEY` in `.env`. Every compose command stops until it is set.
   - Kubernetes: `jwt-signing-key` in `harmony-secrets`.
   - Other hosts: `IdentityConfiguration:SigningKey`.
   - The Aspire AppHost generates a key for local runs.
2. **Name the administrator.** Set an administrator's email and a new password of 12 to 128 characters. (#44)
   - Docker Compose: `HARMONY_ADMIN_EMAIL` and `HARMONY_ADMIN_PASSWORD`.
   - Kubernetes: `admin-email` and `admin-password`.
   - Other hosts: `InitialAdministrator:Email` and `InitialAdministrator:Password`.

   On a new server, this creates the only account; without it, nobody can sign in. On an upgraded server, if that account still has the published default password, the Api replaces it at startup.
3. **Trust your proxy.** Behind an ingress or load balancer, add its network to `IdentityConfiguration:TrustedProxies`, so that the sign-in rate limit sees each caller's own address. With Docker Compose, run `docker compose down` once so that the network is re-created. If the default subnet is in use, set `HARMONY_SUBNET`, `HARMONY_IP_RANGE` and `HARMONY_GATEWAY_IP`. (#44)
4. **Deploy.** The Api migrates the database at startup, on SQL Server or PostgreSQL. It then refuses tokens signed with the old key, so every user signs in once.
5. **Clean up.** Remove `AppConfiguration:Secret` from any custom configuration; it is ignored.

Outside Development, any other account that still has the published default password, such as `john@harmony.com`, can no longer sign in. Harmony has no way yet to reset another user's password. (#44)

### Added

- Each sign-in starts its own session, so a user can stay signed in on up to 10 devices. A session ends after 7 days without use, or 30 days after sign-in. (#44)
- An account is locked for 15 minutes after 5 failed sign-ins. (#44)
- Each address may try to sign in 10 times a minute. After that, the sign-in page says "Too many sign-in attempts. Try again later." (#44)
- The gateway passes the caller's address on to the Api in `X-Forwarded-For`. (#44)
- Sign-in events are logged without personal data. (#44)

### Changed

- **Breaking:** outside Development, the Api needs a signing key and creates no demo accounts. It creates only the administrator you configure. (#44)
- **Breaking:** access tokens last 15 minutes and renew in the background. A token signed with another key, or issued by or for another server, is refused. (#44)
- **Breaking:** outside Development, the published default password no longer signs in. (#44)
- New and changed passwords need 12 to 128 characters, and the published default password cannot be chosen. Existing passwords keep working. (#44)
- Sign-in gives the same answer for an unknown email, a wrong password and a locked account. "Not active" and "email not confirmed" are shown only after the correct password. (#44)
- A deactivated user loses access within 15 minutes. A signed-in user gets permission changes at the next renewal. (#44)
- The web client renews the token once for all waiting requests, also across browser tabs, and no longer shows "Refreshed Token." (#44)
- Harmony maps data with Mapperly and dispatches requests with Mediator instead of AutoMapper and MediatR. Both are open source and generate their code at build time. Nothing that users see changes. (#46)

### Removed

- AutoMapper and MediatR. (#46)
- The `AppConfiguration:Secret` setting, which held the published signing key. (#44)

### Fixed

- The Api did not start when its `Files` folder was missing. (#48)
- A card attachment upload could store only part of the file. (#49)
- A token renewal with an expired or malformed token failed with 500. (#44)
- Several requests that found an expired token at the same time could sign the user out. (#44)

### Security

- Anyone could sign a token for any user, administrators included, with the signing key published in the repository. Fixed by #44.
- Every server created `admin@harmony.com` and `john@harmony.com` with a published password. Fixed by #44.
- Sign-in had no lockout or rate limit, and its messages revealed whether an account existed. Fixed by #44.
- AutoMapper 14.0.0, shipped by every service and the browser client, had three high-severity denial-of-service advisories (GHSA-rvv3-g6hj-g44x, GHSA-6vhm-j9h7-f9gh, GHSA-gpwp-5797-mjff). Fixed by #46.

## [3.0.0] - 2026-12-02

This release closes the open doors of the core API and checks board and workspace access on every request. Read **Upgrading from 2.x** before you upgrade a self-hosted server.

### Upgrading from 2.x

- **Set a GitHub webhook secret.** The SourceControl service now answers every GitHub delivery with 503 until a secret is configured. Use `GITHUB_WEBHOOK_SECRET` with Docker Compose or the `github-webhook-secret` key of `harmony-secrets` on Kubernetes, then enter the same value in each repository's webhook settings on GitHub. The Aspire AppHost generates the secret for local runs. (#40)
- **Log in before calling the API.** Scripts and integrations that called the core API anonymously must now log in first. (#25)
- **Expect 403 and 404.** A refused request now gets 404 when the caller cannot see the workspace, board or item, and 403 when they can see it but their role does not allow the change. Before, it got 200 with an error in the body. (#27)
- **Build with .NET 10.** Building from source needs the .NET 10 SDK, and the solution file is now `Harmony.slnx`.

### Added

- Local development runs the whole system with one command through .NET Aspire (`dotnet run --project src/Aspire/Harmony.AppHost`), with tracing, health checks and resilience shared by every service.
- GitHub webhook deliveries are checked against their signature. Deliveries that are unsigned or signed with the wrong secret are refused with 401. (#40)

### Changed

- **Breaking:** every core API endpoint requires a login, except login, token refresh, registration, email confirmation, forgot password and reset password. (#25)
- **Breaking:** user and role administration require the matching administration permission. Before, any caller could manage users and roles, including making themselves an administrator. (#25)
- **Breaking:** the account and notification settings endpoints no longer take a user ID. They always return the logged-in user's own data. (#25)
- **Breaking:** workspaces and boards are open only to the people who may see them. Private boards are open to their members, Workspace boards to members of the workspace, and Public boards to anyone logged in, but read-only for non-members. (#27)
- **Breaking:** board roles are enforced. Observers can view a board and its cards but cannot change anything, comments included. Only Members and Admins can change a board and its content. (#27)
- Only a board Admin can add, remove or change the role of board members, and nobody can raise their own role. Only a workspace's creator can manage its members, rename it or change its status. (#27)
- Only a comment's author can edit it. (#27)
- Card search, advanced search and board lists return only boards the user may see. (#27)
- Removing a member, changing their role or changing a board's visibility takes effect on the member's next request, not up to five minutes later. (#27)
- The server works out which board a card, list, label, checklist, comment, sprint or attachment belongs to, and no longer trusts a board named in the request. (#27)
- A GitHub delivery that fails now gets a 5xx response, so it shows in GitHub's Recent Deliveries and can be redelivered. Before, failures were hidden behind 200. Deliveries for the same repository are processed one at a time. (#40)
- Harmony runs on .NET 10 with updated packages.

### Removed

- The test endpoint that sent a hard-coded email notification. (#25)
- The API explorer outside the Development environment. (#25)

### Fixed

- Reordering the backlog moved cards on every board, not only on the board being reordered. (#11)
- Reordering the backlog failed after saving because the board ID was missing. (#15)
- Card search returned nothing when no card was excluded from the search. (#17)
- Creating or deleting a card link failed with 500 when the board's card summaries were not cached. (#29)
- Member changes on a retrospective board stored rows that granted nothing. A retrospective Admin row also blocked removing someone from the workspace. (#30)
- Removing a member from an inactive workspace failed with 500. It now answers 404. (#34)
- A branch-deletion push from GitHub failed, and the failure was hidden. It is now accepted. (#40)

### Security

- Anonymous callers could list users, change roles and permissions, and take over a server reachable from the internet. Fixed by #25.
- Any logged-in user could read or change another team's boards and cards, and add themselves to any board as Admin. Fixed by #27.
- Anyone could send forged GitHub webhook deliveries to SourceControl. Fixed by #40.

[Unreleased]: https://github.com/chsakell/Harmony/compare/v3.2.0...HEAD
[3.2.0]: https://github.com/chsakell/Harmony/compare/v3.1.0...v3.2.0
[3.1.0]: https://github.com/chsakell/Harmony/compare/v3.0.0...v3.1.0
[3.0.0]: https://github.com/chsakell/Harmony/compare/v2.16.0...v3.0.0
