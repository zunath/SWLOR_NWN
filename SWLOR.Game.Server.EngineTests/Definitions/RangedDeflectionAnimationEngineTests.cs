using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWScript.Enum;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.EngineTests.Definitions;

public static class RangedDeflectionAnimationEngineTests
{
    [EngineTest("A deflected shot sends the parry for a melee weapon without a shield and the shield block otherwise",
        Category = "RangedDeflectionAnimation", TimeoutSeconds = 90f)]
    public static async Task DeflectedShotReaction(EngineTestContext ctx)
    {
        var attacker = ctx.SpawnCreature("nw_bandit001", 6f);
        await ctx.WaitFrameAsync();
        await ctx.EquipItemAsync(attacker, "b_pistol", InventorySlot.RightHand);

        const ushort shieldBlock = RangedDeflectionAnimation.DeflectReaction;
        const ushort parry = RangedDeflectionAnimation.ParryReaction;
        foreach (var (name, right, left, expected) in new[]
                 {
                     ("One lightsaber", "darklord_wp", "", parry),
                     ("Two lightsabers", "darklord_wp", "darklord_wp", parry),
                     ("Saberstaff", "npcsaberstaff001", "", parry),
                     ("Electroblade", "electroblade_1", "", parry),
                     ("Vibroblade", "b_longsword", "", parry),
                     ("Two vibroblades", "b_longsword", "b_longsword", parry),
                     ("Vibroknife", "b_knife", "", parry),
                     ("Katar and off-hand vibroknife", "b_katar", "b_knife", parry),
                     ("Heavy vibroblade", "b_greatsword", "", parry),
                     ("Polearm", "clanlsupolearm", "", parry),
                     ("Twin blade", "b_twinblade", "", parry),
                     ("Quarterstaff", "b_staff", "", parry),
                     ("Lightsaber and shield", "darklord_wp", "byysk_shield002", shieldBlock),
                     ("Vibroblade and shield", "b_longsword", "byysk_shield002", shieldBlock),
                     ("Katar", "b_katar", "", shieldBlock),
                     ("Power glove", "b_pglove", "", shieldBlock),
                     ("Pistol", "b_pistol", "", shieldBlock),
                     ("Unarmed", "", "", shieldBlock)
                 })
        {
            var defender = ctx.SpawnCreature("nw_bandit001", 2f);
            await ctx.WaitFrameAsync();
            foreach (var slot in new[] { InventorySlot.RightHand, InventorySlot.LeftHand })
            {
                var worn = GetItemInSlot(slot, defender);
                if (GetIsObjectValid(worn)) DestroyObject(worn);
            }
            await ctx.WaitFrameAsync();
            if (right != "") await ctx.EquipItemAsync(defender, right, InventorySlot.RightHand);
            if (left != "") await ctx.EquipItemAsync(defender, left, InventorySlot.LeftHand);

            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                ctx.AssertEqual(expected, ResolveReaction(attacker, defender, RangedDeflectionAnimation.DeflectedResult),
                    $"{name}: deflected shot");
                ctx.Assert(ResolveReaction(attacker, defender, 1) != parry, $"{name}: a hit never sends the parry");
            });
            DestroyObject(defender);
            await ctx.WaitFrameAsync();
        }
    }

    private static ushort ResolveReaction(uint attacker, uint defender, byte attackResult)
    {
        var server = NWNXLib.g_pAppManager.m_pServerExoApp;
        var nativeAttacker = server.GetGameObject(attacker).AsNWSCreature();
        var nativeDefender = server.GetGameObject(defender).AsNWSObject();
        // The engine only sends a reaction when the defender's round has room for it.
        nativeDefender.AsNWSCreature().m_pcCombatRound.StartCombatRound(attacker);
        var round = nativeAttacker.m_pcCombatRound;
        round.StartCombatRound(defender);
        var attack = round.GetAttack(round.m_nCurrentAttack);
        attack.m_nAttackResult = attackResult;
        nativeAttacker.ResolveRangedAnimations(nativeDefender, 1000);
        return attack.m_nReactionAnimation;
    }
}
