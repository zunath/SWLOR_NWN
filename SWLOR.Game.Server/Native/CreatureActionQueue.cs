using NWN.Native.API;

namespace SWLOR.Game.Server.Native;

/// <summary>Edits single entries of a creature's action queue. NWScript can only clear all of it.</summary>
public static class CreatureActionQueue
{
    // The engine keeps PlayAnimation and ActionPlayAnimation at the head of the queue until their duration runs out.
    private const uint PlayAnimationAction = 6;
    private const int ReadyPose = 0;

    /// <summary>Ends the animation at the head of the queue, so the next action starts. False when another action leads.</summary>
    public static bool EndLeadingAnimation(uint creature)
    {
        var native = GetObject(creature);
        if (!IsAnimationLeading(native)) return false;
        native.DeleteCurrentAIAction();
        return true;
    }

    /// <summary>
    /// The number the engine gave the animation at the head of the queue, or null when another action leads. Every queued
    /// action of a creature gets the next number and keeps it. Its address says nothing: the next action often reuses it.
    /// </summary>
    public static int? GetLeadingAnimationId(uint creature)
    {
        var native = GetObject(creature);
        return IsAnimationLeading(native) ? native.m_lQueuedActions.GetHead().m_nGroupActionId : null;
    }

    /// <summary>
    /// Shows the ready pose in place of the animation at the head of the queue, which still holds back the actions behind it
    /// until its time is up. Does nothing when another action leads.
    /// </summary>
    public static void ShowReadyPose(uint creature)
    {
        var native = GetObject(creature);
        if (!IsAnimationLeading(native)) return;
        // The engine sets the animation again from this entry on every tick, so changing only the creature would not last.
        native.m_lQueuedActions.GetHead().m_pParameter[0] = ReadyPose;
        native.SetAnimation(ReadyPose);
    }

    /// <summary>Lets an animation that was just queued run before the actions already waiting.</summary>
    public static void MoveQueuedAnimationToFront(uint creature)
    {
        var actions = GetObject(creature)?.m_lQueuedActions;
        if (actions == null || actions.IsEmpty() != 0 || actions.GetTail().m_nActionId != PlayAnimationAction) return;
        actions.AddHead(actions.RemoveTail());
    }

    public static bool HasActions(uint creature) => GetObject(creature)?.m_lQueuedActions.IsEmpty() == 0;

    /// <summary>True when anything is queued besides an animation at the head, which playing another animation would erase.</summary>
    public static bool HasActionsBesidesLeadingAnimation(uint creature)
    {
        var actions = GetObject(creature)?.m_lQueuedActions;
        return actions != null && actions.IsEmpty() == 0 &&
            (actions.GetHead().m_nActionId != PlayAnimationAction || actions.Count() > 1);
    }

    private static bool IsAnimationLeading(CNWSObject native) => native != null && native.m_lQueuedActions.IsEmpty() == 0 &&
        native.m_lQueuedActions.GetHead().m_nActionId == PlayAnimationAction;

    private static CNWSObject GetObject(uint creature) =>
        NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature)?.AsNWSObject();
}
