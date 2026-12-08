using NWN.Native.API;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Native
{
    public sealed unsafe class OnAIActionAttackObject
    {
        private readonly IHookControl _hooks;

        public OnAIActionAttackObject(IHookControl hooks)
        {
            _hooks = hooks;
        }

        internal const int ACTION_IN_PROGRESS = 1;
        internal const int ACTION_COMPLETE = 2;
        internal const int ACTION_FAILED = 3;

        // Returned by a step of the attack action to go on to the next step; never returned to the engine.
        internal const int ContinueAttackAction = 0;

        internal const int SANCTUARY_SAVE_FAILED = 1;
        internal const float CNW_PATHFIND_TOLERANCE = 0.01f;

        internal const ushort AISTATE_CREATURE_ABLE_TO_GO_HOSTILE = 0x0080;
        internal const ushort AISTATE_CREATURE_USE_HANDS = 0x0004;

        internal const int NWANIMBASE_ANIM_PAUSE = 0;
        internal const int NWANIMBASE_ANIM_READY = 1;
        internal const int NWANIMBASE_ANIM_ATTACK = 9;
        internal const int FEEDBACK_ACTION_CANT_REACH_TARGET = 218;

        internal const int CSERVERAIMASTER_AIACTION_ATTACKOBJECT = 12;
        internal const int CSERVERAIMASTER_AIACTION_CHECKMOVETOOBJECTRADIUS = 17;
        internal const int CSERVERAIMASTER_AIACTION_CHANGEFACINGOBJECT = 19;
        internal const int CNWSOBJECTACTION_PARAMETER_INTEGER = 1;
        internal const int CNWSOBJECTACTION_PARAMETER_FLOAT = 2;
        internal const int CNWSOBJECTACTION_PARAMETER_OBJECT = 3;

        internal const float RANGED_LINE_REPOSITION_ARC_LENGTH = 2.0f;
        internal const float RANGED_LINE_REPOSITION_MAX_ANGLE = 0.7853982f;
        internal const float RANGED_LINE_REPOSITION_COMPLETION_RANGE = 0.25f;

        internal const int CNWSCOMBATROUND_TYPE_INVALID = 0;
        internal const int CNWSCOMBATROUND_TYPE_ATTACK = 1;
        internal const int CNWSCOMBATROUND_TYPE_REACTION = 3;
        internal const int CNWSCOMBATROUND_TYPE_COMSTEP = 4;
        internal const int CNWSCOMBATROUND_TYPE_COMSTEPFB = 5;
        internal const int CNWSCOMBATROUND_TYPE_EQUIP = 6;
        internal const int CNWSCOMBATROUND_TYPE_UNEQUIP = 7;
        internal const int CNWSCOMBATROUND_TYPE_PARRY = 8;

        internal const int WEAPON_ATTACK_TYPE_MAINHAND = 1;
        internal const int WEAPON_ATTACK_TYPE_OFFHAND = 2;


        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.OnAIActionAttackObject);
        }


        internal readonly record struct BlockedLineMovementPlan(
            float DestinationX,
            float DestinationY,
            float DestinationZ,
            float PathCompletionRange,
            float AttackCheckRange,
            bool TrackAttackTarget);

        internal readonly record struct RepositionDestination(float X, float Y, float Z);

        internal static float ResolveWeaponEngagementRange(
            float weaponEngagementRange,
            float maxAttackRange,
            bool usesRangedWeapon)
        {
            if (!usesRangedWeapon)
                return weaponEngagementRange;

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= CNW_PATHFIND_TOLERANCE)
            {
                return weaponEngagementRange;
            }

            var maximumUsableRange = maxAttackRange - CNW_PATHFIND_TOLERANCE;
            return Math.Min(weaponEngagementRange, maximumUsableRange);
        }


        internal static float ResolveMaximumAttackRange(
            float desiredAttackRange,
            float maxAttackRange,
            bool usesRangedWeapon)
        {
            if (!usesRangedWeapon)
                return maxAttackRange;

            if (float.IsNaN(maxAttackRange) ||
                float.IsInfinity(maxAttackRange) ||
                maxAttackRange <= CNW_PATHFIND_TOLERANCE)
            {
                return desiredAttackRange;
            }

            return Math.Max(maxAttackRange, desiredAttackRange);
        }


        internal static float MagnitudeSquared(Vector v)
        {
            return v.x * v.x + v.y * v.y + v.z * v.z;
        }

        internal static float Sqr(float x)
        {
            return x * x;
        }

        internal static bool IsAIState(ushort nAIState, CNWSCreature pCreature)
        {
            return ((pCreature.m_nAIState & nAIState) == nAIState);
        }
    }
}
