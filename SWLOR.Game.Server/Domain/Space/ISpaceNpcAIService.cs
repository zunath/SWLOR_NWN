namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The NPC ships' combat AI: once a second each NPC ship recovers, picks its target, fires the modules it can use and closes in
    /// or keeps its distance. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceNpcAIService
    {
        /// <summary>
        /// When the module caches its data, schedules the NPC ship AI every second. A hot reload reruns it, and each build
        /// schedules its own tick.
        /// </summary>
        void ScheduleSpaceNpcAI();
    }
}
