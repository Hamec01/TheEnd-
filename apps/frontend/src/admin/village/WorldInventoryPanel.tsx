import { useState } from 'react';
import type { VillageState } from './villageApi';
import type { WorldContent } from './worldContent';
import { compareEquipmentValues } from '../../utils/equipmentComparison';
export function WorldInventoryPanel({content,state,onCommand,onClose}:{content:WorldContent;state:VillageState;onCommand:(action:string,id?:string)=>void;onClose:()=>void}) {
  const [selectedId,setSelectedId] = useState<string|null>(null);
  const selected=content.items.find(i=>i.id===selectedId && state.bag.some(e=>e.itemId===i.id));
  const current=content.items.find(i=>i.id===(selected?.slot==='Body'?state.equippedBodyId:state.equippedWeaponId));
  const comparison=selected ? compareEquipmentValues({damage:current?.damage,armor:current?.armor},{damage:selected.damage,armor:selected.armor},key=>key==='damage'?'Урон':'Защита, %') : [];
  return <section className="village-bag" aria-label="Сумка и экипировка"><h3>Сумка и экипировка</h3>{(['Weapon','Body'] as const).map(slot=>{
    const id=slot==='Weapon'?state.equippedWeaponId:state.equippedBodyId;const item=content.items.find(i=>i.id===id);
    return <p key={slot}>{slot==='Weapon'?'Оружие':'Броня'}: <strong>{item?.name??'Пусто'}</strong> <button disabled={!item} onClick={()=>onCommand('unequip',slot)}>Снять</button></p>;
  })}<div className="village-bag-grid">{state.bag.map(e=><button key={e.itemId} onClick={()=>setSelectedId(e.itemId)}>{content.items.find(i=>i.id===e.itemId)?.name} ×{e.quantity}</button>)}</div>
  {selected && <><h4>{selected.name}</h4><p>{selected.description}</p><p>Состав: {selected.composition.map(p=>`${content.materials.find(m=>m.id===p.id)?.name} ×${p.quantity}`).join(', ')}</p>{selected.slot!=='none' && <><table><thead><tr><th>Свойство</th><th>Сейчас</th><th>После</th></tr></thead><tbody>{comparison.map(row=><tr key={row.key}><td>{row.label}</td><td>{row.current}</td><td>{row.next}</td></tr>)}</tbody></table><button onClick={()=>onCommand('equip',selected.id)}>Надеть: {selected.name}</button></>}</>}
  <h4>Материалы</h4>{!state.materials?.length && <p>Материалов пока нет.</p>}{state.materials?.map(part=>{const m=content.materials.find(m=>m.id===part.id)!;return <details key={m.id}><summary>{m.name} ×{part.quantity}</summary><p>{m.description}</p><p>{m.lore}</p><small>Твёрдость {m.hardness} · Плотность {m.density} · Долговечность {m.durability}</small></details>;})}<p>Монеты: {state.gold}</p><button onClick={onClose}>Закрыть сумку</button></section>;
}
