// Вкладка «Квесты» страницы engine/docs/materials/index.html: автор рисует квест схемой и отдаёт агенту.
// Данные лежат рядом: quests.js (для страницы) и quests.md (для чтения агентом). Оба пишет сама страница.
(() => {
const PLACES = ["Тел'фарен", 'Арталон', 'Терамор', 'Теримия', "Айлас'сил"];
const MORE_PLACES = ['Аргос', 'Луминор', 'Криантар'];
const KINDS = {start: 'Начало', choice: 'Выбор игрока', scene: 'Сцена', task: 'Задание', end: 'Финал', quest: 'Другой квест'};
const STATUS = {idea: 'Идея', write: 'Пишу', ready: 'Готов для агента'};
const HOW = ['Разговор с персонажем', 'Герой вошёл в место', 'Герой нашёл или осмотрел предмет', 'Событие в мире', 'После другого квеста', 'Слух или чужой рассказ', 'Начинается сам'];
const RESULT = {win: 'Успех', fail: 'Провал', refuse: 'Отказ', none: 'Обрыв: ничего не происходит'};
const PASS = {start: 'Начинается сразу', open: 'Становится доступен'};
// [поле, подпись, вид, подсказка]
const F = {
  who: ['who', 'Персонаж', 'line', 'Кто говорит или выдаёт'],
  where: ['where', 'Где именно', 'line', 'Дом, улица, пещера'],
  need: ['need', 'Когда доступно', 'area', 'Пусто — всегда. Например: есть ключ, ночь, кузнец жив'],
  effect: ['effect', 'Последствия', 'area', 'Пусто — без последствий. Например: стража запомнит героя'],
  note: ['note', 'Указания агенту', 'area', 'Чего игрок не увидит: настроение, запреты, пожелания'],
};
const FIELDS = {
  start: [F.who, F.where, ['how', 'Как запускается', HOW], ['text', 'Диалог или что происходит', 'big', 'Первые слова персонажа или описание'], F.need, F.note],
  choice: [['title', 'Что выбирает игрок', 'line', 'Например: помочь кузнецу'], ['text', 'Точные слова героя', 'area', 'Если пусто, реплику предложит агент'], F.effect, F.need, F.note],
  scene: [['title', 'Коротко', 'line', 'Например: кузнец рассказал о воре'], F.who, F.where, ['text', 'Что говорят или происходит', 'big', ''], F.effect, F.need, F.note],
  task: [['title', 'Что нужно сделать', 'line', 'Например: найти украденный молот'], F.where, ['text', 'Подробности и подсказки игроку', 'big', ''], F.effect, F.need, F.note],
  end: [['title', 'Чем кончилось', 'line', 'Например: молот вернулся к хозяину'], ['result', 'Итог', RESULT], ['text', 'Последние слова или описание', 'big', ''], ['reward', 'Награда', 'area', 'Деньги, вещи, опыт, отношение людей'], F.effect, F.note],
  quest: [['quest', 'Какой квест', 'quest'], ['pass', 'Как переходит', PASS], F.need, F.note],
};
const NEXT = {start: 'choice', choice: 'scene', scene: 'choice', task: 'scene'};
const KEY = 'theend-quests-v1', W = 190, HEAD = 'window.THEEND_QUESTS=';
const FOLDER = 'C:\\theend\\engine\\docs\\quests';

/* ---------- данные ---------- */
let db = {}, cur = null, sel = null, play = null, find = '', place = '', trash = false;
let undo = [], redo = [], typed = null, view = {x: 0, y: 0, k: 1}, dir = null, granted = false, fileMsg = '', timer = 0;
const now = () => new Date().toISOString();
const uid = p => p + Date.now().toString(36) + Math.random().toString(36).slice(2, 5);
const Q = () => db[cur];
const node = id => Q()?.nodes.find(n => n.id === id);
const list = () => Object.values(db).filter(q => !q.deleted);

// Правки автора и ответ агента сливаются отдельно: побеждает более поздняя запись каждого.
function merge(incoming) {
  let changed = false;
  for (const q of Object.values(incoming || {})) {
    if (!q?.id || !Array.isArray(q.nodes) || !q.nodes.length) continue;
    const mine = db[q.id];
    if (!mine) { db[q.id] = q; changed = true; continue }
    const agent = (q.agent?.at || '') > (mine.agent?.at || '') ? q.agent : mine.agent;
    const best = (q.updated || '') > (mine.updated || '') ? q : mine;
    if (best !== mine || agent !== mine.agent) { db[q.id] = {...best, agent}; changed = true }
  }
  return changed;
}
const parse = text => JSON.parse(text.slice(text.indexOf(HEAD) + HEAD.length).trim().replace(/;$/, ''));
const local = () => { try { return JSON.parse(localStorage.getItem(KEY) || '{}') } catch { return {} } };
function keep() {
  try { localStorage.setItem(KEY, JSON.stringify(db)) }
  catch { fileMsg = 'Браузер не даёт сохранять. Сохраните квесты в проект' }
  clearTimeout(timer);
  if (granted) timer = setTimeout(writeFiles, 1200);
  status();
}
function touch() { Q().updated = now(); keep() }
function snap() { undo.push(JSON.stringify(Q())); if (undo.length > 80) undo.shift(); redo = [] }
function step(from, to) {
  if (!from.length) return;
  to.push(JSON.stringify(Q()));
  const agent = Q().agent; db[cur] = {...JSON.parse(from.pop()), agent};
  if (!node(sel)) sel = null;
  touch(); drawAll();
}

/* ---------- файлы проекта ---------- */
const store = (mode, fn) => new Promise((ok, no) => {
  const r = indexedDB.open('theend-quests', 1);
  r.onupgradeneeded = () => r.result.createObjectStore('h');
  r.onerror = () => no(r.error);
  r.onsuccess = () => { const t = fn(r.result.transaction('h', mode).objectStore('h')); t.onsuccess = () => ok(t.result); t.onerror = () => no(t.error) };
});
let writing = null;
function writeFiles() { writing = (writing || Promise.resolve()).then(writeNow); return writing }
async function writeNow() {
  try {
    const f = await dir.getFileHandle('quests.js');
    if (merge(parse(await (await f.getFile()).text()))) {
      localStorage.setItem(KEY, JSON.stringify(db));
      if (!document.activeElement?.closest?.('.qz')) drawAll();
    }
    for (const [name, text] of [['quests.js', dataText()], ['quests.md', allText()]]) {
      const w = await (await dir.getFileHandle(name, {create: true})).createWritable();
      await w.write(text); await w.close();
    }
    fileMsg = 'Сохранено в проект в ' + new Date().toLocaleTimeString('ru', {hour: '2-digit', minute: '2-digit'});
  } catch (e) {
    granted = false;
    fileMsg = e instanceof SyntaxError ? 'Файл quests.js в проекте испорчен. Он не перезаписан, квесты целы в браузере' : 'Не удалось записать в проект. Квесты целы в браузере';
  }
  status();
}
async function connect() {
  if (!window.showDirectoryPicker) {
    for (const [name, text] of [['quests.js', dataText()], ['quests.md', allText()]]) {
      const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([text])); a.download = name; a.click();
    }
    fileMsg = 'Скачано. Положите оба файла в ' + FOLDER; status(); return;
  }
  try {
    if (!dir || await dir.requestPermission({mode: 'readwrite'}) !== 'granted') dir = await showDirectoryPicker({id: 'theend-quests', mode: 'readwrite'});
    try { await dir.getFileHandle('quests.js') } catch { dir = null; fileMsg = 'Это другая папка. Нужна ' + FOLDER; status(); return }
    await store('readwrite', s => s.put(dir, 'dir'));
    granted = true; await writeFiles();
  } catch (e) { if (e.name !== 'AbortError') fileMsg = 'Браузер не открыл папку. Квесты целы в браузере'; status() }
}
const dataText = () => '// Квесты автора. Пишет страница; агент меняет только поле agent своего квеста, правила в quests.md.\n' + HEAD + JSON.stringify(db, null, 1) + ';\n';

/* ---------- проверка и порядок ---------- */
const exits = (q, n) => (n.to || []).map(id => q.nodes.find(m => m.id === id)).filter(Boolean).sort((a, b) => a.x - b.x);
const last = n => n.kind === 'end' || n.kind === 'quest';
function order(q) {
  const out = [q.nodes[0]];
  for (const n of out) for (const m of exits(q, n)) if (!out.includes(m)) out.push(m);
  return out;
}
const nameOf = (n, q = Q()) => n.kind === 'start' ? q.name : n.kind === 'quest' ? (db[n.quest]?.name || 'Квест не выбран') : n.title || (n.text || '').slice(0, 60) || 'Без названия';
function checks(q) {
  const out = [], seen = order(q), say = (n, t) => out.push([n.id, t]);
  const s = q.nodes[0];
  if (!s.text && !s.note) say(s, 'Не написано, с чего всё начинается');
  const good = new Set(q.nodes.filter(last));
  for (let grew = true; grew;) { grew = false; for (const n of q.nodes) if (!good.has(n) && exits(q, n).some(m => good.has(m))) { good.add(n); grew = true } }
  for (const n of q.nodes) {
    if (!seen.includes(n)) say(n, 'Сюда не ведёт ни одна ветка');
    if (!last(n) && !exits(q, n).length) say(n, 'Ветка обрывается: нужно продолжение или финал');
    else if (!good.has(n)) say(n, 'Круг без выхода: отсюда не дойти до финала');
    if (['choice', 'task', 'scene'].includes(n.kind) && !n.title && !n.text) say(n, 'Пустой пункт');
    if (n.kind === 'quest' && (!db[n.quest] || db[n.quest].deleted)) say(n, 'Не выбран квест для перехода');
    if ((n.text || '').length > (n.kind === 'choice' ? 500 : 2000)) say(n, 'Текст не поместится в игре: предел ' + (n.kind === 'choice' ? 500 : 2000) + ' знаков');
  }
  if (q.kind !== 'main' && !seen.some(n => n.kind === 'end' && n.result === 'refuse')) say(s, 'Игрок не может отказаться, а квест не сюжетный');
  if (!seen.some(n => n.kind === 'quest' || n.kind === 'end' && n.result === 'win')) say(s, 'Нет ни одного успешного финала');
  return out;
}
const leadsTo = q => [...new Set(q.nodes.filter(n => n.kind === 'quest' && db[n.quest] && !db[n.quest].deleted).map(n => n.quest))].map(id => db[id]);
const cameFrom = q => list().filter(o => o.id !== q.id && leadsTo(o).includes(q));

/* ---------- текст для агента ---------- */
const RULES = `# Правила для агента
- Диалоги и точные слова героя, написанные автором, переносить в игру без изменений. Исправлять можно только опечатки.
- Где стоит «не написано», предложи свой вариант в тоне лора и перечисли в отчёте всё, что придумал сам. Лор: docs/lore.
- Схему не менять: каждая ветка ведёт туда, куда указано. Если несколько веток приходят в один пункт, это один общий шаг, а не копии.
- Необязательный квест игрок всегда может отклонить. Сюжетный отклонить нельзя.
- «Последствия: нет» означает, что их не нужно добавлять.
- Чего движок не умеет, не заменяй молча: напиши автору.

## Как это ложится в движок (engine/schemas/v1/foundation.schema.json)
- Квест: ProjectDocument.quests, QuestDefinition. Сюжетный: category main, иначе side или точнее.
- Задание: QuestStep с objectives. Развилка: transitions с conditions. Общий пункт: один targetStepId у нескольких переходов.
- Разговор и выбор игрока: ProjectDocument.dialogues, DialogueNode и DialogueChoice. Выбор у предмета или места: questInteractions.
- Финал: outcomes (completed или failed) с наградой. Последствия: effects. «Когда доступно»: conditions.
- Другой квест: эффект start_quest (начинается сразу) или offer_quest (становится доступен).
- id только латиницей: буквы, цифры, _ и -. Персонажи, вещи и места, на которые ссылается квест, должны существовать в проекте.

## Порядок работы
1. Брать квесты со статусом «Готов для агента». Остальные автор ещё пишет.
2. Собрать квест и пройти в игре каждую ветку до финала.
3. В engine/docs/quests/quests.js у этого квеста изменить только поле agent: {"at": "время ISO, UTC", "inGame": true, "text": "что сделано, что придумано, вопросы автору"}. Остальные поля и quests.md не трогать: их пишет страница.
`;
function questText(q) {
  const seq = order(q), rest = q.nodes.filter(n => !seq.includes(n)), all = [...seq, ...rest], no = n => all.indexOf(n) + 1;
  const o = [`# Квест «${q.name}»`, '', `- id в файле: ${q.id}`, `- Место: ${q.place || 'не привязан'}`, `- Вид: ${q.kind === 'main' ? 'главный сюжет, отказаться нельзя' : 'необязательный, можно отказаться'}`, `- Статус: ${STATUS[q.status]}`];
  if (q.idea) o.push('', '**О чём квест:** ' + q.idea);
  if (q.note) o.push('', '**Указания агенту ко всему квесту:** ' + q.note);
  const a = leadsTo(q), b = cameFrom(q);
  if (a.length) o.push('', 'Ведёт в квесты: ' + a.map(x => `«${x.name}» (${x.id})`).join(', '));
  if (b.length) o.push('', 'Сюда приводят квесты: ' + b.map(x => `«${x.name}» (${x.id})`).join(', '));
  for (const n of all) {
    o.push('', `## ${no(n)}. ${KINDS[n.kind]}: ${nameOf(n, q)}`);
    if (rest.includes(n)) o.push('Не присоединён к схеме. Не делать, спросить автора.');
    const from = all.filter(m => m.to?.includes(n.id));
    if (from.length) o.push((from.length > 1 ? 'Сюда сходятся пункты: ' : 'Приходят из пункта: ') + from.map(no).join(', '));
    for (const [k, label, type] of FIELDS[n.kind]) {
      if (k === 'title' || k === 'quest') continue;
      const v = typeof type === 'object' && !Array.isArray(type) ? type[n[k]] : n[k];
      if (v) o.push(`${label}: ${v}`);
      else if (k === 'text') o.push(`${label}: не написано`);
      else if (k === 'effect') o.push('Последствия: нет');
    }
    if (n.kind === 'quest') o.push(`Квест: ${nameOf(n, q)} (${n.quest || 'не выбран'})`);
    const e = exits(q, n);
    if (e.length) o.push('Дальше:', ...e.map(m => `- пункт ${no(m)}, ${KINDS[m.kind].toLowerCase()}: ${nameOf(m, q)}`));
  }
  const bad = checks(q);
  if (bad.length) o.push('', '## Что автор не закончил', ...bad.map(([id, t]) => `- Пункт ${no(all.find(n => n.id === id))}: ${t}`));
  if (q.agent?.text) o.push('', '## Прошлый ответ агента', q.agent.text);
  return o.join('\n') + '\n';
}
function allText() {
  const a = list().sort((x, y) => (y.status === 'ready') - (x.status === 'ready') || x.name.localeCompare(y.name, 'ru'));
  return '<!-- Файл собирает вкладка «Квесты» в engine/docs/materials/index.html. Руками не править. -->\n' + RULES + '\n# Список квестов\n'
    + (a.map(q => `- ${q.name}: ${STATUS[q.status]}${q.agent?.inGame ? ', уже в игре' + (q.updated > q.agent.at ? ', но автор изменил его позже' : '') : ''}. Место: ${q.place || 'не привязан'}`).join('\n') || 'Пока пусто.') + '\n\n' + a.map(questText).join('\n---\n\n');
}

/* ---------- раскладка ---------- */
const boxH = n => document.querySelector(`.qnode[data-qn="${n.id}"]`)?.offsetHeight || 74;
function layout(q) {
  const depth = new Map(), path = new Set();
  const walk = (n, d) => { if (path.has(n) || (depth.get(n) ?? -1) >= d) return; depth.set(n, d); path.add(n); exits(q, n).forEach(m => walk(m, d + 1)); path.delete(n) };
  walk(q.nodes[0], 0);
  const deep = Math.max(...depth.values());
  q.nodes.forEach(n => { if (!depth.has(n)) depth.set(n, deep + 1) });
  let y = 0; const gap = W + 34;
  for (let d = 0; d <= deep + 1; d++) {
    const row = q.nodes.filter(n => depth.get(n) === d); if (!row.length) continue;
    const want = new Map(row.map(n => {
      const xs = q.nodes.filter(p => p.to?.includes(n.id) && depth.get(p) < d).map(p => { const kids = exits(q, p).filter(k => depth.get(k) === d); return p.x + (kids.indexOf(n) - (kids.length - 1) / 2) * gap });
      return [n, xs.length ? xs.reduce((a, b) => a + b) / xs.length : d ? n.x : 0];
    }));
    row.sort((a, b) => want.get(a) - want.get(b));
    let x = -1e9; const at = row.map(n => x = Math.max(want.get(n), x + gap));
    const shift = row.reduce((s, n, i) => s + at[i] - want.get(n), 0) / row.length;
    row.forEach((n, i) => { n.x = Math.round(at[i] - shift); n.y = y });
    y += Math.max(...row.map(boxH)) + 64;
  }
}
function free(q, n) { while (q.nodes.some(m => m !== n && Math.abs(m.x - n.x) < W + 14 && Math.abs(m.y - n.y) < 90)) n.x += W + 34 }

/* ---------- действия ---------- */
function create(name, where, main) {
  const id = uid('quest_'), n = (kind, title, to = [], more = {}) => ({id: uid('n_'), kind, title, to, x: 0, y: 0, ...more});
  const nodes = [n('start', '', [], {how: HOW[0]}), n('choice', 'Вариант 1'), n('choice', 'Вариант 2')];
  if (!main) { const end = n('end', 'Герой отказался', [], {result: 'refuse'}); nodes.push(n('choice', 'Отказаться', [end.id]), end) }
  nodes[0].to = nodes.filter(x => x.kind === 'choice').map(x => x.id);
  nodes.forEach((x, i) => x.x = i);
  db[id] = {id, name, place: where, kind: main ? 'main' : 'side', status: 'idea', idea: '', note: '', auto: true, created: now(), updated: now(), nodes};
  keep(); openQuest(id);
}
function openQuest(id) { cur = id; sel = id ? db[id].nodes[0].id : null; play = null; undo = []; redo = []; mount(); if (id) { if (Q().auto) { layout(Q()); drawGraph() } start() } }
function add(from, kind, at) {
  snap(); const q = Q(), kids = exits(q, from);
  const n = {id: uid('n_'), kind, title: '', to: [], x: at ? at.x : kids.length ? kids.at(-1).x + W + 34 : from.x, y: at ? at.y : from.y + boxH(from) + 64};
  if (kind === 'end') n.result = 'win';
  if (kind === 'quest') n.pass = 'open';
  if (!at) free(q, n); else q.auto = false;
  q.nodes.push(n); from.to.push(n.id); sel = n.id;
  touch(); drawAll(); if (q.auto) { layout(q); drawGraph() }
  show(n); $z('.qpanel [data-qf]')?.focus();
}
function link(a, b) {
  if (a === b || last(a) || b.kind === 'start') return;
  snap(); a.to = a.to.includes(b.id) ? a.to.filter(x => x !== b.id) : [...a.to, b.id];
  if (Q().auto) layout(Q()); touch(); drawAll();
}
function remove(n) {
  if (n.kind === 'start') return;
  snap(); const q = Q(); q.nodes = q.nodes.filter(m => m !== n); q.nodes.forEach(m => m.to = m.to.filter(x => x !== n.id));
  sel = null; if (q.auto) layout(q); touch(); drawAll();
}

/* ---------- вид ---------- */
const $z = s => document.querySelector('.qz ' + s);
const btn = (a, t, more = '') => `<button data-qa="${a}" ${more}>${t}</button>`;
const opts = (o, v) => (Array.isArray(o) ? o.map(x => [x, x]) : Object.entries(o)).map(([k, t]) => `<option value="${esc(k)}" ${k === v ? 'selected' : ''}>${esc(t)}</option>`).join('');
const placeInput = (id, v, more = '') => `<input id="${id}" list="qplaces" value="${esc(v)}" placeholder="Можно не указывать" ${more}><datalist id="qplaces">${[...new Set([...PLACES, ...MORE_PLACES, ...list().map(q => q.place).filter(Boolean)])].map(p => `<option value="${esc(p)}">`).join('')}</datalist>`;

function listView() {
  const all = trash ? Object.values(db).filter(q => q.deleted) : list();
  const names = [...new Set([...PLACES, ...list().map(q => q.place).filter(Boolean)])];
  const gone = Object.values(db).filter(q => q.deleted).length;
  return `<form class="card qnew"><h2>Создать квест</h2><div class="qline">
    <label>Название<input id="qname" required maxlength="120" autocomplete="off"></label>
    <label>Место${placeInput('qplace', place && place !== '-' ? place : '')}</label>
    <label class="qcheck"><input type="checkbox" id="qmain"> Главный сюжет</label><button class="on">Создать квест</button></div></form>
    <div class="row"><input type="search" id="qfind" value="${esc(find)}" placeholder="Найти квест" aria-label="Найти квест">${btn('copyready', 'Скопировать готовые для агента', all.some(q => q.status === 'ready') && !trash ? '' : 'disabled')}${gone || trash ? btn('trash', trash ? 'К квестам' : `Корзина (${gone})`) : ''}</div>
    ${trash ? '' : `<div class="row">${[['', 'Все места'], ...names.map(n => [n, n]), ['-', 'Без места']].map(([k, t]) => `<button data-qp="${esc(k)}" class="${k === place ? 'on' : ''}" aria-pressed="${k === place}">${esc(t)} <span class="n">${k === '' ? all.length : all.filter(q => (q.place || '-') === k).length}</span></button>`).join('')}</div>`}
    <div id="qlist">${cards()}</div>`;
}
function cards() {
  const w = find.toLowerCase();
  const all = Object.values(db).filter(q => !!q.deleted === trash && (trash || !place || (q.place || '-') === place) && (!w || (q.name + ' ' + q.place + ' ' + q.idea + ' ' + q.nodes.map(n => [n.title, n.who, n.where, n.text].join(' ')).join(' ')).toLowerCase().includes(w)));
  if (!all.length) return `<p class="mute">${trash ? 'Корзина пуста.' : list().length ? 'Ничего не нашлось.' : 'Квестов пока нет. Введите название выше и нажмите «Создать квест».'}</p>`;
  const groups = {}; all.sort((a, b) => a.name.localeCompare(b.name, 'ru')).forEach(q => (groups[q.place || 'Без места'] ||= []).push(q));
  return Object.keys(groups).sort((a, b) => (a === 'Без места') - (b === 'Без места') || a.localeCompare(b, 'ru')).map(g => `<h2>${esc(g)}</h2><div class="cats">${groups[g].map(q => {
    const bad = checks(q).length, to = leadsTo(q);
    return trash ? `<div class="card"><h4>${esc(q.name)}</h4>${btn('restore', 'Вернуть', `data-qid="${q.id}"`)}</div>`
      : `<button class="cat" data-qopen="${q.id}"><b>${esc(q.name)}</b><span class="st ${q.status === 'ready' ? '' : 'todo'}">${STATUS[q.status]}</span>${agentMark(q)}${q.kind === 'main' ? '<span>Главный сюжет</span>' : ''}${q.nodes[0].who ? `<span class="mute">${esc(q.nodes[0].who)}</span>` : ''}${to.length ? `<span class="mute">Ведёт в: ${esc(to.map(x => x.name).join(', '))}</span>` : ''}<span class="mute">${bad ? 'Осталось доделать: ' + bad : 'Схема закончена'}</span></button>`;
  }).join('')}</div>`).join('');
}
const agentMark = q => q.agent?.inGame ? `<span class="done">${q.updated > q.agent.at ? 'В игре, но вы меняли его позже' : 'В игре'}</span>` : q.agent?.text ? '<span class="done">Агент ответил</span>' : '';

const editView = () => `<div class="row">${btn('list', '← Все квесты')}<h2 class="qtitle"></h2>
  ${btn('play', 'Пройти', 'aria-pressed="false"')}${btn('undo', 'Отменить')}${btn('redo', 'Вернуть')}${btn('tidy', 'Разложить ровно')}${btn('out', '−', 'aria-label="Отдалить"')}${btn('in', '+', 'aria-label="Приблизить"')}${btn('fit', 'Вся схема')}${btn('copy', 'Скопировать для агента', 'class="on"')}</div>
  <div class="qwork"><div class="qcanvas"><div class="qin"><svg><defs><marker id="qarr" viewBox="0 0 8 8" refX="7" refY="4" markerUnits="userSpaceOnUse" markerWidth="11" markerHeight="11" orient="auto"><path d="M0 0L8 4L0 8z"/></marker></defs><g></g><path class="qtmp"/></svg><div class="qnodes"></div></div></div><aside class="qpanel"></aside></div>`;

function drawGraph() {
  const q = Q(); if (!q || !$z('.qnodes')) return;
  const bad = new Set(checks(q).map(c => c[0])), focus = document.activeElement?.dataset?.qn;
  $z('.qnodes').innerHTML = q.nodes.map(n => `<div class="qnode k-${n.kind} ${n.kind === 'end' ? 'r-' + n.result : ''} ${n.id === sel ? 'sel' : ''} ${play?.includes(n.id) ? 'way' : ''}" tabindex="0" role="button" data-qn="${n.id}" style="left:${n.x}px;top:${n.y}px">
    <small>${KINDS[n.kind]}${n.kind === 'end' ? ': ' + (n.result === 'none' ? 'обрыв' : RESULT[n.result]?.toLowerCase()) : ''}${bad.has(n.id) ? ' <i title="Есть что доделать">●</i>' : ''}</small><b>${esc(nameOf(n))}</b>${n.kind === 'start' && (q.place || n.who) ? `<span>${esc([q.place, n.who].filter(Boolean).join(', '))}</span>` : ''}${n.text && (n.title || n.kind === 'start') ? `<span>${esc(n.text.slice(0, 70))}${n.text.length > 70 ? '…' : ''}</span>` : ''}${n.effect ? `<span class="ef">Последствия: ${esc(n.effect.slice(0, 50))}${n.effect.length > 50 ? '…' : ''}</span>` : ''}
    ${last(n) ? '' : '<em class="qdot" title="Потяните к другому пункту или на пустое место"></em>'}</div>`).join('');
  if (focus) $z(`[data-qn="${focus}"]`)?.focus({preventScroll: true});
  drawEdges(); $z('.qtitle').textContent = q.name;
  $z('[data-qa=undo]').disabled = play || !undo.length; $z('[data-qa=tidy]').disabled = !!play; $z('[data-qa=redo]').disabled = play || !redo.length;
  const p = $z('[data-qa=play]'); p.textContent = play ? 'Закончить прохождение' : 'Пройти'; p.setAttribute('aria-pressed', !!play);
}
const curve = (x1, y1, x2, y2) => { const d = Math.max(30, Math.abs(y2 - y1) / 2); return `M${x1} ${y1}C${x1} ${y1 + d} ${x2} ${y2 - d} ${x2} ${y2}` };
// Линия, которой мешает чужая карточка, обходит её сбоку.
function route(q, a, b) {
  const x1 = a.x + W / 2, y1 = a.y + boxH(a), x2 = b.x + W / 2, y2 = b.y - 2, d = Math.max(30, Math.abs(y2 - y1) / 2);
  const at = t => { const u = 1 - t; return [u * u * u * x1 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x2, u * u * u * y1 + 3 * u * u * t * (y1 + d) + 3 * u * t * t * (y2 - d) + t * t * t * y2] };
  const inside = (n, x, y) => n !== a && n !== b && x > n.x - 6 && x < n.x + W + 6 && y > n.y && y < n.y + boxH(n);
  for (let t = .05; y2 > y1 && t < 1; t += .05) {
    const [x, y] = at(t), n = q.nodes.find(m => inside(m, x, y)); if (!n) continue;
    const my = n.y + boxH(n) / 2, side = [n.x - 17, n.x + W + 17].sort((p, r) => Math.abs(p - x) - Math.abs(r - x)).find(p => !q.nodes.some(m => inside(m, p, my)));
    if (side !== undefined) return `${curve(x1, y1, side, my - boxH(n) / 2)}V${n.y + boxH(n)}${curve(side, n.y + boxH(n), x2, y2).replace(/^M[^C]*/, '')}`;
  }
  return curve(x1, y1, x2, y2);
}
function drawEdges() {
  const q = Q();
  $z('svg g').innerHTML = q.nodes.flatMap(n => exits(q, n).map(m => { const i = play ? play.indexOf(n.id) : -1; return `<path class="${n.id === sel || m.id === sel ? 'near' : ''} ${i >= 0 && play.some((p, k) => p === n.id && play[k + 1] === m.id) ? 'way' : ''}" marker-end="url(#qarr)" d="${route(q, n, m)}"/>` })).join('');
}
function control([k, label, type, hint], o, own = 'node') {
  const a = `data-qf="${k}" data-qo="${own}"`, v = o[k] ?? '';
  const c = type === 'line' ? `<input ${a} value="${esc(v)}" placeholder="${esc(hint)}">`
    : type === 'area' || type === 'big' ? `<textarea ${a} rows="${type === 'big' ? 6 : 2}" placeholder="${esc(hint)}">${esc(v)}</textarea>`
    : type === 'quest' ? `<select ${a}><option value="">Выберите</option>${list().filter(q => q.id !== cur).map(q => `<option value="${q.id}" ${q.id === v ? 'selected' : ''}>${esc(q.name)}</option>`).join('')}</select>`
    : `<select ${a}>${opts(type, v)}</select>`;
  return `<label>${label}${c}</label>`;
}
function drawPanel() {
  const p = $z('.qpanel'); if (!p) return; const q = Q();
  if (play) { p.innerHTML = playView(q); return }
  const n = node(sel);
  p.innerHTML = `<div class="row">${btn('about', 'О квесте', n ? '' : 'class="on"')}${n ? `<button class="on">${KINDS[n.kind]}</button>` : ''}</div>` + (n ? nodePanel(q, n) : questPanel(q));
}
function nodePanel(q, n) {
  const to = exits(q, n), can = q.nodes.filter(m => m !== n && m.kind !== 'start' && !n.to.includes(m.id));
  return `${n.kind === 'start' ? '' : `<label>Вид пункта<select data-qkind>${opts(Object.fromEntries(Object.entries(KINDS).filter(([k]) => k !== 'start' && (!last({kind: k}) || !to.length || k === n.kind))), n.kind)}</select></label>`}
    ${FIELDS[n.kind].map(f => control(f, n)).join('')}
    ${n.kind === 'quest' && db[n.quest] ? btn('goto', 'Открыть этот квест') : ''}
    ${last(n) ? '' : `<h3>Куда ведёт</h3>${to.map(m => `<div class="qexit"><a class="l" role="button" tabindex="0" data-qgo="${m.id}">${KINDS[m.kind]}: ${esc(nameOf(m))}</a><button data-qcut="${m.id}" aria-label="Убрать связь">×</button></div>`).join('') || '<p class="mute">Пока никуда.</p>'}
    <div class="row">${['choice', 'scene', 'task', 'end', 'quest'].map(k => `<button data-qadd="${k}">+ ${KINDS[k]}</button>`).join('')}</div>
    ${can.length ? `<label>Привести к готовому пункту<select data-qlink><option value="">Выберите</option>${can.map(m => `<option value="${m.id}">${KINDS[m.kind]}: ${esc(nameOf(m))}</option>`).join('')}</select></label>` : ''}`}
    <div class="qbad"></div>${n.kind === 'start' ? '' : `<div class="row">${btn('del', 'Удалить пункт')}</div>`}`;
}
function questPanel(q) {
  const to = leadsTo(q), from = cameFrom(q), lk = a => a.map(x => `<a class="l" role="button" tabindex="0" data-qopen="${x.id}">${esc(x.name)}</a>`).join(', ');
  return `<label>Название<input data-qf="name" data-qo="quest" maxlength="120" value="${esc(q.name)}"></label><label>Место${placeInput('qpl', q.place, 'data-qf="place" data-qo="quest"')}</label>
    ${control(['kind', 'Вид квеста', {side: 'Необязательный, можно отказаться', main: 'Главный сюжет, отказаться нельзя'}], q, 'quest')}
    ${control(['status', 'Статус', STATUS], q, 'quest')}
    ${control(['idea', 'О чём квест', 'big', 'Замысел в нескольких словах'], q, 'quest')}
    ${control(['note', 'Указания агенту ко всему квесту', 'big', 'Настроение, запреты, что придумать самому'], q, 'quest')}
    ${to.length ? `<p>Ведёт в: ${lk(to)}</p>` : ''}${from.length ? `<p>Сюда приводят: ${lk(from)}</p>` : ''}
    ${q.agent?.text || q.agent?.inGame ? `<h3>Ответ агента</h3><p>${agentMark(q)}</p><pre>${esc(q.agent.text || '')}</pre>` : ''}
    <div class="qbad"></div><div class="row">${btn('drop', 'Убрать квест в корзину')}</div>`;
}
function drawBad() {
  const b = $z('.qbad'); if (!b) return;
  const a = checks(Q()).filter(c => !sel || c[0] === sel);
  b.innerHTML = a.length ? `<h3>Осталось доделать</h3><ul>${a.map(([id, t]) => `<li>${sel ? esc(t) : `<a class="l" role="button" tabindex="0" data-qgo="${id}">${esc(nameOf(node(id)))}</a>: ${esc(t)}`}</li>`).join('')}</ul>` : sel ? '' : '<p class="done">Схема закончена: все ветки куда-то ведут.</p>';
}
function playView(q) {
  const n = node(play.at(-1)), to = exits(q, n);
  return `<h3>${KINDS[n.kind]}${n.where ? ', ' + esc(n.where) : ''}</h3><h2>${esc(nameOf(n))}</h2>${n.who ? `<p class="mute">${esc(n.who)}</p>` : ''}<p class="qsay">${esc(n.text || (n.kind === 'quest' ? PASS[n.pass] : 'Текст не написан'))}</p>
    ${n.effect ? `<p><b>Последствия:</b> ${esc(n.effect)}</p>` : ''}${n.reward ? `<p><b>Награда:</b> ${esc(n.reward)}</p>` : ''}${n.kind === 'end' ? `<p class="done">${RESULT[n.result]}</p>` : ''}
    <div class="qways">${to.map(m => `<button data-qstep="${m.id}">${esc(m.kind === 'choice' ? m.text || nameOf(m) : 'Дальше: ' + nameOf(m))}${m.need ? `<br><small>Доступно: ${esc(m.need)}</small>` : ''}</button>`).join('')}</div>
    ${!to.length && !last(n) ? '<p class="mute">Дальше ветка не написана.</p>' : ''}<div class="row">${btn('back', 'Шаг назад', play.length < 2 ? 'disabled' : '')}${btn('again', 'С начала')}${btn('edit', 'Править этот пункт')}</div>`;
}
function drawAll() { if (play && !play.every(node)) play = null; if (cur) { drawGraph(); drawPanel(); drawBad() } else if ($z('#qlist')) $z('#qlist').innerHTML = cards() }
function status() {
  const s = $z('.qsave'); if (!s) return;
  s.innerHTML = `<span class="${granted ? 'done' : 'mute'}">${esc(fileMsg || (granted ? 'Сохраняется в проект' : 'Новые правки хранятся только в этом браузере, агенты их не видят'))}</span>${granted ? '' : btn('save', window.showDirectoryPicker ? 'Сохранять в проект' : 'Скачать файлы квестов')}${granted || dir || !window.showDirectoryPicker ? '' : `<span class="mute">Один раз выберите папку <code>${FOLDER}</code></span>`}`;
}
function mount() {
  const z = document.querySelector('.qz'); if (!z) return;
  if (cur && !Q()) cur = null;
  z.innerHTML = '<div class="row qsave"></div>' + (cur ? editView() : listView());
  status(); if (cur) { drawAll(); place_() }
}
/* ---------- холст ---------- */
function place_() { const i = $z('.qin'); if (i) i.style.transform = `translate(${view.x}px,${view.y}px) scale(${view.k})` }
function fit() {
  const c = $z('.qcanvas'), a = Q().nodes; if (!c) return;
  const x0 = Math.min(...a.map(n => n.x)), y0 = Math.min(...a.map(n => n.y)), x1 = Math.max(...a.map(n => n.x + W)), y1 = Math.max(...a.map(n => n.y + boxH(n)));
  const k = Math.max(.08, Math.min(1, (c.clientWidth - 40) / (x1 - x0), (c.clientHeight - 40) / (y1 - y0)));
  view = {k, x: (c.clientWidth - (x1 - x0) * k) / 2 - x0 * k, y: Math.max(20, (c.clientHeight - (y1 - y0) * k) / 2) - y0 * k}; place_();
}
// Большой квест открываем читаемо, с начала; целиком его показывает «Вся схема».
function start() { fit(); const c = $z('.qcanvas'), n = Q().nodes[0]; if (c && view.k < .6) { view = {k: .85, x: c.clientWidth / 2 - (n.x + W / 2) * .85, y: 20 - n.y * .85}; place_() } }
function show(n) {
  const c = $z('.qcanvas'), x = n.x * view.k + view.x, y = n.y * view.k + view.y, w = W * view.k, h = (boxH(n) + 20) * view.k;
  if (x < 10) view.x += 10 - x; else if (x + w > c.clientWidth - 10) view.x -= x + w - c.clientWidth + 10;
  if (y < 10) view.y += 10 - y; else if (y + h > c.clientHeight - 10) view.y -= y + h - c.clientHeight + 10;
  place_();
}
function zoom(f, cx, cy) {
  const c = $z('.qcanvas'); cx ??= c.clientWidth / 2; cy ??= c.clientHeight / 2;
  const k = Math.max(.08, Math.min(2, view.k * f)); view.x = cx - (cx - view.x) * k / view.k; view.y = cy - (cy - view.y) * k / view.k; view.k = k; place_();
}
function pick(id) { sel = id; drawAll(); if (id) show(node(id)) }
let drag = null;
const world = e => { const r = $z('.qcanvas').getBoundingClientRect(); return {x: (e.clientX - r.left - view.x) / view.k, y: (e.clientY - r.top - view.y) / view.k} };
document.addEventListener('pointerdown', e => {
  const c = e.target.closest?.('.qcanvas'); if (!c || e.button) return;
  const el = e.target.closest('.qnode'), n = el && node(el.dataset.qn);
  drag = {mode: e.target.closest('.qdot') && !play ? 'link' : n ? 'node' : 'pan', n, sx: e.clientX, sy: e.clientY, ox: n ? n.x : view.x, oy: n ? n.y : view.y, moved: false};
  c.setPointerCapture(e.pointerId);
});
document.addEventListener('pointermove', e => {
  if (!drag) return; const dx = e.clientX - drag.sx, dy = e.clientY - drag.sy;
  if (!drag.moved && Math.hypot(dx, dy) < 5) return;
  if (!drag.moved && drag.mode === 'node' && !play) { snap(); Q().auto = false }
  drag.moved = true;
  if (drag.mode === 'pan') { view.x = drag.ox + dx; view.y = drag.oy + dy; place_() }
  else if (drag.mode === 'link') { const p = world(e); $z('.qtmp').setAttribute('d', curve(drag.n.x + W / 2, drag.n.y + boxH(drag.n), p.x, p.y)) }
  else if (!play) { drag.n.x = Math.round(drag.ox + dx / view.k); drag.n.y = Math.round(drag.oy + dy / view.k); const el = $z(`[data-qn="${drag.n.id}"]`); el.style.left = drag.n.x + 'px'; el.style.top = drag.n.y + 'px'; drawEdges() }
});
document.addEventListener('pointerup', e => {
  if (!drag) return; const d = drag; drag = null; $z('.qtmp')?.removeAttribute('d');
  if (!d.moved) { if (play) return; if (d.n) { pick(d.n.id); $z(`[data-qn="${d.n.id}"]`)?.focus({preventScroll: true}) } else pick(null); return }
  if (d.mode === 'node' && !play) { touch(); drawGraph() }
  if (d.mode === 'link') {
    const under = document.elementFromPoint(e.clientX, e.clientY), t = under?.closest('.qnode');
    if (t) { if (!d.n.to.includes(t.dataset.qn)) link(d.n, node(t.dataset.qn)) }
    else if (under?.closest('.qcanvas')) { const p = world(e); add(d.n, NEXT[d.n.kind], {x: Math.round(p.x - W / 2), y: Math.round(p.y)}) }
  }
});
document.addEventListener('pointercancel', () => { if (drag) { drag = null; $z('.qtmp')?.removeAttribute('d'); drawAll() } });
document.addEventListener('wheel', e => { const c = e.target.closest?.('.qcanvas'); if (!c) return; e.preventDefault(); const r = c.getBoundingClientRect(); zoom(Math.exp(-e.deltaY * .0012), e.clientX - r.left, e.clientY - r.top) }, {passive: false});

/* ---------- кнопки и поля ---------- */
const ACT = {
  list: () => openQuest(null), trash: () => { trash = !trash; mount() }, save: connect,
  undo: () => step(undo, redo), redo: () => step(redo, undo), fit, in: () => zoom(1.25), out: () => zoom(.8),
  tidy: () => { snap(); Q().auto = true; layout(Q()); touch(); drawGraph(); fit() },
  about: () => pick(null), del: () => remove(node(sel)), goto: () => openQuest(node(sel).quest),
  copy: b => copy(RULES + '\n' + questText(Q()), b), copyready: b => copy(RULES + '\n' + list().filter(q => q.status === 'ready').map(questText).join('\n---\n\n'), b),
  drop: () => { Q().deleted = true; touch(); openQuest(null) },
  restore: b => { const q = db[b.dataset.qid]; q.deleted = false; q.updated = now(); keep(); if (!Object.values(db).some(x => x.deleted)) trash = false; mount() },
  play: () => { play = play ? null : [Q().nodes[0].id]; drawAll() }, back: () => { play.pop(); drawAll(); show(node(play.at(-1))) }, again: () => { play = [Q().nodes[0].id]; drawAll(); show(node(play[0])) },
  edit: () => { sel = play.at(-1); play = null; drawAll() },
};
document.addEventListener('click', e => {
  if (!e.target.closest('.qz')) return; const el = a => e.target.closest(`[data-${a}]`);
  let b;
  if (b = el('qa')) ACT[b.dataset.qa](b);
  else if (b = el('qopen')) openQuest(b.dataset.qopen);
  else if (b = el('qp')) { place = b.dataset.qp; mount(); document.querySelector(`[data-qp="${CSS.escape(place)}"]`)?.focus() }
  else if (b = el('qgo')) pick(b.dataset.qgo);
  else if (b = el('qcut')) link(node(sel), node(b.dataset.qcut));
  else if (b = el('qadd')) add(node(sel), b.dataset.qadd);
  else if (b = el('qstep')) { play.push(b.dataset.qstep); drawAll(); show(node(b.dataset.qstep)); $z('.qways button')?.focus() }
});
document.addEventListener('submit', e => { if (!e.target.matches('.qnew')) return; e.preventDefault(); const name = $z('#qname').value.trim(); if (name) create(name, $z('#qplace').value.trim(), $z('#qmain').checked) });
document.addEventListener('focusin', () => typed = null);
document.addEventListener('input', e => {
  const t = e.target; if (!t.closest?.('.qz')) return;
  if (t.id === 'qfind') { find = t.value; $z('#qlist').innerHTML = cards(); return }
  const k = t.dataset.qf; if (!k) return;
  if (typed !== t) { snap(); typed = t }
  const o = t.dataset.qo === 'quest' ? Q() : node(sel);
  if (k === 'name' && !t.value.trim()) return;
  o[k] = t.value; touch(); drawGraph(); drawBad();
});
document.addEventListener('change', e => {
  const t = e.target; if (!t.closest?.('.qz')) return;
  if (t.dataset.qf === 'name' && !t.value.trim()) t.value = Q().name;
  if (t.dataset.qf === 'quest') drawAll();
  if ('qlink' in t.dataset && t.value) link(node(sel), node(t.value));
  if ('qkind' in t.dataset) { snap(); const n = node(sel); n.kind = t.value; if (t.value === 'end') n.result ||= 'win'; if (t.value === 'quest') n.pass ||= 'open'; touch(); drawAll() }
});
document.addEventListener('keydown', e => {
  if (!e.target.closest?.('.qz') && !(cur && e.target === document.body && $z('.qcanvas'))) return;
  const text = e.target.matches('input,textarea,select');
  if (e.key === 'Enter' && e.target.matches('a[role=button]')) { e.target.click(); return }
  if (!cur || text) return;
  if ((e.key === 'Enter' || e.key === ' ') && e.target.dataset.qn && !play) { e.preventDefault(); pick(e.target.dataset.qn) }
  if (e.key === 'Delete' && !play && e.target.dataset.qn) remove(node(e.target.dataset.qn));
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyZ' && !play) { e.preventDefault(); e.shiftKey ? ACT.redo() : ACT.undo() }
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyY' && !play) { e.preventDefault(); ACT.redo() }
});
window.addEventListener('storage', e => { if (e.key === KEY && merge(local()) && !document.activeElement?.closest?.('.qpanel')) drawAll() });

/* ---------- подключение к странице ---------- */
document.head.insertAdjacentHTML('beforeend', `<style>
main:has(.qz){max-width:none}.qz h2{margin:4px 0}.qz label{display:block;font-size:13px;color:var(--mute);margin:8px 0}.qz label input:not([type=checkbox]),.qz label select,.qz textarea{display:block;width:100%;margin-top:2px;color:var(--ink);font-size:15px}
.qz textarea{font:15px/1.45 inherit;font-family:inherit;color:var(--ink);background:var(--card);border:1px solid var(--line);border-radius:8px;padding:6px 10px;resize:vertical;field-sizing:content;max-height:50vh}.qz textarea[rows="6"]{min-height:120px}.qz{color-scheme:light dark}
.qz button:disabled{opacity:.45;cursor:default}.qz :focus-visible{outline:2px solid var(--acc);outline-offset:2px}
.qline{display:flex;flex-wrap:wrap;gap:12px;align-items:end}.qline label{flex:1 1 220px;margin:0}.qline .qcheck{flex:0 0 auto;padding:7px 0;color:var(--ink);font-size:15px}
.qtitle{flex:1 1 160px;min-width:0;overflow-wrap:anywhere}
.qwork{display:grid;grid-template-columns:minmax(0,1fr) 360px;gap:12px;height:max(480px,calc(100vh - 275px))}
.qcanvas{position:relative;overflow:hidden;border:1px solid var(--line);border-radius:10px;background:var(--card);touch-action:none;cursor:grab;user-select:none}
.qin{position:absolute;left:0;top:0;transform-origin:0 0}.qin svg{position:absolute;left:0;top:0;width:1px;height:1px;overflow:visible;pointer-events:none}
.qin path{fill:none;stroke:var(--mute);stroke-width:1.5}.qin marker path{fill:var(--mute);stroke:none}.qin path.near{stroke:var(--acc);stroke-width:2.5}.qin path.way{stroke:var(--ok);stroke-width:4}
.qnode{position:absolute;width:${W}px;min-height:60px;padding:9px 14px 12px;border:1.5px solid var(--mute);border-radius:12px;background:var(--bg);cursor:pointer;font-size:13px;line-height:1.3;overflow-wrap:anywhere}
.qnode small{display:block;color:var(--mute);font-size:12px}.qnode small i{color:var(--acc);font-style:normal}.qnode b{display:block;font:600 15px/1.25 Georgia,serif}.qnode span{display:block;margin-top:3px;color:var(--mute)}.qnode .ef{color:var(--acc)}
.k-start{border-width:3px;border-color:var(--acc)}.k-choice{border-radius:30px;border-color:var(--acc);background:var(--accbg)}.k-choice small,.k-choice span{color:var(--ink)}.k-task{border-style:dashed}.k-end{border-color:var(--ok);border-width:3px;border-radius:30px}.r-refuse,.r-none{border-color:var(--mute)}.r-fail{border-color:var(--acc)}.k-quest{border-style:double;border-width:5px}
.qnode.sel{box-shadow:0 0 0 3px var(--acc)}.qnode.way{box-shadow:0 0 0 3px var(--ok)}
.qdot{position:absolute;left:50%;bottom:-10px;width:18px;height:18px;margin-left:-9px;border-radius:50%;background:var(--acc);border:3px solid var(--card);cursor:crosshair}
.qpanel{overflow:auto;border:1px solid var(--line);border-radius:10px;background:var(--bg);padding:4px 14px 14px}.qpanel ul{padding-left:18px;margin:4px 0}
.qexit{display:flex;justify-content:space-between;gap:8px;align-items:center;margin:4px 0}.qexit button{padding:2px 9px}.qsay{white-space:pre-wrap}.qways{display:grid;gap:6px}.qways button{text-align:left}
@media(max-width:900px){.qwork{grid-template-columns:minmax(0,1fr);height:auto}.qcanvas{height:60vh}.qpanel{overflow:visible}}
</style>`);
merge(local()); merge(window.THEEND_QUESTS);
TABS.quest = 'Квесты';
VIEW.quest = () => { queueMicrotask(() => { mount(); if (cur) start() }); return '<div class="qz"></div>' };
if (location.hash === '#quests') tab = 'quest';
document.addEventListener('click', e => { const b = e.target.closest('[data-tab]'); if (b) history.replaceState(null, '', b.dataset.tab === 'quest' ? '#quests' : location.pathname + location.search) });
render();
if (window.showDirectoryPicker) store('readonly', s => s.get('dir')).then(async h => {
  if (!h) return; dir = h; granted = await h.queryPermission({mode: 'readwrite'}) === 'granted'; if (granted) writeFiles(); else status();
}).catch(() => {});
})();
