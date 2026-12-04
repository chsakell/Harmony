using Harmony.Domain.Automation;
using Harmony.Domain.Enums;
using Harmony.Domain.Enums.Automations;
using Shouldly;
using Xunit;

namespace Harmony.Automations.UnitTests.Mapping
{
    /// <summary>
    /// The pre-change output of the automation-template mapping (spec #46, FR-404), as
    /// <c>GetAutomationTemplatesHandler</c> calls it: a list of templates. Committed passing against AutoMapper
    /// before it was replaced.
    /// </summary>
    [Trait("Requirement", "FR-404")]
    public class AutomationMappingOutputTests
    {
        [Fact]
        public void Map_AutomationTemplate_AllMembersMatchPreChangeOutput()
        {
            var template = new AutomationTemplate
            {
                Id = "template-id",
                Summary = "Template summary",
                Name = "Template name",
                Type = AutomationType.SumUpStoryPoints,
                Enabled = true,
                NotificationTypes = [NotificationType.CardCreated, NotificationType.CardMoved],
            };

            var dto = MapperUnderTest.ToAutomationTemplateDtos([template]).ShouldHaveSingleItem();

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe("template-id"),
                () => dto.Name.ShouldBe("Template name"),
                () => dto.Summary.ShouldBe("Template summary"),
                () => dto.Type.ShouldBe(AutomationType.SumUpStoryPoints),
                () => dto.Enabled.ShouldBeTrue());
        }

        [Fact]
        public void Map_AutomationTemplates_KeepsOrder()
        {
            var templates = new[] { "first", "second", "third" }
                .Select(id => new AutomationTemplate { Id = id, Name = id, NotificationTypes = [] });

            var dtos = MapperUnderTest.ToAutomationTemplateDtos(templates);

            dtos.Select(dto => dto.Id).ShouldBe(["first", "second", "third"]);
        }
    }
}
