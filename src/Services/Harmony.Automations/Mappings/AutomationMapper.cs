using Harmony.Application.DTO.Automation;
using Harmony.Domain.Automation;
using Riok.Mapperly.Abstractions;

namespace Harmony.Automations.Mappings
{
    /// <summary>
    /// Maps automation templates to their DTOs (Mapperly, source-generated). It keeps AutoMapper's output (spec #46,
    /// FR-404): the order of the templates, and an empty list for a null one. A destination member that nothing fills
    /// must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything else fails the build (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class AutomationMapper
    {
        public static partial AutomationTemplateDto ToAutomationTemplateDto(AutomationTemplate template);

        public static List<AutomationTemplateDto> ToAutomationTemplateDtos(IEnumerable<AutomationTemplate>? templates) =>
            templates is null ? [] : [.. templates.Select(ToAutomationTemplateDto)];
    }
}
