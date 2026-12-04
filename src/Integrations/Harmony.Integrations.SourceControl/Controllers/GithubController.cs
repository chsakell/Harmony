using Harmony.Application.Features.SourceControl.Commands.CreateBranch;
using Harmony.Application.Features.SourceControl.Commands.DeleteBranch;
using Harmony.Application.Helpers;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePullRequest;
using Harmony.Application.SourceControl.Features.SourceControl.Commands.CreatePush;
using Harmony.Domain.Enums.SourceControl;
using Harmony.Domain.SourceControl;
using Harmony.Integrations.SourceControl.Configurations;
using Harmony.Integrations.SourceControl.Constants;
using Harmony.Integrations.SourceControl.Webhooks;
using Harmony.Integrations.SourceControl.WebhookRequests.GitHub;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Harmony.Integrations.SourceControl.Controllers
{
    public class GithubController : Controller
    {
        private readonly IMediator _mediator;
        private readonly KeyedLock _repositoryLock;
        private readonly GitHubConfiguration _configuration;
        private readonly ILogger<GithubController> _logger;

        public GithubController(
            IMediator mediator,
            KeyedLock repositoryLock,
            IOptions<GitHubConfiguration> configuration,
            ILogger<GithubController> logger)
        {
            _mediator = mediator;
            _repositoryLock = repositoryLock;
            _configuration = configuration.Value;
            _logger = logger;
        }

        /// <summary>
        /// GitHub webhook. A delivery is processed only when its X-Hub-Signature-256 matches the configured secret.
        /// A failure is answered with a 5xx status, so it shows in GitHub's delivery log and can be redelivered.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var deliveryId = Request.Headers[GithubConstants.GitHubDeliveryHeader].ToString();

            if (string.IsNullOrEmpty(_configuration.WebhookSecret))
            {
                _logger.LogError("GitHub webhook delivery {DeliveryId} refused: GitHubConfiguration:WebhookSecret is not configured.", deliveryId);
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            byte[] body;
            using (var buffer = new MemoryStream())
            {
                await Request.Body.CopyToAsync(buffer, cancellationToken);
                body = buffer.ToArray();
            }

            if (!GitHubWebhookSignature.IsValid(_configuration.WebhookSecret, body,
                    Request.Headers[GithubConstants.GitHubSignatureHeader].FirstOrDefault()))
            {
                _logger.LogWarning("GitHub webhook delivery {DeliveryId} refused: missing or invalid {Header}.",
                    deliveryId, GithubConstants.GitHubSignatureHeader);
                return Unauthorized();
            }

            var eventType = Request.Headers[GithubConstants.GitHubEventHeader].ToString();

            return eventType switch
            {
                "push" => await HandlePushWebhook(body, cancellationToken),
                GithubConstants.GitHubCreateEvent or GithubConstants.GitHubDeleteEvent => await HandleEventWebhook(body, eventType, cancellationToken),
                "pull_request" => await HandlePullRequestWebhook(body, cancellationToken),
                // ping and events Harmony does not use
                _ => Ok(),
            };
        }

        private async Task<IActionResult> HandleEventWebhook(byte[] body, string eventType, CancellationToken cancellationToken)
        {
            var request = JsonSerializer.Deserialize<GitHubBranchRequest>(body);

            if (request?.Repository is null)
            {
                return BadRequest();
            }

            if (request.Type != "branch")
            {
                return Ok();
            }

            IRequest<Result<bool>> command = eventType == GithubConstants.GitHubCreateEvent
                ? new CreateBranchCommand()
                {
                    SerialKey = CardHelper.GetSerialKey(request.Ref),
                    Name = request.Ref,
                    Repository = ToRepository(request.Repository),
                    Creator = ToUser(request.Sender)
                }
                : new DeleteBranchCommand()
                {
                    Name = request.Ref,
                    RepositoryId = request.Repository.Id.ToString()
                };

            return await SendForRepository(request.Repository, command, cancellationToken);
        }

        private async Task<IActionResult> HandlePushWebhook(byte[] body, CancellationToken cancellationToken)
        {
            var request = JsonSerializer.Deserialize<GitHubPushRequest>(body);

            if (request?.Repository is null || request.Ref is null)
            {
                return BadRequest();
            }

            // GitHub sends this push (no head commit) with every branch or tag deletion; the delete event handles it.
            if (request.Deleted)
            {
                return Ok();
            }

            var tagPushed = false;
            var branchPushed = false;
            string pushedRef;

            if (request.Ref.StartsWith("refs/heads/", StringComparison.Ordinal))
            {
                pushedRef = request.Ref["refs/heads/".Length..];
                branchPushed = true;
            }
            else if (request.Ref.StartsWith("refs/tags/", StringComparison.Ordinal))
            {
                pushedRef = request.Ref["refs/tags/".Length..];
                tagPushed = true;
            }
            else
            {
                return Ok();
            }

            var push = new CreatePushCommand()
            {
                SerialKey = CardHelper.GetSerialKey(pushedRef),
                Ref = pushedRef,
                Repository = ToRepository(request.Repository),
                Commits = (request.Commits ?? []).Select(ToCommit).ToList(),
                Sender = ToUser(request.Sender),
                HeadCommit = request.HeadCommit is null ? null : ToCommit(request.HeadCommit),
                BranchPushed = branchPushed,
                TagPushed = tagPushed
            };

            return await SendForRepository(request.Repository, push, cancellationToken);
        }

        private async Task<IActionResult> HandlePullRequestWebhook(byte[] body, CancellationToken cancellationToken)
        {
            var request = JsonSerializer.Deserialize<GitHubPullRequest>(body);

            if (request?.Repository is null || request.PullRequest?.Head is null || request.PullRequest.Base is null)
            {
                return BadRequest();
            }

            var details = request.PullRequest;

            var pullRequest = new CreatePullRequestCommand()
            {
                SerialKey = CardHelper.GetSerialKey(details.Head.Ref),
                Id = details.Id.ToString(),
                Action = request.Action,
                HtmlUrl = details.HtmlUrl,
                DiffUrl = details.DiffUrl,
                State = details.State switch
                {
                    "opened" => PullRequestState.Opened,
                    "closed" => details.MergedAt.HasValue ? PullRequestState.Merged : PullRequestState.Closed,
                    _ => PullRequestState.Opened
                },
                Title = details.Title,
                Number = details.Number,
                CreatedAt = details.CreatedAt,
                UpdatedAt = details.UpdatedAt,
                ClosedAt = details.ClosedAt,
                MergedAt = details.MergedAt,
                SourceBranch = details.Head.Ref,
                TargetBranch = details.Base.Ref,
                MergeCommitSha = details.MergeCommitSha,
                Assignees = (details.Assignees ?? []).Select(ToUser).ToList(),
                Reviewers = (details.RequestedReviewers ?? []).Select(ToUser).ToList(),
                Repository = ToRepository(request.Repository),
                Sender = ToUser(request.Sender)
            };

            return await SendForRepository(request.Repository, pullRequest, cancellationToken);
        }

        /// <summary>
        /// Sends the command while holding the repository's lock. The handlers check, then insert (repository, branch),
        /// so two deliveries of one repository must not run at the same time. Exceptions are not caught: the exception
        /// handler answers 500.
        /// </summary>
        private async Task<IActionResult> SendForRepository(GitHubRepository repository,
            IRequest<Result<bool>> command, CancellationToken cancellationToken)
        {
            var key = $"github:{repository.Id}";

            using var lease = await _repositoryLock.TryAcquireAsync(key, _configuration.WebhookLockTimeout, cancellationToken);

            if (lease is null)
            {
                _logger.LogWarning("GitHub webhook delivery {DeliveryId} refused: repository {RepositoryId} is busy with another delivery for longer than {Timeout}.",
                    Request.Headers[GithubConstants.GitHubDeliveryHeader].ToString(), repository.Id, _configuration.WebhookLockTimeout);
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            await _mediator.Send(command, cancellationToken);

            return Ok();
        }

        private static Repository ToRepository(GitHubRepository repository) => new()
        {
            RepositoryId = repository.Id.ToString(),
            Name = repository.Name,
            FullName = repository.FullName,
            Url = repository.HtmlUrl,
            Provider = SourceControlProvider.GitHub
        };

        private static RepositoryUser ToUser(GitHubUser user) => new(user?.Login, user?.AvatarUrl, user?.HtmlUrl);

        private static Commit ToCommit(GitHubCommit commit) => new()
        {
            Url = commit.Url,
            Author = new Author()
            {
                Email = commit.Author?.Email,
                Name = commit.Author?.Name,
                Username = commit.Author?.Username,
            },
            Id = commit.Id,
            Message = commit.Message,
            Timestamp = commit.Timestamp,
            Added = commit.Added ?? new List<string>(),
            Removed = commit.Removed ?? new List<string>(),
            Modified = commit.Modified ?? new List<string>(),
        };
    }
}
