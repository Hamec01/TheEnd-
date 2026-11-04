# 03. Порядок реализации и задания

> **История.** Написано до решений автора от 3–4 ноября 2026: интерфейс и редактор теперь на C#, TS/React только временная панель. Действующие документы: `THE_END_P0_FOUNDATION_MASTER_PLAN_2026-11-04_RU.md`, [09-WORK-PLAN](09-WORK-PLAN.ru.md), ADR-002…005.

**Корректировка первого принимаемого выпуска, 22.10.2026:** [EDITOR-01…09: полноценный RPG-редактор](07-NEXT-WORLD-EDITOR.ru.md). R01/R02 заготовки использовать; Asset Composer, карта/инспекторы, редакторы содержания и Zone Editor развивать в одном authoring workflow. Повторный старт с аудита/БД и новые самостоятельные стенды не являются следующей задачей. Общие R00–R13 ниже сохраняют инженерные зависимости и конечный объём, продуктовую последовательность первого выпуска уточняет документ 07.

Дата: 21.10.2026. **Все этапы ниже — план, пока не представлены новые доказательства приёмки.** Уже существующие заготовки уменьшают работу, но не закрывают gates. Порядок один; старые M/OW/S-таблицы используются как исторические ссылки.

Текущее исполнение от 22.10.2026: [MIG-001 audit](audit/MIG-001.ru.md), [MIG-003…006 — изолированная первая вертикаль](audit/MIG-003-006.ru.md), [ADR-001](ADR-001-foundation.ru.md). Это полезная основа, но не закрывает редактор. Протокол неполных источников и восстановления MIG-002 хранится в audit; старые source не очищаются. Дальнейшая работа следует EDITOR-01…09, используя уже готовые repository/commands/host и выполняя необходимые защитные проверки внутри затронутых систем.

## 1. Логика последовательности

Решение пользователя 22.10.2026: PostgreSQL сейчас не нужен и не блокирует создание движка. БД исключена из текущей локальной приёмки; неизвестное состояние старой БД не считается пустым и не очищается. Продолжение — R02 на локальных project/package/save файлах. Дополнительное уточнение: игровой renderer — C# / MonoGame, TS/React остаётся UI редакторов.

```mermaid
flowchart TD
    R00[R00 Инвентаризация и защищённый исходник] --> R01[R01 Проект, контракты, команды, save foundation]
    R01 --> R02[R02 Рабочий host и viewport]
    R02 --> R03[R03 Карта и библиотека ассетов]
    R03 --> R04[R04 Движение, физика, ранний боевой тест]
    R04 --> R05[R05 Материалы, вещи, торговля, кузня]
    R05 --> R06[R06 NPC, взаимодействия, диалоги, квесты]
    R06 --> R07[R07 Экшен-бой и арена]
    R07 --> R08[R08 Деревня, созданная автором без кода]
    R08 --> R09[R09 Большой мир, interiors, 1000 / 250 NPC]
    R09 --> R10[R10 Полные RPG графы, навыки, эффекты]
    R10 --> R11[R11 Королевства, экономика, профессии]
    R11 --> R12[R12 Сборка, публикация и переключение UI]
    R12 --> R13[R13 Полная приёмка и вывод старого runtime]
```

Чанки, ID, tiers и отдельные saves закладываются в R01–R04. В R09 заканчивается их производственная интеграция и нагрузочная приёмка. Нельзя сначала реализовать монолитную карту, а затем объявить, что streaming будет «когда-нибудь». Полный RPG каталог не нужен до первого полезного авторского цикла; в R04 уже проверяются ощущения удара/движения.

## 2. Общие правила работы

- Одна задача = законченный небольшой сценарий с UI/контрактом/C# исполнением/проверкой. Не оставлять серию красивых несвязанных страниц.
- Перед заменой поведения прочитать конкретные TS source symbols и применимые тесты; для изменённого дизайна записать причину расхождения.
- Если неподдержанная возможность встречается в активном контенте, остановить его Publish с понятным сообщением; сохранять draft и исходник.
- В каждой задаче учитывать сохранение/загрузку и повтор команды, не откладывать их до конца проекта.
- Не заполнять каталог большим числом выдуманных предметов/NPC вместо разработки редакторных инструментов.
- Последовательность допускает техническую корректировку через ADR с причиной. Изменение продуктового поведения требует решения пользователя. Не считать прошедшее время согласием.
- Нельзя считать весь этап готовым из-за зелёного build. Использовать acceptance IDs из [05](05-ACCEPTANCE.ru.md).

