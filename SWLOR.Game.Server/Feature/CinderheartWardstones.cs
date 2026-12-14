using System;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AIService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature
{
    public static class CinderheartWardstones
    {
        private const string Nexus = "esh_cindernexus";
        private const string Wyrm = "esh_nx_wyrm";
        public const string WardstoneResref = "esh_nx_wardstone";
        private const string Owner = "CINDERHEART_WARD_OWNER";
        private const string West = "eu_nx_ward_w";
        private const string East = "eu_nx_ward_e";
        private const string Phase = "CINDERHEART_WARD_PHASE";
        private const string State = "CINDERHEART_WARD_STATE";
        private const string Attempt = "CINDERHEART_WARD_ATTEMPT";
        private const string FirstStone = "CINDERHEART_WARD_FIRST";
        private const string TelegraphId = "CINDERHEART_WARD_TELEGRAPH";
        private const string Barrier = "CINDERHEART_WARD_BARRIER";
        private const int Ready = 1;
        private const int Charging = 2;
        private const int Overloading = 3;
        private const int Open = 4;
        internal const float LinkWindow = 8f;
        internal const float ExposureWindow = 12f;
        private const float PulseWarning = 2.5f;
        private const float PulseRadius = 3.5f;

        internal static bool IsEncounterWyrm(uint creature) =>
            GetIsObjectValid(creature) && GetResRef(creature) == Wyrm && IsNexus(GetArea(creature));

        private static bool IsNexus(uint area) => GetIsObjectValid(area) && GetResRef(area) == Nexus;

        internal static int GetNextThreshold(int completedPhases) => completedPhases switch
        {
            0 => 65,
            1 => 30,
            _ => 0
        };

        public static bool ShouldLink(int completedPhases, int currentHp, int maxHp)
        {
            var threshold = GetNextThreshold(completedPhases);
            return threshold > 0 && currentHp > 0 && maxHp > 0 && currentHp * 100L <= maxHp * (long)threshold;
        }

        [NWNEventHandler(ScriptName.OnCreatureDamagedAfter)]
        public static void OnDamaged() => CheckPhase(OBJECT_SELF);

        [NWNEventHandler(ScriptName.OnCreatureHeartbeatAfter)]
        public static void OnHeartbeat()
        {
            var boss = OBJECT_SELF;
            if (!IsEncounterWyrm(boss) || GetIsDead(boss) || AI.IsLeashEvading(boss))
                return;

            if (HasFighters(boss))
                CheckPhase(boss);
            else if (GetLocalInt(boss, Phase) > 0 || GetLocalInt(boss, State) > 0 ||
                     GetCurrentHitPoints(boss) < GetMaxHitPoints(boss))
            {
                Reset(boss);
                Enmity.ClearEnmityTable(boss);
                NPCAI.ClearState(boss);
                SetCurrentHitPoints(boss, GetMaxHitPoints(boss));
            }
        }

        [NWNEventHandler(ScriptName.OnCreatureLeashStarted)]
        [NWNEventHandler(ScriptName.OnCreatureDeathBefore)]
        public static void OnEncounterEnded()
        {
            if (IsEncounterWyrm(OBJECT_SELF))
                Reset(OBJECT_SELF);
        }

        private static void CheckPhase(uint boss)
        {
            if (!IsEncounterWyrm(boss) || GetIsDead(boss) || AI.IsLeashEvading(boss) ||
                GetLocalInt(boss, State) != 0 || !HasFighters(boss) ||
                !ShouldLink(GetLocalInt(boss, Phase), GetCurrentHitPoints(boss), GetMaxHitPoints(boss)))
                return;

            if (!TryRaiseWardstones(boss))
                return;

            // Separate tagged immunities cover ordinary attacks and typed ability damage.
            foreach (var type in Enum.GetValues<DamageType>())
                ApplyEffectToObject(DurationType.Permanent,
                    TagEffect(SupernaturalEffect(EffectDamageImmunityIncrease(type, 100)), Barrier), boss);
            ApplyEffectToObject(DurationType.Permanent,
                TagEffect(SupernaturalEffect(EffectVisualEffect(VisualEffect.Vfx_Dur_Aura_Fire)), Barrier), boss);
            SetLocalInt(boss, State, Ready);
            Announce(boss, "The Wyrm draws power from both wardstones! Use the west and east stones within eight seconds of each other.");
        }

        internal static void WarnBreath(uint boss)
        {
            if (IsEncounterWyrm(boss))
                Announce(boss, "The Wyrm draws in ash. Move out of the marked cone!");
        }

        [NWNEventHandler(ScriptName.OnPlaceableCinderheartWardstoneClick)]
        public static void ClickWardstone() => ActivateWardstone(OBJECT_SELF, GetPlaceableLastClickedBy());

        [NWNEventHandler(ScriptName.OnPlaceableCinderheartWardstoneUse)]
        public static void UseWardstone() => ActivateWardstone(OBJECT_SELF, GetLastUsedBy());

        private static void ActivateWardstone(uint stone, uint player)
        {
            var area = GetArea(stone);
            if (!IsNexus(area) || GetResRef(stone) != WardstoneResref ||
                !IsFighter(player, area) || GetDistanceBetween(stone, player) > 5f)
                return;

            var boss = GetLocalObject(stone, Owner);
            if (!IsEncounterWyrm(boss) || GetArea(boss) != area || GetIsDead(boss) ||
                AI.IsLeashEvading(boss) || !HasFighters(boss))
            {
                SendMessageToPC(player, "The wardstone is dormant.");
                return;
            }

            switch (GetLocalInt(boss, State))
            {
                case Ready:
                    BeginLink(boss, stone);
                    break;
                case Charging:
                    if (GetLocalObject(boss, FirstStone) != stone)
                        Expose(boss);
                    break;
                case Overloading:
                    SendMessageToPC(player, "The wardstones are venting. Step clear of the heat.");
                    break;
                case Open:
                    break;
                default:
                    SendMessageToPC(player, "The wardstone hums, but the Wyrm is not drawing on it.");
                    break;
            }
        }

        private static void BeginLink(uint boss, uint stone)
        {
            SetLocalInt(boss, State, Charging);
            SetLocalObject(boss, FirstStone, stone);
            var attempt = NextAttempt(boss);
            Announce(boss, $"{GetName(stone)} is primed. Use the other wardstone now!");
            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Com_Hit_Fire), stone);

            Schedule(LinkWindow, () =>
            {
                if (ExpireWindow(boss, attempt, Charging))
                    Overload(boss, attempt, stone);
            });
        }

        private static void Expose(uint boss)
        {
            var attempt = NextAttempt(boss);
            SetLocalInt(boss, State, Open);
            SetLocalInt(boss, Phase, GetLocalInt(boss, Phase) + 1);
            DeleteLocalObject(boss, FirstStone);
            RemoveBarrier(boss);
            RemoveWardstones(boss);
            Announce(boss, "The ward link breaks! Strike the Wyrm while it reels.");
            Schedule(ExposureWindow, () =>
            {
                if (ExpireWindow(boss, attempt, Open))
                    CheckPhase(boss);
            });
        }

        private static void Overload(uint boss, int attempt, uint stone)
        {
            if (!GetIsObjectValid(stone))
            {
                SetLocalInt(boss, State, Ready);
                return;
            }

            Announce(boss, "The primed wardstone overloads! Get out of the marked circle, then try both stones again.");
            var telegraph = Telegraph.CreateSphereTelegraph(boss, GetPosition(stone), PulseRadius, PulseWarning, true,
                (_, targets) =>
                {
                    if (!ExpireWindow(boss, attempt, Overloading))
                        return;

                    var area = GetArea(boss);
                    foreach (var target in targets.Where(target => IsFighter(target, area) && GetIsEnemy(target, boss)))
                    {
                        var damage = Math.Max(1, GetMaxHitPoints(target) / 10);
                        AssignCommand(boss, () => ApplyEffectToObject(DurationType.Instant,
                            EffectDamage(damage, DamageType.Fire), target));
                        ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Com_Hit_Fire), target);
                        SendMessageToPC(target, "You are caught in the wardstone's heat pulse.");
                    }
                    Announce(boss, "The wardstones settle. Try the link again.");
                });
            if (string.IsNullOrEmpty(telegraph))
                SetLocalInt(boss, State, Ready);
            else
                SetLocalString(boss, TelegraphId, telegraph);
        }

        public static int? StateAfterExpiry((int Attempt, int State) current, (int Attempt, int State) timer, bool hasFighters)
        {
            if (current != timer)
                return null;

            return timer.State switch
            {
                Charging when hasFighters => Overloading,
                Charging or Overloading => Ready,
                Open => 0,
                _ => null
            };
        }

        // Always retire a current timer. Only run its combat effects if fighters are still present.
        private static bool ExpireWindow(uint boss, int attempt, int state)
        {
            if (!IsEncounterWyrm(boss) || GetIsDead(boss) || AI.IsLeashEvading(boss))
                return false;

            var current = (GetLocalInt(boss, Attempt), GetLocalInt(boss, State));
            var hasFighters = HasFighters(boss);
            var next = StateAfterExpiry(current, (attempt, state), hasFighters);
            if (!next.HasValue)
                return false;

            if (state == Charging)
                DeleteLocalObject(boss, FirstStone);
            else if (state == Overloading)
                DeleteLocalString(boss, TelegraphId);

            if (next.Value == 0)
                DeleteLocalInt(boss, State);
            else
                SetLocalInt(boss, State, next.Value);
            return hasFighters;
        }

        private static void Reset(uint boss)
        {
            NextAttempt(boss);
            var telegraph = GetLocalString(boss, TelegraphId);
            DeleteLocalString(boss, TelegraphId);
            if (!string.IsNullOrEmpty(telegraph))
                Telegraph.CancelTelegraph(telegraph);

            RemoveBarrier(boss);
            RemoveWardstones(boss);
            DeleteLocalInt(boss, State);
            DeleteLocalInt(boss, Phase);
            DeleteLocalObject(boss, FirstStone);
        }

        private static void RemoveBarrier(uint boss)
        {
            for (var effect = GetFirstEffect(boss); GetIsEffectValid(effect); effect = GetNextEffect(boss))
                if (GetEffectTag(effect) == Barrier)
                    RemoveEffect(boss, effect);
        }

        private static int NextAttempt(uint boss)
        {
            var attempt = GetLocalInt(boss, Attempt) + 1;
            SetLocalInt(boss, Attempt, attempt);
            return attempt;
        }

        private static bool TryRaiseWardstones(uint boss)
        {
            var area = GetArea(boss);
            var west = GetWaypointByTag(West + "_wp");
            var east = GetWaypointByTag(East + "_wp");
            if (!GetIsObjectValid(west) || !GetIsObjectValid(east) || GetArea(west) != area || GetArea(east) != area)
                return false;

            if (TryRaiseWardstone(boss, west, West, "West Wardstone") &&
                TryRaiseWardstone(boss, east, East, "East Wardstone"))
                return true;

            // A partially opened link must not leave the fight immune or a stray pillar behind.
            RemoveWardstones(boss);
            return false;
        }

        private static bool TryRaiseWardstone(uint boss, uint waypoint, string tag, string name)
        {
            var stone = CreateObject(ObjectType.Placeable, WardstoneResref, GetLocation(waypoint));
            if (!GetIsObjectValid(stone))
                return false;

            SetTag(stone, tag);
            SetName(stone, name);
            SetLocalObject(stone, Owner, boss);
            SetLocalObject(boss, tag, stone);
            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Com_Hit_Fire), stone);
            return true;
        }

        private static void RemoveWardstones(uint boss)
        {
            RemoveWardstone(boss, West);
            RemoveWardstone(boss, East);
        }

        private static void RemoveWardstone(uint boss, string tag)
        {
            var stone = GetLocalObject(boss, tag);
            DeleteLocalObject(boss, tag);
            if (GetIsObjectValid(stone))
                DestroyObject(stone);
        }

        private static bool IsFighter(uint player, uint area) =>
            GetIsObjectValid(player) && GetIsPC(player) && !DMPresence.IsControlledByDM(player) &&
            GetArea(player) == area && !GetIsDead(player) && GetCurrentHitPoints(player) > 0;

        private static bool HasFighters(uint boss)
        {
            var area = GetArea(boss);
            var home = GetObjectByTag("eu_nx_boss");
            return Area.GetPlayersInArea(area).Any(player => IsFighter(player, area) &&
                GetIsEnemy(player, boss) && GetIsObjectValid(home) && GetArea(home) == area &&
                GetDistanceBetween(player, home) <= 35f);
        }

        private static void Announce(uint boss, string message) =>
            Messaging.SendMessageNearbyToPlayers(boss, message, 35f);

        private static void Schedule(float delay, Action callback) =>
            AssignCommand(GetModule(), () => DelayCommand(delay, callback));
    }
}
