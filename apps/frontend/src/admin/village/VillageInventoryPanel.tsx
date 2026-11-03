import { useState } from 'react';
import { compareEquipmentValues } from '../../utils/equipmentComparison';
import type { VillageState, VillageWeapon } from './villageApi';

export function VillageInventoryPanel({ state, weapons, onEquip, onUnequip, onPotion, onClose }: {
  state: VillageState; weapons: VillageWeapon[]; onEquip: (id: string) => void; onUnequip: () => void; onPotion: () => void; onClose: () => void;
}) {
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const equipped = weapons.find(w => w.id === state.equippedWeaponId);
  const selected = weapons.find(w => w.id === selectedId && state.bag.some(entry => entry.itemId === w.id));
  const rows = selected ? compareEquipmentValues({ damage: equipped?.damage }, { damage: selected.damage }, () => 'Урон удара') : [];
  return <section className="village-bag" aria-label="Сумка и оружие"><h3>Сумка и оружие</h3><p>Слот оружия: <strong>{equipped?.name ?? 'Пусто'}</strong></p>
    <button disabled={!equipped} onClick={onUnequip}>Снять оружие в сумку</button>
    <h4>Предметы в сумке</h4><div className="village-bag-grid">{state.bag.map(entry => <button key={entry.itemId} className={entry.itemId === selected?.id ? 'is-selected' : ''} onClick={() => setSelectedId(entry.itemId)}>{weapons.find(w => w.id === entry.itemId)?.name ?? entry.itemId}<small>× {entry.quantity}</small></button>)}</div>
    {!state.bag.length && <p>Предметов нет. Покупка и ковка добавляют оружие сюда.</p>}
    {selected && <><h4>Сравнение с надетым</h4><p>{equipped?.name ?? 'Пустой слот'} → {selected.name}</p><table><thead><tr><th>Характеристика</th><th>Сейчас</th><th>После</th><th>Разница</th></tr></thead><tbody>{rows.map(row => <tr key={row.key}><td>{row.label}</td><td>{row.current}</td><td>{row.next}</td><td>{row.diff > 0 ? '+' : ''}{row.diff}</td></tr>)}</tbody></table><button onClick={() => onEquip(selected.id)}>Надеть: {selected.name}</button></>}
    <p>Золото: {state.gold} · Руда: {state.ore} · Зелья: {state.potions}</p>
    <button disabled={state.potions < 1 || state.hp >= 100} onClick={onPotion}>Выпить зелье</button>
    <small>Сейчас подключено оружие тестового сценария. Полный каталог, остальные слоты чиби и характеристики будут переноситься отдельно.</small>
    <button onClick={onClose}>Закрыть сумку</button>
  </section>;
}