## R00. Зафиксировать исходную систему и границы очистки

**Зависимости:** нет. **Связь:** SYS-01/02/29/30/35, DATA-01…04.

Задачи:

1. Снять `git status`, исходные hashes затронутых файлов, активные режимы content storage и адреса сервисов. Сохранить существующие незавершённые изменения; не выполнять reset/clean.
2. Сопоставить local file/API/БД read-only; экспортировать localStorage mining, branches, runtime отдельно через предусмотренный инструмент UI. Если origin недоступен — записать неполноту, не подставлять пустой массив.
3. Составить manifest protected: карта/зоны/города/лор, **все мини-игры и все древа навыков** с assets/config/graph nodes/edges/progress, Composer sources. Проверить восстановление копии в отдельную директорию. Реестр обязательного паритета — [06](06-MINIGAMES-AND-TREES.ru.md).
4. Пометить prototype paths и подготовленный reset script как непроизводственные. Зафиксировать broken bandit/blurred forge в defect ledger.
5. Заполнить начальную матрицу SYS-ID с символами и status. До очистки найти auto-seed/legacy restore, способные вернуть удалённый контент.

**Выход:** полный audit bundle без секретов, источники/конфликты, reproducible restore report, список защищённого и кандидатного к архиву. **Gate:** можно восстановить исходную карту, все мини-игры и деревья; нет неучтённого storage, выдаваемого за пустое.

## R01. Общий проект, типизированный контракт и основа сохранений

**Зависимости:** R00. **Связь:** SYS-01/02/35, CON-01…06, SAVE-01.

1. Выбрать один schema source, зафиксировать generator/tool versions. Создать минимальные ProjectManifest, Definition/Instance IDs, Space/Chunk index, AssetRef, command/result/event, diagnostics, capability registry.
2. Ввести отдельные authoring project, compiled package, game save и preferences. Перенести только минимальный пустой проект и reference map, не весь RPG schema в одну задачу.
3. C# editor repository с revision, atomic batch и undo/redo. Подключить одну настоящую React форму к новому repository adapter. Остальной UI пока читает старый источник с явной границей, без dual write.
4. Handshake protocol/schema/capabilities, structured errors, idempotency экономических операций foundation. UI показывает connection/load/error/conflict states.
5. Publish строит неизменяемый пакет, проверяет ссылки и неподдержанные узлы. Play создаёт отдельную session; остановка не записывает игровые изменения в source.
6. Save foundation: schema/package hash, world clock/RNG, atomic snapshot и load validation. Тест несовместимости и ошибки записи с сохранением предыдущего файла.

**Выход:** пустой переносимый проект, одна сквозная форма и typed client. **Gate:** изменить → undo → save → перезапуск → publish → Play → save/load, плюс ошибочный ID и stale revision. Не начинать массовую замену форм до этого.

## R02. Принять host, GPU viewport и ввод

**Зависимости:** R01. **Связь:** EDIT-01, PERF-01.

1. Короткий технический прототип выбранного host с настоящей TS панелью и GPU viewport, draw list из C# state.
2. Проверить focus, IME/русский текст, keyboard routing, DPI, resize, drag/drop, popup/modal overlap, fullscreen/windowed, input capture.
3. Проверить batching/camera/atlas/alpha/Y-sort на 250 визуальных акторах без заявления о готовом бою.
4. Зафиксировать ADR: renderer/host adapter, transport, версии зависимостей, ограничения и измерения. Если не проходит — исправить или сменить adapter до расширения UI.

**Выход:** технически принятый viewport, минимальная сборка-запуск. **Gate:** UI и viewport реально работают в одном редакторе; никакой покадровой пересылки изображений. Только после этого перенос сложной сцены.

## R03. Карта, ассеты и свободное размещение — первый авторский результат

**Зависимости:** R01/R02. **Связь:** SYS-03/06/09/10/11, EDIT-02…08, ART-01…04.

1. New World: bounds/units/terrain, reference PNG calibration, расширение карты. Chunk manifest используется с первого файла.
2. Общий canvas Zone Editor: layers, thumbnails, brush ghost, свободные placements, transform inspector, select/group/duplicate/delete, undo/redo.
3. Ground/terrain brushes и базовые переходы, logical overlays, базовые collision/hurt/interaction формы в inspector. Развести grid snap и nav resolution.
4. Composer export package → Import preview → stable assets/frames → prefab definition → placement. Сохранить source settings/reimport mappings и самостоятельный размер visuals.
5. Приёмка туловища чиби/всех направлений, pivots/trim; исправление источника кузницы с проверкой масштаба. Это дефект pipeline, а не повод перерисовывать всю библиотеку.
6. Catalog references вместо hardcoded image URLs; поиск употреблений и удаление с диагностикой.

