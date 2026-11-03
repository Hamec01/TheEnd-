# Старый редактор THE END: аудит перед переносом

Дата: 20.10.2026. Задача — сохранить существующие инструменты, данные и связи при переходе игрового runtime на C#. Этот документ дополняет ROADMAP.ru.md и EDITOR_ROADMAP.ru.md.

Это снимок старой админки на момент аудита. Последующие изменения: пользователь отказался от отдельного Sprite Studio в пользу существующего Asset Composer; теперь он подключён через `/admin/asset-editor`. Также выполнена защита карты от записи после failed load. Подробности — [IMPLEMENTATION_PROGRESS.ru.md](IMPLEMENTATION_PROGRESS.ru.md). Исторические пути/риски ниже сохранены как исходная точка сравнения.

## Что действительно проверено

- В отдельной вкладке открыты все 28 маршрутов админки, включая `/admin/trees`, который использует общий LivingWorldPage. Запросов создания/сохранения/удаления контента в ходе обхода не выполнялось. Для раскрытия форм города и локации использовались только несохранённые черновики в этой вкладке.
- Сохранены 162 состояния интерфейса: основные страницы и вложенные вкладки NPC, навыков, городов, локаций, всех 11 профессий, шахт, кузнеца, плотника, мастерских, биомов, деревьев, симуляции, Sprite Studio и все 17 категорий звука. Это покрытие экранов, а не 162 пройденных игровых теста.
- Сопоставлены маршруты, ключевые компоненты, обработчики, API, модели и реальные данные файла `apps/backend/data/theend_content.local.json`.
- Скриптом `scripts/audit-legacy-editor.py` построен индекс 271 исходного файла: 112 524 строки, SHA256, импорты, функции с номерами строк, обращения к сохранению и браузерному storage. Это индекс для проверки изменений, а не утверждение о ручном построчном ревью всех файлов.
- Машинная инвентаризация: `docs/legacy-editor-inventory.json`. Снимки UI: `output/admin-audit/browser-states.json` (диагностический материал, игнорируется Git).

Ограничение: backend контента сейчас недоступен. В браузере наблюдаются пустые списки, `save failed` и ошибки загрузки; полная проверка CRUD, импорта с записью, игровых переходов, боёв и наград не выполнена. Полнота форм и наличие обработчика не доказывают рабочее поведение. Реальное содержимое сверялось чтением JSON, без запуска seed/import поверх пользовательских данных.

## Объём существующего контента

Это состояние прочитанного файла, а не гарантированно актуальный снимок живого сервера.

| Система | Найдено |
| --- | --- |
| Карта мира | 17 зон, 3 региона, 4506 клеток регионов, 2 маркера внутри worldMap |
| Города и самостоятельные локации | 7 городов, 4 локации; городские места дополнительно вложены в города |
| NPC | 34 определения, 16 mapBindings |
| Мировая симуляция | 5 архетипов, 5 маршрутов, 5 spawn rules в worldSim |
| Квесты и диалоги | 12 квестов, 28 диалогов, 1 quest interaction, 4 квестовых предмета |
| Отдельная коллекция questMarkers | 5 записей; нельзя автоматически считать их теми же 2 маркерами worldMap |
| Предметы/материалы/торговцы | 257 / 155 / 8 |
| Боевые карты/навыки/VFX | 5 / 17 / 3 |
| Рецепты и визуальные профили | 41 рецепт, 9 visual profiles, 1 сет |
| Изображения/листы/звук | 579 images, 10 imageSheets, 32 sounds |
| Биомы/деревья | 6 / 12 |
| Профессии | 107 professionSkills, 74 carpenterItemTemplates, 4 workshops |
| Кузнец | 2 forge tiers, 2 modules, 3 tools, 4 quality tiers, 1 visual preset, 1 balance record |
| Sprite Studio | 7 body templates, 6 animation sets, 9 equipment bindings, 3 sprite profiles |

В этом снимке нет повторных ID внутри проиндексированных коллекций. Это не проверка всех межколлекционных ссылок. Количество шахт, веток профессий и player item instances нельзя установить по одному этому файлу — часть данных находится в браузере.

## Карта всех разделов

