using Harmony.Domain.Enums;

namespace Harmony.Domain.Entities
{
    public class Sprint : AuditableEntity<Guid>
    {
        public string Name { get; set; }
        public string Goal { get; set; }
        public Board Board { get; set; }
        public Guid BoardId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public SprintStatus Status { get; set; }
        /// <summary>When the sprint was completed (UTC); null for a sprint that is not Completed or was completed before spec #56.</summary>
        public DateTime? DateCompleted { get; set; }
        public List<Card> Cards { get; set; }
        public Retrospective? Retrospective { get; set; }
    }
}