**Выход:** автор сам задаёт карту, раскладывает здания/деревья/NPC placeholders и сохраняет. **Gate:** карта создана с нуля через UI и открыта после restart; move/scale не теряет связанную физику и marker refs. Визуальные заготовки ещё не называют полноценными NPC.

## R04. Движение, коллизии и ранняя проверка боя

**Зависимости:** R03. **Связь:** SYS-04/05/24, PHY-01…08, PLAY-01.

1. C# fixed loop независим от render/HTTP; клиент передаёт приказы, renderer интерполирует.
2. Kinematic actor, static shapes, broadphase/sweeps/slide, профили поверхности; завести actor radius, hurtbox и interaction отдельно.
3. Chunked navigation, clearance, line-of-sight, async job revision, обход dynamic blockers/двери; mouse MoveTo.
4. Z и базовый AttackTarget с тестовым hit shape: один противник/стена/двигающаяся цель, windup/active/recovery, без сложного RPG баланса.
5. Камера: ближний базовый масштаб, нельзя дальше базы, можно ближе; editor camera независима. Pick преобразуется через ту же camera matrix.

**Выход:** персонаж перемещается и геометрически попадает/промахивается. **Gate:** тонкая стена, угол, большой scale, moving target и 30/60/144 render FPS. Если ощущения/геометрия не работают, не расширять дерево магии.

## R05. Материалы → вещи → торговля → кузня

**Зависимости:** R04. **Связь:** SYS-12…18, ITEM-01…08, CRAFT-01…05.

1. Material/ItemArchetype/ItemDefinition/ItemInstance/Recipe, role-based composition, units/formula policy. Сделать формы и summary свойств.
2. Создать **через админку** один лорный материал, вспомогательные материалы, меч и Body, рецепт и shop assortment. Указать источник лора; числа пометить test balance.
3. Atomic inventory/stack/transfer, manual equip, comparison preview, chibi slots, требования. Buy/sell quotes и stock.
4. Production session и заказ NPC с fee/cancel/progress/save. Resource reservation и результат exactly-once в рамках сохранённой транзакции.
5. Перенести состояние/переходы существующей blacksmith-session в C#, сохранив UI; сравнить action traces. Привязать новый состав к фактическому результату мини-игры. Не считать таймер заменой.

**Выход:** изготовленная/купленная вещь реально имеет состав, свойства, instance, и надевается из сумки. **Gate:** пустые/нехватающие ресурсы, повтор команды, full bag, save середины ковки, новая комбинация материала без изменения кода.

## R06. NPC, взаимодействия, диалоги и первый квест

**Зависимости:** R05. **Связь:** SYS-20…23/28 basis, NPC-01…05, QUEST-01…07.

1. Убрать special NPC kinds как источник услуг. Capabilities shop/forge/dialogue/encounter; definition+placement+state, standing anchors.
2. Behavior templates worker/resident/patrol, meaningful personality traits, priority interrupts, расписание/home/work.
3. Общие Condition/Action/Event с schema/UI/executor/trace. Ввести минимум inventory/quest/flag/NPC-alive/zone и atomic rewards.
4. Dialogue graph и quest step runtime, inspector «почему условие ложно». Не flatten шаги. Маркеры с object/zone refs.
5. Автором связать старика, колодец, квестовую вещь, реплики/возврат/награду. Дубликат такого NPC и другого колодца должен работать с другими ID.

**Выход:** с нуля создаётся квест «достать меч из колодца», NPC живёт и возобновляет занятие после разговора. **Gate:** wrong target/remote choice/reward replay/save active objective/перемещение NPC.

## R07. Экшен-боёвка, навыки и настраиваемая арена

**Зависимости:** R04/R05/R06. **Связь:** SYS-19/24…26/34 basis, FIGHT-01…09.

1. Action definitions/phases, weapon-based attack profile, реальная hit geometry, immunity/relation filters, hit ledger.
2. Один melee и один направленный projectile test skill через skill editor; per-skill cast mode, preview→release LMB, resources/cooldown/cancel.
3. Damage/status pipeline с утверждённым минимальным balance profile; effects/animation/audio event bindings.
4. Enemy AI: threat/approach/windup/reposition/flee; не просто одинаковое движение в героя.
5. EncounterDefinition: площадь/anchors/enemy pool/difficulty/count limits/rewards/failure/reset; guard capability с UI выбора.

