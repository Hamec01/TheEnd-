/** Shared by the legacy inventory and the C# preview: compare the same slot, never mutate it. */
export function compareEquipmentValues(
  current: Record<string, number | undefined> = {},
  next: Record<string, number | undefined> = {},
  label: (key: string) => string = key => key,
) {
  return Array.from(new Set([...Object.keys(next), ...Object.keys(current)]))
    .map(key => ({ key, label: label(key), current: current[key] ?? 0, next: next[key] ?? 0, diff: (next[key] ?? 0) - (current[key] ?? 0) }))
    .filter(row => row.current !== 0 || row.next !== 0);
}
