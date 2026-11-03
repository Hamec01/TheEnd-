# 05. Приёмка, нагрузка, открытые решения

Это план проверок, **не результаты их запуска**. Тестовые значения должны храниться в fixtures/package; игровой код не содержит special cases для этих ID. Проверки выполнять по мере этапов и повторять при затронутых изменениях.

Для первого принимаемого выпуска применяется полный сквозной проход [07 — полноценный RPG-редактор](07-NEXT-WORLD-EDITOR.ru.md). Отдельно пройденные карта, движение или одна форма показывают прогресс, но не закрывают выпуск.

## 1. Минимальный набор доказательств на систему

Для `verified` обязательны: source/target mapping; положительный и отрицательный сценарии; сохранение/загрузка; authoring через UI; совместимость версий/ссылок; отсутствие второго TS исполнителя. Для боя/анимаций/ввода нужна ручная визуальная проверка, для экономики/сохранений — транзакционные тесты, для нагрузки — reproducible benchmark.

Legacy TS tests использовать как oracle только там, где смысл сохраняется. Turn combat и новые чиби slots принимаются по новому дизайну. Сравнивать неизменённые формулы с явным RNG/time/rounding; DOM screenshot не доказывает совпадение расчётов.

## 2. Реестр приёмочных сценариев

| ID | Проверка | Условие успеха |
| --- | --- | --- |
| DATA-01 | Архив project/content/storage | Есть карта, все browser datasets или явный список недоступного; исходник не перезаписан |
| DATA-02 | Восстановление копии | Из архива читаются карта/зоны, все мини-игры и деревья; совпадают manifest hashes |
| DATA-03 | Cleanup dependency graph | Карта/мини-игры/trees остаются; shared images не удалены, dangling refs объяснены |
| DATA-04 | Чистый повторный старт | Старые seeds не возвращают удалённое наполнение; новый project самодостаточен |
| CON-01 | TS↔C# round trip | ID/enum/required/null/numbers/units совпадают, unknown значения не принимаются |
| CON-02 | Stale author revision | Изменение отвергнуто без частичных side effects, UI предлагает compare/reload |
| CON-03 | Retry commandId | Одна операция/receipt; повтор не дублирует покупку/награду/Undo |
| CON-04 | Publish неподдержанного | Сборка отклонена с path к полю; draft и оригинал сохранены |
| CON-05 | Edit/Play isolation | Play меняет session, не source; publish создаёт новый package |
| CON-06 | Lost connection/reconnect | Нет autosave fallback поверх source, snapshot/delta sequence восстановлен |
| EDIT-01 | Host и ввод | DPI/focus/русский текст/overlay/resize/drag работают; UI не теряет команды |
| EDIT-02 | Пустая карта | Автор задаёт bounds/units/terrain, сохраняет/открывает без demo seed |
| EDIT-03 | Свободное размещение | Дробные координаты, rotate/scale, optional snap; объект не перескакивает на клетку |
| EDIT-04 | Layers/undo | Lock/visibility/history общие для placements/зон/NPC; Play state не откатывается |
| EDIT-05 | Размер мира/подложка | Расширение не смещает объекты; уменьшение показывает последствия; original PNG сохранён |
| EDIT-06 | References | Перенос объекта двигает его marker/anchor, удаление показывает usages |
| EDIT-07 | Предпросмотр | До постановки видны арт, габариты и физические формы; inspector понятен без JSON |
| EDIT-08 | Поверхности/берег | Разные terrain materials и переходы, визуал и collision не подменяют друг друга |
| EDIT-09 | Контекстный инспектор | Для NPC/дерева/здания/ресурса показаны их компоненты; animation/audio/physics/behavior/interaction/refs сохраняются и имеют C# потребителя |
| EDIT-10 | Prefab и instance | Изменение template обновляет экземпляры, override остаётся; сброс override возвращает template без потери placement ID |
| ZONE-01 | Инструменты и слои | Select/circle/polygon/rectangle/pan/measure и passability brush/eraser работают на общем canvas с undo/save/reopen |
| ZONE-02 | Условия и взаимодействия | Level/item/quest/faction/discovery условия и inspect/enter/quest/resource/battle/transition/rest/locked исполняются C#, причина отказа видна |
| ZONE-03 | Связи и состояния | Region/kingdom/city/location/resource/profession/quest refs, state visuals и music/ambient сохраняются; broken ref блокирует Publish |
| ZONE-04 | Координаты и миникарта | Legacy 0..1 geometry переносится сохранённым transform; zone/discovery/markers совпадают на canvas, в runtime и на миникарте |
| ART-01 | Чиби экспорт | Полный торс/экипировка, правильные направления/pivot, idle/walk/attack/hurt/death |
| ART-02 | Нарезка | Alpha suggestions не теряют части; grid/manual/padding/trim round trip |
| ART-03 | Кузница и масштаб | На базовом/максимальном zoom исходник имеет нужную детализацию; размер здания читается относительно героя |
| ART-04 | Reimport | Стабильные asset/frame IDs, placements и animation bindings сохранены |
| ART-05 | Composer прямо в редакторе | Поиск/preview/выбор ассета → постановка в текущий project без ручной загрузки PNG; receipt/повтор/ошибка проверены |
| ART-06 | Генератор → анимированный NPC | Существующий генератор Composer, одежда, реальные клипы/направления; «Использовать в мире» и обратное редактирование сохраняют NPC/placement/collision refs |
| PHY-01 | Крона/ствол/дом | Крона рисуется большой, ствол блокирует малую форму; фундамент реально непроходим |
| PHY-02 | Угол/тонкая стена | Sweep/slide не пропускают героя через стену при большом dt/рывке |
| PHY-03 | Преобразования | Поворот/scale/pivot согласованы с collider; nonuniform unsupported явно |
| PHY-04 | Узкий проход | Clearance учитывает radius; unreachable не вызывает бесконечное движение |
| PHY-05 | Trigger | Enter/exit один раз при пересечении, не каждый render frame; overlaps независимы |
| PHY-06 | Дверь и nav revision | Путь перестраивается после закрытия, stale worker result не применяется |
| PHY-07 | Межчанковые формы | Нет щелей/дубликатов collision на границе, объект имеет одного владельца state |
| PHY-08 | Legacy profiles | Сохранено различие blocked player/NPC, region resolution не потеряно |
| PLAY-01 | Мышь/Z/камера | Оба режима mouse, Z не обходит action lock, zoom out за базу запрещён, editor zoom свободен |
| ITEM-01 | Состав | ItemInstance показывает материал/роль/количество/качество; топливо не стало частью клинка |
| ITEM-02 | Сравнение | UI и бой используют C# итог, replacement учитывает сеты/слоты/двуручность |
| ITEM-03 | Bag/manual equip | Buy/craft кладёт в сумку; equip отдельной командой |
| ITEM-04 | Чиби slots | Нет gloves/boots/legs; шлем/body/оружие/щит/украшения по profile |
| ITEM-05 | Сет | 3–6 валидных pieces, повтор одного не даёт ложный бонус |
| ITEM-06 | Экономическая атомарность | Нехватка денег/stock/места не оставляет половину транзакции |
| ITEM-07 | Retry/save | Покупка/передача/награда не дублируются после retry/load |
| ITEM-08 | Snapshot материала | Обновление шаблона не меняет готовый меч без explicit migration |
| CRAFT-01 | Рецепт/ресурсы | Проверены profession/tool/station/inputs; невозможный рецепт не тратит ресурсы |
| CRAFT-02 | NPC и игрок | Один recipe; заказ/fee и настоящая self mini-game дают допустимый результат |
| CRAFT-03 | Stages/save | Mini-game продолжается на сохранённом этапе, RNG/качество не сбрасываются |
| CRAFT-04 | Cancel/fail | Возврат/потери по явной политике, work reservation снята, reward не выдан дважды |
| CRAFT-05 | Навыки→результат | Реальные бонусы дерева влияют на работу/качество/доступ, не только текст tooltip |
| NPC-01 | Создание через UI | Новый NPC с другим ID/appearance/capabilities работает без нового кода |
| NPC-02 | Характер | Осторожный отступает при заданном условии, рабочий/патруль выполняют profile |
| NPC-03 | Разговор | NPC остановился для взаимодействия и возобновил занятие; distance проверена повторно |
| NPC-04 | Work anchors | Нет бесконечной давки/двойного занятия одного станка; timeout/очередь работают |
| NPC-05 | Identity/save | NPC не клонируется/не воскресает при reload/смене tier/space |
| QUEST-01 | Шаги | Следующий шаг не выполнен событием до активации без explicit retroactive policy |
| QUEST-02 | Доставка | Нужный предмет действительно передан NPC; wrong item/target отвергнут |
| QUEST-03 | Dialogue choice | Условия повторно проверены, disabled reason понятен, effects атомарны |
| QUEST-04 | Reward once | Повтор choice/event/save reload не повторяет награду |
| QUEST-05 | Save active | Ветка/count/flags/markers/run IDs сохраняются |
| QUEST-06 | Независимые копии | Два квеста/два колодца/два NPC не используют общий hardcode state |
| QUEST-07 | Полный graph | Parallel/optional/fail/repeat/escort/time и остальные утверждённые types покрыты; R10 gate |
| FIGHT-01 | Геометрия меча | Цель ушла → промах, близкая за стеной → нет урона |
| FIGHT-02 | Hit ledger | Одна цель один раз за обычный swing, multihit только по profile |
| FIGHT-03 | Быстрый снаряд | Sweep поражает/блокируется корректно между тиками |
| FIGHT-04 | Cast mode | Направленный skill preview→release LMB, immediate skill без лишней стадии |
| FIGHT-05 | Costs/cancel | Spam/cancel/Z/death/stun не обходят ресурс/cooldown/recovery |
| FIGHT-06 | Status/effects | Stacking/DoT/immune/expire/source attribution и chain budget корректны |
| FIGHT-07 | Arena | Число/сложность/anchors через данные, одна награда, invalid count не списывает деньги |
| FIGHT-08 | Renderer rate | Одинаковые tick commands дают одинаковый результат на 30/60/144 render FPS в принятой сборке |
| FIGHT-09 | Save combat | Правильно восстановлены action/HP/status/projectiles/RNG или документированная безопасная policy save |
| WORLD-01 | Наружный маршрут | Город→лес→деревня→арена без смены exterior scene и blocking loading |
| WORLD-02 | Два дома | Один template, независимые interiors/сундуки/NPC/return anchors |
| WORLD-03 | Boundary/unload | Inventory/death/quest/job survive unload/reload, stale async load отброшен |
| WORLD-04 | Far NPC | Дальний персонаж продолжает расписание/задачу, появление не телепортирует на глазах |
| WORLD-05 | Factions | Directed relations одинаково влияют на attack filters, сервисы, реплики и репутацию |
| WORLD-06 | Resources/economy | Добыча истощается, regrowth/restock по правилам; reload не даёт бесплатный ресурс |
| WORLD-07 | Minimap | Зоны/discovery/object markers согласованы с новым миром и save |
| SAVE-01 | Atomic failure | Ошибка записи сохраняет предыдущий валидный save/project |
| SAVE-02 | Package mismatch | Понятный отказ/explicit migration, без тихой подмены IDs/правил |
| SAVE-03 | Restore complex | NPC job+quest+inventory+world clock+RNG+мини-игра+дерево восстановлены |
| BUILD-01 | Clean machine | Release без Vite/Nest/Python/внешних дисков и ручных путей |
| BUILD-02 | Full authoring loop | Export/import/restart на копии, все зависимости доступны |

