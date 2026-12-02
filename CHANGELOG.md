# Changelog

All notable changes to Harmony are recorded in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and Harmony follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Releases before 3.0.0 are listed only on the [GitHub releases page](https://github.com/chsakell/Harmony/releases).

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

[3.0.0]: https://github.com/chsakell/Harmony/compare/v2.16.0...v3.0.0
