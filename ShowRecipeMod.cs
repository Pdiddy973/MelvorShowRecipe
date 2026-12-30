using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.CustomControls;
using Godot;
using MelvorModLoader;

namespace ShowRecipe;

/// <summary>
/// Shows every recipe, also the locked ones. The game replaces a locked recipe's name, picture and inputs by what it
/// needs, and does not open it. This mod shows all of it, with what it needs in the game's own red text, and lets you
/// open it to see its details. Quest recipes stay hidden until their quest is active, as in the game. The buttons that
/// start a locked recipe stay disabled.
/// </summary>
public class ShowRecipeMod : IMod
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>What the mod remembers about one view. The game keeps and reuses views for other recipes.</summary>
    class State
    {
        public bool Locked;
        public bool Handled;
        public bool Hooked;
        public object? Skill;
        public object? Opens;
        public bool? Selectable;
        public Container? Box;
        public Container? OwnBox;
        public ConditionGroup?[] Groups = [];
        public readonly List<ConditionGroupView> Views = new();
        public object? Drawn;
    }

    /// <summary>How one of the game's views shows a locked thing. Everything is the name of a property of the view,
    /// or a path of names.</summary>
    class Rule
    {
        /// <summary>What the view is about. Nothing is done while it is empty.</summary>
        public required string Item;
        /// <summary>The requirements that lock it.</summary>
        public required string[] Needs;
        /// <summary>When this is not met the game hides the view, and it stays hidden.</summary>
        public string? Display;
        /// <summary>The part the requirements go below, mostly the label with the name.</summary>
        public string? Name;
        /// <summary>The real name, where the game writes ???.</summary>
        public string? Text;
        public string[] Show = [];
        public string[] Hide = [];
        /// <summary>Parts that make room for the requirements. They come back when it is unlocked.</summary>
        public string[] Swap = [];
        /// <summary>Buttons that open the details.</summary>
        public string[] Open = [];
        /// <summary>Buttons that start the action. The game does not always check the requirements itself.</summary>
        public string[] Block = [];
        /// <summary>A button whose press the game ignores for a locked item: the item goes into this property.</summary>
        public (string Button, string Into)? Select;
        public bool Center;
        public Action<Control, State>? Extra;
        /// <summary>A box of the mod's own for the requirements, for a view without room for them.</summary>
        public Func<Control, Container>? Box;
        /// <summary>Where the game keeps the open location, for a view that opens one.</summary>
        public SavedPlace? Place;
    }

    /// <summary>
    /// For Agility and Fishing, which start without looking at the requirements of the location: the game writes the
    /// open location to the save, and opens it again without looking at them either.
    /// </summary>
    /// <param name="Skill">The path to the skill, from the view or from one it is in.</param>
    /// <param name="Property">The skill's property with the open location.</param>
    /// <param name="Data">The location's property with its data.</param>
    /// <param name="Opens">The data of the location that the view opens, a path from the view.</param>
    /// <param name="Active">The data of the location where the skill is busy, a path from the skill, when the button of
    /// the active action opens it.</param>
    record SavedPlace(string Skill, string Property, string Data, string Opens, string? Active = null);

    /// <summary>The last unlocked location that was open, and the locked one that the page shows.</summary>
    class Place
    {
        public object? Last;
        public object? Shown;
        /// <summary>The page that shows it. The game makes a new one each time you go to the skill.</summary>
        public Node? Page;
    }

    static readonly Dictionary<string, Rule> s_rules = new()
    {
        // The panel with the details of the selected recipe and its Create button.
        ["ArtisanSelectedRecipeContainer"] = SelectedRecipe("CreateRecipeButton", "RecipeName"),
        ["CookingSelectedRecipeContainer"] = SelectedRecipe("CreateRecipeButton", "RecipeName"),
        ["HerbloreSelectedRecipeContainer"] = SelectedRecipe("CreateRecipeButton", "RecipeName"),
        ["FiremakingActionView"] = SelectedRecipe("StartButton", null),
        // (the bonfire burns the selected log without looking at its requirements. The button is hidden, because the
        // game enables it again whenever the bank changes)
        ["FiremakingBonfireView"] = new()
        {
            Item = "Bonfire.Action.SelectedRecipe",
            Needs = ["Bonfire.Action.SelectedRecipe.Recipe.Requirements", "Bonfire.Action.SelectedRecipe.Category.Requirements"],
            Swap = ["AddLogsButton"],
        },

        ["HuntingAnimalTrackingView"] = new()
        {
            Item = "Animal",
            Needs = ["Animal.Animal.Requirements", "Animal.Location.Location.Requirements"],
            Display = "Animal.Animal.DisplayRequirements",
            Name = "AnimalName", Show = ["UnlockedContainer"], Hide = ["LockedContainer"],
            Select = ("ToggleButton", "Animal.Component"),
            // (the text is black, for the light card of an unlocked animal)
            Extra = (view, _) =>
            {
                if (Get<StyleBox>(view, "UnlockedStyleBox") is { } card && view.GetThemeStylebox("panel") != card) view.AddThemeStyleboxOverride("panel", card);
            },
        },
        ["HuntingSelectedRecipeContainer"] = new()
        {
            Item = "Action.SelectedAnimal",
            Needs = ["Action.SelectedAnimal.Animal.Requirements", "Action.SelectedAnimal.Location.Location.Requirements"],
            Name = "RecipeName", Block = ["CreateRecipeButton"],
        },

        ["ThievingLocationSelectView"] = new()
        {
            Item = "Category", Needs = ["Category.Data.Requirements"], Display = "Category.Data.DisplayRequirements",
            Name = "CategoryName", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Open = ["SelectButton"], Center = true,
        },
        ["ThievingRecipeView"] = new()
        {
            Item = "Active",
            Needs = ["Active.Recipe.Requirements", "Active.Recipe.Category.Requirements"],
            Display = "Active.Recipe.DisplayRequirements",
            Name = "RequirementsToStartLabel", Show = ["UnlockedContainer"], Hide = ["ConditionView"], Block = ["StartButton"],
            Extra = (view, _) =>
            {
                Write(Get<Label>(view, "RecipeName"), Text(view, "Active.Recipe.DisplayName"));
                Reveal(Get<Node>(view, "RecipeIcon"));
            },
        },

        ["AgilityLocationSelectView"] = new()
        {
            Item = "Category", Needs = ["Category.Location.Requirements"], Display = "Category.Location.DisplayRequirements",
            Name = "CategoryName", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Open = ["SelectButton"], Center = true,
            Place = new("Agility", "SelectedLocation", "Location", "Category.Location"),
        },
        // (the game starts a course without looking at its location's requirements, and enables the button again when
        // your items change, so it is hidden as well)
        ["AgilityCourseView"] = new()
        {
            Item = "BoundObject",
            Needs = ["BoundObject.Course.Requirements", "BoundObject.Course.Location.Requirements"],
            Display = "BoundObject.Course.DisplayRequirements",
            Name = "CourseNameLabel", Text = "BoundObject.Course.DisplayName",
            Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Block = ["StartCourseButton"], Swap = ["StartCourseButton"],
        },

        ["TechniqueLevelView"] = new()
        {
            Item = "Technique", Needs = ["Technique.Technique.UnlockRequirements"],
            Name = "NextLevelProgress", Show = ["UnlockedContainer"], Hide = ["Requirements"],
            // (a click opens the location where the technique is trained)
            Place = new("Agility", "SelectedLocation", "Location", "Technique.Technique.TrainingLocation"),
        },

        ["SelectConstellationView"] = new()
        {
            Item = "Constellation",
            Needs = ["Constellation.Constellation.Requirements", "Constellation.Constellation.SecondaryRequirements"],
            Display = "Constellation.Constellation.DisplayRequirements",
            Name = "NameLabel", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Center = true,
        },
        ["CurrentConstellationView"] = new()
        {
            Item = "Action.SelectedConstellation",
            Needs = ["Action.SelectedConstellation.Constellation.Requirements", "Action.SelectedConstellation.Constellation.SecondaryRequirements"],
            Name = "ConstellationName", Block = ["StudyButton"], Center = true,
        },

        ["FishingLocationOption"] = new()
        {
            Item = "Location", Needs = ["Location.Location.Requirements"], Display = "Location.Location.DisplayRequirements",
            Name = "LocationName", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Swap = ["SpecialItemsLocated^"], Open = ["Button"], Center = true,
            Place = new("Location.Component", "CurrentLocation", "Location", "Location.Location", "CurrentRecipe.Location"),
        },
        ["FishingSpotSelectButton"] = new()
        {
            Item = "Recipe", Needs = ["Recipe.Recipe.Requirements"], Display = "Recipe.Recipe.DisplayRequirements",
            Name = "FishingSpotLabel", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Open = [""],
            Place = new("Location.Component", "CurrentLocation", "Location", "Location.Location", "CurrentRecipe.Location"),
            Extra = ShowFish,
        },
        // (the game starts to fish without looking at the requirements, so Block matters here)
        ["FishingRecipeView"] = new()
        {
            Item = "Recipe",
            Needs = ["Recipe.Recipe.Requirements", "Location.Location.Requirements"],
            Display = "Recipe.Recipe.DisplayRequirements",
            Name = "StartButton", Show = ["UnlockedContainer"], Hide = ["LockedContainer"], Block = ["StartButton"], Center = true,
        },

        ["WoodcuttingTreeSelectView"] = new()
        {
            Item = "Tree", Needs = ["Tree.Recipe.Requirements"], Display = "Tree.Recipe.DisplayRequirements",
            Show = ["UnlockedContainer", "WoodcuttingStatsIcon"], Hide = ["LockedContainer", "CutButton"], Center = true,
            Box = view => Plate(Get<Node>(view, "CutButton")!.GetParent()),
            Extra = (view, _) => Colour(Get<CanvasItem>(view, "TreeMedia"), Colors.White),
        },
        ["MiningRockSelectView"] = new()
        {
            Item = "Rock", Needs = ["Rock.Recipe.Requirements"], Display = "Rock.Recipe.DisplayRequirements",
            Name = "RockName", Show = ["UnlockedContainer", "MiningStatsIcon"], Hide = ["LockedContainer"], Block = ["MineButton"],
            Swap = ["MineButton"], Center = true,
        },

        // (a locked recipe is selected by the game itself, and the mill would run it: Start stays disabled)
        ["GrainMillView"] = new()
        {
            Item = "GrainMill.SelectedRecipe", Needs = ["GrainMill.SelectedRecipe.Recipe.Requirements"],
            Name = "ProductLabel", Block = ["StartButton"],
        },

        // The tooltip of a seed.
        ["FarmingSelectedRecipeView"] = new()
        {
            Item = "Recipe", Needs = ["Recipe.Recipe.Requirements"],
            Name = "RecipeName", Show = ["SelectedContainer"], Hide = ["UnlockRequirements"],
        },
    };

    static Rule SelectedRecipe(string button, string? name) => new()
    {
        Item = "Action.SelectedRecipe",
        Needs = ["Action.SelectedRecipe.Recipe.Requirements", "Action.SelectedRecipe.Category.Requirements"],
        Name = name, Block = [button],
    };

    /// <summary>A dark plate at the bottom of the tree's picture, where an unlocked tree has its Cut button.</summary>
    static Container Plate(Node parent)
    {
        var plate = new PanelContainer { CustomMinimumSize = new Vector2(150, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.07f, 0.07f, 0.06f, 0.9f), ContentMarginTop = 2, ContentMarginBottom = 2 });
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddChild(box);
        parent.AddChild(plate);
        plate.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        plate.GrowHorizontal = Control.GrowDirection.Both;
        plate.GrowVertical = Control.GrowDirection.Begin;
        return box;
    }

    static readonly Dictionary<(Type, string), PropertyInfo> s_props = new();

    ModContext _ctx = null!;
    readonly HashSet<Node> _nodes = new();
    readonly ConditionalWeakTable<Node, State> _states = new();
    readonly ConditionalWeakTable<object, Place> _places = new();
    readonly HashSet<string> _told = new();

    public void OnLoad(ModContext ctx)
    {
        _ctx = ctx;
        ctx.Tree.NodeAdded += Added;
        ctx.Frame += Tick;
    }

    /// <summary>Notes the views as the game puts them on screen.</summary>
    void Added(Node node)
    {
        if (node.GetType().Name is "MovingFishSprite") _nodes.Add(node);
        if (node is not Control control) return;
        if (node is CraftingRecipeButton)
        {
            _nodes.Add(node);
            _states.GetOrCreateValue(node).Selectable = null;
        }
        else if (IsTab(node) || node.GetType().Name is "FishingAvailableProductsView") _nodes.Add(node);
        else if (s_rules.TryGetValue(node.GetType().Name, out Rule? rule))
        {
            _nodes.Add(node);
            if (node.GetType().Name is "GrainMillView" && !_states.GetOrCreateValue(node).Hooked)
            {
                _states.GetOrCreateValue(node).Hooked = true;
                node.TreeExiting += () => Try(node, () => LeaveMill(node));
            }
            Try(node, () => { if (Path(node, rule.Item) != null && !Needs(control, rule).All(Met)) Block(control, rule); });
        }
    }

    static bool IsTab(Node node)
    {
        for (Type? t = node.GetType(); t != null; t = t.BaseType)
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(BaseCategoryButton<>)) return true;
        return false;
    }

    void Tick()
    {
        if (GameAccess.IsComputingOffline) return;
        _nodes.RemoveWhere(n => !GodotObject.IsInstanceValid(n) || !n.IsInsideTree());
        Node[] nodes = _nodes.ToArray();
        // (first, because a view that unlocks reads the open location again)
        var failed = new HashSet<Node>();
        foreach (Node node in nodes)
            if (s_rules.TryGetValue(node.GetType().Name, out Rule? rule) && rule.Place is { } saved && !Try(node, () => KeepUnlocked((Control)node, saved)))
                failed.Add(node);
        foreach (Node node in nodes)
        {
            if (!GodotObject.IsInstanceValid(node) || failed.Contains(node)) continue;
            Try(node, () =>
            {
                if (node is CraftingRecipeButton recipe) ShowRecipe(recipe);
                else if (s_rules.TryGetValue(node.GetType().Name, out Rule? rule))
                {
                    if (node.GetType().Name is "GrainMillView") RememberMill(node);
                    ShowView((Control)node, rule);
                }
                else if (node is PanelButtonContainer tab) ShowTab(tab);
                else if (node is Control) ShowCatch(node);
                else ShowSwimming(node);
            });
        }
    }

    bool Try(Node node, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Once($"{node.GetType().Name} could not be changed: {(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}");
            return false;
        }
    }

    /// <summary>A recipe: its name, picture and inputs as if it was unlocked, with what it still needs below them.</summary>
    void ShowRecipe(CraftingRecipeButton button)
    {
        if (Get<IActiveCraftingRecipe>(button, "Recipe") is not { } active) return;
        if (!Met(active.Recipe.DisplayRequirements)) return;   // (its quest is not active: the game hides it)
        ConditionGroup needs = active.Recipe.Requirements;
        ConditionGroup? tab = (active as IActiveCategorizedRecipe)?.Category.Requirements;
        State state = _states.GetOrCreateValue(button);
        if (Get<Container>(button, "UnlockedContainer") is not { } box) return;

        if (needs.AreMet && Met(tab))
        {
            if (!state.Locked) return;
            state.Locked = false;
            ShowNeeds(state, box, null, false);
            button.Update();   // (the game's own look for an unlocked recipe)
            return;
        }

        if (!state.Handled)
        {
            state.Handled = true;
            button.Pressed += () => Try(button, () =>
            {
                if (Get<IActiveCraftingRecipe>(button, "Recipe") is { } recipe && _states.GetOrCreateValue(button).Locked && !InMill(button))
                    Open(button, recipe, "SelectedRecipe");
            });
        }
        state.Locked = true;
        // (the Grain Mill has no such place: the game selects the recipe itself, and the mod disables its Start)
        state.Selectable ??= InMill(button) || FindPlace(button, active, "SelectedRecipe") != null;
        if (button.Disabled == state.Selectable.Value) button.Disabled = !state.Selectable.Value;
        Show(box, true);
        Show(Get<Control>(button, "RecipeMedia"), true);
        Show(Get<Control>(button, "LockedContainer"), false);
        ShowNeeds(state, box, null, false, needs, tab);
    }

    /// <summary>A locked tab: what it needs below its name, and it opens. A Farming tab stays closed, because the
    /// game lets you buy and plant its plots without looking at the tab's requirements.</summary>
    void ShowTab(PanelButtonContainer button)
    {
        if (Get<IActiveRecipeCategory>(button, "Category") is not { } category) return;
        State state = _states.GetOrCreateValue(button);
        bool opens = button.GetType().Name != "FarmingCategoryButton";
        if (opens && !state.Handled)
        {
            state.Handled = true;
            button.Pressed += () => Try(button, () =>
            {
                if (Get<IActiveRecipeCategory>(button, "Category") is { } tab && !Met(tab.Data.Requirements))
                    Open(button, tab, "SelectedCategory", "SelectedLocation");
            });
        }
        if (Get<Label>(button, "CategoryName")?.GetParent() is not Container box) return;
        ShowNeeds(state, box, null, false, category.Data.Requirements);
        if (Met(category.Data.Requirements)) return;
        Show(Get<Control>(button, "UnlockedContainer"), true);
        Show(Get<Control>(button, "UnlockedRequirements"), false);
        if (opens && button.Disabled) button.Disabled = false;
    }

    /// <summary>
    /// The game's own Select methods refuse a locked recipe or tab, so it is set directly. Starting it still goes
    /// through the game's checks, and the game deselects it by itself when a save is loaded.
    /// </summary>
    void Open(Node from, object item, params string[] names)
    {
        if (FindPlace(from, item, names) is { } place) place.Property.SetValue(place.Component, item);
        else Once($"a locked {item.GetType().Name} could not be opened: its skill was not found");
    }

    static (object Component, PropertyInfo Property)? FindPlace(Node from, object item, params string[] names)
    {
        for (Node? node = from.GetParent(); node != null; node = node.GetParent())
        {
            if (Find(node.GetType(), "Action") is not { } action || action.GetValue(node) is not { } component) continue;
            foreach (string name in names)
                if (Find(component.GetType(), name) is { } property && property.PropertyType.IsInstanceOfType(item)) return (component, property);
        }
        return null;
    }

    /// <summary>
    /// Keeps a locked location out of the save: the page goes on showing it, but the skill gets the last unlocked one
    /// back. This runs in every frame before the game's timers, so also before it saves by itself.
    /// </summary>
    void KeepUnlocked(Control view, SavedPlace saved)
    {
        if (Skill(view, saved.Skill) is not { } skill) return;
        bool Free(object? location) => location == null || Met(Path(location, saved.Data + ".Requirements") as ConditionGroup);
        if (!_places.TryGetValue(skill, out Place? place))
        {
            _places.Add(skill, place = new Place());
            if (saved.Active is { } active)
                skill.GetType().GetEvent("CurrentActionSelected")!.AddEventHandler(skill, new EventHandler((_, _) => Try(view, () => Reopen(skill, saved, Path(skill, active)))));
        }
        Node? page = view;
        while (page != null && !page.GetType().Name.EndsWith("ActionView")) page = page.GetParent();
        object? open = Value(skill, saved.Property);
        if (!Free(open))
        {
            place.Shown = open;
            place.Page = page;
            SetQuietly(skill, saved.Property, Free(place.Last) ? place.Last : null);
        }
        else
        {
            if (open != place.Last || (page != null && page != place.Page)) place.Shown = null;
            else if (place.Shown is { } shown && Free(shown))
            {
                // (it unlocked while the page shows it)
                SetQuietly(skill, saved.Property, open = shown);
                place.Shown = null;
            }
            place.Last = open;
        }

        State state = _states.GetOrCreateValue(view);
        // (the game empties a spot's button when it is pressed, so these are kept for then)
        state.Skill = skill;
        state.Opens = Path(view, saved.Opens);
        if (state.Hooked) return;
        state.Hooked = true;
        OnPressed(s_rules[view.GetType().Name].Open is [{ Length: > 0 } button] ? Get<Control>(view, button) : view, () => Try(view, () =>
        {
            if (state.Skill is { } pressed) Reopen(pressed, saved, state.Opens);
        }));
    }

    static bool InMill(Node button)
    {
        for (Node? node = button.GetParent(); node != null; node = node.GetParent())
            if (node.GetType().Name is "GrainMillView") return true;
        return false;
    }

    /// <summary>The last unlocked recipe that was selected in the Grain Mill.</summary>
    void RememberMill(Node view)
    {
        if (Value(view, "GrainMill") is not { } mill) return;
        object? selected = Value(mill, "SelectedRecipe");
        if (selected != null && !Met(Path(selected, "Recipe.Requirements") as ConditionGroup)) return;
        if (!_places.TryGetValue(mill, out Place? place)) _places.Add(mill, place = new Place());
        place.Last = selected;
    }

    /// <summary>
    /// When the Grain Mill closes on a locked recipe, the last unlocked one is selected again, so the save does not
    /// keep the locked one: the game would start it without the mod. This goes through the game's own SelectRecipe,
    /// which refuses while the mill has products of another recipe to collect.
    /// </summary>
    void LeaveMill(Node view)
    {
        if (Value(view, "GrainMill") is not { } mill || Value(mill, "SelectedRecipe") is not { } selected) return;
        if (Met(Path(selected, "Recipe.Requirements") as ConditionGroup)) return;
        object? last = _places.TryGetValue(mill, out Place? place) ? place.Last : null;
        (mill.GetType().GetMethod("SelectRecipe") ?? throw new MissingMethodException(mill.GetType().Name, "SelectRecipe")).Invoke(mill, [last]);
    }

    /// <summary>To the game the last unlocked location never closed, so it does nothing when it is opened again.</summary>
    void Reopen(object skill, SavedPlace saved, object? data)
    {
        if (Value(skill, saved.Property) is not { } open || Path(open, saved.Data) != data) return;
        if (!_places.TryGetValue(skill, out Place? place) || place.Shown is not { } shown || shown == open) return;
        SetQuietly(skill, saved.Property, shown);
        Find(skill.GetType(), saved.Property)!.SetValue(skill, open);
        place.Shown = null;
    }

    /// <summary>Follows the path from the view, or from the nearest view around it that has its first property.</summary>
    static object? Skill(Node view, string path)
    {
        string first = path.Split('.')[0];
        for (Node? node = view; node != null; node = node.GetParent())
            if (Find(node.GetType(), first)?.GetValue(node) != null) return Path(node, path);
        return null;
    }

    /// <summary>Changes a property of the game without telling its views. Tells them when a game update renamed the
    /// field behind it.</summary>
    static void SetQuietly(object owner, string property, object? value)
    {
        string field = "_" + char.ToLowerInvariant(property[0]) + property[1..];
        for (Type? t = owner.GetType(); t != null; t = t.BaseType)
            if (t.GetField(field, Members) is { } found)
            {
                found.SetValue(owner, value);
                return;
            }
        (Find(owner.GetType(), property) ?? throw new MissingMemberException(owner.GetType().Name, property)).SetValue(owner, value);
    }

    static void OnPressed(Control? button, Action action)
    {
        if (button is BaseButton b) b.Pressed += action;
        else if (button is BaseButtonContainer c) c.Pressed += action;
        else throw new InvalidOperationException("a button is missing");
    }

    /// <summary>Any of the views in the table.</summary>
    void ShowView(Control view, Rule rule)
    {
        State state = _states.GetOrCreateValue(view);
        ConditionGroup?[] needs = Path(view, rule.Item) == null ? [] : Needs(view, rule);
        if (needs.All(Met))
        {
            if (!state.Locked) return;
            state.Locked = false;
            ShowNeeds(state, null, null, false);
            Show(state.OwnBox?.GetParent() as CanvasItem, false);
            foreach (string part in rule.Swap) Show(Part(view, part), true);
            foreach (string button in rule.Block) SetDisabled(Get<Control>(view, button), false);
            Call(view, "Update");   // (the game's own look, which disables the button again if it has another reason)
            return;
        }
        if (rule.Display != null && !Met(Path(view, rule.Display) as ConditionGroup)) return;

        state.Locked = true;
        Block(view, rule);   // (first: when this fails nothing is shown)
        if (rule.Select is { } select && !state.Handled)
        {
            state.Handled = true;
            Get<BaseButton>(view, select.Button)!.Pressed += () => Try(view, () =>
            {
                if (!_states.GetOrCreateValue(view).Locked || Path(view, rule.Item) is not { } item || Path(view, select.Into) is not { } component) return;
                (Find(component.GetType(), "SelectedAnimal") ?? throw new MissingMemberException(component.GetType().Name, "SelectedAnimal")).SetValue(component, item);
            });
        }
        foreach (string part in rule.Hide) Show(Get<Control>(view, part), false);
        foreach (string part in rule.Show) Show(Get<Control>(view, part), true);
        foreach (string part in rule.Swap) Show(Part(view, part), false);
        foreach (string button in rule.Open) SetDisabled(button == "" ? view : Get<Control>(view, button), false);
        if (rule.Box != null)
        {
            state.OwnBox ??= rule.Box(view);
            Show(state.OwnBox.GetParent() as CanvasItem, true);
            ShowNeeds(state, state.OwnBox, null, rule.Center, needs);
        }
        if (rule.Name != null)
        {
            Node? after = Get<Node>(view, rule.Name);
            if (rule.Text != null) Write(after as Label, Text(view, rule.Text));
            while (after != null && after != view && after.GetParent() is not VBoxContainer) after = after.GetParent();
            if (after?.GetParent() is VBoxContainer box) ShowNeeds(state, box, after, rule.Center, needs);
        }
        rule.Extra?.Invoke(view, state);
    }

    /// <summary>A part of the view, or with ^ the row it is in.</summary>
    static CanvasItem? Part(Control view, string name) =>
        name.EndsWith('^') ? Get<Node>(view, name[..^1])?.GetParent() as CanvasItem : Get<CanvasItem>(view, name);

    static ConditionGroup?[] Needs(Control view, Rule rule) => rule.Needs.Select(n => Path(view, n) as ConditionGroup).ToArray();

    static void Block(Control view, Rule rule)
    {
        foreach (string button in rule.Block) SetDisabled(Get<Control>(view, button), true);
    }

    /// <summary>The fish of a locked spot, where the game shows question marks.</summary>
    static void ShowFish(Control view, State state)
    {
        if (Get<Container>(view, "AvailableFishContainer") is not { } box || Path(view, "Recipe.Recipe.RandomProducts") is not IEnumerable products) return;
        TextureRect[] icons = box.GetChildren().OfType<TextureRect>().Where(c => !c.IsQueuedForDeletion()).ToArray();
        if (icons.Length == 0 || ReferenceEquals(state.Drawn, icons[0])) return;
        state.Drawn = icons[0];
        int i = 0;
        foreach (object product in products)
        {
            if (i == icons.Length) break;
            icons[i].Texture = Path(product, "Item.Icon") as Texture2D;
            Explain(icons[i++], Text(product, "Item.DisplayName"));
        }
    }

    /// <summary>The row of fish on a location: the ones you cannot catch yet are black, with ??? as their name.</summary>
    static void ShowCatch(Node row)
    {
        Node? view = row.GetParent();
        while (view != null && view.GetType().Name != "FishingLocationOption") view = view.GetParent();
        if (view == null || Path(view, "Location.AvailableProducts") is not IList fish) return;
        Node[] icons = row.GetChildren().Where(c => !c.IsQueuedForDeletion()).ToArray();
        for (int i = 0; i < icons.Length && i < fish.Count; i++)
            if (Reveal(icons[i])) Explain(icons[i], Text(fish[i]!, "DisplayName"));
    }

    /// <summary>A fish in the water, a question mark while its spot is locked.</summary>
    void ShowSwimming(Node sprite)
    {
        if (Value(sprite, "MovingFish") is not { } fish || Path(sprite, "Recipe.Recipe.Requirements") is not ConditionGroup needs || needs.AreMet) return;
        State state = _states.GetOrCreateValue(sprite);
        if (ReferenceEquals(state.Drawn, fish)) return;
        state.Drawn = fish;
        Call(sprite, "UpdateForRequirements", true);
    }

    /// <summary>Shows an icon that the game blacked out. False when it already was visible.</summary>
    static bool Reveal(Node? icon)
    {
        if (icon == null || Find(icon.GetType(), "IsHidden")?.GetValue(icon) is not true) return false;
        Call(icon, "SetHidden", false);
        return true;
    }

    static void Explain(Node icon, string? text)
    {
        if (text != null && icon.GetChildren().FirstOrDefault(c => c.GetType().Name == "TextTooltip") is { } tooltip) Call(tooltip, "SetContent", text);
    }

    /// <summary>
    /// Lists the groups that are not met, each in the game's own requirement view, below the given node or at the end
    /// of the box. A group that only repeats what is already listed is left out (Super potions ask for the same as
    /// their tab), also when it asks for a lower level of the same skill (a course and its location).
    /// </summary>
    static void ShowNeeds(State state, Container? box, Node? after, bool center, params ConditionGroup?[] groups)
    {
        ConditionGroup?[] unmet = groups.Where(g => !Met(g)).ToArray();
        if (state.Groups.SequenceEqual(unmet) && (unmet.Length == 0 || state.Box == box)) return;
        state.Groups = unmet;
        state.Box = box;
        foreach (ConditionGroupView view in state.Views)
        {
            if (!GodotObject.IsInstanceValid(view)) continue;
            view.Unbind();
            view.QueueFree();
        }
        state.Views.Clear();
        if (box == null) return;
        var listed = new Dictionary<string, int>();
        foreach (ConditionGroup? group in unmet)
        {
            if (group!.Conditions.Count(c => IsNew(listed, c)) == 0) continue;
            var view = new ConditionGroupView { CenterConditions = center, MouseFilter = Control.MouseFilterEnum.Pass };
            box.AddChild(view);
            if (after != null) box.MoveChild(view, after.GetIndex() + 1 + state.Views.Count);
            view.Bind(group);
            state.Views.Add(view);
        }
    }

    /// <summary>Whether a condition asks for something that is not listed yet, or for a higher level of it.</summary>
    static bool IsNew(Dictionary<string, int> listed, Condition condition)
    {
        string text = condition.GetDescription(false, false);
        // (only for levels: "Major Node 2" is not a lower "Major Node 4")
        Match level = condition.GetType().Name == "LevelCondition" ? Regex.Match(text, @"\d+(?=\D*$)") : Match.Empty;
        string what = level.Success ? text.Remove(level.Index, level.Length) : text;
        int amount = level.Success && int.TryParse(level.Value, out int n) ? n : 0;
        if (listed.TryGetValue(what, out int known) && known >= amount) return false;
        listed[what] = amount;
        return true;
    }

    static bool Met(ConditionGroup? group) => group == null || group.AreMet;

    static void Show(CanvasItem? item, bool visible)
    {
        if (item != null && item.Visible != visible) item.Visible = visible;
    }

    static void Colour(CanvasItem? item, Color colour)
    {
        if (item != null && item.Modulate != colour) item.Modulate = colour;
    }

    static void Write(Label? label, string? text)
    {
        if (label != null && text != null && label.Text != text) label.Text = text;
    }

    static void SetDisabled(Control? button, bool disabled)
    {
        if (button is BaseButton b) { if (b.Disabled != disabled) b.Disabled = disabled; }
        else if (button is BaseButtonContainer c) { if (c.Disabled != disabled) c.Disabled = disabled; }
        else throw new InvalidOperationException("a button is missing");
    }

    /// <summary>A property of the game's class that may be private. Throws when a game update renamed it.</summary>
    static T? Get<T>(object owner, string name) where T : class => Value(owner, name) as T;

    static object? Value(object owner, string name) =>
        (Find(owner.GetType(), name) ?? throw new MissingMemberException(owner.GetType().Name, name)).GetValue(owner);

    /// <summary>Follows a path of properties. Null as soon as one of them is.</summary>
    static object? Path(object owner, string path)
    {
        object? value = owner;
        foreach (string name in path.Split('.'))
        {
            if (value == null) return null;
            value = Value(value, name);
        }
        return value;
    }

    /// <summary>A text of the game in the player's language. The name of an item also has a plural.</summary>
    static string? Text(object owner, string path) => Path(owner, path) switch
    {
        null => null,
        { } text when Find(text.GetType(), "PluralText") != null => Call(text, "GetPluralText", 1) as string,
        { } text => Value(text, "Message") as string,
    };

    static object? Call(object owner, string name, params object[] args)
    {
        Type[] types = args.Select(a => a.GetType()).ToArray();
        for (Type? t = owner.GetType(); t != null; t = t.BaseType)
            if (t.GetMethod(name, Members, types) is { } method) return method.Invoke(owner, args);
        throw new MissingMethodException(owner.GetType().Name, name);
    }

    static PropertyInfo? Find(Type type, string name)
    {
        if (s_props.TryGetValue((type, name), out PropertyInfo? known)) return known;
        for (Type? t = type; t != null; t = t.BaseType)
            if (t.GetProperty(name, Members) is { } property) return s_props[(type, name)] = property;
        return null;
    }

    void Once(string message)
    {
        if (_told.Add(message)) _ctx.Log(message);
    }
}
