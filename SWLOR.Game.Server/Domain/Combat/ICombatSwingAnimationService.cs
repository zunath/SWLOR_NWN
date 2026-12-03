using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The playback of timed melee rolls as consecutive native attack bursts: the playbacks of each creature's swing and the two
    /// per-object update hooks that show them to each observer. Moved from <c>Native/WeaponAttackAnimation</c> and
    /// <c>NativeSinks/WeaponAttackAnimationSink</c> (the pure rules and the packet projection stay in <c>Native</c>). The
    /// animation sink, the attack ready and swing parts and the off-hand cycle reach it; the swing duration is a static member
    /// of the class. Static content and the engine tests reach the instance through <c>GameServices.CombatSwingAnimation</c>.
    /// </summary>
    public unsafe interface ICombatSwingAnimationService
    {
        /// <summary>Starts the playback of the rolls the swing just made, or cancels the creature's playback when it shows none.</summary>
        void Capture(CNWSCreature creature, int firstAttack, int cycleDuration, bool pendingOffHand = false);

        /// <summary>Cancels the creature's playback.</summary>
        void Cancel(uint creature);

        /// <summary>Adds the off hand's roll to the playback once that hand has resolved.</summary>
        void CompleteOffHand(CNWSCreature creature, int firstAttack);

        /// <summary>Whether a playback of the object's swing is still showing.</summary>
        bool IsPlaying(CNWSObject obj);

        /// <summary>Whether the observer's client has yet to be sent the object's current stage.</summary>
        bool NeedsAnimationUpdate(CNWSObject obj, uint playerId);

        /// <summary><c>CNWSMessage::ComputeUpdateRequired</c>: calls the engine, then asks for an animation update where a playback needs one; runs per object per frame.</summary>
        uint ComputeUpdate(void* message, void* player, void* obj, void* last, int playerObject, nint original);

        /// <summary><c>CNWSMessage::WriteGameObjUpdate_UpdateObject</c>: writes the animation update of the playback's stage; runs per object per frame.</summary>
        void WriteUpdate(void* message, void* player, void* obj, void* last, uint updates, uint appearance, nint original);
    }
}
