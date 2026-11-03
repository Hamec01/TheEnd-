# 04. Контракты, примеры переноса и авторских сценариев

Примеры ниже — **спецификация**, не готовые endpoints/классы проекта. Не копировать их в production без schema generation, validation и тестов. Они показывают агенту границу между UI и движком.

## 1. Один источник схем

Проектное решение R01: versioned JSON Schema как источник transport/authoring DTO, из него генерируются TS types/validators и C# DTO/converters. Поддерживаемое подмножество схем фиксируется; discriminated unions и nullable/required поля обязательно проверяются round trip fixtures. Не поддерживаемый генератором узел — ошибка сборки, а не `any`/`object` по умолчанию.

Domain classes могут отличаться от DTO; явный mapper выполняет смысловую валидацию. Form metadata (русские подписи, units, tooltip, reference picker) и capabilities ссылаются на schema IDs. Один источник не означает, что все сложные UI формы генерируются автоматически: удобные существующие формы сохраняются.

Пример целевого расположения:

```text
engine/schemas/v1/                # контрактные исходники
engine/src/TheEnd.Contracts/Generated/
apps/frontend/src/engine/generated/
engine/content/...               # реализации compiler/validators, не схемы в JSX
engine/tests/fixtures/contracts/
```

При R01 агент выбирает/проверяет конкретный generator и документирует воспроизводимую команду. Пока этого нет, три вручную поддерживаемые копии одного enum не считаются контрактной основой.

## 2. Как переносить enum

### 2.1 Значение сохраняет смысл

Реальный старый тип в `apps/frontend/src/types/quest.ts`:

```ts
export type QuestRunStatus =
  'not_started' | 'active' | 'completed' | 'failed' | 'abandoned';
```

В C# читаемое имя не должно менять сериализованное значение. Иллюстрация для используемого в репозитории .NET 10:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

public enum QuestRunStatus
{
    [JsonStringEnumMemberName("not_started")] NotStarted,
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("completed")] Completed,
    [JsonStringEnumMemberName("failed")] Failed,
    [JsonStringEnumMemberName("abandoned")] Abandoned
}

// Transport options. Add the converter in the generated contract registration.
var options = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
};
options.Converters.Add(
    new JsonStringEnumConverter<QuestRunStatus>(allowIntegerValues: false));
