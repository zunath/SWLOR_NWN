using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.PerkService;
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
    // Inside the last 0.2 seconds of the cast.
    private const float LateInCast = 1.35f;

    [EngineTest("A completed Throw Lightsaber winds up for the whole cast and throws only when it ends",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task ThrowStartsAtCompletion(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.2f);
        ctx.Assert(frames.Where(frame => frame.Seconds < 1.3f).All(frame => frame.Clip), "The windup plays for the whole cast");
        ctx.Assert(frames.Where(frame => frame.Casting).All(frame => frame.Animation != cast.SaberThrow), "No throw during the cast");
        var throwing = frames.FirstOrDefault(frame => frame.Animation == cast.SaberThrow);
        ctx.Assert(throwing.Seconds is >= CastSeconds - .1f and < CastSeconds + .25f,
            $"The throw starts as the cast ends, but started at {throwing.Seconds:0.00}");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The throw deals its damage");
    });

    [EngineTest("Moving just before the end of the cast never throws the lightsaber", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task LateMovementNeverThrows(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.5f, () =>
            ObjectPlugin.SetPosition(cast.Actor, GetPosition(cast.Actor) + new Vector3(.4f, 0f, 0f)));
        AssertCancelled(ctx, cast, frames);
    });

    [EngineTest("A throw refused when the cast ends stops the windup and never throws", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task RefusedThrowStops(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
        AssertCancelled(ctx, cast, await cast.StartAndWatch(FeatType.ThrowLightsaber1, 2.5f, cast.EmptyForcePoints)));

    [EngineTest("Force Judgment refused when the cast ends stops its clip", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task RefusedJudgmentStops(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
        AssertCancelled(ctx, cast, await cast.StartAndWatch(FeatType.ForceJudgment1, 2.5f, cast.EmptyForcePoints)));

    [EngineTest("Force Judgment keeps its follow-through after a completed cast", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task CompletedJudgmentFollowsThrough(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 2.2f);
        ctx.Assert(frames.Where(frame => frame.Seconds < 2f).All(frame => frame.Clip), "The clip runs from the cast start through the release");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The cast deals its damage");
    });

    [EngineTest("The throw faces the position its damage uses when the target sidesteps late", Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static Task ThrowFacesTheDamageLine(EngineTestContext ctx) => PlayerCast(ctx, async cast =>
    {
        await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f, () =>
            ObjectPlugin.SetPosition(cast.Target, GetPosition(cast.Actor) + new Vector3(2f, 5f, 0f)));
        var line = GetPosition(cast.Target) - GetPosition(cast.Actor);
        var expected = MathF.Atan2(line.Y, line.X) * 180f / MathF.PI;
        var off = MathF.Abs((GetFacing(cast.Actor) - expected + 540f) % 360f - 180f);
        ctx.Assert(off < 5f, $"The caster faces {GetFacing(cast.Actor):0} but the damage line runs at {expected:0}");
        ctx.Assert(GetCurrentHitPoints(cast.Target) < cast.TargetHitPoints, "The sidestepping target is still on the thrown line");
    });

    [EngineTest("An NPC on the player skeleton plays the clip during the cast and stops it when interrupted",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static async Task HumanoidNpc(EngineTestContext ctx)
    {
        var npc = await SpawnNpc(ctx, "civilian");
        var cast = await Prepare(ctx, npc);
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 2.4f, () => UsePerkFeat.InterruptAbilityActivation(npc));
        AssertCancelled(ctx, cast, frames);
        ctx.Assert(frames.Where(frame => frame.Seconds < 1.3f).All(frame => frame.Clip), "The clip starts with the cast");
    }

    [EngineTest("An NPC without the player skeleton gestures natively for the cast and stops when interrupted",
        Category = "ForceCastAnimation", TimeoutSeconds = 45f)]
    public static async Task CreatureNpc(EngineTestContext ctx)
    {
        var npc = await SpawnNpc(ctx, "nw_rat001");
        var cast = await Prepare(ctx, npc);
        var frames = await cast.StartAndWatch(FeatType.ForceJudgment1, 2.4f, () => UsePerkFeat.InterruptAbilityActivation(npc));
        ctx.Assert(frames.All(frame => !frame.Clip), "A model without the clip never claims it");
        ctx.Assert(frames.Where(frame => frame.Seconds is > .1f and < 1.3f).All(frame => frame.Animation == cast.CastOut),
            $"The native gesture covers the cast: {Describe(frames)}");
        ctx.Assert(frames.Where(frame => frame.Seconds > 1.8f).All(frame => frame.Animation != cast.CastOut),
            $"The interruption ends the native gesture: {Describe(frames)}");
    }

    [EngineTest("Throw Lightsaber winds up with a second saber, and with a saberstaff through the native gesture",
        Category = "ForceCastAnimation", TimeoutSeconds = 60f)]
    public static async Task ThrowGrips(EngineTestContext ctx)
    {
        foreach (var (right, left, clip) in new[] { ("darklord_wp", "darklord_wp", true), ("npcsaberstaff001", "", false) })
        {
            var npc = await SpawnNpc(ctx, "civilian");
            await ctx.EquipItemAsync(npc, right, InventorySlot.RightHand);
            if (left != "") await ctx.EquipItemAsync(npc, left, InventorySlot.LeftHand);
            var cast = await Prepare(ctx, npc);
            var frames = await cast.StartAndWatch(FeatType.ThrowLightsaber1, 1.9f);
            var windup = frames.Where(frame => frame.Seconds is > .1f and < 1.3f).ToArray();
            ctx.Assert(windup.All(frame => clip ? frame.Clip : !frame.Clip && frame.Animation == cast.CastOut), $"{right}+{left} windup: {Describe(frames)}");
            ctx.Assert(frames.Any(frame => frame.Animation == cast.SaberThrow), $"{right}+{left} throws: {Describe(frames)}");
            DestroyObject(npc);
            DestroyObject(cast.Target);
            await ctx.WaitFrameAsync();
        }
    }

    private static void AssertCancelled(EngineTestContext ctx, Cast cast, List<Frame> frames)
    {
        ctx.Assert(frames.All(frame => frame.Animation != cast.SaberThrow), $"A cancelled cast never throws: {Describe(frames)}");
        ctx.Assert(frames.Any(frame => frame.Clip), "The clip played during the cast");
        ctx.Assert(frames.Where(frame => frame.Seconds > CastSeconds + .3f).All(frame => !frame.Clip && frame.Animation != frames[2].Animation),
            $"The clip stops with the cast: {Describe(frames)}");
        ctx.AssertEqual(cast.TargetHitPoints, GetCurrentHitPoints(cast.Target), "A cancelled cast deals no damage");
    }

    private static string Describe(List<Frame> frames)
    {
        var changes = new List<Frame>();
        foreach (var frame in frames)
            if (changes.Count == 0 || changes[^1].Animation != frame.Animation || changes[^1].Clip != frame.Clip || changes[^1].Casting != frame.Casting)
                changes.Add(frame);
        return string.Join(", ", changes.Select(frame =>
            $"{frame.Seconds:0.00}s anim {frame.Animation}{(frame.Clip ? " clip" : "")}{(frame.Casting ? " casting" : "")}"));
    }

    private static async Task PlayerCast(EngineTestContext ctx, Func<Cast, Task> test)
    {
        using var player = await PlayerAbilityFixture.CreateAsync(ctx);
        player.Update(record =>
        {
            record.Perks[PerkType.ThrowLightsaber] = 1;
            record.Perks[PerkType.ForceJudgment] = 1;
        });
        await ctx.EquipItemAsync(player.Creature, "b_longsword", InventorySlot.RightHand);
        var cast = await Prepare(ctx, player.Creature, player);
        try { await test(cast); }
        finally
        {
            Combat.SetAbilityHitResolutionOverride(null);
            UsePerkFeat.InterruptAbilityActivation(player.Creature);
        }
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

    private static async Task<Cast> Prepare(EngineTestContext ctx, uint actor, PlayerAbilityFixture player = null)
    {
        var target = ctx.SpawnCreature("nw_rat001", 5f);
        await ctx.DelaySecondsAsync(1f);
        var cast = new Cast { Context = ctx, Actor = actor, Target = target, Player = player };
        await ctx.ExecuteInCreatureContextAsync(actor, () =>
        {
            foreach (var creature in new[] { actor, target })
            {
                SetEventScript(creature, EventScript.Creature_OnHeartbeat, "");
                SetEventScript(creature, EventScript.Creature_OnNotice, "");
            }
            CreaturePlugin.AddFeat(actor, FeatType.ThrowLightsaber1);
            CreaturePlugin.AddFeat(actor, FeatType.ForceJudgment1);
            SetPlotFlag(target, false);
            ctx.SuppressNPCNaturalRegen(target);
            Stat.SetNPCMaxHitPoints(target, 10000, true);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 45f);
            ctx.MakeHostile(target);
            Combat.SetAbilityHitResolutionOverride(true);
            ClearAllActions(true);
        });
        cast.TargetHitPoints = GetCurrentHitPoints(target);

        // The engine renumbers script animations, so read its numbers from the animations themselves.
        cast.SaberThrow = await Calibrate(ctx, actor, () => ActionPlayAnimation(Animation.SaberThrow, 2));
        cast.CastOut = await Calibrate(ctx, actor, () => PlayAnimation(Animation.CastOutAnimation, 1f, 1f));
        ctx.Assert(cast.SaberThrow != cast.CastOut, "The throw and the native gesture are distinguishable");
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

    /// <param name="Clip">An authored clip is playing, not merely blending out.</param>
    private readonly record struct Frame(float Seconds, int Animation, bool Clip, bool Casting);

    private sealed class Cast
    {
        public EngineTestContext Context { get; init; }
        public uint Actor { get; init; }
        public uint Target { get; init; }
        public PlayerAbilityFixture Player { get; init; }
        public int TargetHitPoints { get; set; }
        public int SaberThrow { get; set; }
        public int CastOut { get; set; }

        public void EmptyForcePoints() => Player.Update(record => record.FP = 0);

        public async Task<List<Frame>> StartAndWatch(FeatType feat, float seconds, Action lateInCast = null)
        {
            await Context.ExecuteInCreatureContextAsync(Actor, () =>
                Context.Assert(UsePerkFeat.TryUseAbility(Actor, Target, feat, GetLocation(Target)),
                    $"The cast starts: {Ability.GetLastActivationDenialReason()}"));
            var started = DateTime.UtcNow;
            var frames = new List<Frame>();
            // The gesture is assigned to the caster, so it begins on the next frame.
            await Context.WaitFrameAsync();
            while ((DateTime.UtcNow - started).TotalSeconds < seconds)
            {
                var elapsed = (float)(DateTime.UtcNow - started).TotalSeconds;
                var token = GetLocalString(Actor, PlaybackToken);
                frames.Add(new Frame(elapsed, ReadAnimation(Actor), token != "" && !token.StartsWith("ending:"),
                    UsePerkFeat.GetActiveAbilityActivationId(Actor) != string.Empty));
                if (lateInCast != null && elapsed >= LateInCast)
                {
                    Context.Assert(frames[^1].Casting, "The cast is still running when it is disturbed");
                    var disturb = lateInCast;
                    lateInCast = null;
                    await Context.ExecuteInCreatureContextAsync(Actor, disturb);
                }
                await Context.WaitFrameAsync();
            }
            Context.Log(Describe(frames));
            return frames;
        }
    }
}