| Маршрут | Инструменты и данные, которые сохраняем | Основные исходники |
| --- | --- | --- |
| `/admin` | Статус контента, seed-кнопка, zoom/скорость героя; последние настройки относятся к runtime preferences | `admin/pages/DashboardPage.tsx`, `worldmap/worldMapRuntimeSettings.ts` |
| `/admin/backup` | Full export, preview, dry run, add missing, merge by ID, replace, конфликты и ссылки; резервные копии | `admin/pages/BackupPage.tsx`, `services/content/contentApi.ts` |
| `/admin/items` | Тип/подтип/слот/редкость/хват, диапазон урона и типы, требования, характеристики, equipment/use effects, augments, sockets, upgrade rules, set ID, изображения/звук/лор | `admin/pages/ItemsPage.tsx`, content models, rpg-domain |
| `/admin/item-instances` | Уникальные вещи игрока и effective snapshot отдельно от каталога; поиск, просмотр, удаление экземпляра | `admin/pages/ItemInstancesPage.tsx`, `services/playerItemInstances.ts` |
| `/admin/item-sets` | Состав, бонусы/штрафы по порогам, эффекты, иллюстрации, preview, JSON | `admin/pages/ItemSetsPage.tsx` |
| `/admin/materials` | Категория/редкость/регион, роли и профессии, свойства крафта, кузнечные свойства, допустимые шаблоны, связь с item | `admin/pages/MaterialsPage.tsx`, `admin/components/*Material*` |
| `/admin/loot-tables` | Источник и ID источника, шансы/количества/веса, средняя добыча, три режима импорта | `admin/pages/LootTablesPage.tsx` |
| `/admin/crafting-recipes` | Тип/профессия/станция, inputs/outputs, уровень/навыки/blueprint/quest, затраты/время, шанс и failure mode, result pools, visual profiles | `admin/pages/CraftingRecipesPage.tsx` |
| `/admin/skills` | 14 вкладок: основное, уровни, costs, damage/effects, VFX, target/cast, requirements, acquisition, class/race rules, runes, shamanism, risks, preview | `admin/skills/SkillForm.tsx` и дочерние редакторы |
| `/admin/visual-fx` | Атлас/анимация, caster/target/projectile/area, placement, anchor, rotation, scale/blend/depth, projectile lifecycle, shake/audio, sequence preview | `admin/pages/VisualFxPage.tsx`, `admin/visual-fx/*` |
| `/admin/quests` | Шаги и objectives, conditions, rewards, failure consequences, triggers, репутация, изображения, validation, статусы и повторяемость | `admin/pages/QuestsPage.tsx`, `types/quest.ts`, quest services |
| `/admin/quest-items` | Отдельный quest inventory, изображения, drop/sell/transfer, cleanup после завершения, debug persistence | `admin/pages/QuestItemsPage.tsx` |
| `/admin/quest-interactions` | Связи zone/object/item/NPC/quest/step/objective, requirements, choices/effects, репутация/подданство, consume/hide | `admin/pages/QuestInteractionsPage.tsx` |
| `/admin/npcs` | 11 вкладок: идентичность, изображения, размещение, combat stats, skills, inventory/loot, trade, dialogues, quests, behavior, validation | `admin/pages/NpcsPage.tsx`, `types/npc.ts`, NPC services |
| `/admin/dialogues` | Граф nodes/choices, start node, условия/эффекты, NPC/quest links, mine action, голос/музыка, репутация/подданство, preview/validation | `admin/pages/DialoguesPage.tsx`, dialogue services |
| `/admin/merchants` | City/location IDs, ассортимент/цены/stock, торговля материалами, world-sim trader и создание архетипа | `admin/pages/MerchantsPage.tsx` |
| `/admin/images` | Загрузка, список, preview, resize с сохранением копии, удаление | `admin/pages/ImagesPage.tsx`, `services/content/imageService.ts` |
| `/admin/sprite-studio` | Control/Playground/Visual Forge/Bindings; body templates, anchors, clips, profiles, visual/equipment bindings, runtime assembly rules, resolver preview, validation/export | `admin/pages/SpriteStudioPage.tsx`, `admin/spriteStudio/*` |
| `/admin/cities` | Карта города и выбор геометрии мест; main/lore/population/rule/gameplay/locations/images/audio | `admin/pages/CitiesPage.tsx`, `types/city.ts` |
| `/admin/locations` | Main, state variants, внутренние areas, NPC/merchants/quests/dialogues/battleMaps, entry requirements, effects, JSON | `admin/pages/LocationsPage.tsx`, `types/location.ts` |
| `/admin/zone-editor` | Карта мира, 6 логических слоёв, geometry tools, проходы, markers/NPC, location sprites, условия и связи, диагностика, history/JSON | `worldmap/WorldMapScreen.tsx`, `WorldMapCanvas.tsx`, `ZoneEditorPanel.tsx` |
| `/admin/battle-maps` | Сетка и viewport, клетки/вода/сложность/укрытия, spawn/exit/extraction, objects/traps/NPC/triggers, history, asset/audio refs | `components/BattleMapEditor.tsx`, battle map contracts |
| `/admin/diplomacy` | Акторы королевств/рас/фракций, directed global relations, war/target rows, import modes | `admin/pages/DiplomacyPage.tsx` |
| `/admin/world-sim` | Archetypes/routes/spawn rules/monitor/import-export; GM-команды, конфигурация и настройки визуального движения | `admin/pages/WorldSimulationAdmin.tsx`, backend `worldsim/*` |
| `/admin/sounds` | 17 категорий, slots, registry/legacy/file references, preview/upload, поиск владельцев и замена ссылок | `admin/pages/SoundsPage.tsx`, `SoundSlotsPanel.tsx`, audio/sound services |
| `/admin/biomes` | Климат/регион/опасность/вода, resource kinds/pools, tree pool, прочие resource pools и JSON | `admin/pages/LivingWorldPage.tsx` |
| `/admin/trees` | Общие данные, HP/твёрдость/устойчивость/риск/tiers/XP, wood profile, drops, биомы, images и JSON; тот же компонент | `admin/pages/LivingWorldPage.tsx`, `TreeWoodProfileEditor.tsx` |
| `/admin/professions` | 11 профессий, branches/skills, специализированные вкладки и workshops | `admin/professions/*`, `admin/mining/*`, `admin/blacksmith/*` |

