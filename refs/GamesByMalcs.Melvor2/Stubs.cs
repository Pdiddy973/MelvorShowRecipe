// Signatures of the game types the mod uses, so it can be built without the game installed.
using System;
using System.Collections.ObjectModel;
using Godot;

namespace GamesByMalcs.Melvor2.Conditions
{
    public abstract class Condition
    {
        public string GetDescription(bool centered, bool coloured) => throw null!;
    }

    public class ConditionGroup
    {
        public bool AreMet => throw null!;
        public ReadOnlyCollection<Condition> Conditions => throw null!;
    }

    public class ConditionGroupView : VBoxContainer
    {
        public bool CenterConditions { get => throw null!; set => throw null!; }
        public void Bind(ConditionGroup group) => throw null!;
        public void Unbind() => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Data.Recipes
{
    public class RecipeCategory
    {
        public Conditions.ConditionGroup? Requirements => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.CustomControls
{
    public class BaseButtonContainer : Container
    {
        public event Action? Pressed { add => throw null!; remove => throw null!; }
        public bool Disabled { get => throw null!; set => throw null!; }
    }

    public class PanelButtonContainer : BaseButtonContainer
    {
    }
}

namespace GamesByMalcs.Melvor2.Components
{
    public interface IActiveRecipeCategory
    {
        Data.Recipes.RecipeCategory Data { get; }
    }

    public abstract class BaseCategoryButton<TCategory> : CustomControls.PanelButtonContainer where TCategory : class, IActiveRecipeCategory
    {
    }
}

namespace GamesByMalcs.Melvor2.Components.CraftingAction
{
    public interface ICraftingRecipe
    {
        Conditions.ConditionGroup Requirements { get; }
        Conditions.ConditionGroup? DisplayRequirements { get; }
    }

    public interface IActiveCraftingRecipe
    {
        ICraftingRecipe Recipe { get; }
    }

    public class CraftingRecipeButton : CustomControls.PanelButtonContainer
    {
        public void Update() => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Components.CategorizedCraftingAction
{
    public interface IActiveCategorizedRecipe : CraftingAction.IActiveCraftingRecipe
    {
        Data.Recipes.RecipeCategory Category { get; }
    }

}

namespace GamesByMalcs.Melvor2
{
    public class Game
    {
    }
}
