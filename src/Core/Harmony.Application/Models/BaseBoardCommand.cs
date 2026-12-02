using Harmony.Application.Authorization;

namespace Harmony.Application.Models
{
    public abstract class BaseBoardCommand
    {
        public Guid BoardId { get; set; }

        /// <summary>
        /// Declares that the authorization step writes the resolved owning board into <see cref="BoardId"/>, so the
        /// handler acts on the board the server found, not on the one the body named (spec #27, FR-206).
        /// </summary>
        protected void WritesOwningBoard(IResourceDeclaration declaration) =>
            declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
    }
}
