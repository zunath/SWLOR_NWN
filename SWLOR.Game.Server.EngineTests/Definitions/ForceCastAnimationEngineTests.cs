using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.EngineTests.Definitions;

/// <summary>Runs real casts and reads the animation the server holds for the caster on every frame.</summary>
public static class ForceCastAnimationEngineTests
{
    private const string PlaybackToken = "_NAMED_ANIMATION_PLAYBACK";
    private const float CastSeconds = 1.5f;
    private const float ShortCastSeconds = 1f;
    private const string Saberstaff = "npcsaberstaff001";
    private const string Unarmed = "";
    // Later than the 1.3 seconds at which a throw timed to look right would have to start before the cast is over.
    private const float LateInCast = 1.4f;
    private const float EarlyInCast = .6f;
    // An assigned animation starts within a few frames.
    private const float Settled = .3f;

    [EngineTest("A completed Throw Lightsaber winds up for the whole cast and throws only when it ends",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task ThrowStartsAtCompletion(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.2f);
        cast.AssertPlays(frames, cast.Carrier, Settled, 1.3f, "The windup plays for the whole cast");
        cast.AssertNeverPlays(frames.Where(frame => frame.Casting), cast.SaberThrow, "No throw during the cast");
        var throwing = frames.FirstOrDefault(frame => frame.Animation == cast.SaberThrow);
        ctx.Assert(throwing.Animation == cast.SaberThrow && throwing.Seconds is >= CastSeconds - .1f and < CastSeconds + .25f,
            $"The throw starts as the cast ends: {Describe(frames)}");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The throw deals its damage");
    });

    [EngineTest("Moving just before the end of the cast never throws the lightsaber", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task LateMovementNeverThrows(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.5f, LateInCast, () =>
            ObjectPlugin.SetPosition(cast.Actor, GetPosition(cast.Actor) + new Vector3(.4f, 0f, 0f)));
        cast.AssertCancelled(frames, cast.Carrier, LateInCast, CastSeconds + .3f);
    });

    [EngineTest("A throw refused when the cast ends stops the windup and never throws", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task RefusedThrowStops(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.5f, LateInCast, cast.EmptyForcePoints);
        cast.AssertCancelled(frames, cast.Carrier, LateInCast, CastSeconds + .3f);
    });

    [EngineTest("Force Judgment refused when the cast ends stops its clip", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task RefusedJudgmentStops(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 2.5f, LateInCast, cast.EmptyForcePoints);
        cast.AssertCancelled(frames, cast.Carrier, LateInCast, CastSeconds + .3f);
    });

    [EngineTest("Force Judgment keeps its follow-through after a completed cast", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task CompletedJudgmentFollowsThrough(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 2.2f);
        cast.AssertPlays(frames, cast.Carrier, Settled, 2f, "The clip runs from the cast start through the release");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast deals its damage");
    });

    [EngineTest("Interrupting a cast leaves an animation it did not start playing", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task InterruptionSparesAnotherAnimation(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var other = string.Empty;
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 1.4f, EarlyInCast, () =>
        {
            other = NamedAnimation.PlayNative(cast.Actor, Animation.CastOutAnimation, 5f);
            ctx.Assert(UsePerkFeat.InterruptAbilityActivation(cast.Actor), "The cast was still running");
        });
        ctx.Assert(!frames[^1].Casting, "The cast is interrupted");
        ctx.AssertEqual(other, GetLocalString(cast.Actor, PlaybackToken), "The other animation keeps its ownership");
        cast.AssertPlays(frames, cast.CastOut, EarlyInCast + Settled, 1.4f, "The other animation keeps playing");
        NamedAnimation.StopIfCurrent(cast.Actor, other);
    });

