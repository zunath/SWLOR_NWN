using System;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using FitVector = System.Numerics.Vector3;

namespace SWLOR.Game.Server.EngineTests.Definitions;

public static class WeaponHandFitEngineTests
{
    [EngineTest("A held pistol takes its wearer's hand move and keeps it when a former wearer refreshes", Category = "WeaponHandFit", TimeoutSeconds = 60f)]
    public static async Task DisplacedPistolKeepsItsNewWearersMove(EngineTestContext ctx)
    {
        var droid = ctx.SpawnCreature("civilian");
        var cathar = ctx.SpawnCreature("civilian", 2f);
        await ctx.ExecuteInCreatureContextAsync(droid, () => SetBody(droid, AppearanceType.Droid, 1));
        await ctx.ExecuteInCreatureContextAsync(cathar, () => SetBody(cathar, AppearanceType.Cathar, 201));

        var pistol = await ctx.EquipItemAsync(droid, "b_pistol", InventorySlot.RightHand);
        await ctx.ExecuteInCreatureContextAsync(droid, () => WeaponHandFit.Apply(droid));
        var droidMove = WeaponHandFitCatalog.Get("pmz0_handr001");
        ctx.Assert(droidMove != FitVector.Zero, "The droid frame has a recorded move");
        AssertMove(ctx, pistol, droidMove, "The droid's held pistol takes the droid frame's move");

        // A transform something else set on the item survives the fit and its removal.
        await ctx.ExecuteInCreatureContextAsync(droid, () =>
        {
            SetObjectVisualTransform(pistol, ObjectVisualTransform.TranslateX, ReadMove(pistol).X + .1f);
            WeaponHandFit.Apply(droid);
        });
        AssertMove(ctx, pistol, droidMove + new FitVector(.1f, 0f, 0f), "Refreshing keeps a transform the fit does not own");

        await ctx.ExecuteInCreatureContextAsync(droid, () =>
        {
            ClearAllActions();
            ActionUnequipItem(pistol);
            ActionGiveItem(pistol, cathar);
        });
        await ctx.WaitUntilAsync(() => GetItemPossessor(pistol) == cathar, 10f, "the pistol to change hands");
        AssertMove(ctx, pistol, new FitVector(.1f, 0f, 0f), "A pistol that left the hand keeps only the transform it does not own");

        await ctx.ExecuteInCreatureContextAsync(cathar, () => ActionEquipItem(pistol, InventorySlot.RightHand));
        await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, cathar) == pistol, 10f, "the new wearer to hold the pistol");
        var catharMove = WeaponHandFitCatalog.Get("pmo0_handr201");
        await ctx.ExecuteInCreatureContextAsync(cathar, () => WeaponHandFit.Apply(cathar));
        AssertMove(ctx, pistol, catharMove + new FitVector(.1f, 0f, 0f), "The new wearer's pistol takes the Cathar hand's move");

        // The former wearer still remembers the pistol it held; its next refresh must not reset the new wearer's fit.
        await ctx.ExecuteInCreatureContextAsync(droid, () => WeaponHandFit.Apply(droid));
        AssertMove(ctx, pistol, catharMove + new FitVector(.1f, 0f, 0f), "The former wearer's refresh leaves the new wearer's move in place");
    }

    [EngineTest("A held rifle takes the rifle move for its wearer's hand and loses it when unequipped", Category = "WeaponHandFit", TimeoutSeconds = 60f)]
    public static async Task HeldRifleTakesTheRifleMove(EngineTestContext ctx)
    {
        var droid = ctx.SpawnCreature("civilian");
        await ctx.ExecuteInCreatureContextAsync(droid, () => SetBody(droid, AppearanceType.Droid, 1));

        var rifle = await ctx.EquipItemAsync(droid, "b_rifle", InventorySlot.RightHand);
        await ctx.ExecuteInCreatureContextAsync(droid, () => WeaponHandFit.Apply(droid));
        var pistolMove = WeaponHandFitCatalog.Get("pmz0_handr001");
        var rifleMove = WeaponHandFit.RifleMove(pistolMove, "pmz0_handr001");
        ctx.Assert(rifleMove != FitVector.Zero && rifleMove != pistolMove, "The droid frame's rifle move differs from its pistol move");
        AssertMove(ctx, rifle, rifleMove, "The droid's held rifle takes the rifle move");

        await ctx.ExecuteInCreatureContextAsync(droid, () =>
        {
            ClearAllActions();
            ActionUnequipItem(rifle);
        });
        await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, droid) != rifle, 10f, "the rifle to leave the hand");
        await ctx.ExecuteInCreatureContextAsync(droid, () => WeaponHandFit.Apply(droid));
        AssertMove(ctx, rifle, FitVector.Zero, "A rifle that left the hand carries no move");
    }

    [EngineTest("Swapping a pistol for a rifle and back leaves no move behind on a Mon Calamari", Category = "WeaponHandFit", TimeoutSeconds = 90f)]
    public static async Task SwappingPistolAndRifleLeavesNoMoveBehind(EngineTestContext ctx)
    {
        const string hand = "pmh0_handr204";
        var wearer = ctx.SpawnCreature("civilian");
        await ctx.ExecuteInCreatureContextAsync(wearer, () => SetBody(wearer, AppearanceType.MonCalamari, 204));
        var pistolMove = WeaponHandFitCatalog.Get(hand);
        var rifleMove = WeaponHandFit.RifleMove(new FitVector(.002f, -.029f, .012f), hand);

        var pistol = await ctx.EquipItemAsync(wearer, "b_pistol", InventorySlot.RightHand);
        await ctx.ExecuteInCreatureContextAsync(wearer, () => WeaponHandFit.Apply(wearer));
        AssertMove(ctx, pistol, pistolMove, "The pistol takes the hand's pistol move");

        var rifle = await ctx.EquipItemAsync(wearer, "b_rifle", InventorySlot.RightHand);
        await ctx.ExecuteInCreatureContextAsync(wearer, () => WeaponHandFit.Apply(wearer));
        AssertMove(ctx, rifle, rifleMove, "The rifle takes the hand's own rifle move");
        AssertMove(ctx, pistol, FitVector.Zero, "The pistol it replaced carries no move");

        // The equip validator refuses an occupied hand, so the rifle leaves it first.
        await ctx.ExecuteInCreatureContextAsync(wearer, () =>
        {
            ClearAllActions();
            ActionUnequipItem(rifle);
        });
        await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, wearer) != rifle, 10f, "the rifle to leave the hand");
        await ctx.ExecuteInCreatureContextAsync(wearer, () => ActionEquipItem(pistol, InventorySlot.RightHand));
        await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, wearer) == pistol, 10f, "the pistol to return to the hand");
        await ctx.ExecuteInCreatureContextAsync(wearer, () => WeaponHandFit.Apply(wearer));
        AssertMove(ctx, pistol, pistolMove, "The pistol takes its move again");
        AssertMove(ctx, rifle, FitVector.Zero, "The rifle it replaced carries no move");
    }

    [EngineTest("A copy of a fitted pistol takes its own wearer's hand move", Category = "WeaponHandFit", TimeoutSeconds = 60f)]
    public static async Task CopiedPistolTakesItsOwnWearersMove(EngineTestContext ctx)
    {
        var droid = ctx.SpawnCreature("civilian");
        var cathar = ctx.SpawnCreature("civilian", 2f);
        await ctx.ExecuteInCreatureContextAsync(droid, () => SetBody(droid, AppearanceType.Droid, 1));
        await ctx.ExecuteInCreatureContextAsync(cathar, () => SetBody(cathar, AppearanceType.Cathar, 201));

        var pistol = await ctx.EquipItemAsync(droid, "b_pistol", InventorySlot.RightHand);
        await ctx.ExecuteInCreatureContextAsync(droid, () => WeaponHandFit.Apply(droid));
        AssertMove(ctx, pistol, WeaponHandFitCatalog.Get("pmz0_handr001"), "The original takes the droid frame's move");

        // Looting copies an equipped weapon with its locals; the copy starts with no transform of its own.
        var copy = OBJECT_INVALID;
        await ctx.ExecuteInCreatureContextAsync(cathar, () => copy = CopyItem(pistol, cathar, true));
        ctx.Assert(GetIsObjectValid(copy), "The pistol was copied with its locals");
        await ctx.ExecuteInCreatureContextAsync(cathar, () => ActionEquipItem(copy, InventorySlot.RightHand));
        await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, cathar) == copy, 10f, "the new wearer to hold the copy");
        await ctx.ExecuteInCreatureContextAsync(cathar, () => WeaponHandFit.Apply(cathar));
        AssertMove(ctx, copy, WeaponHandFitCatalog.Get("pmo0_handr201"), "The copy takes the Cathar hand's move, not the difference from the original's");
    }

    private static void SetBody(uint creature, AppearanceType appearance, int hand)
    {
        SetCreatureAppearanceType(creature, appearance);
        SetGender(creature, Gender.Male);
        SetPhenoType(PhenoType.Normal, creature);
        SetCreatureBodyPart(CreaturePart.RightHand, hand, creature);
        SetCreatureBodyPart(CreaturePart.LeftHand, hand, creature);
        var armor = GetItemInSlot(InventorySlot.Chest, creature);
        if (GetIsObjectValid(armor))
        {
            // The fixture's outfit must not replace the natural hands under test.
            EquippedItemAppearance.Set(armor, SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType.ArmorModel,
                (int)SWLOR.NWN.API.NWScript.Enum.Item.AppearanceArmor.RightHand, 0);
            EquippedItemAppearance.Set(armor, SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType.ArmorModel,
                (int)SWLOR.NWN.API.NWScript.Enum.Item.AppearanceArmor.LeftHand, 0);
            EquippedItemAppearance.Refresh(creature, armor);
        }
    }

    private static FitVector ReadMove(uint item) => new(
        GetObjectVisualTransform(item, ObjectVisualTransform.TranslateX),
        GetObjectVisualTransform(item, ObjectVisualTransform.TranslateY),
        GetObjectVisualTransform(item, ObjectVisualTransform.TranslateZ));

    private static void AssertMove(EngineTestContext ctx, uint item, FitVector expected, string label)
    {
        var actual = ReadMove(item);
        ctx.Assert(Math.Abs(actual.X - expected.X) < .0001f && Math.Abs(actual.Y - expected.Y) < .0001f &&
                   Math.Abs(actual.Z - expected.Z) < .0001f, $"{label}: expected {expected}, was {actual}");
    }
}
