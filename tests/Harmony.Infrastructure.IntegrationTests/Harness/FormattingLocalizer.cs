using Microsoft.Extensions.Localization;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Answers every name with itself, formatted with the arguments, as the Api's localizer does for a name that has
    /// no resource. Handler messages can then be asserted exactly.
    /// </summary>
    public sealed class FormattingLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Format(name, arguments), resourceNotFound: true);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
