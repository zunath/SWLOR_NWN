using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Crafting
{
    public class RecipeUnlockRequirement: IRecipeRequirement
    {
        private readonly RecipeType _recipe;
        public RecipeType Recipe => _recipe;
        public RecipeUnlockRequirement(RecipeType recipe)
        {
            _recipe = recipe;
        }
    }
}