```

Итог wire value — `"not_started"`, не число 0 и не `"NotStarted"`. [System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/customize-properties) поддерживает строковые enum и явные имена. Этот converter сам по себе не гарантирует все ограничения схемы: строгий регистр/набор строк дополнительно проверяет schema validator. Вход `0`, `"typo"`, `null` для required поля отклоняется. `Enum.Parse` без контроля значений не использовать для доверенного состояния.

Тесты: TS fixture каждого значения → C# → JSON → TS; unknown/int/null; отсутствие обязательного поля; stable strings при переименовании C# member. Настройки missing/unmapped не заменяют domain validation; [неизвестные поля](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/missing-members) и [обязательные поля](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/required-properties) контролируются отдельно. Required presence также не означает автоматически non-null или корректный reference.

### 2.2 Смысл меняется — нужен mapping, а не enum rename

Старый `ItemSlot` содержит head, necklace, chest, outerwear, belt, leftHand, rightHand, gloves, legs, boots, ring и другие. Новый профиль чиби отделяет **тип допустимого слота** (`helmet/body/weapon/shield/ring/amulet`) от **конкретного socket ID** (`ring-1`, `ring-2`, … по профилю).

| Старое | Кандидат mapping | Проверка |
| --- | --- | --- |
| head | helmet | Item type подходит, разрешён чиби appearance |
| chest | body | Броня/одежда, ограничения и visuals |
| necklace | amulet | Не менять имя ID предмета только из-за слота |
| leftHand/rightHand | weapon или shield | По типу/хвату/назначению; двуручное не может оставить несовместимый щит |
| ring | ring kind | Instance надевается в выбранный socket; не всегда ring-1 |
| gloves/legs/boots | retired | Архив + отчёт, не скрытая конверсия в body |
| none/quest/misc | non-equippable | Остаётся предметом/составом, но без equipment slot |

Legacy adapter возвращает `Mapped`, `NeedsDecision` или `Retired` с source path; не молча fallback в первый enum. Layout и число ring sockets — data profile; текущая C# enum Ring1–3 не делает три кольца обязательными.

### 2.3 Временные значения и единицы

`durationTurns: 3` нельзя честно заменить на `durationSeconds: 3` без решения дизайна. Converter сохраняет исходную запись в migration report и блокирует активный skill, пока не задан новый duration/periodic profile. UI показывает секунды, units world distance, degrees; runtime может компилировать radians/ticks. Целые количества/валюта не становятся double только потому, что в TS всё `number`.

## 3. Команды редактирования

```json
{
  "protocolVersion": 1,
  "commandId": "cmd-editor-73",
  "projectId": "project-teramor",
  "expectedRevision": 42,
  "type": "editor.movePlacement",
  "payload": {
    "placementId": "place-old-man",
    "spaceId": "world-main",
    "position": { "x": 18.25, "z": 12.6 }
  }
}
```

Ответ содержит commandId, accepted/rejected, resultingRevision, changedRefs, diagnostics. На конфликте revision — отказ без частичного перемещения. Повтор commandId возвращает прежний результат, но не добавляет второе действие Undo. `editor.batch` атомарно меняет дом+portal+anchors; пока не проверены все ссылки, ничего не публикуется.

Для drag UI рисует временный transform, final commit отправляется командой; preview не сохраняет 60 revisions в секунду. Undo/Redo принадлежат editor service. Локальный undo текста textarea до commit остаётся UX формы.

## 4. Игровые команды, ответы и события

```json
{
  "protocolVersion": 1,
  "commandId": "cmd-player-125",
  "sessionId": "session-a",
  "type": "game.interact",
  "payload": {
    "actorId": "actor-player",
    "targetInstanceId": "npc-ruden-instance",
    "interactionId": "shop"
  }
}
```

Клиент не присылает количество выдаваемого золота, истинную позицию после телепорта, HP результата или dt. Runtime проверяет actor ownership, жив/занят/режим, capability, дистанцию/line-of-sight, target existence и текущие условия. Если далеко — создаёт approach order, открывает UI только после подтверждённого прибытия. NPC мог уйти; приказ следует его реальному state/stand anchor.

Пример отказа:

```json
{
  "commandId": "cmd-player-126",
  "accepted": false,
  "code": "recipe.materials_missing",
  "messageKey": "craft.materialsMissing",
  "details": [{ "definitionId": "mat-zeptrite-ingot", "required": 3, "available": 2 }],
  "serverTick": 1280
}
```

Локализованный UI показывает недостающий материал, а не stack trace. Для runtime не использовать expected global world revision каждого тика — он устаревает от движения любого NPC. Inventory/shop/craft операции используют revisions затронутых контейнеров/quote, gameplay commands — session tick/sequence в нужном протоколе.

Команда покупки содержит shop instance, quote ID, item/quantity и command ID. Проверки+списание денег+уменьшение stock+добавление instance+запись receipt едины. Экономический receipt/dedupe переживает save/reload; переполнение ledger решается checkpoint/compaction, а не бесконечным хранением всех mouse-move.

Подтверждённое событие:

```json
{
  "eventId": "evt-1280-07",
  "tick": 1280,
  "type": "inventory.itemAdded",
  "actorId": "actor-player",
  "transactionId": "tx-purchase-51",
  "payload": {
    "instanceId": "item-instance-9",
    "definitionId": "item-zeptrite-sword",
    "quantity": 1,
    "source": "purchase"
  }
}
```

Квест `craft_item` слушает `craft.completed`, не любую itemAdded; покупка не считается ковкой автоматически. `collect_item` может проверять наличие/получение по explicit policy, `deliver_item` требует transfer transaction. Повторный eventId не двигает objective второй раз.

Handshake возвращает protocol versions, package/schema versions, capabilities с supported nodes/commands. State stream использует sequence + deltas; reconnect требует полного snapshot и продолжает с новым sequence. UI не склеивает несовместимые deltas. Авторское publish не hot-patch-ит текущий бой; новая Play session закрепляется за новым пакетом.

### 4.1 Минимальные группы команд

| Группа | Примеры |
| --- | --- |
| Editor | create/open/save project, set definition, place/transform/group, set shape, paint terrain, undo/redo, validate/publish |
| Movement/combat | moveTo, stopOrder, setCombatMode, attackTarget, aimSkill, confirmCast, cancelCast |
| Interaction | approach/use, chooseDialogue, startEncounter, enterPortal |
| Inventory/economy | split/transfer, equip/unequip, useItem, requestQuote/buy/sell |
| Work sessions | startWork, submitInput, cancelWork, resumeWork; результат считает runtime |
| Progression | inspectSkillAvailability, learnSkill/selectBranch, requestRespec если разрешён правилами |
| Session | pause editor preview, save/load, close; timeStep не доверять UI |

## 5. Definition, placement и instance на примере кузнеца

```text
NpcDefinition "npc-ruden"
  appearance → "look-ruden"
  statsProfile → "villager-craftsman"
  personality → cautious:0.6, discipline:0.8, generosity:0.3
  capabilities
    dialogue → "dialogue-ruden"
    shop → "shop-ruden"
    production → stationProfile:"forge", recipeSet:"village-metalwork"
  behavior → "worker-with-rest"

