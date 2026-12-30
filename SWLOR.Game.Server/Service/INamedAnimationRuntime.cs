using System;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service;

/// <summary>The native operations required for a temporary per-creature animation replacement.</summary>
public interface INamedAnimationRuntime
{
    bool IsValid(uint creature);
    string GetToken(uint creature);
    void SetToken(uint creature, string token);
    void Replace(uint creature, string source, string replacement);
    ActionType CurrentAction(uint creature);
    void ClearActions(uint creature);
    /// <summary>Ends the animation at the head of the action queue, keeping the actions behind it. False when another action leads.</summary>
    bool EndLeadingAnimation(uint creature);
    void MoveQueuedAnimationToFront(uint creature);
    /// <summary>
    /// Stands the creature ready while the animation at the head of the action queue keeps its place and time, whoever
    /// queued it: check <see cref="ReadLeadingAnimation"/> first.
    /// </summary>
    void ShowReadyPose(uint creature);
    /// <summary>The animation at the head of the action queue, or null when another action leads.</summary>
    QueuedAnimation? ReadLeadingAnimation(uint creature);
    /// <summary>Queues the brief animation that makes the client drop the weapon's carrying hold.</summary>
    void QueueHoldRemoval(uint creature);
    bool HasActions(uint creature);
    /// <summary>True when anything is queued besides an animation at the head.</summary>
    bool HasOtherActions(uint creature);
    void Schedule(float seconds, Action callback);
}