Все пути в таблице, кроме отдельно обозначенного backend, относительны `apps/frontend/src`. Реестр импорта/вызовов в JSON позволяет пройти от страницы до её зависимостей.

## Вложенные редакторы, которые легко потерять

### Карта мира, города и локации — три разных уровня

У Zone Editor нормализованные координаты 0..1, circle/polygon/rect, 6 слоёв и отдельная раскраска проходов. `locationSprite` хранит imageUrl/assetKey, world/location visibility, anchor, offsets, scale и zIndex; `stateSprites` добавляет состояния. Зона также хранит условия входа/видимости, переходы, квестовый запуск, ресурсы, профессию, parent area, город/королевство/фракцию, музыку и ambient.

`City.locations[]` — вложенные городские места со своей геометрией, services, workshop/shop/NPC/quest references, unlock/visibility, encounters, battle maps, auto dialogue triggers и звуком. Это не коллекция `content.locations`.

`WorldLocation` — самостоятельная локация с state variants, внутренними `areas[]`, entry requirements, effects и ссылками. Области могут иметь доступность/видимость по состояниям и квестам. Нельзя слить эти три сущности только потому, что в UI они называются «локация».

### Профессии

- Общие вкладки всех 11 профессий: общее/навыки/ветки. Общее для ряда профессий — описание/заготовка страницы, а не универсальный CRUD всех параметров.
- Горняк: mines, depths, block tables, hazards + hazard tables, loot tables, tools; отдельный пакет merge/replace. Файл `MiningTabPlaceholders.tsx` вопреки имени подключает настоящие редакторы — его нельзя пометить заглушкой по названию.
- Кузнец: forge tiers/modules/tools, stages, quality, visual preset, XP/balance, audio, skill/branch package.
- Плотник: trees/wood profile, 74 шаблона в снимке, инструменты, повозки/транспорт, профессии и связи с рецептами/материалами.
- Мастерские: profession/workshop kind, интерьер, аренда, access rules, interaction points; используются из NPC, города и локации.

### Графика уже имеет контракты

Старый `ImageSheetPicker` умеет выбирать обычную картинку или frame зарегистрированного imageSheet, задавать размеры клетки и передавать `GameImageRef`. Есть нормализация legacy URL, материализация frame, presets загрузки, runtime image resolver.

Sprite Studio уже содержит body/animation/profile/binding/assembly contracts. Новый Python importer должен поставлять данные в эту библиотеку через явное сопоставление; отдельный бесконечно растущий реестр с другими ID создаст потерю связей. Генераторы/Phaser preview сохраняются как имеющиеся инструменты UI, но подтверждение C# отображения требует отдельного runtime adapter.

## Где находятся данные