Мини-игры/деревья имеют дополнительные обязательные MG/TREE IDs в [06](06-MINIGAMES-AND-TREES.ru.md). Все перечисленные здесь capability families входят в конечный scope; ранний milestone может честно показывать ещё не реализованное.

## 3. Приёмочный сценарий VILLAGE

**VILLAGE-A — создание.** Пользователь без исходников создаёт новый проект; задаёт карту; ставит terrain, деревню/площадку арены/шахту/кузню/дом старика/колодец; размещает spawn; назначает коллизии, NPC, character/routine, магазин/рецепты, диалоги и квест. Validator показывает недостающие связи и приводит к нужной форме.

**VILLAGE-B — квест.** В Play герой мышью подходит к старику, выбирает реплику, получает квест. Осматривает правильный колодец, забирает меч, возвращает старому NPC, получает одну награду. Другой колодец/пустая сумка/повтор реплики не завершают квест. Save/restart до возврата не теряет меч/прогресс.

**VILLAGE-C — покупка.** У кузнеца купить готовое оружие/броню по ассортименту. Они лежат в сумке, сравнение показывает material/quality, ручное equip меняет effective stats и visual bindings. Нельзя купить больше stock или с отрицательными деньгами.

**VILLAGE-D — производство.** Получить руду из настроенной шахты, остальные ингредиенты допустимым способом; выплавить материал, изготовить меч и Body: отдельно self-work через существующую мини-игру и отдельно заказ кузнецу. Проверить отсутствие материалов, прерывание/сохранение работы, реальные bonuses дерева. Итоговый instance показывает состав. Материалы/навыки/рецепты выбираются в UI.

