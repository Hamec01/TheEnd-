import { useEffect, useRef, useState } from 'react';
import { foundation, notifyNativePlay } from '../../engine/foundationClient';
import type { GameSave, ProjectDocument } from '../../engine/generated/foundation';

const KEYS = ['Q', 'W', 'E', 'R'];

/** HUD of the running session. All numbers come from the C# world snapshot. */
export function PlayPanel({ project, onError, onStop }: { project: ProjectDocument; onError: (message: string) => void; onStop?: () => void }) {
  const [session, setSession] = useState<GameSave | null>(null);
  const [native, setNative] = useState(true);
  const [starting, setStarting] = useState(false);
  const sessionRef = useRef<GameSave | null>(null);
  sessionRef.current = session;
  useEffect(() => {
    if (!session) return;
    const timer = window.setInterval(() => {
      const id = sessionRef.current?.id; if (!id) return;
      foundation.snapshot(id).then(setSession).catch(() => { setSession(null); notifyNativePlay(null); });
    }, 250);
    return () => window.clearInterval(timer);
  }, [session?.id]);
  useEffect(() => () => { if (sessionRef.current) { notifyNativePlay(null); void foundation.stop(sessionRef.current.id).catch(() => undefined); } }, []);

  async function start() {
    setStarting(true);
    try {
      const pkg = await foundation.publish(project.id, project.revision);
      const play = await foundation.play(pkg.id);
      setSession(play.session);
      setNative(notifyNativePlay(play.session.id));
    } catch (e) { onError(e instanceof Error ? e.message : String(e)); }
    finally { setStarting(false); }
  }
  async function stop() {
    const current = session; setSession(null); notifyNativePlay(null);
    if (current) await foundation.stop(current.id).catch(() => undefined);
    onStop?.();
  }
  const send = (input: Parameters<typeof foundation.input>[1]) => { if (session) foundation.input(session.id, input).then(setSession).catch(e => onError(String(e instanceof Error ? e.message : e))); };

  const world = session?.world;
  const hero = world?.actors[0];
  const heroDef = project.characters?.find(c => c.id === hero?.characterId);
  const item = (id: string) => project.items?.find(i => i.id === id);
  const skills = (heroDef?.skillIds ?? []).map(id => project.skills?.find(s => s.id === id)).filter(Boolean);
  return <section style={{ display: 'grid', gap: 8, padding: 10, border: '2px solid #22c55e', borderRadius: 8, marginTop: 16 }}>
    <h3 style={{ margin: 0 }}>Игра</h3>
    {!session && <button style={{ minHeight: 44, fontSize: 16 }} disabled={starting} onClick={() => void start()}>{starting ? 'Публикация… (первый запуск большого мира копирует ассеты один раз, до минуты)' : '▶ Играть (опубликовать и запустить)'}</button>}
    {session && !native && <p role="alert">Карта игры рисуется в нативном окне редактора (OPEN WORLD EDITOR). Здесь показан только HUD.</p>}
    {session && world && hero && <>
      <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
        <button onClick={() => void stop()}>■ Стоп</button>
        <button onClick={() => void foundation.saveGame(session.id).then(setSession).catch(e => onError(String(e)))}>Сохранить прохождение</button>
        <button onClick={() => send({ type: 'toggleCombat' })}>{world.combatMode ? 'Убрать оружие (Z)' : 'Достать оружие (Z)'}</button>
        <span>Тик {session.worldTick}</span>
      </div>
      <div>
        <div style={{ height: 14, background: '#1f2937', borderRadius: 4, overflow: 'hidden' }}>
          <div style={{ width: `${Math.round(hero.hp / hero.maxHp * 100)}%`, height: '100%', background: '#22c55e' }} />
        </div>
        <small>Здоровье {Math.ceil(hero.hp)} / {hero.maxHp} · Золото {world.gold} · Опыт {world.xp}{world.arena ? ` · Арена: волна ${world.arena.wave + 1}` : ''}</small>
      </div>
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(4, 1fr)', gap: 6 }}>
        {KEYS.map((key, index) => {
          const skill = skills[index]; const cd = skill ? hero.cooldowns?.find(c => c.skillId === skill.id)?.remaining ?? 0 : 0;
          return <div key={key} title={skill?.description ?? ''} style={{ padding: 6, border: '1px solid #4b5563', borderRadius: 6, opacity: skill ? 1 : .4, background: cd > 0 ? '#1f2937' : '#0f2a1a', textAlign: 'center' }}>
            <strong>{key}</strong><br /><small>{skill?.name ?? '—'}</small><br /><small>{cd > 0 ? `${cd.toFixed(1)} с` : skill ? 'готово' : ''}</small>
          </div>;
        })}
      </div>
      <p style={{ margin: 0, fontSize: 12, opacity: .8 }}>ПКМ — идти / атаковать / говорить. Зажмите Q/W/E/R — прицел, отпустите — применить. S — стоп, колесо — масштаб.</p>
      <details open><summary>Задания · {world.quests.length}</summary>
        {world.quests.length === 0 && <p>Поговорите с персонажами (ПКМ), чтобы получить задание.</p>}
        {world.quests.map(progress => {
          const quest = project.quests?.find(q => q.id === progress.questId); const objective = quest?.objectives?.[progress.objectiveIndex];
          return <p key={progress.questId} style={{ margin: '4px 0' }}><strong>{quest?.name}</strong> — {progress.status === 'completed' ? '✓ выполнено' : `${objective?.text ?? ''} (${progress.count}/${objective?.count ?? 1})`}</p>;
        })}
      </details>
      <details open><summary>Снаряжение и сумка · {world.bag.length}</summary>
        <p style={{ margin: '4px 0' }}>Оружие: {world.equippedWeaponId ? <>{item(world.equippedWeaponId)?.name} <button onClick={() => send({ type: 'unequip', itemId: world.equippedWeaponId! })}>снять</button></> : '—'}
          {' · '}Броня: {world.equippedArmorId ? <>{item(world.equippedArmorId)?.name} <button onClick={() => send({ type: 'unequip', itemId: world.equippedArmorId! })}>снять</button></> : '—'}</p>
        <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
          {world.bag.map((id, index) => { const it = item(id); return <span key={index} style={{ padding: '2px 6px', border: '1px solid #4b5563', borderRadius: 4 }}>{it?.name ?? id}
            {(it?.kind === 'weapon' || it?.kind === 'armor') && <button onClick={() => send({ type: 'equip', itemId: id })}>надеть</button>}
            {it?.kind === 'consumable' && <button onClick={() => send({ type: 'use', itemId: id })}>использовать</button>}</span>; })}
        </div>
      </details>
      <details open><summary>Журнал</summary>
        <div style={{ maxHeight: 220, overflow: 'auto', fontSize: 13 }}>
          {[...world.log].reverse().slice(0, 30).map((event, index) => <div key={index} style={{ color: event.kind === 'hit' ? '#fca5a5' : event.kind === 'quest' ? '#fde68a' : event.kind === 'dialogue' ? '#bfdbfe' : event.kind === 'error' ? '#f87171' : undefined }}>{event.text}</div>)}
        </div>
      </details>
    </>}
  </section>;
}