| Источник | Содержимое | Что требуется при миграции |
| --- | --- | --- |
| Content API `/api/content/*` | Основные коллекции, world-map, картинки/аудио, preview, import/export/validation/autosave | Экспорт snapshot, проверка ID/ссылок, бинарные ресурсы, read-only original, versioned import |
| Backend file storage | Рабочий JSON и резервные копии; путь выбирается конфигурацией | Установить фактически используемый файл; не выбирать старый content-db.json просто по имени |
| `content.worldSim` + `/api/world-simulation/*` | Архетипы/маршруты/spawn rules; active entities/monitor и GM commands отдельно | Отделить определения от runtime state; перенос конфигурации не равен переносу поведения/экономики |
| `services/miningRepository.ts` | `theend.mining.*` в localStorage: шахты, глубины, таблицы, инструменты | Отдельно выгрузить пакет из нужного браузерного профиля; defaults не заменяют авторские изменения |
| `services/professionBranchRepository.ts` | `theend.professionBranches.v1` в localStorage | Мигрировать ветки, exclusive groups, prerequisites и связи навыков |
| `services/professionSkillRepository.ts` | `theend.professionSkills.v2`, с синхронизацией backend | Явно сверить локальную и серверную версии, включая изображения, без тихого выбора одной |
| `services/playerItemInstances.ts` | Реестр уникальных вещей игрока | Это данные сохранений, не новые шаблоны каталога; сохранить snapshots/overrides и владельца |
| `zoneEditorStorage.ts` | Карта сохраняется через backend; `editorDataDraft` только в памяти; view settings в localStorage | Не принимать слово Storage за надёжный offline save |
| Runtime preferences/профиль | Камера, Phaser movement tuning, discovery, quests, flags, персонажи и т.д. | Отделить настройки редактора от сохранений игры и gameplay definitions |
| PNG/WebP/audio и uploads | Часть JSON — лишь ID/URL/frame reference | Манифест ресурсов с hash, проверка наличия, перенос относительных путей, упаковка реальных файлов |

`theend_runtime.local.json` содержит runtime accounts/characters/arenaData. Его содержимое не включалось в этот отчёт: перенос контента не должен случайно импортировать или публиковать аккаунты/сохранения.

## Риски и обнаруженные ограничения

1. **Недоступный backend и запасные данные.** В открытом Zone Editor видны 1 зона/0 регионов, хотя файл содержит 17/3. Инициализация умеет оставить текущий запасной набор при ошибке загрузки; после failed load код разрешает обычные saves. До восстановления соединения нужна защита от записи fallback поверх настоящей карты, понятное load state и явная операция нового проекта.
2. **История не общая для всех сущностей.** `ZoneEditorSnapshot` включает zones/regions/draft/selectedZoneId. Маркеров и NPC там нет; NPC placement вызывает отдельный saveNpc. Нельзя обещать глобальное Undo на весь workspace, пока это не объединено командами/транзакциями. Лимит старой истории — 100 полных снимков; для огромной карты нужны изменения по командам/чанкам.
3. **Два места questMarkers.** В общей коллекции — 5, внутри worldMap — 2. Нужны сравнение ID/полей, происхождение и правила разрешения конфликтов; простое сложение/дедупликация может менять смысл.
4. **Карта не содержит весь мир.** Текущий C# LegacyMapImport архивирует выбранный worldMap; NPC definitions/mapBindings, cities, locations, quests, images и worldSim в этот archive не попадают. Даже передача полного content envelope в этот importer не превращает его в полный импорт проекта.
5. **Неполный список BackupPage.** `CONTENT_KEYS` перечисляет 19 коллекций; в реальном снимке есть, например, locations, diplomacy, recipes visuals, professions и sprite collections. Preview/unknown warnings/duplicate/conflict checks поэтому покрывают не всё и могут называть известные backend коллекции неизвестными. Сам export берёт backend payload целиком: это не доказательство, что экспорт уже удаляет эти коллекции. Нужен тест полного кругового переноса.
6. **LocalStorage не охвачен full content backup.** Шахты, ветки и instances нельзя считать сохранёнными по факту наличия кнопки Full Content JSON.
7. **Проходимость имеет разные профили.** У игрока старый `blocked` замедляет, у NPC запрещает проход. Также отличаются серверная и клиентская трактовки смешанной сетки. Существующие TS→C# fixtures надо сохранить и расширять.
8. **Разные системы координат.** Нормализованная мировая карта, городские/внутренние формы и tactical grid с cellSize/gridOffset — разные пространства. Требуются именованные преобразования; damage range в клетках нельзя без решения приравнять к метрам C#.
9. **Текущий WorldMapScreen сильно связан с игрой.** Его editorLayout находится в компоненте примерно на 13 тысяч строк вместе с персонажем, диалогами, профессиями и боем. Выделять editor controller/view нужно постепенно, сохраняя существующие компоненты и отключая игровые побочные эффекты в admin mode.
10. **Подготовленные разделы не реализованы.** LivingWorldPage plants/animals/fish/monsters/events показывает явные заглушки. Пулы соответствующих ID в биоме есть, но это не готовые экологические симуляции.
11. **UI и runtime разные по степени готовности.** Registry/preview навыка или VFX не подтверждает работу эффекта в C#. Настройки скорости Phaser относятся к прежнему renderer; переносится их смысл после измерений, а не произвольные числовые коэффициенты.
12. **Нет результата проверки бинарной переносимости.** Наличие 579 image records не подтверждает наличие 579 доступных изображений. Нужны обход реальных asset references, hash/размеры/crops и пробная сборка без старых абсолютных путей.