**VILLAGE-E — бой.** У стража выбрать число/сложность. Войти на реальную площадку, Z/attack order, избежать windup удара, попасть мечом, проверить хотя бы один направленный навык. Victory/failure и награда по encounter; shop/craft не обходят restrictions в бою. Save/restore не пересоздаёт полный stock/добычу/награду.

**VILLAGE-F — жизнь.** Наблюдать работающего кузнеца, старика с занятием и стража на патруле, у противника иной профиль поведения. Разговор/бой прерывают и затем возобновляют допустимые занятия. Характер влияет хотя бы на одну проверяемую реакцию каждого профиля.

**VILLAGE-G — универсальность.** Продублировать деревню/квест/производственную цепочку с другими ID и позициями средствами UI. Новый запуск работает без добавления ветвей в исходники. Затем перенести проект на чистый workspace.

Для первого принятого milestone обязательны A–G. В отчёте явно отделять временные visuals от готового pipeline и минимальную шахтную interaction от полной переносимой мини-игры добычи.

## 4. Производительность: измерения, а не обещания

До фиксации SLA агент записывает CPU/GPU/RAM/OS/resolution/build mode. Пользователь ещё не задал минимальную машину. Ниже **проектные целевые бюджеты** для первичной проверки на согласованном ПК, не текущие измеренные результаты:

