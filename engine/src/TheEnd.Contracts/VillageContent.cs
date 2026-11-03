namespace TheEnd.Contracts;

public sealed class VillageContent
{
    public int Version { get; set; } = 1;
    public List<WorldMaterial> Materials { get; set; } = [];
    public List<WorldItem> Items { get; set; } = [];
    public List<WorldRecipe> Recipes { get; set; } = [];
    public List<WorldDialogue> Dialogues { get; set; } = [];
    public List<WorldQuest> Quests { get; set; } = [];
    public List<WorldShop> Shops { get; set; } = [];
    public string MineMaterialId { get; set; } = "";
    public int MineCapacity { get; set; } = 40;
    public string WellItemId { get; set; } = "";
    public string ArenaNpcId { get; set; } = "";
}
public sealed class WorldMaterial
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Lore { get; set; } = "";
    public double Hardness { get; set; }
    public double Density { get; set; }
    public double Durability { get; set; }
    public double DamageMultiplier { get; set; } = 1;
    public double ArmorMultiplier { get; set; } = 1;
}
public sealed class WorldStack
{
    public string Id { get; set; } = "";
    public int Quantity { get; set; } = 1;
}
public sealed class WorldItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Slot { get; set; } = "none";
    public double Damage { get; set; }
    public double Armor { get; set; }
    public int Price { get; set; }
    public List<WorldStack> Composition { get; set; } = [];
}
public sealed class WorldRecipe
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<WorldStack> Inputs { get; set; } = [];
    public List<WorldStack> OutputMaterials { get; set; } = [];
    public List<WorldStack> OutputItems { get; set; } = [];
    public int Gold { get; set; }
    public double Seconds { get; set; } = 3;
}
public sealed class WorldCondition
{
    public string Type { get; set; } = "";
    public string Key { get; set; } = "";
}
public sealed class WorldAction
{
    public string Type { get; set; } = "";
    public string QuestId { get; set; } = "";
}
public sealed class WorldChoice
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string? NextNodeId { get; set; }
    public List<WorldCondition> Conditions { get; set; } = [];
    public List<WorldAction> Actions { get; set; } = [];
}
public sealed class WorldDialogueNode
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public List<WorldChoice> Choices { get; set; } = [];
}
public sealed class WorldDialogue
{
    public string Id { get; set; } = "";
    public string StartNodeId { get; set; } = "";
    public List<WorldDialogueNode> Nodes { get; set; } = [];
}
public sealed class WorldObjective
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string Text { get; set; } = "";
    public int Count { get; set; } = 1;
}
public sealed class WorldQuest
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<WorldObjective> Objectives { get; set; } = [];
    public int RewardGold { get; set; }
    public List<WorldStack> RewardItems { get; set; } = [];
}
public sealed class WorldShop
{
    public string Id { get; set; } = "";
    public List<WorldStack> Items { get; set; } = [];
    public List<WorldOffer> Materials { get; set; } = [];
}
public sealed class WorldOffer
{
    public string Id { get; set; } = "";
    public int Price { get; set; }
}
public sealed class WorldRoutineStep
{
    public string Activity { get; set; } = "";
    public string Speech { get; set; } = "";
    public WorldPoint Offset { get; set; }
    public double Seconds { get; set; } = 8;
}
public sealed class WorldNpcState
{
    public string ObjectId { get; set; } = "";
    public WorldPoint Position { get; set; }
    public int Step { get; set; }
    public double Remaining { get; set; }
    public string Activity { get; set; } = "";
    public string Speech { get; set; } = "";
    public bool FacingLeft { get; set; }
}
public sealed class WorldQuestState
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "active";
    public Dictionary<string, int> Progress { get; set; } = [];
}
public sealed class WorldCraftJob
{
    public string RecipeId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string Maker { get; set; } = "player";
    public double Remaining { get; set; }
}
