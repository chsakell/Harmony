using Harmony.Application.SourceControl.DTO;
using Harmony.Application.SourceControl.Mappings;
using Harmony.Domain.SourceControl;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Mapping
{
    /// <summary>
    /// The only place a source-control mapping test touches the mapper (spec #46, FR-404). It called AutoMapper until
    /// R-14 switched it to <see cref="SourceControlMapper"/>; no test body or expected value changed with it.
    /// </summary>
    public static class MapperUnderTest
    {
        public static BranchDto ToBranchDto(Branch branch) => SourceControlMapper.ToBranchDto(branch);
    }
}
