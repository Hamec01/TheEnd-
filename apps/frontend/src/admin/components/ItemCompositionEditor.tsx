import { useEffect, useState } from 'react';
import type { AdminItem, Material } from '../../services/content/models';
import { getContentCollection } from '../../services/content/contentApi';
export function ItemCompositionEditor({ value, onChange }: { value: NonNullable<AdminItem['composition']>; onChange: (next: NonNullable<AdminItem['composition']>) => void }) {
  const [materials,setMaterials] = useState<Material[]>([]);
  const [error,setError] = useState('');
  useEffect(()=>{let active=true;void getContentCollection<Material>('materials').then(rows=>{if(active)setMaterials(rows);}).catch(e=>{if(active)setError(String(e));});return()=>{active=false;};},[]);
  return <fieldset className="admin-full-span"><legend>Материальный состав предмета</legend><p>Первый материал — основа: его множители влияют на урон и защиту. Топливо указывается в рецепте и не входит в состав изделия.</p>{error && <p role="alert">{error}</p>}{value.map((part,index)=><div key={index} className="admin-form-grid"><label>Материал <select value={part.materialId} onChange={e=>onChange(value.map((p,i)=>i===index?{...p,materialId:e.target.value}:p))}><option value="">Выберите материал</option>{materials.map(m=><option key={m.id} value={m.id}>{m.name}</option>)}</select></label><label>Количество <input type="number" min={1} max={1000} value={part.quantity} onChange={e=>onChange(value.map((p,i)=>i===index?{...p,quantity:Number(e.target.value)}:p))}/></label><button type="button" onClick={()=>onChange(value.filter((_,i)=>i!==index))}>Убрать компонент</button></div>)}<button type="button" onClick={()=>onChange([...value,{materialId:'',quantity:1}])}>Добавить материал</button></fieldset>;
}