NpcPlacement "place-ruden"
  definition → "npc-ruden"
  position/space → world-main, (14.2, 9.6)
  homeAnchor/workAnchor/restAnchor → выбранные точки карты

NpcInstance "npc-ruden-instance"
  placement → "place-ruden"
  currentPosition/HP/inventory/currentJob/dialogueSession/worldTime
```

Перенос placement в editor влияет на следующий Play, не тайно телепортирует NPC текущего сохранения. Новый «портной» создаётся тем же набором capabilities с другой recipe set, а не новым if в `VillageSession`.

Trait values выше — пример интерфейса, не утверждённые характеристики. Чтобы trait имел смысл, behavior profile явно использует его в rule; editor показывает эту связь.

## 6. Состав предмета и расчёт

Предложение для первого тестового набора, не утверждённый баланс:

```text
Material: Зептирит
  loreSource: Lore/Заметки Бромбли_ Металлы.docx
  description: по источнику
  properties: hardness/density/forgeability/... с единицами и gameplay ranges

ItemArchetype: короткий меч
  materialSlots: blade(metal), hilt(wood), wrap(leather/cloth)
  statFormulaProfile: sword-v1

Recipe: короткий меч из зептирита
  inputs: слитки + древесина + обмотка + уголь
  binding: слитки→blade, древесина→hilt, обмотка→wrap
  fuel: уголь, consumed, не часть итогового состава
  output: ItemInstance со snapshot реально выбранного состава/качества
```

Пример прозрачной формулы на тестовых параметрах: `damage = round(baseDamage × blade.damageFactor × quality.damageFactor)`. Если base=18, bladeFactor=1.1, qualityFactor=1, результат 20 при определённом округлении. **Это только иллюстрация**, не готовая новая формула всего оружия. Параметры записываются в definition/формульный профиль, а UI получает breakdown от C#.

`Math.Round` C# по умолчанию имеет другое поведение на midpoint, чем распространённое ожидание от `Math.round` TS. Для положительного диапазона можно выбрать explicit AwayFromZero, для отрицательных модификаторов отдельно определить правило. Граничные `.5`, overflow, NaN/infinity и negative quantities — обязательные тесты. Не дублировать расчёт в TS «для сравнения», иначе карточка и бой разойдутся.

Armor, material hardness и процент mitigation разделены: показывать автору итог по выбранной защитной формуле, не назвать hardness=60 «60% защиты». Износ/качество/комплекты и buffs входят в breakdown отдельно.

## 7. Квест без кода: «Меч в колодце»

Авторские действия:

1. В «Предметы» создать quest item «Старый меч», ограничить продажу/выбрасывание по выбранной политике.
2. В карте поставить колодец, задать interaction shape и доступный stand anchor. Добавить interaction «Осмотреть» через form.
3. Создать NPC старика, appearance/character/routine, поставить у дома.
4. Создать dialogue graph: рассказ → предложение помочь → напоминание → возврат/благодарность.
5. В quest editor создать шаг «Узнать историю», затем «Поднять меч», затем «Вернуть старику», выбрать targets через ссылки. Можно начать run прямо accepted choice; первый шаг задаётся данными, не обязателен для всех квестов.
6. Кнопка «Помогу» → action StartQuest; у колодца условие QuestStepActive → action Transfer/CreateQuestItem (политика один раз на world/quest run); delivery choice проверяет inventory и активный шаг → атомарно consume+CompleteQuest+Reward.
7. Назначить markers на NPC/колодец по условиям. Открыть validator, исправить недоступный anchor/отсутствующую ссылку, Publish→Play.

Пример узлов (псевдо-JSON общего DSL):

```json
{
  "when": {
    "all": [
      { "type": "quest.stepActive", "questId": "quest-well", "stepId": "return" },
      { "type": "inventory.has", "itemId": "item-old-sword", "quantity": 1 }
    ]
  },
  "do": {
    "type": "transaction",
    "actions": [
      { "type": "inventory.deliver", "itemId": "item-old-sword", "quantity": 1, "recipient": "interactionTarget" },
      { "type": "quest.complete", "questId": "quest-well" }
    ]
  }
}
```

Награда задаётся в quest definition и выдаётся при успешном completion один раз; не дублировать её ещё и отдельным action в том же диалоге. Неуспех любого действия откатывает всю транзакцию. Циклическое completion через собственное reward event обрабатывается reentrancy guard/transaction boundary.

Ключевой тест универсальности: дублировать квест с другим предметом, NPC и объектом. Он работает через те же узлы, без изменения C# или JSX и без имен `well` в quest executor.

## 8. Форма коллизии и атака

Псевдоструктура prefab:

```text
TreePrefab
  visual: crownSprite, pivot=(0.5,0.9), height=5 units
  movementCollider: circle(radius=0.45, center=ground)
  interaction: circle(radius=1.6), action=harvest
  targetHurtbox: trunk shape, enabled для повреждаемого дерева
  navigation: obstacle=true, clearance profile
