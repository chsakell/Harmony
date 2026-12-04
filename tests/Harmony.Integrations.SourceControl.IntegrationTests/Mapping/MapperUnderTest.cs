using AutoMapper;
using Harmony.Application.SourceControl.DTO;
using Harmony.Application.SourceControl.Mappings;
using Harmony.Domain.SourceControl;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Mapping
{
    /// <summary>
    /// The only place a source-control mapping test touches the mapper (spec #46, FR-404). It calls AutoMapper,
    /// configured with the source-control profile, until R-14 switches this file to the Mapperly methods.
    /// </summary>
    public static class MapperUnderTest
    {
        private static readonly IMapper Mapper =
            new MapperConfiguration(config => config.AddProfile<SourceControlProfile>()).CreateMapper();

        public static BranchDto ToBranchDto(Branch branch) => Mapper.Map<BranchDto>(branch);
    }
}
