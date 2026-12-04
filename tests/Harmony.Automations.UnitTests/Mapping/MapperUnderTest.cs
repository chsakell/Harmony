using AutoMapper;
using Harmony.Application.DTO.Automation;
using Harmony.Automations.Mappings;
using Harmony.Domain.Automation;

namespace Harmony.Automations.UnitTests.Mapping
{
    /// <summary>
    /// The only place an automation mapping test touches the mapper (spec #46, FR-404). It calls AutoMapper, configured
    /// with the Automations profile, until R-14 switches this file to the Mapperly methods.
    /// </summary>
    public static class MapperUnderTest
    {
        private static readonly IMapper Mapper =
            new MapperConfiguration(config => config.AddProfile<AutomationProfile>()).CreateMapper();

        public static List<AutomationTemplateDto> ToAutomationTemplateDtos(IEnumerable<AutomationTemplate> templates) =>
            Mapper.Map<List<AutomationTemplateDto>>(templates);
    }
}