| Метрика | Начальная цель |
| --- | --- |
| Display | 1080p, цель 60 FPS; p95 frame ≤16.7 ms, p99 ≤33.3 ms после прогрева |
| Simulation | Fixed 30 Hz, полный tick p95 ≤8 ms и p99 ≤16 ms при 250 активных; запас до 33.3 ms обязателен |
| Player command | Принятие нормального локального приказа ≤2 simulation ticks, feedback измерять отдельно от animation windup |
| Pathfinding | Бюджет CPU около 2 ms/tick для применения/планирования; player path имеет приоритет, overload не блокирует весь кадр |
| Streaming | Нет регулярных main-thread stalls >50 ms на exterior маршруте; disk/cache условия записаны |
| Memory | Первый рабочий лимит world runtime+textures около 1.5 GiB, отдельно UI/WebView; уточнить по реальному пакету/ПК |
| Long run | 30 минут маршрута/боёв без монотонного роста live entities/assets/RAM; сравнивать после GC и стабилизации кешей |

Бюджеты path/physics/AI входят в общий tick, не складывать их с ним как независимые обещания. Если гипотеза не проходит, фиксировать bottleneck/размер данных и менять реализацию либо согласовывать профиль, а не уменьшать число NPC скрыто.

Обязательные стенды:

