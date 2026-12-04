using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Harmony.Application.Authorization;
using Harmony.Application.Features.Automations.Commands.CreateAutomation;
using Mediator;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// Fail closed (spec #27, NFR-202): every ID that a declared request carries is declared, written back as the
    /// owning board, or exempt with a reason. The matrix cannot catch a missing same-board declaration, because every
    /// fixture ID is on one board.
    /// </summary>
    [Trait("Requirement", "NFR-202")]
    public class RequestDeclarationTests
    {
        [Fact]
        [Trait("Requirement", "NFR-201")]
        public void EveryRequestType_DeclaresAccessOrIsListed()
        {
            // The automation requests moved to their own project in #46 (Flagged concern 8); the check still covers them.
            var requestTypes = new[] { typeof(IResourceRequest).Assembly, typeof(CreateAutomationCommand).Assembly }
                .SelectMany(assembly => assembly.GetTypes())
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .ToList();

            var undeclared = requestTypes
                .Where(type => !typeof(IResourceRequest).IsAssignableFrom(type) && !UndeclaredRequests.All.ContainsKey(type))
                .Select(type => type.FullName)
                .Order(StringComparer.Ordinal)
                .ToList();
            var stale = UndeclaredRequests.All.Keys
                .Where(type => typeof(IResourceRequest).IsAssignableFrom(type) || !requestTypes.Contains(type))
                .Select(type => type.FullName)
                .ToList();

            undeclared.ShouldBeEmpty("Declare access on these request types (IResourceRequest), or list them in UndeclaredRequests "
                + "with a category and reason: " + string.Join(", ", undeclared));
            stale.ShouldBeEmpty("UndeclaredRequests lists types that now declare access or no longer exist: " + string.Join(", ", stale));
        }

        [Fact]
        public void ListedInternalOrSelf_NotSentAsResourceByControllers()
        {
            var controllers = Directory.GetFiles(Path.Combine(RepositoryRoot(), "src", "Services", "Harmony.Api", "Controllers"), "*.cs",
                    SearchOption.AllDirectories)
                .Select(File.ReadAllText)
                .ToList();
            controllers.ShouldNotBeEmpty();

            var sent = UndeclaredRequests.All
                .Where(entry => entry.Value.Category == UndeclaredCategory.Internal)
                .Select(entry => entry.Key.Name)
                .Where(name => controllers.Any(source => Regex.IsMatch(source, $@"{Regex.Escape(name)}")))
                .Order(StringComparer.Ordinal)
                .ToList();

            sent.ShouldBeEmpty("A controller sends these request types, so they are not internal: declare their access or list them "
                + "with the scope of their endpoint: " + string.Join(", ", sent));
        }

        [Fact]
        public void EveryIdProperty_IsDeclaredOrExempt()
        {
            var declared = typeof(IResourceRequest).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && typeof(IResourceRequest).IsAssignableFrom(type));

            var violations = IdDeclarationGuard.FindViolations(declared, ExemptIds.Everywhere, ExemptIds.PerRequest);

            violations.ShouldBeEmpty(
                "Declare each ID (Primary, SameBoard or VisibleOnly), write the owning board back to it, or add it to "
                + "ExemptIds with a reason: " + string.Join(", ", violations));
        }

        [Fact]
        public void ExemptIds_EachEntryNamesAnIdMemberOfItsRequest()
        {
            var stale = ExemptIds.PerRequest.Keys
                .Where(key => !IdDeclarationGuard.IdMemberPaths(key.Type).Contains(key.Member))
                .Select(key => $"{key.Type.Name}.{key.Member}")
                .ToList();

            stale.ShouldBeEmpty("ExemptIds names members that are not ID members of their request: " + string.Join(", ", stale));
        }

        [Fact]
        public void FindViolations_UndeclaredSameBoardId_NamesIt()
        {
            var violations = Find(typeof(MissingSameBoardFixture));

            violations.ShouldBe([$"{nameof(MissingSameBoardFixture)}.{nameof(MissingSameBoardFixture.ListId)}"]);
        }

        [Fact]
        public void FindViolations_DeclaredOrWrittenBack_ReturnsNothing()
        {
            Find(typeof(DeclaredFixture)).ShouldBeEmpty();
        }

        [Fact]
        public void FindViolations_NestedIdListsAndDictionaryKeys_AreChecked()
        {
            var violations = Find(typeof(CollectionsFixture));

            violations.ShouldBe(
            [
                $"{nameof(CollectionsFixture)}.{nameof(CollectionsFixture.Cards)}",
                $"{nameof(CollectionsFixture)}.{nameof(CollectionsFixture.IssueType)}.Id",
                $"{nameof(CollectionsFixture)}.{nameof(CollectionsFixture.ListPositions)}",
                $"{nameof(CollectionsFixture)}.{nameof(CollectionsFixture.SprintIds)}",
            ], ignoreOrder: true);
        }

        [Fact]
        public void FindViolations_DeclaredOnlyOneOfAList_NamesTheList()
        {
            Find(typeof(PartialListFixture)).ShouldBe([$"{nameof(PartialListFixture)}.{nameof(PartialListFixture.Cards)}"]);
        }

        [Fact]
        public void FindViolations_ExemptMembers_ReturnNothing()
        {
            var violations = IdDeclarationGuard.FindViolations([typeof(ExemptFixture)],
                new Dictionary<string, string> { ["UserId"] = "a user, not a resource" },
                new Dictionary<(Type Type, string Member), string> { [(typeof(ExemptFixture), nameof(ExemptFixture.SkipCardId))] = "only excludes" });

            violations.ShouldBeEmpty();
        }

        [Fact]
        public void FindViolations_DeclareThrows_NamesTheType()
        {
            Find(typeof(ThrowingFixture)).ShouldHaveSingleItem().ShouldStartWith($"{nameof(ThrowingFixture)}: Declare threw");
        }

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Harmony.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Harmony.slnx not found above " + AppContext.BaseDirectory);
        }

        private static IReadOnlyList<string> Find(Type type) =>
            IdDeclarationGuard.FindViolations([type], new Dictionary<string, string>(), new Dictionary<(Type Type, string Member), string>());

        // Fixtures: request types of the test assembly, so EveryIdProperty_IsDeclaredOrExempt does not scan them.

        public sealed class MissingSameBoardFixture : IResourceRequest
        {
            public Guid CardId { get; set; }

            public Guid? ListId { get; set; }

            public string Title { get; set; } = string.Empty;

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
        }

        public sealed class DeclaredFixture : IResourceRequest
        {
            public Guid BoardId { get; set; }

            public Guid CardId { get; set; }

            public string WorkspaceId { get; set; } = string.Empty;

            public Guid? TargetCardId { get; set; }

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

            void IResourceRequest.Declare(IResourceDeclaration declaration)
            {
                declaration.Primary(ResourceKind.Card, CardId);
                declaration.Primary(ResourceKind.Workspace, WorkspaceId);
                declaration.VisibleOnly(ResourceKind.Card, TargetCardId);
                declaration.WritesOwningBoardTo(id => BoardId = id);
            }
        }

        public sealed class CollectionsFixture : IResourceRequest
        {
            public Guid BoardId { get; set; }

            public List<Guid> Cards { get; set; } = [];

            public List<Guid> SprintIds { get; set; } = [];

            public Dictionary<Guid, short> ListPositions { get; set; } = [];

            public NestedIssueType IssueType { get; set; } = new();

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
        }

        public sealed class PartialListFixture : IResourceRequest
        {
            public Guid BoardId { get; set; }

            public List<Guid> Cards { get; set; } = [];

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

            void IResourceRequest.Declare(IResourceDeclaration declaration)
            {
                declaration.Primary(ResourceKind.Board, BoardId);
                declaration.SameBoard(ResourceKind.Card, Cards.Take(1));
            }
        }

        public sealed class NestedIssueType
        {
            public Guid Id { get; set; }

            public string Summary { get; set; } = string.Empty;
        }

        public sealed class ExemptFixture : IResourceRequest
        {
            public Guid BoardId { get; set; }

            public string UserId { get; set; } = string.Empty;

            public Guid? SkipCardId { get; set; }

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
        }

        public sealed class ThrowingFixture : IResourceRequest
        {
            public Guid BoardId { get; set; }

            RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

            void IResourceRequest.Declare(IResourceDeclaration declaration) => throw new InvalidOperationException("broken");
        }
    }

    /// <summary>
    /// Fills every ID-like member of a request type with a distinct value, calls <see cref="IResourceRequest.Declare"/>
    /// with a recording declaration, and reports each member whose value is neither declared, written back as the
    /// owning board, nor exempt (plan #27, <i>The guard test for declarations</i>). ID-like members are: <c>Guid</c>,
    /// <c>Guid?</c> and string members ending in <c>Id</c>; <c>List&lt;Guid&gt;</c> members ending in <c>Ids</c> or
    /// <c>Cards</c>; one level of nested <c>Id</c>; and the keys of a <c>Dictionary&lt;Guid, ...&gt;</c>.
    /// </summary>
    internal static class IdDeclarationGuard
    {
        public static IReadOnlyList<string> FindViolations(IEnumerable<Type> requestTypes,
            IReadOnlyDictionary<string, string> exemptEverywhere,
            IReadOnlyDictionary<(Type Type, string Member), string> exemptPerRequest)
        {
            var violations = new List<string>();
            foreach (var type in requestTypes.OrderBy(type => type.Name, StringComparer.Ordinal))
            {
                var request = (IResourceRequest)RuntimeHelpers.GetUninitializedObject(type);
                var members = Fill(request);
                var recorder = new RecordingDeclaration();
                try
                {
                    request.Declare(recorder);
                }
                catch (Exception exception)
                {
                    violations.Add($"{type.Name}: Declare threw {exception.GetType().Name} ({exception.Message})");
                    continue;
                }

                var sentinel = Guid.NewGuid();
                foreach (var write in recorder.Writers)
                {
                    write(sentinel);
                }

                foreach (var member in members)
                {
                    if (exemptEverywhere.ContainsKey(member.Path) || exemptPerRequest.ContainsKey((type, member.Path)))
                    {
                        continue;
                    }

                    var writtenBack = member.Property is { } property && Equals(Current(request, property), sentinel);
                    if (!writtenBack && !member.Values.All(recorder.Declared.Contains))
                    {
                        violations.Add($"{type.Name}.{member.Path}");
                    }
                }
            }

            return violations;
        }

        /// <summary>The paths of a request type's ID-like members, as violations and exemptions name them.</summary>
        public static IReadOnlySet<string> IdMemberPaths(Type requestType) =>
            Fill((IResourceRequest)RuntimeHelpers.GetUninitializedObject(requestType)).Select(member => member.Path).ToHashSet();

        private static object? Current(object request, PropertyInfo property)
        {
            var value = property.GetValue(request);
            return value is string text && Guid.TryParse(text, out var parsed) ? parsed : value;
        }

        private static List<IdMember> Fill(IResourceRequest request)
        {
            var members = new List<IdMember>();
            foreach (var property in Properties(request.GetType()))
            {
                var type = property.PropertyType;
                var name = property.Name;
                if (type == typeof(Guid) || type == typeof(Guid?))
                {
                    var value = Guid.NewGuid();
                    property.SetValue(request, value);
                    members.Add(new IdMember(name, [value], property));
                }
                else if (type == typeof(string) && name.EndsWith("Id", StringComparison.Ordinal))
                {
                    var value = Guid.NewGuid();
                    property.SetValue(request, value.ToString());
                    members.Add(new IdMember(name, [value], property));
                }
                else if (type.IsAssignableFrom(typeof(List<Guid>))
                    && (name.EndsWith("Ids", StringComparison.Ordinal) || name.EndsWith("Cards", StringComparison.Ordinal)))
                {
                    var values = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
                    property.SetValue(request, values);
                    members.Add(new IdMember(name, values, null));
                }
                else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>)
                    && type.GetGenericArguments()[0] == typeof(Guid))
                {
                    var dictionary = (IDictionary)Activator.CreateInstance(type)!;
                    var valueType = type.GetGenericArguments()[1];
                    var keys = new[] { Guid.NewGuid(), Guid.NewGuid() };
                    foreach (var key in keys)
                    {
                        dictionary[key] = valueType.IsValueType ? Activator.CreateInstance(valueType) : null;
                    }

                    property.SetValue(request, dictionary);
                    members.Add(new IdMember(name, keys, null));
                }
                else if (NestedId(type) is { } nestedId)
                {
                    var nested = RuntimeHelpers.GetUninitializedObject(type);
                    var value = Guid.NewGuid();
                    nestedId.SetValue(nested, value);
                    property.SetValue(request, nested);
                    members.Add(new IdMember($"{name}.Id", [value], null));
                }
            }

            return members;
        }

        private static IEnumerable<PropertyInfo> Properties(Type type) =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetIndexParameters().Length == 0 && property.GetSetMethod(nonPublic: true) is not null);

        /// <summary>A class of this solution (not a string or collection) with a settable <c>Guid Id</c>.</summary>
        private static PropertyInfo? NestedId(Type type)
        {
            if (!type.IsClass || type == typeof(string) || typeof(IEnumerable).IsAssignableFrom(type)
                || type.Namespace?.StartsWith("Harmony", StringComparison.Ordinal) != true)
            {
                return null;
            }

            var id = type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
            return id is not null && (id.PropertyType == typeof(Guid) || id.PropertyType == typeof(Guid?))
                && id.GetSetMethod(nonPublic: true) is not null
                ? id
                : null;
        }

        private sealed record IdMember(string Path, IReadOnlyList<Guid> Values, PropertyInfo? Property);

        private sealed class RecordingDeclaration : IResourceDeclaration
        {
            public HashSet<Guid> Declared { get; } = [];

            public List<Action<Guid>> Writers { get; } = [];

            public void Primary(ResourceKind kind, Guid id) => Declared.Add(id);

            public void Primary(ResourceKind kind, string id)
            {
                if (Guid.TryParse(id, out var parsed))
                {
                    Declared.Add(parsed);
                }
            }

            public void OptionalPrimary(ResourceKind kind, Guid? id) => Add(id);

            public void SameBoard(ResourceKind kind, Guid? id) => Add(id);

            public void SameBoard(ResourceKind kind, IEnumerable<Guid> ids)
            {
                foreach (var id in ids ?? [])
                {
                    Declared.Add(id);
                }
            }

            public void VisibleOnly(ResourceKind kind, Guid? id) => Add(id);

            public void WritesOwningBoardTo(Action<Guid> write) => Writers.Add(write);

            private void Add(Guid? id)
            {
                if (id is { } value)
                {
                    Declared.Add(value);
                }
            }
        }
    }
}