**Выход:** новая арена назначается на любой участок карты через UI. **Gate:** промах, стенка, один hit/взмах, fast projectile, interruption, один reward/бой и сохранение; сложность не меняется во время незавершённого encounter без правил.

## R08. Первый полный результат: деревня, сделанная пользователем

**Зависимости:** R03–R07. **Связь:** полный VILLAGE acceptance.

1. Открыть **новый пустой authoring project**, без hidden demo seed.
2. В UI создать размеры, terrain, дома/деревья, кузню, шахтный вход, колодец, арену, spawn; назначить navigation/colliders.
3. Создать внешний вид и definitions кузнеца/старика/стража/противников, роли/характер/занятия/диалоги.
4. Материалы/меч/Body/recipes/shop создать или импортировать проверенным пакетом через тот же UI. Настроить шахту как минимальный resource node; полная шахтная мини-игра ещё имеет свой этап.
5. Настроить квест старика, магазин, заказ кузнецу, self-work **в сохранённой мини-игре**, arena selection/reward.
6. Пройти обе ветки снаряжения: купить готовое; добыть/купить материалы и изготовить самому/заказать. Каждую вещь надеть вручную.
7. Save/restart/load в ключевых точках, export/import проекта в чистый workspace и повторный Play.

**Выход:** инструкция автору и пакет деревни, полностью созданный через обычные инструменты. **Gate:** для изменения цели/меча/рецепта/NPC/площадки не нужна ни одна строка TS/C#. При отсутствии мини-игры/instance/save/связей нельзя объявлять «деревня готова».

## R09. Производственный открытый мир и 1000+/250 NPC

**Зависимости:** R08; foundational chunks уже R01–R04. **Связь:** SYS-04/06…08/27/31, WORLD-01…07, PERF-02…05.

1. Background loading/unloading, dependency pins, boundary ownership, incremental save; маршруты между чанками.
2. Согласовать размер ×10 и эталон масштаба. Перенести reference map/зоны/города через сохранённый transform; сами terrain/города автор перерисовывает.
3. Интерьеры/portals/return stack и NPC переходы, разные instance spaces; города остаются наружными.
4. LOD AI с hysteresis/catch-up, world clock, persistent identity/death/inventory, priority jobs. Дальние NPC не требуют sprite objects.
5. Миникарта/exploration, markers, политические/географические контексты.
6. Длинные маршруты, 1000/2000 persistent NPC и 250 активных в настоящем городе/бою; профилировать pathfinding, physics, AI, renderer, IO/GC по отдельности.

**Выход:** large world benchmark report + сценарии границ/interiors. **Gate:** никакого visible loading наружных городов, дублей NPC и постоянного роста RAM после поездки; соблюдён agreed hardware budget.

## R10. Полная RPG основа: квестовые графы, эффекты и развитие

**Зависимости:** R08/R09. **Связь:** SYS-12/15/19/21…25.

1. По матрице довести objective/condition/reward/action типы, включая escort/fail/repeat/time/parallel; закрыть шаги, которые были deferred в R06.
2. Stats/races/progression/requirements, предметные effects, set thresholds, sockets/runes/augments по выбранной новой модели.
3. Полный effect/status toolkit, channel/summon/aura/DoT/control families; редактор показывает только реально поддержанное. Магия из лора — новые definitions.
4. Сложные validation cases, циклы proc/quest graphs, сохранение action/status/cooldown, статистический баланс отдельно от correctness.

**Выход:** автор может комбинировать поддержанные RPG-механики без исходников. **Gate:** каждая старая возможность либо verified новым сценарием, либо явно изменена/отложена с решением; «всё из JSON» без executor не принимается.

## R11. Жизнь мира, королевства и профессии

**Зависимости:** R09/R10. **Связь:** SYS-07/18/27…33.

