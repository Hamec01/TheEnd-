using TheEnd.Contracts;

namespace TheEnd.Runtime;

/// <summary>First playable authoring slice. All gameplay changes happen here, never in React.</summary>
public sealed partial class VillageSession
{
    public VillageProject Project { get; }
    public VillageState State { get; }
    public VillageSession(VillageProject project)
    {
        Project = VillageProjects.Upgrade(project);
        VillageProjects.ValidatePlayable(Project);
        State = new() { Player = Project.Spawn, Message = "Карта запущена. Подойдите к размещённому NPC или объекту." };
        State.Enemies = Project.Objects.Where(o => o.Kind == "enemy").Select(o => new VillageEnemy
        { Id = o.Id, Position = o.Position, Hp = 36, MaxHp = 36 }).ToList();
        if (Project.Content is { } content)
        {
            State.EquippedWeaponId = null; State.Potions = 0; State.MineRemaining = content.MineCapacity;
            foreach (var enemy in State.Enemies)
            {
                var source = Project.Objects.Single(o => o.Id == enemy.Id); var npc = Definition(source)!;
                enemy.NpcId = npc.Id; enemy.Hp = enemy.MaxHp = npc.Hp; enemy.Damage = npc.Damage; enemy.AggressionRadius = npc.AggressionRadius; enemy.FleeAtHpPercent = npc.FleeAtHpPercent; enemy.Home = source.Position;
            }
            State.Npcs = Project.Objects.Where(o => o.Kind is "npc" or "elder" or "guard" or "blacksmith" && Definition(o) is not null).Select(o => new WorldNpcState { ObjectId = o.Id, Position = o.Position, Remaining = Definition(o)!.Routine.FirstOrDefault()?.Seconds ?? 8 }).ToList();
        }
    }
    public static double Distance(WorldPoint a, WorldPoint b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
    public VillageSave Save()
    {
        if (State.ArenaActive) throw new InvalidDataException("Завершите бой перед сохранением прохождения.");
        return VillageProjects.Copy(new VillageSave { Project = Project, State = State });
    }
    public static VillageSession Restore(VillageSave save)
    {
        if (save.Version is not (1 or 2) || save.Project is null || save.State is null) throw new InvalidDataException("Неверная версия сохранения.");
        var session = new VillageSession(save.Project); var state = save.State;
        if (!VillageProjects.Walkable(session.Project, state.Player) || !double.IsFinite(state.Hp) || state.Hp is <= 0 or > 100 || state.Gold is < 0 or > 1000000 || state.Ore is < 0 or > 12 || state.MineRemaining < 0 || state.MineRemaining > (session.Project.Content?.MineCapacity ?? 12) || state.Potions is < 0 or > 1000000 || state.ArenaActive || state.Quest is not ("notStarted" or "accepted" or "found" or "completed"))
            throw new InvalidDataException("Некорректное состояние героя или незавершённый бой.");
        if (state.Enemies is null || state.Enemies.Count != session.State.Enemies.Count || state.Enemies.Select(e => e?.Id).Distinct().Count() != state.Enemies.Count || state.Enemies.Any(e => e is null || e.Arena || !session.State.Enemies.Any(original => original.Id == e.Id && e.Hp <= original.MaxHp) || !VillageProjects.Walkable(session.Project, e.Position) || !double.IsFinite(e.Hp) || e.Hp < 0))
            throw new InvalidDataException("Некорректное состояние противников.");
        var restored = session.State;
        restored.Player = state.Player; restored.Hp = state.Hp; restored.Gold = state.Gold; restored.Ore = state.Ore; restored.MineRemaining = state.MineRemaining;
        restored.Potions = state.Potions; restored.ForgedSword = state.ForgedSword; restored.Quest = state.Quest;
        if (save.Version == 1)
        {
            // v1 had no bag: a forged sword was equipped automatically. Preserve its result once.
            restored.EquippedWeaponId = state.ForgedSword ? "iron_sword" : "training_sword";
            if (state.ForgedSword) VillageInventoryRules.Add(restored, "training_sword");
        }
        else
        {
            if (state.Mode is not ("exploration" or "combat")) throw new InvalidDataException("Неизвестный режим управления.");
            if (session.Project.Content is null) VillageInventoryRules.Validate(state); else session.RestoreGameplay(state);
            restored.Bag = VillageProjects.Copy(state.Bag); restored.EquippedWeaponId = state.EquippedWeaponId; restored.Mode = state.Mode; restored.FacingLeft = state.FacingLeft;
        }
        foreach (var enemy in restored.Enemies) { var source = state.Enemies.Single(e => e.Id == enemy.Id); enemy.Hp = source.Hp; enemy.Position = source.Position; }
        restored.Message = "Прохождение загружено. Квест, покупки, добыча и оружие восстановлены.";
        return session;
    }
    private static WorldPoint Direction(WorldPoint a, WorldPoint b)
    {
        var length = Distance(a, b);
        return length > .0001 && double.IsFinite(length) ? new((b.X - a.X) / length, (b.Z - a.Z) / length) : new(1, 0);
    }
    private bool CanMove(WorldPoint p) => VillageProjects.Walkable(Project, p) && (!State.ArenaActive || Distance(p, Arena) < 5.8 * ArenaScale);
    private bool ClearLine(WorldPoint from, WorldPoint to)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(Distance(from, to) / .1));
        for (var i = 1; i <= steps; i++)
            if (!VillageProjects.Walkable(Project, new(from.X + (to.X - from.X) * i / steps, from.Z + (to.Z - from.Z) * i / steps))) return false;
        return true;
    }
    private VillagePlacement ActiveArena => Project.Objects.Single(o => o.Id == State.ActiveArenaId && o.Kind == "arena");
    private WorldPoint Arena => ActiveArena.Position;
    private double ArenaScale => ActiveArena.Scale;
    private bool Near(string id, string kind) => Project.Objects.Any(o => o.Id == id && o.Kind == kind && Distance(ActorPosition(o), State.Player) <= 2.5);
    private void Message(string text) => State.Message = text;
    public void Command(VillageInput input)
    {
        if (input.Action is null) return;
        if (input.Action is "enterCombat" or "leaveCombat" or "toggleCombat")
        {
            State.Mode = input.Action == "toggleCombat" ? State.Mode == "combat" ? "exploration" : "combat" : input.Action == "enterCombat" ? "combat" : "exploration";
            if (State.Mode == "exploration" && State.OrderKind == "attack") ClearOrder();
            Message(State.Mode == "combat" ? "Боевой режим. Оружие готово." : "Оружие убрано. Режим исследования."); return;
        }
        if (input.Action is "moveTo" or "attackTarget" or "interact" or "cancelOrder") { IssueOrder(input); return; }
        if (GameplayCommand(input)) return;
        if (input.Action == "potion")
        {
            if (State.Potions < 1 || State.Hp >= 100) { Message("Зелья нет или здоровье уже полное."); return; }
            State.Potions--; State.Hp = Math.Min(100, State.Hp + 45); Message("Зелье восстановило здоровье."); return;
        }
        var id = input.TargetId ?? "";
        if (input.Action == "equip")
        {
            Message(VillageInventoryRules.Equip(State, input.ItemId) ? "Оружие надето. Заменённый предмет возвращён в сумку." : "Предмета нет в сумке."); return;
        }
        if (input.Action == "unequip")
        {
            VillageInventoryRules.Unequip(State); Message("Оружие снято и убрано в сумку."); return;
        }
        if (State.ArenaActive) { Message("Сначала завершите бой на арене."); return; }
        switch (input.Action)
        {
            case "talk" when Project.Objects.Any(o => o.Id == id && o.Kind is "npc" or "elder" or "blacksmith" or "guard" && Distance(o.Position, State.Player) <= 2.5):
                Message(Project.Objects.Single(o => o.Id == id).Dialogue is { Length: > 0 } dialogue ? dialogue : "Персонаж пока ничего не говорит."); break;
            case "quest" when Near(id, "elder"):
                if (State.Quest == "notStarted") { State.Quest = "accepted"; Message("Старик: мой меч упал в колодец. Найди и принеси его мне."); }
                else if (State.Quest == "found") { State.Quest = "completed"; State.Gold += 30; Message("Меч возвращён старику. Награда: 30 монет."); }
                else Message(State.Quest == "completed" ? "Старик: спасибо за возвращённый меч!" : "Старик: поищи меч в колодце.");
                break;
            case "well" when Near(id, "well"):
                if (State.Quest == "accepted" && Project.Objects.Any(o => o.Kind == "elder" && o.QuestTargetId == id)) { State.Quest = "found"; Message("Вы достали из колодца меч старика. Вернитесь к нему."); }
                else Message(State.Quest == "notStarted" ? "На дне виден старый меч. Узнайте, чей он." : "В колодце больше ничего нет.");
                break;
            case "mine" when Near(id, "mine"):
                if (State.MineRemaining <= 0 || State.MineCooldown > 0) { Message("Жила истощена или удар киркой ещё не завершён."); break; }
                State.Ore++; State.MineRemaining--; State.MineCooldown = .8; Message("Добыта железная руда (+1)."); break;
            case "buy" when Near(id, "blacksmith"):
                if (State.Gold < 5) { Message("Нужно 5 монет."); break; }
                State.Gold -= 5; State.Potions++; Message("Куплено лечебное зелье за 5 монет."); break;
            case "buyWeapon" when Near(id, "blacksmith"):
                var weapon = VillageInventoryRules.Find(input.ItemId);
                if (weapon?.BuyPrice is not { } price) { Message("Такого оружия нет в продаже."); break; }
                if (State.Gold < price) { Message($"Нужно {price} монет."); break; }
                State.Gold -= price; VillageInventoryRules.Add(State, weapon.Id); Message($"{weapon.Name} куплен и помещён в сумку. Наденьте его вручную."); break;
            case "forge" when Near(id, "blacksmith"):
                if (State.ForgedSword) { Message("Меч по тестовому рецепту уже выкован."); break; }
                if (State.Gold < 10 || State.Ore < 3) { Message("Для меча нужны 3 руды и 10 монет."); break; }
                State.Gold -= 10; State.Ore -= 3; State.ForgedSword = true; VillageInventoryRules.Add(State, "iron_sword"); Message("Железный меч выкован и помещён в сумку. Сравните и наденьте его вручную."); break;
            case "arena" when Near(id, "guard"):
                if (input.EnemyCount is < 1 or > 8 || input.Difficulty is < 1 or > 3) { Message("Выберите 1–8 врагов и сложность 1–3."); break; }
                State.ActiveArenaId = Project.Objects.Single(o => o.Id == id).ArenaId;
                ClearOrder();
                State.ArenaActive = true; State.ArenaDifficulty = input.Difficulty; State.ArenaReward = input.EnemyCount * input.Difficulty * 10;
                State.ArenaReturn = State.Player; State.Player = new(Arena.X - 3 * ArenaScale, Arena.Z); State.Projectiles.Clear(); State.SwingTime = 0;
                State.Enemies.RemoveAll(e => e.Arena);
                var arenaNpc = Project.NpcDefinitions.SingleOrDefault(n => n.Id == Project.Content?.ArenaNpcId);
                var arenaHp = arenaNpc is null ? 24 + input.Difficulty * 12 : arenaNpc.Hp * (1 + (input.Difficulty - 1) * .35);
                for (var i = 0; i < input.EnemyCount; i++) State.Enemies.Add(new() { Id = $"arena-{i}", NpcId = arenaNpc?.Id, Damage = (arenaNpc?.Damage ?? 8) * input.Difficulty, AggressionRadius = 30, FleeAtHpPercent = arenaNpc?.FleeAtHpPercent ?? 0, Home = Arena, Arena = true, Position = new(Arena.X + (2 + i % 2) * ArenaScale, Arena.Z + (-3 + i / 2 * 1.7) * ArenaScale), Hp = arenaHp, MaxHp = arenaHp });
                Message("Бой начался. Z — достать оружие, ПКМ по врагу — подойти и атаковать, ПКМ по земле — идти."); break;
            default: Message("Подойдите ближе к нужному персонажу или объекту."); break;
        }
    }
    public void Advance(VillageInput input, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || !double.IsFinite(input.X) || !double.IsFinite(input.Z) || !double.IsFinite(input.Aim.X) || !double.IsFinite(input.Aim.Z)) return;
        if (input.Attack) StartSwing(input.Aim);
        if (Project.Content is null && State.Mode == "combat" && input.Cast && VillageSkills.Find(input.SkillId) is not null && State.CastCooldown <= 0)
        { State.CastCooldown = 1.8; State.Projectiles.Add(new() { Position = State.Player, Direction = Direction(State.Player, input.Aim) }); }
        var remaining = Math.Min(seconds, .25);
        while (remaining > 0) { var dt = Math.Min(remaining, 1.0 / 60); Tick(input, dt); remaining -= dt; }
    }
    private void Tick(VillageInput input, double dt)
    {
        UpdateWorld(dt);
        var previousPlayer = State.Player;
        UpdateOrder(dt);
        var move = Direction(new(0, 0), new(input.X, input.Z));
        if (Math.Abs(input.X) + Math.Abs(input.Z) > .001)
        {
            ClearOrder();
            var x = State.Player with { X = State.Player.X + move.X * 4.5 * dt };
            if (CanMove(x)) State.Player = x;
            var z = State.Player with { Z = State.Player.Z + move.Z * 4.5 * dt };
            if (CanMove(z)) State.Player = z;
        }
        if (Math.Abs(State.Player.X - previousPlayer.X) > .0001) State.FacingLeft = State.Player.X < previousPlayer.X;
        State.AttackCooldown = Math.Max(0, State.AttackCooldown - dt); State.CastCooldown = Math.Max(0, State.CastCooldown - dt); State.MineCooldown = Math.Max(0, State.MineCooldown - dt);
        State.SwingTime = Math.Max(0, State.SwingTime - dt);
        if (State.SwingTime is > 0 and < .21 && !State.SwingHit)
        {
            State.SwingHit = true;
            foreach (var enemy in State.Enemies.Where(e => e.Hp > 0 && e.Arena == State.ArenaActive && Distance(e.Position, State.Player) <= 2.3))
            {
                var dir = Direction(State.Player, enemy.Position);
                if (dir.X * State.SwingDirection.X + dir.Z * State.SwingDirection.Z >= .45 && ClearLine(State.Player, enemy.Position)) enemy.Hp = Math.Max(0, enemy.Hp - State.SwingDamage);
            }
        }
        foreach (var projectile in State.Projectiles)
        {
            projectile.Life -= dt;
            projectile.Position = new(projectile.Position.X + projectile.Direction.X * dt * 12, projectile.Position.Z + projectile.Direction.Z * dt * 12);
            if (!VillageProjects.Walkable(Project, projectile.Position)) { projectile.Life = 0; continue; }
            var hit = State.Enemies.FirstOrDefault(e => e.Hp > 0 && e.Arena == State.ArenaActive && Distance(e.Position, projectile.Position) < .65);
            if (hit is not null) { hit.Hp = Math.Max(0, hit.Hp - 18); projectile.Life = 0; }
        }
        State.Projectiles.RemoveAll(p => p.Life <= 0);
        foreach (var enemy in State.Enemies.Where(e => e.Hp > 0 && e.Arena == State.ArenaActive))
        {
            enemy.Cooldown = Math.Max(0, enemy.Cooldown - dt);
            if (enemy.Windup > 0)
            {
                enemy.Windup -= dt;
                if (enemy.Windup <= 0)
                {
                    if (Distance(State.Player, enemy.AttackPoint) < 1.05 && ClearLine(enemy.Position, State.Player)) State.Hp = Math.Max(0, State.Hp - (Project.Content is null ? enemy.Arena ? State.ArenaDifficulty * 5 + 3 : 6 : enemy.Damage) * (1 - VillageContentRules.Armor(Project, State) / 100));
                    enemy.Cooldown = .9;
                }
            }
            else if (Project.Content is not null && enemy.Hp / enemy.MaxHp * 100 <= enemy.FleeAtHpPercent && Distance(enemy.Position, State.Player) < 3.5)
            {
                enemy.Activity = "Отступает, бережёт жизнь";
                var away = Direction(State.Player, enemy.Position); var escape = new WorldPoint(enemy.Position.X + away.X * dt * 1.5, enemy.Position.Z + away.Z * dt * 1.5);
                if (CanMove(escape)) enemy.Position = escape; else if (enemy.Cooldown <= 0) { enemy.Windup = .8; enemy.AttackPoint = State.Player; }
            }
            else if (Distance(enemy.Position, State.Player) < 1.4 && enemy.Cooldown <= 0)
            { enemy.Windup = .65; enemy.AttackPoint = State.Player; }
            else if (Distance(enemy.Position, State.Player) < enemy.AggressionRadius && Distance(enemy.Position, State.Player) > 1.1)
            {
                enemy.Activity = "Преследует";
                var d = Direction(enemy.Position, State.Player);
                var p = new WorldPoint(enemy.Position.X + d.X * dt * (enemy.Arena ? 1.2 + State.ArenaDifficulty * .25 : 1.3), enemy.Position.Z + d.Z * dt * (enemy.Arena ? 1.2 + State.ArenaDifficulty * .25 : 1.3));
                if (CanMove(p)) enemy.Position = p;
            }
        }
        if (State.Hp <= 0)
        {
            ClearOrder();
            State.Enemies.RemoveAll(e => e.Arena); State.ArenaActive = false; State.Projectiles.Clear(); State.SwingTime = 0; State.Player = Project.Spawn; State.Hp = 100;
            foreach (var enemy in State.Enemies) { enemy.Position = Project.Objects.Single(o => o.Id == enemy.Id).Position; enemy.Hp = enemy.MaxHp; enemy.Windup = 0; }
            Message("Поражение. Вы вернулись в деревню; вещи сохранены.");
        }
        else if (State.ArenaActive && State.Enemies.Where(e => e.Arena).All(e => e.Hp <= 0))
        {
            if (Project.Content is not null) QuestEvent("survive_battle", State.ActiveArenaId ?? "");
            ClearOrder();
            State.Gold += State.ArenaReward; State.ArenaActive = false; State.Player = State.ArenaReturn; State.Enemies.RemoveAll(e => e.Arena); State.Projectiles.Clear(); State.SwingTime = 0;
            Message($"Победа на арене! Награда: {State.ArenaReward} монет.");
        }
    }
}
