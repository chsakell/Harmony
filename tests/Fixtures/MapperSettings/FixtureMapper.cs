using Riok.Mapperly.Abstractions;

namespace Harmony.Fixtures.MapperSettings
{
    public class FixtureSource
    {
        public int Id { get; set; }

        public string Name { get; set; }
    }

    // Source and target must differ: a same-type mapping assigns the reference and maps no member.
    public class FixtureTarget
    {
        public int Id { get; set; }

        public string Name { get; set; }

#if UNMAPPED_TARGET
        public string Unfilled { get; set; }
#endif
    }

    /// <summary>
    /// One mapper, configured like the repository's mappers. MapperSettingsTests selects a variant with
    /// -p:DefineConstants: UNMAPPED_TARGET adds a target member no source fills (FR-408), IGNORE_MISSING declares a
    /// member that does not exist as not mapped (FR-409), and no constant gives a valid mapper.
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class FixtureMapper
    {
#if IGNORE_MISSING
        [MapperIgnoreTarget("Missing")]
#endif
        public static partial FixtureTarget ToTarget(FixtureSource source);
    }
}