1. Kingdom/faction/relations/reputation/civic state, laws/service access и world event propagation; AI и боевые фильтры пользуются теми же relations.
2. Economy/торговцы/производство/restock: bounded sources/sinks и supply rules, persistent jobs/cargo. Полная стратегическая симуляция государств только в согласованном объёме, не выдумывать новую 4X игру.
3. Шахты: depths/block tables/tools/hazards/loot/session; дерево/биомы/wood properties; плотник/components/templates/workshops/rental.
4. **Обязательно перенести все оставшиеся мини-игры и все древа навыков.** Полный список профессий и отдельно обнаруженных мини-игр, интерфейсы start/input/result/cancel/save, паритет механик, quality/risks/XP, ranks/prerequisites/exclusive groups и влияния навыков на игры; проверка выдачи rewards C#. Standalone и встроенные варианты не считать одинаковыми без diff. Этот функционал нельзя вычеркнуть как необязательный.
5. Дневная жизнь/память/отношения/реакции NPC, дальняя симуляция без невозможных скачков; profiler regression.

**Выход:** новые ремесленные и мировые цепочки создаются в админке. **Gate:** матрица не теряет детали мастерских/веток/материалов; старые TS runtime calculations перестают быть источником результата.

## R12. Полная админка, переносимость и выпуск

**Зависимости:** R10/R11. **Связь:** SYS-01/02/09…11/34…36, SAVE/BUILD.

1. Все оставшиеся формы переключить на единый C# repository/validation/preview; старые TS DTO/вычисления либо generated, либо legacy adapter без write ownership.
2. Backup/restore включает authoring dependencies, original art settings и все коллекции. Save compatibility policy и migrations отдельно.
3. Package builder, asset/audio manifests, отсутствие абсолютных dev paths, runtime без Python и Node dev servers.
4. Error recovery, disconnected UI, stale publish, corrupt save, missing asset; русский UI/help и diagnostics drilldown.
5. Smoke на чистой Windows-среде и описанной машине, измерение cold launch/load/save/package size.

**Выход:** устанавливаемый редактор/игра и переносимый проект. **Gate:** другой компьютер открывает проект/игру без старого workspace и без ручного редактирования путей.

## R13. Вывод старого runtime и конечная приёмка

**Зависимости:** R00–R12.

1. Закрыть все SYS-ID и acceptance IDs доказательствами либо явно согласованным исключением из выпуска.
2. Повторить авторскую деревню, large world и сложный RPG сценарий в release build. Проверить, что UI сам не выдаёт награды/урон/вещи.
3. Составить dependency graph старого runtime, удалить/архивировать только больше не используемые части после full regression. Старые тесты можно оставить как importer fixtures.
4. Проверить, что чистый старт не seed-ит legacy каталог, protected map/лор/мини-игра сохранены, rollback bundle читается.

**Выход:** один движок и один главный authoring workflow. **Gate:** нет двух независимых источников игровых правил, скрытых hardcoded заданий или неучтённой потери функций.

## 3. Ближайшие конкретные задания агенту

Историческое первое поручение — R00 и первая вертикаль R01. Оно уже частично выполнено. Текущее поручение от 22.10.2026 — **EDITOR-01…09 из документа 07**, а не повтор списка MIG ниже. Готовым результатом считается весь связный editor; ранние карта/движение являются внутренними проверками.

| Ticket | Что сделать | Что показать |
| --- | --- | --- |
| MIG-001 | Зафиксировать dirty tree, активные storage и состояние незавершённого среза | Audit manifest, без отката чужих правок |
| MIG-002 | Архивировать content/worldmap/лор/кузню + экспорт недостающих browser datasets | Restore rehearsal и список отсутствующего, если есть |
| MIG-003 | Принять ADR контрактов/ID/версий и карту write ownership | Документ + минимальные round-trip fixtures |
| MIG-004 | New/Open/Save пустого проекта с reference map через C# editor services | UI создаёт проект, save/reopen/ошибка записи |
| MIG-005 | Один editing command, revision conflict, undo/redo и typed adapter | UI → C# → persisted result без двойной записи |
| MIG-006 | Publish/Play из immutable package и базовый game save | Play не меняет authoring, version mismatch понятен |

Продолжение на 22.10.2026: использовать выполненное из MIG/R02 и закончить редакторский workflow документа 07. Не продолжать специальные ветки `VillageGameplay`. Если существующий кусок решает задачу — извлечь/переиспользовать после проверки вместо переписывания ради языка.

## 4. Отчёт после каждого ticket

Запись: Ticket/SYS-ID; что пользователь теперь способен сделать; какие старые source symbols прочитаны; что изменено семантически; команды проверки и результат; путь к сценарию/артефакту; оставшиеся ограничения; следующий ticket. Счётчик тестов — дополнительная информация, главным доказательством остаётся пройденный сценарий. При незавершённом code change обновить статус сразу, чтобы следующий агент не принял его за готовый фундамент.
