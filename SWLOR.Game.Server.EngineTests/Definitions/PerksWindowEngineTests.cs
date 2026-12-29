using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.BeastMasteryService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.PerkService;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Loads the real perk lists for a native PC. Client combo box clicks need separate verification.
    /// </summary>
    public static class PerksWindowEngineTests
    {
        private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;

        [EngineTest("A category picked before switching perk lists shows all of the new list", Category = "PerksWindow", TimeoutSeconds = 45f)]
        public static async Task LateCategoryPickAfterSwitchingLists(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var beast = new Beast { Name = "Perks window beast", OwnerPlayerId = fixture.Id, Type = BeastType.Womprat, Level = 20 };
            DB.Set(beast);
            fixture.Update(player => player.ActiveBeastId = beast.Id);

            try
            {
                var model = new PerksViewModel();
                typeof(GuiViewModelBase<PerksViewModel, GuiPayloadBase>).GetProperty("Player", InstancePrivate)
                    .SetValue(model, fixture.Creature);
                typeof(PerksViewModel).GetField("_initialLoadDone", InstancePrivate).SetValue(model, true);

                await ctx.ExecuteInCreatureContextAsync(fixture.Creature, () =>
                {
                    AssertStaleCategoriesFallBack(ctx, model, model.OnClickBeastPerks(), PerkGroupType.Beast, PerkGroupType.Player);
                    AssertStaleCategoriesFallBack(ctx, model, model.OnClickMyPerks(), PerkGroupType.Player, PerkGroupType.Beast);
                });
            }
            finally
            {
                DB.Delete<Beast>(beast.Id);
            }
        }

        private static void AssertStaleCategoriesFallBack(
            EngineTestContext ctx, PerksViewModel model, Action switchList, PerkGroupType shown, PerkGroupType replaced)
        {
            switchList();
            var allPerks = model.PerkButtonTexts.ToList();
            ctx.Assert(allPerks.Count > 0, $"{shown} perks are listed after switching");
            var listed = Perk.GetAllActivePerkCategories(shown).Keys.ToList();

            foreach (var category in listed)
            {
                model.SelectedPerkCategoryId = (int)category;
                ctx.AssertEqual((int)category, model.SelectedPerkCategoryId, $"{shown} list accepts {category}");
            }

            foreach (var category in Perk.GetAllActivePerkCategories(replaced).Keys.Except(listed))
            {
                model.SelectedPerkCategoryId = (int)category;
                ctx.AssertEqual(0, model.SelectedPerkCategoryId, $"{shown} list refuses {category}");
                ctx.Assert(allPerks.SequenceEqual(model.PerkButtonTexts), $"{shown} list shows every perk after refusing {category}");
            }
        }
    }
}