## Безопасный порядок переноса

1. Установить источник проекта: рабочий content snapshot, worldSim, отдельные браузерные пакеты профессий/веток, ресурсы и по необходимости отдельные сохранения. Зафиксировать происхождение, versions, hashes, ID и counts. Исходники остаются доступными для отката.
2. Ввести единый project manifest/resource registry и таблицу legacy ID → stable ID. Сначала import/dry run/diagnostics; неизвестные данные сохранять в migration archive. Отчёт о сохранении не заменяет исполнение поля.
3. Выделить существующий React editor controller/view из игрового WorldMapScreen. Общие canvas/inspector/history оставить узнаваемыми; API хранения подключить через явный content transport. Любая неудачная загрузка блокирует перезапись неизвестного исходного проекта.
4. Подключить C# viewport и рисование terrain/props в этот workspace. На нём же редактировать прежние зоны, маркеры, проходы и NPC bindings. Пересчёт normalized↔world coordinates проходит отдельные round-trip проверки.
5. Объединить команды объектов, markers, зон, проходов и NPC placements в транзакционную историю. Для связанных коллекций — согласованное сохранение, для большой карты — dirty chunks.
6. Переносить семантику C# по зависимостям: геометрия/движение → взаимодействия/состояния → персонаж/предметы → combat/effects → quests/dialogues → профессии/экономика/worldsim. На каждом шаге сверять с исполняемым TS, а не только с UI.
7. Закрывать этап реальным сценарием на пользовательском контенте и автономной сборкой. Старую систему отключать после выполнения обязательной матрицы, а не после появления нового окна.

## Обязательные сценарии паритета

| Сценарий | Что сравниваем |
| --- | --- |
| Открыть/сохранить/открыть весь проект | Коллекции, ID, неизвестные поля, paths, hashes, markers из обоих источников |
| Потерять backend при загрузке/сохранении | Нет перезаписи исходника fallback-данными, черновик доступен для восстановления |
| Нарисовать проход/стену и выполнить Undo/Redo | Точная сетка, порядок перекрытия, один мазок — одна команда, результат после reload |
| Нарисовать объект, вращать/масштабировать, менять слой | Pivot/Y-sort/transform/collision одинаковы в editor и Play |
| Войти в город и выбрать место | Та же геометрия, services, NPC/quests/workshops/encounters и условия unlock |
| Локация active→destroyed→restored | Картинка, canEnter, internal areas, references и требования меняются согласованно |
| Разместить NPC и перезапустить проект | Сохранён mapBinding; статичный NPC не дублируется сущностью worldsim |
| Пройти NPC dialogue→quest→objective→reward | Тот же граф, flags/items/reputation/citizenship, visibility и cleanup quest items |
| Ударить мечом/применить навык | Геометрия попадания и timing; после подтверждения попадания — согласованные costs/damage/effects |
| Экипировать предмет с сокетами и сетом | Effective stats, активация/деактивация augment, thresholds; instance отличается от template |
| Пройти рецепт/кузню/шахту/рубку/мастерскую | Inputs/outputs, durability/качество/риски/XP, drops, дерево/материал/шаблон и навыки |
| Изменить экипировку в Sprite Studio | Body, clip, equipment layers/anchors и binding ID совпадают на world/battle/paperdoll surface |
| Перенести звук и VFX | Владелец ссылки, событие запуска, spatial/placement settings, loop/fades; ресурсы реально в сборке |
| Запустить 1000+ мировых / 250 активных NPC | Конфигурация и поведение, бюджеты AI/pathfinding/physics/render/IO; synthetic scheduler probe недостаточно |

Сценарии выше — приёмка будущих этапов. Этот аудит их не выдаёт за уже пройденные проверки. На этом шаге изменены только документация и инструмент инвентаризации; игровая логика и пользовательский контент не переписывались.
