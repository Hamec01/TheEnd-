namespace TheEnd.Contracts;

// Input mode belongs to a skill, independently of its eventual artwork and combat effects.
public sealed record VillageSkill(string Id, string Name, string Key, string InputMode, double Range);