- **PERF-01**: 250 визуальных акторов в host — только viewport/input gate, не AI benchmark.
- **PERF-02**: 1000 и 2000 persistent NPC, дальние schedule/jobs, 250 active; profiler time по каждой системе и backlog age.
- **PERF-03**: 250 реальных участников боя, движение/поиск цели/удары/снаряды/области/VFX/sound, плотный проход и препятствия. Пакет фиксирует соотношение бойцов/заклинателей и количество эффектов; нельзя использовать 250 стоящих кружков.
- **PERF-04**: long route across chunks + interior visits, async IO, сохранение dirty world, холодный/тёплый cache.
- **PERF-05**: удвоение числа дальних NPC и площади мира не вызывает пропорциональный рост render draw/полного physics tick; увеличение активных измеряется отдельно.

Собирать p50/p95/p99 tick/frame, active/near/far counts, paths queued/age, collision candidate counts, draw calls/triangles/texture memory, allocations/GC, IO timings, pending commands. Сохранять fixtures/seed/build/настройки и csv/json отчёт. Существующая синтетическая CPU-проба не заменяет ни один полный PERF-02…05.

## 5. Что уточнять у пользователя и когда

Вопросы не блокируют чтение исходников, архив и базовый контракт. Агент задаёт их перед зависимым геймплейным решением, показывает разумные варианты/preview и не выдаёт временный fixture default за согласованный дизайн.

| ID | Не решено | Когда нужно |
| --- | --- | --- |
| DEC-01 | «Карта ×10»: площадь или каждая сторона? Географический/временной масштаб путешествия | R03 UI допускает оба; до масштабирования всей карты R09 |
| DEC-02 | Сколько ring sockets, какие сочетания оружия/щита/двуручного? | До завершения equipment profile R05 |
| DEC-03 | Остановка приказа, отмена прицеливания, переназначение hotkeys, блок ввода в боевом/мирном режиме | R04/R07; mouse/Z/attack order уже согласованы |
| DEC-04 | Смена Z/движение во время windup/recovery, manual dodge/block, auto-attack move policy | Перед финальными боевыми действиями R07 |
| DEC-05 | Броня/точность/crit/level scaling/ресурсы, friendly fire, смерть/потери/respawn | Перед балансным профилем/arena rewards R07 |
| DEC-06 | Пауза мира при меню/диалоге/мини-игре и поведение окна в фоне | До общей mini-game session R05; не останавливать мир незаметно |
| DEC-07 | Inventory layout/capacity/weight, quest-item ограничения и сохранение старых прохождений | R05/R12; manual equip/сравнение уже согласованы |
| DEC-08 | NPC могут умереть/заменяться при фоновых событиях? Квестовые NPC и безопасные зоны | До полноценного LOD R09 |
| DEC-09 | Минимальный ПК/дисплей, нужен ли не-Windows или мультиплеер | Зафиксировать до production host/SLA, архитектура adapter позволяет уточнение |
| DEC-10 | Новый art style/эталон размера героя-дома-дерева; конкретные имена/история новых NPC/оружия | R03/R08; Planetki лишь ориентир |
| DEC-11 | Сохранение изученного прогресса и respec после чиби/новой магии | До tree migration публикации; графы/функциональность сохранять обязательно |

Технические defaults (размер чанка, транспорт сообщений, структура assemblies) агент выбирает по evidence и фиксирует в ADR; не задаёт пользователю каждый такой вопрос. Утверждённые mouse/Z/manual equip/open world/все мини-игры/все деревья повторно не спрашивать.

## 6. Definition of Done миграции

Все SYS-ID имеют решение и доказательства; все мини-игры и древа перенесены с паритетом функциональности; authored village A–G проходит; load/restore/package/clean-machine и PERF gates приняты; старые игровые TS executors не остаются вторым источником истины; no-code authoring не требует правки JSON для обычной задачи; protected map/лор/исходники сохранены. Незаконченные возможности показываются честно, но ими нельзя закрыть финальный этап.
