using Harmony.Application.DTO.Automation;
using Harmony.Automations.Mappings;
using Harmony.Domain.Automation;

namespace Harmony.Automations.UnitTests.Mapping
{
    /// <summary>
    /// The only place an automation mapping test touches the mapper (spec #46, FR-404). It called AutoMapper until R-14
    /// switched it to <see cref="AutomationMapper"/>; no test body or expected value changed with it.
    /// </summary>
    public static class MapperUnderTest
    {
        public static List<AutomationTemplateDto> ToAutomationTemplateDtos(IEnumerable<AutomationTemplate> templates) =>
            AutomationMapper.ToAutomationTemplateDtos(templates);
    }
}