```

Удар меча: attack profile с start delay, active interval, recovery, range/angle и фильтром целей. Profile получает мощность/скорость из equipped instance; визуальная длина PNG не определяет range неявно. Показ «зона поражения» в skill editor запрашивает тот же geometry evaluator C#, что runtime. На стенде shape casts рисуют цветом проверенные сегменты и попавшие target IDs.

## 9. Контракт мини-игры и деревьев

Общий session envelope не означает одинаковые правила всех игр. Каждая mini-game имеет own rules version/schema и renderer adapter. Подробности — [06](06-MINIGAMES-AND-TREES.ru.md).

```text
StartWork(stationInstance, recipe/template, selectedMaterials, tool)
→ WorkSession(id, rulesVersion, seed, stage, allowedInputs, effectiveSkillBonuses)

SubmitInput(sessionId, sequence, actionType, payload)
→ StateDelta(stage, timers, quality/risks, feedback)

Complete (внутреннее решение C#)
→ WorkResult(receiptId, itemInstances, materialsUsed, quality, xp)
```

RNG/таймеры и допустимость действий принадлежат C#. Клиентский timestamp может использоваться только по явно принятой local input timing policy; браузер не присылает готовую награду. Для чувствительных timing mini-games renderer может предсказывать indicator, но итог оценивается по session clock и последовательности inputs с допустимой latency. Сохранить ощущение ввода — обязательная часть паритета, а не только пересчёт финального score.

TreeDefinition хранит node IDs, edges/prerequisites, branch/exclusive groups, ranks, стоимость, layout/icon refs, эффекты/открываемые механики. LearnedState отдельно: выбранные branches, rank/points/XP/unlocks. `LearnSkill` в C# повторно проверяет требования и атомарно списывает стоимость. UI показывает reasons/связи и пользуется возвращёнными availability/effect previews.

## 10. Миграционный отчёт

На каждую запись:

```text
source: collection/id/JSONPath + file/origin + sourceSchemaVersion
target: definitionId/JSONPath + targetSchemaVersion
decision: preserved | transformed | needsDecision | archived
reason: сохранённый смысл / изменение дизайна / неподдержанный runtime node
evidence: source symbol + fixture/test IDs
```

`needsDecision` не превращать в пустое/нулевое поле. Для drafts допускается сохранение legacy payload в архивном namespace; исполняемый пакет его игнорировать молча не может. Все references на новые IDs проходят одну migration map, включая NPC→диалоги→квесты→предметы→материалы→мини-игры→навыки.
