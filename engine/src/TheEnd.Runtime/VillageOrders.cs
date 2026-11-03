using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed partial class VillageSession
{
    private readonly Queue<WorldPoint> route = new();
    private double repathIn;
    private WorldPoint? plannedTarget;
    private void ClearOrder()
    {
        route.Clear(); plannedTarget = null; repathIn = 0;
        State.OrderKind = "idle"; State.OrderTargetId = null; State.Destination = null;
    }
    private void StartSwing(WorldPoint aim)
    {
        if (State.Mode != "combat" || State.EquippedWeaponId is null || State.AttackCooldown > 0 || State.SwingTime > 0) return;
        State.SwingTime = .36; State.SwingHit = false; State.SwingDamage = VillageContentRules.Damage(Project, State);
        State.AttackCooldown = .6; State.SwingDirection = Direction(State.Player, aim);
        State.FacingLeft = aim.X < State.Player.X;
    }
    private bool Plan(WorldPoint point)
    {
        route.Clear(); plannedTarget = point; repathIn = .35;
        var path = VillageNavigation.Find(Project, State.Player, point, CanMove);
        if (path is null) return false;
        foreach (var waypoint in path) route.Enqueue(waypoint);
        return true;
    }
    private void IssueOrder(VillageInput input)
    {
        ClearOrder();
        if (input.Action == "cancelOrder") return;
        if (input.Action == "moveTo")
        {
            if (input.Destination is not { } destination || !VillageProjects.InBounds(Project, destination) || !Plan(destination)) { Message("К этой точке нет доступного пути."); return; }
            State.OrderKind = "move"; State.Destination = destination; return;
        }
        if (input.Action == "attackTarget")
        {
            if (State.Mode != "combat") { Message("Сначала достаньте оружие: Z."); return; }
            if (State.EquippedWeaponId is null) { Message("Наденьте оружие из сумки."); return; }
            var enemy = State.Enemies.SingleOrDefault(e => e.Id == input.TargetId && e.Hp > 0 && e.Arena == State.ArenaActive);
            if (enemy is null) { Message("Цель недоступна."); return; }
            State.OrderKind = "attack"; State.OrderTargetId = enemy.Id; return;
        }
        var obj = Project.Objects.SingleOrDefault(o => o.Id == input.TargetId && o.Kind is "npc" or "elder" or "guard" or "blacksmith" or "well" or "mine" or "forge");
        if (obj is null || State.ArenaActive) { Message("Сейчас с этим объектом нельзя взаимодействовать."); return; }
        var objectPosition = ActorPosition(obj);
        if (Distance(State.Player, objectPosition) > 2.3)
        {
            // Choose an approachable point, rather than pathing into the object's solid centre.
            var near = Direction(objectPosition, State.Player);
            var candidates = Enumerable.Range(0, 16).Select(i =>
            {
                var angle = Math.Atan2(near.Z, near.X) + i * Math.PI / 8;
                var radius = Math.Max(2.1, VillageProjects.Radius(obj) + .15);
                return new WorldPoint(objectPosition.X + Math.Cos(angle) * radius, objectPosition.Z + Math.Sin(angle) * radius);
            }).OrderBy(p => Distance(State.Player, p));
            if (!candidates.Any(p => CanMove(p) && Plan(p))) { Message("К объекту нет доступного подхода."); return; }
        }
        State.OrderKind = "interact"; State.OrderTargetId = obj.Id;
    }
    private void UpdateOrder(double dt)
    {
        repathIn = Math.Max(0, repathIn - dt);
        if (State.OrderKind == "attack")
        {
            var enemy = State.Enemies.SingleOrDefault(e => e.Id == State.OrderTargetId && e.Hp > 0 && e.Arena == State.ArenaActive);
            if (enemy is null || State.Mode != "combat" || State.EquippedWeaponId is null) { ClearOrder(); return; }
            if (Distance(State.Player, enemy.Position) <= 2.05 && ClearLine(State.Player, enemy.Position))
            { route.Clear(); plannedTarget = null; StartSwing(enemy.Position); return; }
            if (repathIn <= 0 && (route.Count == 0 || plannedTarget is not { } target || Distance(target, enemy.Position) > .6))
                if (!Plan(enemy.Position)) { ClearOrder(); Message("До противника нет доступного пути."); return; }
        }
        if (State.OrderKind == "interact")
        {
            var obj = Project.Objects.Single(o => o.Id == State.OrderTargetId);
            if (Distance(State.Player, ActorPosition(obj)) <= 2.3)
            {
                ClearOrder(); State.InteractionObjectId = obj.Id; State.InteractionSerial++; if (Project.Content is not null) BeginDialogue(obj); return;
            }
        }
        var remaining = 4.5 * dt;
        while (route.TryPeek(out var point) && remaining > 0)
        {
            var distance = Distance(State.Player, point);
            var direction = Direction(State.Player, point); var step = Math.Min(distance, remaining);
            var next = new WorldPoint(State.Player.X + direction.X * step, State.Player.Z + direction.Z * step);
            if (!VillageNavigation.Clear(State.Player, next, CanMove)) { ClearOrder(); Message("Путь перекрыт."); return; }
            State.Player = next; remaining -= step;
            if (distance <= step + .00001) route.Dequeue(); else break;
        }
        if (State.OrderKind == "move" && route.Count == 0) ClearOrder();
    }
}