    [EngineTest("The throw faces and damages along the line to a target that sidesteps late", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task ThrowFacesTheDamageLine(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        // The chosen target is hit wherever it stands, so bystanders on the old and the new line show where the blade goes.
        var oldLine = await SpawnTarget(ctx, 3f);
        var newLine = await SpawnTarget(ctx, 2f, -2f);
        var (oldLineHitPoints, newLineHitPoints) = (GetCurrentHitPoints(oldLine), GetCurrentHitPoints(newLine));
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber3, 1.9f, LateInCast, () => SidestepInView(cast, newLine));
        ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow), $"The cast completes and throws: {Describe(frames)}");
        cast.AssertNeverPlays(frames.Where(frame => frame.Casting), cast.SaberThrow, "The blade does not leave before the sidestep");
        var line = GetPosition(cast.Target) - GetPosition(cast.Actor);
        var expected = MathF.Atan2(line.Y, line.X) * 180f / MathF.PI;
        var off = MathF.Abs((GetFacing(cast.Actor) - expected + 540f) % 360f - 180f);
        ctx.Assert(off < 5f, $"The caster faces {GetFacing(cast.Actor):0} but the damage line runs at {expected:0}");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The sidestepping target is hit");
        ctx.Assert(GetCurrentHitPoints(newLine) < newLineHitPoints, "A bystander on the line to its new position is hit");
        ctx.AssertEqual(oldLineHitPoints, GetCurrentHitPoints(oldLine), "A bystander on the line to its old position is not");
    }, throwRank: 3);

    [EngineTest("A move queued during the windup happens after the throw", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task QueuedMoveFollowsTheThrow(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f, EarlyInCast, () => QueueMove(cast));
        ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow && frame.Seconds < CastSeconds + .25f),
            $"The throw does not wait for the queued move: {Describe(frames)}");
        await AssertMoves(cast);
    });

    [EngineTest("A move queued during the windup happens after a refused throw", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task QueuedMoveSurvivesARefusal(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.6f, EarlyInCast, () =>
        {
            QueueMove(cast);
            cast.EmptyForcePoints();
        });
        ctx.AssertEqual(cast.TargetHitPoints, GetCurrentHitPoints(cast.Target), "The cast was refused");
        await AssertMoves(cast);
    });

    [EngineTest("A move queued during Force Judgment happens after its clip when the fight ends meanwhile", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task QueuedMoveFollowsJudgment(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await cast.StartAndWatch(FeatType.ForceJudgment1, 2f, EarlyInCast, () => QueueMove(cast));
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast deals its damage");
        // A clip that runs out returns a creature to its idle pose only out of combat, and playing that erases the queue.
        ctx.Log($"In combat after the cast: {GetIsInCombat(cast.Actor)}");
        await ctx.ExecuteInCreatureContextAsync(cast.Actor, () =>
            NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(cast.Actor).AsNWSCreature().SetCombatState(0));
        ctx.Assert(!GetIsInCombat(cast.Actor), "The fight is over before the clip is");
        await AssertMoves(cast);
    });

    // Both attack tests need a player: other creatures get a fresh attack order after every cast, which replaces their queue.
    // The player was not attacking before the cast, so the cast has no attack of its own to resume.
    [EngineTest("An attack a script queues during the windup happens after the throw", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task QueuedAttackFollowsTheThrow(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var distance = GetDistanceBetween(cast.Actor, cast.Target);
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f, EarlyInCast, () =>
            ActionDoCommand(() => ActionAttack(cast.Target)));
        ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow && frame.Seconds < CastSeconds + .25f),
            $"The throw does not wait for the queued attack: {Describe(frames)}");
        await ctx.WaitUntilAsync(() => GetDistanceBetween(cast.Actor, cast.Target) < distance - 1f, 8f, "the player to close in for the queued attack");
        ctx.AssertEqual(cast.Target, ActionInterruption.GetQueuedAttackTarget(cast.Actor), "The player closes in to attack");
    });

    [EngineTest("An attack ordered on an enemy in reach during the windup continues after the cast", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task OrderedAttackContinues(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        // The engine starts a player's attack order at once instead of queueing it, so it ends the windup itself.
        await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f, EarlyInCast, () =>
        {
            ObjectPlugin.SetPosition(cast.Target, GetPosition(cast.Actor) + new Vector3(1.2f, 0f, 0f));
            ActionAttack(cast.Target);
        });
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast completes and deals its damage");
        ctx.AssertEqual(cast.Target, ActionInterruption.GetQueuedAttackTarget(cast.Actor), "The player is still attacking");
    });

    [EngineTest("A caster knocked down, stunned or dazed during the windup leaves it and pays nothing", Category = "ForceCastAnimation", TimeoutSeconds = 75f)]
    public static Task IncapacitatedCasterLeavesTheWindup(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        SetPlotFlag(cast.Actor, false);
        var recastGroup = Ability.GetAbilityDetail(FeatType.ThrowLightsaber1).RecastGroup;
        // Daze has no pose of its own, so a dazed caster only has to leave the windup.
        foreach (var (name, hasPose, create) in new (string, bool, Func<Effect>)[]
                 { ("knockdown", true, () => EffectKnockdown()), ("stun", true, () => EffectStunned()), ("daze", false, () => EffectDazed()) })
        {
            // The pose the effect gives a creature that is not casting is the one the interrupted caster must show.
            await ApplyControl(cast, create);
            await ctx.DelaySecondsAsync(.5f);
            var pose = ReadAnimation(cast.Actor);
            await RemoveControl(cast);

            var hitPoints = GetCurrentHitPoints(cast.Target);
            var (forcePoints, stamina) = (Stat.GetCurrentFP(cast.Actor), Stat.GetCurrentStamina(cast.Actor));
            await ctx.ExecuteInCreatureContextAsync(cast.Actor, () => ctx.Assert(
                UsePerkFeat.TryUseAbility(cast.Actor, cast.Target, FeatType.ThrowLightsaber1, GetLocation(cast.Target)),
                $"The cast starts: {Ability.GetLastActivationDenialReason()}"));
            await ctx.DelaySecondsAsync(EarlyInCast);
            ctx.AssertEqual(cast.Carrier, ReadAnimation(cast.Actor), "The windup is playing");
            await ApplyControl(cast, create);
            await ctx.DelaySecondsAsync(.5f);
            for (var frame = 0; frame < 30; frame++)
            {
                var shown = ReadAnimation(cast.Actor);
                ctx.Assert(hasPose ? shown == pose : shown != cast.Carrier && shown != cast.SaberThrow,
                    $"The caster leaves the windup for the {name}: animation {shown} on frame {frame}, {pose} without a cast");
                await ctx.WaitFrameAsync();
            }
            ctx.AssertEqual(string.Empty, UsePerkFeat.GetActiveAbilityActivationId(cast.Actor), "The cast is interrupted");
            ctx.AssertEqual(string.Empty, GetLocalString(cast.Actor, PlaybackToken), "No playback owns the caster");
            ctx.AssertEqual(hitPoints, GetCurrentHitPoints(cast.Target), "The interrupted cast deals no damage");
            ctx.AssertEqual(forcePoints, Stat.GetCurrentFP(cast.Actor), $"The {name} leaves the Force points alone");
            ctx.AssertEqual(stamina, Stat.GetCurrentStamina(cast.Actor), $"The {name} leaves the stamina alone");
            ctx.Assert(!Recast.IsOnRecastDelay(cast.Actor, recastGroup).Item1, $"The {name} starts no cooldown");
            ctx.Log($"{name}: pose {pose} without a cast, {ReadAnimation(cast.Actor)} after the interrupted cast");
            await RemoveControl(cast);
        }
    });

    [EngineTest("Eclipse of Resolve gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task EclipseOfResolveGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.EclipseOfResolve1, PerkType.EclipseOfResolve, CastSeconds,
        cast => StatusEffect.HasStatusEffect<EclipseOfResolve1StatusEffect>(cast.Target));

    [EngineTest("Force Choke gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceChokeGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceChoke1, PerkType.ForceChoke, CastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(cast.Target));

    [EngineTest("Force Drain gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceDrainGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceDrain1, PerkType.ForceDrain, ShortCastSeconds,
        cast => GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints);

    [EngineTest("Force Spark gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceSparkGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceSpark1, PerkType.ForceSpark, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceSpark1StatusEffect>(cast.Target));

    [EngineTest("Mind Trick gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task MindTrickGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.MindTrick1, PerkType.MindTrick, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<ConfusionStatusEffect>(cast.Target));

    [EngineTest("Cloud Mind gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task CloudMindGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.CloudMind1, PerkType.CloudMind, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<CloudedMindStatusEffect>(cast.Target));

    [EngineTest("Nightmare Field gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task NightmareFieldGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.NightmareField1, PerkType.NightmareField, CastSeconds,
        cast => StatusEffect.HasStatusEffect<NightmareField1StatusEffect>(cast.Target));

    [EngineTest("Weaken Resolve gestures for its whole cast and stops when the cast does", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task WeakenResolveGestures(EngineTestContext ctx) => CastGesture(ctx, FeatType.WeakenResolve1, PerkType.WeakenResolve, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<WeakenResolve1StatusEffect>(cast.Target));

    [EngineTest("Force Spark gestures the same with a saberstaff", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceSparkWithASaberstaff(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceSpark1, PerkType.ForceSpark, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceSpark1StatusEffect>(cast.Target), Saberstaff);

    [EngineTest("Force Spark gestures the same unarmed", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceSparkUnarmed(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceSpark1, PerkType.ForceSpark, ShortCastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceSpark1StatusEffect>(cast.Target), Unarmed);

    [EngineTest("Force Choke gestures the same with a saberstaff", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceChokeWithASaberstaff(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceChoke1, PerkType.ForceChoke, CastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(cast.Target), Saberstaff);

    [EngineTest("Force Choke gestures the same unarmed", Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static Task ForceChokeUnarmed(EngineTestContext ctx) => CastGesture(ctx, FeatType.ForceChoke1, PerkType.ForceChoke, CastSeconds,
        cast => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(cast.Target), Unarmed);

    /// <summary>
    /// Casts one ability three times: refused as it ends, knocked down halfway, then completed. Neither of the first two
    /// starts a cooldown, so the last can follow them.
    /// </summary>
    private static Task CastGesture(EngineTestContext ctx, FeatType feat, PerkType perk, float castSeconds, Func<Cast, bool> landed,
        string weapon = "b_longsword") => PlayerCast(ctx, async cast =>
        {
            await PrepareGesture(cast, feat, perk, landed);
            var forcePoints = Stat.GetCurrentFP(cast.Actor);
            var late = castSeconds - .1f;

            var refused = await cast.StartAndWatch(feat, castSeconds + 1f, late, cast.EmptyForcePoints);
            cast.AssertCancelled(refused, cast.Gesture, late, castSeconds + .3f);
            cast.AssertGestureEndsWithTheCast(refused);
            ctx.Assert(refused.All(frame => !frame.Landed), "A refused cast has no effect");
            cast.Player.Update(record => record.FP = forcePoints);

            var knockedDown = await cast.StartAndWatch(feat, castSeconds + 1f, EarlyInCast, () =>
                ApplyEffectToObject(DurationType.Temporary, TagEffect(IgnoreEffectImmunity(EffectKnockdown()), ControlTag), cast.Actor, 20f));
            cast.AssertCancelled(knockedDown, cast.Gesture, EarlyInCast, EarlyInCast + .3f);
            cast.AssertGestureEndsWithTheCast(knockedDown);
            ctx.Assert(knockedDown.All(frame => !frame.Landed), "An interrupted cast has no effect");
            ctx.AssertEqual(forcePoints, Stat.GetCurrentFP(cast.Actor), "An interrupted cast costs nothing");
            await RemoveControl(cast);

            var completed = await cast.StartAndWatch(feat, castSeconds + 1f);
            cast.AssertPlays(completed, cast.Gesture, Settled, castSeconds + .5f, "The gesture runs from the cast start through its release");
            cast.AssertLandsAsTheCastEnds(completed, castSeconds);
        }, weapon: weapon);

    private static async Task PrepareGesture(Cast cast, FeatType feat, PerkType perk, Func<Cast, bool> landed)
    {
        cast.Player.Update(record =>
        {
            record.Perks[perk] = 1;
            record.Skills[SkillType.Espionage].Rank = 50;
        });
        await cast.Context.ExecuteInCreatureContextAsync(cast.Actor, () =>
        {
            CreaturePlugin.AddFeat(cast.Actor, feat);
            SetPlotFlag(cast.Actor, false);
            // Within the five metre areas centred on the caster.
            ObjectPlugin.SetPosition(cast.Target, GetPosition(cast.Actor) + new Vector3(3f, 0f, 0f));
        });
        cast.Landed = () => landed(cast);
        // A weapon carried in both hands is posed through another engine animation.
        cast.Gesture = AbilityAnimationEquipment.ReadHold(cast.Actor) == AnimationWeaponHold.None ? cast.Carrier : cast.HoldRemoval;
    }

    private const string ControlTag = "FORCE_CAST_TEST_CONTROL";

    private static Task ApplyControl(Cast cast, Func<Effect> create) => cast.Context.ExecuteInCreatureContextAsync(cast.Actor, () =>
        ApplyEffectToObject(DurationType.Temporary, TagEffect(IgnoreEffectImmunity(create()), ControlTag), cast.Actor, 20f));

    /// <summary>Ends the effect and waits until the creature stands ready again.</summary>
    private static async Task RemoveControl(Cast cast)
    {
        // An incapacitated creature may not run commands assigned to it, so the target removes the effect.
        await cast.Context.ExecuteInCreatureContextAsync(cast.Target, () => RemoveEffectByTag(cast.Actor, ControlTag));
        await cast.Context.WaitUntilAsync(() => !Ability.IsIncapacitated(cast.Actor) && GetCommandable(cast.Actor), 5f, "the effect to end");
        await cast.Context.DelaySecondsAsync(2f);
    }

    private static void QueueMove(Cast cast) => ActionMoveToLocation(cast.Context.GetArenaLocation(2f));

    private static Task AssertMoves(Cast cast) => cast.Context.WaitUntilAsync(() =>
        GetDistanceBetweenLocations(GetLocation(cast.Actor), cast.Context.GetArenaLocation(2f)) < .5f, 8f, "the queued move to happen");

    /// <summary>Moves the target around the caster to a spot the caster can see, since a hidden target refuses the cast.</summary>
    private static void SidestepInView(Cast cast, uint bystander)
    {
        var origin = GetPosition(cast.Actor);
        var line = GetPosition(cast.Target) - origin;
        foreach (var degrees in new[] { 60f, -60f, 45f, -45f })
        {
            var turn = Matrix4x4.CreateRotationZ(degrees * MathF.PI / 180f);
            ObjectPlugin.SetPosition(cast.Target, origin + System.Numerics.Vector3.Transform(line, turn));
            if (LineOfSightObject(cast.Actor, cast.Target) && LineOfSightVector(origin, GetPosition(cast.Target)))
            {
                ObjectPlugin.SetPosition(bystander, origin + (GetPosition(cast.Target) - origin) * .5f);
                cast.Context.Log($"The target sidesteps {degrees:0} degrees");
                return;
            }
        }
        cast.Context.Assert(false, "The target has a visible spot to sidestep to");
    }

    [EngineTest("An NPC on the player skeleton plays the clip during the cast and stops it when interrupted",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task HumanoidNpc(EngineTestContext ctx) => NpcInterruption(ctx, "civilian", cast => cast.Carrier);

    [EngineTest("An NPC without the player skeleton gestures natively for the cast and stops when interrupted",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task CreatureNpc(EngineTestContext ctx) => NpcInterruption(ctx, "nw_rat001", cast => cast.CastOut);

    [EngineTest("An NPC plays Force Choke's clip during the cast and stops it when interrupted",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static async Task NpcForceChoke(EngineTestContext ctx)
    {
        async Task Choke(Func<Cast, Task> test)
        {
            var npc = await SpawnNpc(ctx, "civilian");
            ctx.SetNPCPerkLevel(npc, PerkType.ForceChoke, 1);
            await RunCast(ctx, npc, null, async cast =>
            {
                await ctx.ExecuteInCreatureContextAsync(npc, () => CreaturePlugin.AddFeat(npc, FeatType.ForceChoke1));
                cast.Gesture = cast.Carrier;
                cast.Landed = () => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(cast.Target);
                await test(cast);
            });
        }

        await Choke(async cast =>
        {
            var completed = await cast.StartAndWatch(FeatType.ForceChoke1, CastSeconds + 1f);
            cast.AssertPlays(completed, cast.Gesture, Settled, 1.3f, "The gesture covers the cast");
            cast.AssertLandsAsTheCastEnds(completed, CastSeconds);
        });
        await Choke(async cast =>
        {
            var interrupted = await cast.StartAndWatch(FeatType.ForceChoke1, CastSeconds + 1f, EarlyInCast,
                () => UsePerkFeat.InterruptAbilityActivation(cast.Actor));
            cast.AssertCancelled(interrupted, cast.Gesture, EarlyInCast, EarlyInCast + .3f);
            cast.AssertGestureEndsWithTheCast(interrupted);
            ctx.Assert(interrupted.All(frame => !frame.Landed), "An interrupted cast has no effect");
        });
    }

    private static async Task NpcInterruption(EngineTestContext ctx, string resref, Func<Cast, int> gesture)
    {
        var npc = await SpawnNpc(ctx, resref);
        await RunCast(ctx, npc, null, async cast =>
        {
            var completed = await cast.StartAndWatch(FeatType.ForceJudgment1, 1.9f);
            cast.AssertPlays(completed, gesture(cast), Settled, 1.3f, "The gesture covers the cast");
            ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast deals its damage");
        });
        npc = await SpawnNpc(ctx, resref);
        await RunCast(ctx, npc, null, async cast =>
        {
            // Well before the gesture would end by itself, so only the interruption can stop it.
            var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 1.9f, EarlyInCast, () => UsePerkFeat.InterruptAbilityActivation(npc));
            cast.AssertCancelled(frames, gesture(cast), EarlyInCast, EarlyInCast + .3f);
        });
    }

    [EngineTest("Throw Lightsaber winds up with a second saber, and with a saberstaff or pistol by pointing",
        Category = "ForceCastAnimation", TimeoutSeconds = 80f)]
    public static async Task ThrowGrips(EngineTestContext ctx)
    {
        var pointing = AbilityAnimationBinding.PointingWindup.Name;
        foreach (var (right, left, clip) in new[]
                 {
                     ("darklord_wp", "darklord_wp", AuthoredAnimation.ThrowLightsaber.Name), ("npcsaberstaff001", "", pointing), ("b_pistol", "", pointing)
                 })
        {
            var npc = await SpawnNpc(ctx, "civilian");
            await ctx.EquipItemAsync(npc, right, InventorySlot.RightHand);
            if (left != "") await ctx.EquipItemAsync(npc, left, InventorySlot.LeftHand);
            await RunCast(ctx, npc, null, async cast =>
            {
                var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f);
                // Both windups play through one engine animation, which the throw can follow, so check the clip mapped onto it.
                cast.AssertPlays(frames, cast.Carrier, Settled, 1.3f, $"{right}+{left} winds up");
                ctx.Assert(frames.Where(frame => frame.Seconds is >= Settled and < 1.3f).All(frame => frame.Clip == clip),
                    $"{right}+{left} plays {clip}: {string.Join(", ", frames.Select(frame => frame.Clip).Distinct())}");
                ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow && frame.Seconds < CastSeconds + .25f),
                    $"{right}+{left} throws as the cast ends: {Describe(frames)}");
            });
        }
    }

    [EngineTest("A missed throw takes a shouldered weapon off the shoulder first, without starting combat",
        Category = "ForceCastAnimation", TimeoutSeconds = 125f)]
    public static async Task MissedThrowLiftsTheHold(EngineTestContext ctx)
    {
        // What xbowr and plpause1 map to: the weapon's own hold plays nothing, and the other removes it from the arm.
        const string shoulder = NamedAnimationPlayback.ShoulderHoldSource + "/" + NamedAnimationPlayback.NoHoldName;
        const string rifle = NamedAnimationPlayback.NoHoldName + "/" + NamedAnimationPlayback.RifleHoldSource;
        foreach (var (weapon, hits, hold) in new[]
                 {
                     ("npcsaberstaff001", false, shoulder), ("b_greatsword", false, shoulder), ("b_rifle", false, rifle),
                     ("npcsaberstaff001", true, "/"), ("b_longsword", false, "/")
                 })
        {
            var lifts = hold != "/";
            var name = $"{weapon} {(hits ? "hit" : "miss")}";
            uint creature;
            using (var player = await PlayerAbilityFixture.CreateAsync(ctx))
            {
                creature = player.Creature;
                player.Update(record => record.Perks[PerkType.ThrowLightsaber] = 1);
                await ctx.EquipItemAsync(creature, weapon, InventorySlot.RightHand);
                await RunCast(ctx, creature, player, async cast =>
                {
                    Combat.SetAbilityHitResolutionOverride(hits);
                    var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 4.3f);
                    var throwAt = frames.FindIndex(frame => frame.Animation == cast.SaberThrow);
                    ctx.Assert(throwAt > 0 && frames[throwAt].Seconds < CastSeconds + (lifts ? .65f : .3f), $"{name} throws as the cast ends: {Describe(frames)}");
                    ctx.AssertEqual(lifts, frames[throwAt - 1].Animation == cast.HoldRemoval, $"{name} drops the hold just before the throw: {Describe(frames)}");
                    // Clients are told about animations every 0.2 seconds and never hear of a shorter one.
                    if (lifts)
                        ctx.Assert(frames[throwAt].Seconds - frames.First(frame => frame.Animation == cast.HoldRemoval).Seconds > .2f,
                            $"{name} shows the hold removal long enough for clients to see it: {Describe(frames)}");
                    // The weapon is back in the hand less than two seconds after it leaves.
                    var flight = frames.Where(frame => frame.Seconds >= frames[throwAt].Seconds && frame.Seconds < frames[throwAt].Seconds + 2f);
                    ctx.Assert(flight.All(frame => frame.Hold == hold), $"{name} keeps the hold off for the whole flight");
                    ctx.AssertEqual("/", frames[^1].Hold, $"{name} gets the hold back afterwards");
                    ctx.AssertEqual(hits, frames[throwAt].InCombat, $"{name} leaves the combat state alone");
                    ctx.AssertEqual(hits, GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, $"{name} damage");
                });
            }
            // The next player spawns on the same spot.
            await Remove(ctx, creature);
        }
    }

    [EngineTest("A caster killed by what the damage provokes never throws, dead or revived",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task DeathErasesTheThrow(EngineTestContext ctx) => PlayerCast(ctx, cast => ReactionErasesTheThrow(cast, new BlazingSpikesStatusEffect(), dies: true));

    [EngineTest("A caster knocked down by what the damage provokes never throws, down or back up",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task KnockdownErasesTheThrow(EngineTestContext ctx) => PlayerCast(ctx, cast => ReactionErasesTheThrow(cast, new KnockdownReactionProbeStatusEffect()));

    [EngineTest("A caster with no windup left to replace, knocked down by what the damage provokes, never throws",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static async Task KnockdownErasesTheThrowWithoutAWindup(EngineTestContext ctx)
    {
        var npc = await SpawnNpc(ctx, "civilian");
        await ctx.EquipItemAsync(npc, "b_longsword", InventorySlot.RightHand);
        await RunCast(ctx, npc, null, cast => ReactionErasesTheThrow(cast, new KnockdownReactionProbeStatusEffect(), dropWindup: true));
    }

    [EngineTest("A caster subdued by what the damage provokes, and so revived at once, never throws",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static async Task SubdualErasesTheThrow(EngineTestContext ctx)
    {
        using var player = await PlayerAbilityFixture.CreateAsync(ctx);
        player.Update(record => record.Perks[PerkType.ThrowLightsaber] = 1);
        await ctx.EquipItemAsync(player.Creature, "b_longsword", InventorySlot.RightHand);
        // Created second: a player created before the caster does not count as its enemy.
        using var opponent = await PlayerAbilityFixture.CreateAsync(ctx, 5f);
        // Only a player with subdual mode on revives the player they defeat on the spot.
        opponent.Update(record => record.Settings.IsSubdualModeEnabled = true);
        var area = GetArea(opponent.Creature);
        var pvp = AreaPlugin.GetPVPSetting(area);
        AreaPlugin.SetPVPSetting(area, PvPSetting.FullPvP);
        try
        {
            await RunCast(ctx, player.Creature, player, async cast =>
            {
                await ctx.ExecuteInCreatureContextAsync(cast.Actor, () =>
                {
                    SetPlotFlag(cast.Target, false);
                    ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(5000), cast.Target, 45f);
                    ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), cast.Target, 45f);
                    SetPCDislike(cast.Actor, cast.Target);
                    SetPCDislike(cast.Target, cast.Actor);
                });
                await ReactionErasesTheThrow(cast, new BlazingSpikesStatusEffect(), lethal: true);
                ctx.Assert(StatusEffect.HasStatusEffect<SubdualPenaltyStatusEffect>(cast.Actor), "The caster was subdued");
            }, opponent.Creature);
        }
        finally
        {
            AreaPlugin.SetPVPSetting(area, pvp);
        }
    }

    private static async Task ReactionErasesTheThrow(Cast cast, IStatusEffect reaction, bool dies = false, bool lethal = false, bool dropWindup = false)
    {
        var (ctx, caster) = (cast.Context, cast.Actor);
        ctx.Assert(StatusEffect.ApplyStatusEffect(cast.Target, cast.Target, reaction, 60f), "The target reacts to damage");
        await ctx.ExecuteInCreatureContextAsync(caster, () =>
        {
            SetEventScript(caster, EventScript.Creature_OnDeath, ScriptName.OnPlayerDeath);
            SetPlotFlag(caster, false);
            SetImmortal(caster, false);
        });
        if (dies || lethal) ObjectPlugin.SetCurrentHitPoints(caster, 1);

        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.5f, EarlyInCast, !dropWindup ? null : () =>
        {
            NamedAnimation.TrackWindup(caster, null);
            NamedAnimation.ReleaseForNativePlayback(caster);
        });
        ctx.AssertEqual(dies, GetIsDead(caster), "The caster is dead");
        ctx.AssertEqual(!dies, Ability.IsIncapacitated(caster), "The caster is knocked down");
        cast.AssertNeverPlays(frames, cast.SaberThrow, "The reaction erases the throw");
        var after = frames.Where(frame => frame.Seconds >= CastSeconds + Settled).ToList();
        ctx.Assert(after.Count > 0 && after.All(frame => !frame.AnimationQueued), $"No throw waits in the queue: {Describe(frames)}");
        ctx.Assert(frames[^1].Animation != cast.Carrier, $"The windup is over: {Describe(frames)}");
        ctx.Assert(!frames[^1].Owned && frames[^1].Clip == "" && frames[^1].Hold == "/", $"Nothing stays mapped: {Describe(frames)}");

        await ctx.ExecuteInCreatureContextAsync(caster, () =>
        {
            if (dies) ApplyEffectToObject(DurationType.Instant, EffectResurrection(), caster);
            else StatusEffect.RemoveStatusEffect<KnockdownStatusEffect>(caster);
        });
        await ctx.WaitUntilAsync(() => !GetIsDead(caster) && !Ability.IsIncapacitated(caster), 3f, "the caster to get up");
        var recovered = new List<int>();
        var until = DateTime.UtcNow.AddSeconds(2.5);
        while (DateTime.UtcNow < until)
        {
            recovered.Add(ReadAnimation(caster));
            await ctx.WaitFrameAsync();
        }
        ctx.Assert(!recovered.Contains(cast.SaberThrow), $"No throw after getting up either: {string.Join(", ", recovered.Distinct())}");
    }

    [EngineTest("Putting the weapon away mid-cast drops the pointing windup, whatever the weapon",
        Category = "ForceCastAnimation", TimeoutSeconds = 80f)]
    public static async Task WeaponChangeDropsTheWindup(EngineTestContext ctx)
    {
        foreach (var weapon in new[] { "npcsaberstaff001", "b_pistol", "b_rifle" })
        {
            var npc = await SpawnNpc(ctx, "civilian");
            await ctx.EquipItemAsync(npc, weapon, InventorySlot.RightHand);
            await RunCast(ctx, npc, null, async cast =>
            {
                var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.4f, EarlyInCast,
                    () => CreaturePlugin.RunUnequip(npc, GetItemInSlot(InventorySlot.RightHand, npc)));
                ctx.Assert(!GetIsObjectValid(GetItemInSlot(InventorySlot.RightHand, npc)), $"{weapon} is put away");
                cast.AssertPlays(frames, cast.Carrier, Settled, EarlyInCast, $"{weapon} winds up");
                cast.AssertNeverPlays(frames.Where(frame => frame.Seconds >= EarlyInCast + .3f), cast.Carrier, $"{weapon} no longer points");
            });
        }
    }

    [EngineTest("Putting a saberstaff away during Force Choke ends the pose and keeps the cast and the queued move",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task WeaponChangeKeepsTheQueue(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await PrepareGesture(cast, FeatType.ForceChoke1, PerkType.ForceChoke,
            choke => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(choke.Target));
        var frames = await cast.StartAndWatch(FeatType.ForceChoke1, CastSeconds + .3f, EarlyInCast, () => QueueMoveAndPutWeaponAway(cast));
        cast.AssertPlays(frames, cast.Gesture, Settled, EarlyInCast, "The gesture plays until the weapon changes");
        cast.AssertNeverPlays(frames.Where(frame => frame.Seconds >= EarlyInCast + .15f), cast.Gesture, "The gesture ends with the weapon");
        cast.AssertLandsAsTheCastEnds(frames, CastSeconds);
        await AssertMoves(cast);
    }, weapon: Saberstaff);

    [EngineTest("Changing weapon during Throw Lightsaber still throws before the queued move",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task WeaponChangeKeepsTheThrowFirst(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        // The throw needs a weapon in hand when the cast ends.
        var longsword = await CarryItem(cast, "b_longsword");
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f, EarlyInCast, () =>
        {
            QueueMoveAndPutWeaponAway(cast);
            ctx.Assert(CreaturePlugin.RunEquip(cast.Actor, longsword, InventorySlot.RightHand), "The next weapon is drawn");
        });
        cast.AssertPlays(frames, cast.Carrier, Settled, EarlyInCast, "The windup plays until the weapon changes");
        cast.AssertNeverPlays(frames.Where(frame => frame.Seconds >= EarlyInCast + .15f), cast.Carrier, "The windup ends with the weapon");
        ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow && frame.Seconds < CastSeconds + .25f),
            $"The throw does not wait for the queued move: {Describe(frames)}");
        await AssertMoves(cast);
    }, weapon: Saberstaff);

    [EngineTest("Another animation that took the gesture's place survives a weapon change",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task WeaponChangeSparesAnotherAnimation(EngineTestContext ctx) =>
        WeaponChangeSpares(ctx, () => PlayAnimation(Animation.CastOutAnimation, 1f, 2f), cast => cast.CastOut);

    [EngineTest("A twin of the gesture's animation that took its place survives a weapon change",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task WeaponChangeSparesATwinAnimation(EngineTestContext ctx) => WeaponChangeSpares(ctx, () =>
    {
        var gesture = ReadLeadingAnimation(OBJECT_SELF);
        PlayAnimation(Animation.FireForgetDodgeSide, gesture.Speed, gesture.Duration);
        ctx.AssertEqual(gesture, ReadLeadingAnimation(OBJECT_SELF), "Only the queue entry itself differs");
    }, cast => cast.Gesture);

    /// <param name="replace">Plays an animation as any script may, without telling the gesture's playback.</param>
    private static Task WeaponChangeSpares(EngineTestContext ctx, Action replace, Func<Cast, int> animation) => PlayerCast(ctx, async cast =>
    {
        await PrepareGesture(cast, FeatType.ForceChoke1, PerkType.ForceChoke,
            choke => StatusEffect.HasStatusEffect<ForceChokeDamageStatusEffect>(choke.Target));
        var frames = await cast.StartAndWatch(FeatType.ForceChoke1, EarlyInCast + 1.5f, EarlyInCast, () =>
        {
            replace();
            QueueMoveAndPutWeaponAway(cast);
        });
        cast.AssertPlays(frames, animation(cast), EarlyInCast + .15f, EarlyInCast + 1.5f, "The other animation plays on");
        cast.AssertLandsAsTheCastEnds(frames, CastSeconds);
        await AssertMoves(cast);
    }, weapon: Saberstaff);

    private static (long Animation, float Speed, float Duration) ReadLeadingAnimation(uint creature)
    {
        var values = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject().m_lQueuedActions.GetHead().m_pParameter;
        return (values[0], BitConverter.Int32BitsToSingle((int)values[1]), BitConverter.Int32BitsToSingle((int)values[2]));
    }

    [EngineTest("Changing a helmet and a ring during an unarmed Force Spark leaves the gesture playing",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task OtherEquipmentKeepsAnUnarmedGesture(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await PrepareGesture(cast, FeatType.ForceSpark1, PerkType.ForceSpark,
            spark => StatusEffect.HasStatusEffect<ForceSpark1StatusEffect>(spark.Target));
        await AssertOtherEquipmentKeepsTheGesture(cast, FeatType.ForceSpark1, ShortCastSeconds);
        cast.Context.Assert(cast.Landed(), "The cast lands");
    }, weapon: Unarmed);

    [EngineTest("Changing a helmet and a ring during Force Judgment leaves the gesture playing",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task OtherEquipmentKeepsJudgment(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        cast.Gesture = cast.Carrier;
        await AssertOtherEquipmentKeepsTheGesture(cast, FeatType.ForceJudgment1, CastSeconds);
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast deals its damage");
    });

    /// <summary>Takes a ring off and puts a helmet on mid-cast, which raises both equipment events.</summary>
    private static async Task AssertOtherEquipmentKeepsTheGesture(Cast cast, FeatType feat, float castSeconds)
    {
        var helmet = await CarryItem(cast, "advent_helmet");
        var ring = await cast.Context.EquipItemAsync(cast.Actor, "advent_ring", InventorySlot.RightRing);
        var frames = await cast.StartAndWatch(feat, castSeconds + .5f, EarlyInCast, () =>
        {
            cast.Context.Assert(CreaturePlugin.RunUnequip(cast.Actor, ring), "The ring comes off");
            cast.Context.Assert(CreaturePlugin.RunEquip(cast.Actor, helmet, InventorySlot.Head), "The helmet goes on");
        });
        cast.Context.AssertEqual(helmet, GetItemInSlot(InventorySlot.Head, cast.Actor), "The helmet is worn");
        cast.Context.Assert(!GetIsObjectValid(GetItemInSlot(InventorySlot.RightRing, cast.Actor)), "The ring is off");
        cast.AssertPlays(frames, cast.Gesture, Settled, castSeconds + .3f, "The gesture plays on through the cast");
    }

    private static async Task<uint> CarryItem(Cast cast, string resref)
    {
        var item = OBJECT_INVALID;
        await cast.Context.ExecuteInCreatureContextAsync(cast.Actor, () => item = CreateItemOnObject(resref, cast.Actor));
        await cast.Context.DelaySecondsAsync(.5f);
        return item;
    }

    private static void QueueMoveAndPutWeaponAway(Cast cast)
    {
        QueueMove(cast);
        cast.Context.Assert(CreaturePlugin.RunUnequip(cast.Actor, GetItemInSlot(InventorySlot.RightHand, cast.Actor)), "The weapon is put away");
    }

    [EngineTest("Drawing a rifle during an unarmed Force Spark ends the gesture and keeps the cast",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task DrawingAWeaponEndsAnUnarmedGesture(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await PrepareGesture(cast, FeatType.ForceSpark1, PerkType.ForceSpark,
            spark => StatusEffect.HasStatusEffect<ForceSpark1StatusEffect>(spark.Target));
        var rifle = await CarryItem(cast, "b_rifle");
        var frames = await cast.StartAndWatch(FeatType.ForceSpark1, ShortCastSeconds + 1f, EarlyInCast,
            () => ctx.Assert(CreaturePlugin.RunEquip(cast.Actor, rifle, InventorySlot.RightHand), "The rifle is drawn"));
        cast.AssertPlays(frames, cast.Gesture, Settled, EarlyInCast, "The gesture plays until the weapon changes");
        cast.AssertNeverPlays(frames.Where(frame => frame.Seconds >= EarlyInCast + .15f), cast.Gesture, "The gesture ends with the weapon");
        cast.AssertLandsAsTheCastEnds(frames, ShortCastSeconds);
    }, weapon: Unarmed);

    private static string Describe(List<Frame> frames)
    {
        var changes = new List<Frame>();
        foreach (var frame in frames)
            if (changes.Count == 0 || changes[^1].Animation != frame.Animation || changes[^1].Owned != frame.Owned || changes[^1].Casting != frame.Casting ||
                changes[^1].AnimationQueued != frame.AnimationQueued)
                changes.Add(frame);
        return string.Join(", ", changes.Select(frame =>
            $"{frame.Seconds:0.00}s anim {frame.Animation}{(frame.Owned ? " owned" : "")}{(frame.Casting ? " casting" : "")}{(frame.AnimationQueued ? " queued" : "")}"));
    }

    private static async Task PlayerCast(EngineTestContext ctx, Func<Cast, Task> test, int throwRank = 1,
        string weapon = "b_longsword")
    {
        using var player = await PlayerAbilityFixture.CreateAsync(ctx);
        player.Update(record =>
        {
            record.Perks[PerkType.ThrowLightsaber] = throwRank;
            record.Perks[PerkType.ForceJudgment] = 1;
        });
        if (weapon != Unarmed) await ctx.EquipItemAsync(player.Creature, weapon, InventorySlot.RightHand);
        await RunCast(ctx, player.Creature, player, test);
    }

    /// <summary>Forces ability hits for one caster and target, and always restores the shared override.</summary>
    private static async Task RunCast(EngineTestContext ctx, uint actor, PlayerAbilityFixture player, Func<Cast, Task> test, uint target = OBJECT_INVALID)
    {
        Cast cast = null;
        Combat.SetAbilityHitResolutionOverride(true);
        try
        {
            cast = await Prepare(ctx, actor, player, target);
            await test(cast);
        }
        finally
        {
            Combat.SetAbilityHitResolutionOverride(null);
            UsePerkFeat.InterruptAbilityActivation(actor);
            if (cast != null && target == OBJECT_INVALID) await Remove(ctx, cast.Target);
            if (player == null) await Remove(ctx, actor);
        }
    }

    /// <summary>Waits until the creature is gone, or the next one spawned on its spot is pushed aside, out of sight.</summary>
    private static async Task Remove(EngineTestContext ctx, uint creature)
    {
        await ctx.ExecuteInCreatureContextAsync(creature, () =>
        {
            SetPlotFlag(creature, false);
            SetImmortal(creature, false);
        });
        DestroyObject(creature);
        await ctx.WaitUntilAsync(() => !GetIsObjectValid(creature), 3f, "the creature to be removed");
    }

    private static async Task<uint> SpawnNpc(EngineTestContext ctx, string resref)
    {
        var npc = ctx.SpawnCreature(resref);
        await ctx.DelaySecondsAsync(1f);
        ctx.SetNPCPerkLevel(npc, PerkType.ThrowLightsaber, 1);
        ctx.SetNPCPerkLevel(npc, PerkType.ForceJudgment, 1);
        ctx.SetNPCResources(npc, 50, 50);
        return npc;
    }

    /// <summary>A hostile creature that stays where it is and survives every hit.</summary>
    private static async Task<uint> SpawnTarget(EngineTestContext ctx, float xOffset, float yOffset = 0f)
    {
        var target = ctx.SpawnCreature("nw_rat001", xOffset, yOffset);
        await ctx.DelaySecondsAsync(1f);
        await ctx.ExecuteInCreatureContextAsync(target, () =>
        {
            SetEventScript(target, EventScript.Creature_OnHeartbeat, "");
            SetEventScript(target, EventScript.Creature_OnNotice, "");
            SetPlotFlag(target, false);
            ctx.SuppressNPCNaturalRegen(target);
            Stat.SetNPCMaxHitPoints(target, 10000, true);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 45f);
            ctx.MakeHostile(target);
            ClearAllActions(true);
        });
        return target;
    }

    private static async Task<Cast> Prepare(EngineTestContext ctx, uint actor, PlayerAbilityFixture player = null, uint target = OBJECT_INVALID)
    {
        if (target == OBJECT_INVALID) target = await SpawnTarget(ctx, 5f);
        var cast = new Cast { Context = ctx, Actor = actor, Target = target, Player = player };
        await ctx.ExecuteInCreatureContextAsync(actor, () =>
        {
            SetEventScript(actor, EventScript.Creature_OnHeartbeat, "");
            SetEventScript(actor, EventScript.Creature_OnNotice, "");
            CreaturePlugin.AddFeat(actor, FeatType.ThrowLightsaber1);
            CreaturePlugin.AddFeat(actor, FeatType.ThrowLightsaber3);
            CreaturePlugin.AddFeat(actor, FeatType.ForceJudgment1);
            ClearAllActions(true);
        });
        cast.TargetHitPoints = GetCurrentHitPoints(target);

        // The engine renumbers script animations, so read its numbers from the animations themselves.
        cast.SaberThrow = await Calibrate(ctx, actor, () => ActionPlayAnimation(Animation.SaberThrow, 2));
        cast.CastOut = await Calibrate(ctx, actor, () => PlayAnimation(Animation.CastOutAnimation, 1f, 1f));
        cast.Carrier = await Calibrate(ctx, actor, () => PlayAnimation(Animation.PointForward, 1f, 1f));
        cast.HoldRemoval = await Calibrate(ctx, actor, () => PlayAnimation(Animation.FireForgetDodgeSide));
        ctx.AssertEqual(4, new[] { cast.SaberThrow, cast.CastOut, cast.Carrier, cast.HoldRemoval }.Distinct().Count(),
            "The throw, the native gesture, the clip carrier and the hold removal are distinguishable");
        return cast;
    }

    private static async Task<int> Calibrate(EngineTestContext ctx, uint actor, Action play)
    {
        var idle = ReadAnimation(actor);
        await ctx.ExecuteInCreatureContextAsync(actor, play);
        await ctx.WaitUntilAsync(() => ReadAnimation(actor) != idle, 2f, "the reference animation to start");
        var value = ReadAnimation(actor);
        await ctx.ExecuteInCreatureContextAsync(actor, () =>
        {
            ClearAllActions(true);
            PlayAnimation(Animation.LoopingPause, 1f, .1f);
        });
        await ctx.WaitUntilAsync(() => ReadAnimation(actor) != value, 3f, "the reference animation to end");
        return value;
    }

    private static int ReadAnimation(uint creature) =>
        NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject().m_nAnimation;

    private static string ReadClip(uint creature, string source = NamedAnimationPlayback.LoopSource) => WeaponAttackAnimation.ReadAnimationReplacements(
        NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject()).GetValueOrDefault(source, "");

    /// <summary>Whether the action queue holds an animation, playing or waiting.</summary>
    private static bool HasQueuedAnimation(uint creature)
    {
        const uint playAnimationAction = 6;
        var actions = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject().m_lQueuedActions;
        for (var node = actions.GetHeadPos(); node != null; node = node.pNext)
            if (actions.GetAtPos(node).m_nActionId == playAnimationAction) return true;
        return false;
    }

    private static string ReadHolds(uint creature) =>
        $"{ReadClip(creature, NamedAnimationPlayback.RifleHoldSource)}/{ReadClip(creature, NamedAnimationPlayback.ShoulderHoldSource)}";

    /// <param name="Animation">The animation the server is playing on the creature, not what the cast asked for.</param>
    /// <param name="Owned">A started playback still owns the creature.</param>
    /// <param name="Clip">The clip mapped onto the carrier's loop.</param>
    /// <param name="Landed">The ability has taken effect, when the test says how to tell.</param>
    /// <param name="Hold">What the rifle and the shoulder hold are mapped to.</param>
    private readonly record struct Frame(float Seconds, int Animation, bool Owned, bool Casting, string Clip, bool Landed, string Hold, bool InCombat, bool AnimationQueued);

    private sealed class Cast
    {
        public EngineTestContext Context { get; init; }
        public uint Actor { get; init; }
        public uint Target { get; init; }
        public PlayerAbilityFixture Player { get; init; }
        public int TargetHitPoints { get; set; }
        public int SaberThrow { get; set; }
        public int CastOut { get; set; }
        /// <summary>The animation an authored clip plays through.</summary>
        public int Carrier { get; set; }
        /// <summary>The animation this caster's gesture plays through, which depends on the weapon.</summary>
        public int Gesture { get; set; }
        public Func<bool> Landed { get; set; } = () => false;
        /// <summary>The animation that makes the client drop a carrying hold. Clips play through it too when there is one.</summary>
        public int HoldRemoval { get; set; }

        public void EmptyForcePoints() => Player.Update(record => record.FP = 0);

        public void AssertPlays(List<Frame> frames, int animation, float from, float to, string message)
        {
            var window = frames.Where(frame => frame.Seconds >= from && frame.Seconds < to).ToArray();
            Context.Assert(window.Length > 0 && window.All(frame => frame.Animation == animation),
                $"{message} (animation {animation}): {Describe(frames)}");
        }

        public void AssertNeverPlays(IEnumerable<Frame> frames, int animation, string message)
        {
            var all = frames.ToList();
            Context.Assert(all.All(frame => frame.Animation != animation), $"{message} (animation {animation}): {Describe(all)}");
        }

        public void AssertCancelled(List<Frame> frames, int gesture, float cancelledAt, float stoppedBy)
        {
            AssertPlays(frames, gesture, Settled, cancelledAt, "The gesture plays until the cast is cancelled");
            var after = frames.Where(frame => frame.Seconds >= stoppedBy).ToList();
            Context.Assert(after.Count > 0 && after.All(frame => !frame.Owned), $"Nothing owns the caster afterwards: {Describe(frames)}");
            AssertNeverPlays(after, gesture, "The gesture stops with the cast");
            AssertNeverPlays(frames, SaberThrow, "A cancelled cast never throws");
            Context.AssertEqual(TargetHitPoints, GetCurrentHitPoints(Target), "A cancelled cast deals no damage");
        }

        /// <summary>
        /// The gesture is paced to reach its release exactly as the cast ends, so one that outlives a cancelled cast by even
        /// a frame shows its release.
        /// </summary>
        public void AssertGestureEndsWithTheCast(List<Frame> frames) =>
            AssertNeverPlays(frames.Where(frame => !frame.Casting), Gesture, "The gesture stops before its release");

        public void AssertLandsAsTheCastEnds(List<Frame> frames, float castSeconds)
        {
            Context.Assert(frames.All(frame => !frame.Casting || !frame.Landed), $"The effect waits for the cast to end: {Describe(frames)}");
            var ended = frames.FirstOrDefault(frame => !frame.Casting).Seconds;
            var landed = frames.FirstOrDefault(frame => frame.Landed).Seconds;
            Context.Assert(ended >= castSeconds - .05f && ended < castSeconds + .3f, $"The cast ends on time: {Describe(frames)}");
            Context.Assert(landed >= ended && landed < ended + .1f, $"The effect lands as the cast ends, {ended:0.00}s, not {landed:0.00}s");
        }

        public async Task<List<Frame>> StartAndWatch(FeatType feat, float seconds, float disturbAt = 0f, Action disturb = null)
        {
            var started = DateTime.MinValue;
            await Context.ExecuteInCreatureContextAsync(Actor, () =>
            {
                // The game clock that times the cast stands still while this script runs.
                started = DateTime.UtcNow;
                Context.Assert(UsePerkFeat.TryUseAbility(Actor, Target, feat, GetLocation(Target)),
                    $"The cast starts: {Ability.GetLastActivationDenialReason()}");
            });
            var frames = new List<Frame>();
            // The gesture is assigned to the caster, so it begins on the next frame.
            await Context.WaitFrameAsync();
            while ((DateTime.UtcNow - started).TotalSeconds < seconds)
            {
                var elapsed = (float)(DateTime.UtcNow - started).TotalSeconds;
                var token = GetLocalString(Actor, PlaybackToken);
                frames.Add(new Frame(elapsed, ReadAnimation(Actor), token != "" && !token.StartsWith("ending:"),
                    UsePerkFeat.GetActiveAbilityActivationId(Actor) != string.Empty, ReadClip(Actor), Landed(),
                    ReadHolds(Actor), GetIsInCombat(Actor), HasQueuedAnimation(Actor)));
                if (disturb != null && elapsed >= disturbAt)
                {
                    Context.Assert(frames[^1].Casting, "The cast is still running when it is disturbed");
                    var action = disturb;
                    disturb = null;
                    await Context.ExecuteInCreatureContextAsync(Actor, action);
                }
                await Context.WaitFrameAsync();
            }
            Context.Log($"{Describe(frames)}; last denial: '{Ability.GetLastActivationDenialReason()}'");
            return frames;
        }
    }
}
