namespace TheEnd.Contracts;

public sealed class VillageProject
{
    public int Version { get; set; } = 3;
    public string Name { get; set; } = "Деревня у старой арены";
    public int Width { get; set; } = 40;
    public int Depth { get; set; } = 28;
    public WorldPoint Spawn { get; set; } = new(17, 21);
    public string[] Terrain { get; set; } = [];
    public List<VillagePlacement> Objects { get; set; } = [];
    public List<VillageTerrainStroke> TerrainStrokes { get; set; } = [];
    public List<VillageNpcDefinition> NpcDefinitions { get; set; } = [];
    public VillageContent? Content { get; set; }
}

public sealed class VillageTerrainStroke
{
    public string Material { get; set; } = "path";
    public double Radius { get; set; } = 1;
    public List<WorldPoint> Points { get; set; } = [];
}

public sealed class VillagePlacement
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "house";
    public string Name { get; set; } = "Дом";
    public WorldPoint Position { get; set; }
    public double Scale { get; set; } = 1;
    public double Rotation { get; set; }
    public int RenderLayer { get; set; }
    public double? CollisionRadius { get; set; }
    public string? Appearance { get; set; }
    public string? Dialogue { get; set; }
    public string? QuestTargetId { get; set; }
    public string? ArenaId { get; set; }
    public string? NpcId { get; set; }
}

public sealed class VillageInput
{
    public double X { get; set; }
    public double Z { get; set; }
    public WorldPoint Aim { get; set; }
    public bool Attack { get; set; }
    public bool Cast { get; set; }
    public string? SkillId { get; set; }
    public bool Paused { get; set; }
    public string? Action { get; set; }
    public string? TargetId { get; set; }
    public string? ItemId { get; set; }
    public string? RecipeId { get; set; }
    public string? ChoiceId { get; set; }
    public string? Maker { get; set; }
    public WorldPoint? Destination { get; set; }
    public int EnemyCount { get; set; } = 2;
    public int Difficulty { get; set; } = 1;
}

public sealed class VillageEnemy
{
    public string Id { get; set; } = "";
    public WorldPoint Position { get; set; }
    public double Hp { get; set; }
    public double MaxHp { get; set; }
    public double Windup { get; set; }
    public double Cooldown { get; set; }
    public WorldPoint AttackPoint { get; set; }
    public bool Arena { get; set; }
    public string? NpcId { get; set; }
    public double Damage { get; set; } = 6;
    public double AggressionRadius { get; set; } = 7;
    public double FleeAtHpPercent { get; set; }
    public WorldPoint Home { get; set; }
    public string Activity { get; set; } = "Наблюдает";
}

public sealed class VillageProjectile
{
    public WorldPoint Position { get; set; }
    public WorldPoint Direction { get; set; }
    public double Life { get; set; } = 1;
}

public sealed class VillageState
{
    public string Mode { get; set; } = "exploration";
    public bool FacingLeft { get; set; }
    public string OrderKind { get; set; } = "idle";
    public string? OrderTargetId { get; set; }
    public WorldPoint? Destination { get; set; }
    public string? InteractionObjectId { get; set; }
    public int InteractionSerial { get; set; }
    public WorldPoint Player { get; set; }
    public double Hp { get; set; } = 100;
    public int Gold { get; set; } = 20;
    public int Ore { get; set; }
    public int MineRemaining { get; set; } = 12;
    public int Potions { get; set; } = 1;
    public bool ForgedSword { get; set; }
    public List<VillageBagEntry> Bag { get; set; } = [];
    public List<WorldStack> Materials { get; set; } = [];
    public string? EquippedBodyId { get; set; }
    public List<WorldQuestState> Quests { get; set; } = [];
    public List<WorldNpcState> Npcs { get; set; } = [];
    public WorldCraftJob? Craft { get; set; }
    public string? DialogueObjectId { get; set; }
    public string? DialogueNodeId { get; set; }
    public bool WellLooted { get; set; }
    public Dictionary<string, int> ShopPurchases { get; set; } = [];
    public string? EquippedWeaponId { get; set; } = "training_sword";
    public string Quest { get; set; } = "notStarted";
    public bool ArenaActive { get; set; }
    public int ArenaDifficulty { get; set; }
    public int ArenaReward { get; set; }
    public WorldPoint ArenaReturn { get; set; }
    public string? ActiveArenaId { get; set; }
    public double AttackCooldown { get; set; }
    public double CastCooldown { get; set; }
    public double MineCooldown { get; set; }
    public double SwingTime { get; set; }
    public WorldPoint SwingDirection { get; set; }
    public bool SwingHit { get; set; }
    public double SwingDamage { get; set; }
    public string Message { get; set; } = "Поговорите со стариком у его дома.";
    public List<VillageEnemy> Enemies { get; set; } = [];
    public List<VillageProjectile> Projectiles { get; set; } = [];
}

public sealed class VillageSave
{
    public int Version { get; set; } = 2;
    public VillageProject Project { get; set; } = new();
    public VillageState State { get; set; } = new();
}
