# 06. Все мини-игры и все древа навыков — обязательный перенос

**Прямое уточнение пользователя 21.10.2026:** «сохраняем все мини игры — все древа навыков; функционал хороший, нужно его перенести на новый движок».

Это защищённый объём работ. «Пересоздать оружие/магию/материалы/NPC» не разрешает удалять мини-игры, деревья, их условия и эффекты. Можно заменить привязку к старому предмету или оформление навыка, сохранив смысл и связь через migration map. Исключить рабочую мини-игру/ветку из окончательной миграции может только новое прямое решение пользователя.

## 1. Что именно сохраняется

У мини-игры: механика и последовательность стадий, управление/тайминг, визуальная обратная связь, условия входа, инструменты/станки/сложность, риск/ошибки/качество, состояния успеха/провала/выхода, награды/XP/потери, влияние навыков и рабочих материалов. Сохраняются исходники и необходимые картинки/звук до проверенного переноса. Если игру собираются переделывать позднее, сначала сохранить её рабочую версию и контракт.

У дерева: все деревья/ветки/узлы/связи, названия/описания, позиции и иконки, costs/ranks/required levels/skills/branches, взаимные блокировки, выбор специализации, конечные испытания, modifiers/unlocks, условия действия эффектов. Существующий progression state архивируется отдельно и по принятой политике переносится; новое прохождение может стартовать без изученных навыков, но само дерево не исчезает.

Не требуется сохранять TS как язык расчётов. UI/анимационный renderer допускается переиспользовать; истинные правила, таймеры, RNG, результат, XP, владение ресурсами и learned state переходят в C#.

## 2. Найденные источники мини-игр

Это стартовый реестр по чтению workspace, не утверждение о полном playthrough всех вариантов. R00 расширяет его по imports/call sites и реальному запуску. Отдельные каталоги без исходников не выдавать за готовую реализацию.

| ID | Игра / варианты | Источник | Особенности переноса |
| --- | --- | --- | --- |
| MINI-01 | Кузнец | `apps/frontend/src/features/blacksmith/*`, `apps/frontend/src/admin/blacksmith/*`, `packages/rpg-domain/src/blacksmith-session.ts`, `apps/backend/src/blacksmith/*` | prep/heat/strike/quench/finish; recipe/custom_forge/item_work, quality/defects/bonuses, modules/tools/forge tiers. Привязки новых материалов заменить явно |
| MINI-02 | Добыча/шахта | `apps/frontend/src/features/mining/MiningPhaserRenderer.tsx`, `services/miningRuntime.ts`, miningRepository, `admin/mining/*`, mining types | Запас ударов/энергии, depth/block tables/hazards/loot/tools, skill effects per run/per depth; отделить render от RNG/runtime |
| MINI-03 | Плотник, workshop/craft/arcade | `apps/frontend/src/professions/carpenter/game/*`, `game/craftMiniGame/*`, `minigames/arcade/*`, carpenterCraftMiniGameAdapter/Commit | Проверить реально разные режимы: качество, integrity, ошибки, risk, traitRetention, результат компонента. Не удалять один как «дубликат» по названию |
| MINI-04 | Дровосек / распил | `mini-games/Woodcutter-Mini/artifacts/3d-game/src/game/scenes/{GameScene,SawScene,...}` | Сохранить оба режима и terminal flows. Сравнить с плотником, общего происхождения недостаточно для объединения |
| MINI-05 | Рыбалка | `mini-games/Profession-Game-Maker/lib/fishing-mini-game/src/FishingMiniGame.ts` | Собственная game session/результат/тайминг, общий adapter к миру/инвентарю |
| MINI-06 | Ювелир | `mini-games/Profession-Game-Maker/lib/jeweler-mini-game/src/JewelerMiniGame.ts` | Своя механика качества/ошибок; исходный UI не заменять универсальной кнопкой Craft |
| MINI-07 | Рунорез | `mini-games/Profession-Game-Maker/lib/rune-carver/src/RuneCarverMiniGame.ts`, `types.ts` | Рисование/проверка руны и result profile изучить отдельно, RNG/score/выдача в C# |
| MINI-X | Остальные обнаруженные варианты | Все call sites mini-games, профессий и панелей, добавляемые в R00 | Обязательны к учёту; отсутствие в этой начальной таблице не разрешает удалить |

`Profession-Game-Maker/artifacts/3d-game/src/App.tsx` явно подключает fishing/jeweler/runecarver и показывает самостоятельный UI. Наличие callback, пишущего результат в console, не доказывает интеграцию с инвентарём THE END. В новом движке нужна игровая transaction receipt, но standalone игру и её механику сохранить.

На момент проверки папки `mini-games/Carpenter-Mini-Game` и `mini-games/kuznec mini-game` пусты. Это не означает, что этих мини-игр нет — рабочие источники найдены внутри frontend/domain. `mini-games/Gemstone-Miner` содержит конфигурационные файлы, но исходники игры не найдены и в просмотренном HEAD вложенного Git; проверить другие доступные архивы/источники в R00, не воссоздавать догадками и не считать её полноценно просмотренной. Встроенная mining-механика учитывается независимо.

## 3. Источники деревьев

| Источник | Содержимое / риск |
| --- | --- |
| `content.professionSkills` | В прочитанном файле 107 записей; это число навыков, **не число деревьев** |
| `services/professionBranchRepository.ts` | Ветки в `theend.professionBranches.v1`, normalization, seed/default merge; backup JSON контента один их не охватывает |
| `types/profession.ts` | Skill/Branch, exclusive groups, prerequisites, positionX/Y, effect conditions и limits per run/depth |
| `services/professionSkillTreeUtils.ts` | Логика открытия веток/финальных условий, часть конкретных ID захардкожена |
| `features/professions/SkillTreeView.tsx`, Node/DetailsPanel | UI связей, locked/available/learned/blocked, раскладка/пояснения |
| `admin/professions/ProfessionBranchEditor.tsx`, ProfessionSkillEditor, `admin/pages/ProfessionBranchesPage.tsx` | Авторские формы и операции над деревьями |
| `services/playerProfessions.ts`, `rpg-domain/professions.ts`, PlayerProfessionsPanel | Прогресс/XP/изученное/выбор и вызовы правил |
| `features/blacksmith/blacksmithSkillEffects.ts`, mining effects/runtime, carpenter rules | Реальное применение эффектов, а не только наличие полей в узле |
| Skill acquisition/requirements, race/class/rune/shamanism в `admin/skills/*` и `rpg-domain/skills/*` | Связи боевых/магических навыков; включить все реально найденные графы/цепочки, не ограничиваться professionSkills |

В перечне профессий сейчас 11: горняк, кузнец, плотник, кожевник, ювелир, рунорез, рыбак, повар, охотник, алхимик, травник. Наличие профессии не доказывает отдельную мини-игру для неё; наличие standalone дровосека не позволяет забыть его из-за отсутствия отдельной двенадцатой строки профессии.

Для каждого дерева агент создаёт паспорт: tree ID, источник, root nodes, node/edge counts, groups, effects, player storage keys, UI entry, тестовый набор изучения и unlocked outcomes. Сверить и implicit prerequisites из кода, и explicit edges данных.

### Пример реально найденного скрытого правила

В `professionSkillTreeUtils.ts` есть список starter skills кузнеца и `canUnlockFinalBlacksmithTrial`: проверяет выбранные master paths и минимум пять изученных навыков в каждой, затем требует не меньше двух подходящих путей. Простого экспорта нарисованных стрелок недостаточно — условие исчезнет.

В новом контракте это должно стать именованным rule node, например «Выбрано минимум 2 мастерских пути, в каждом изучено минимум 5 навыков» с typed references/порогами; его C# executor покрывается теми же граничными случаями 1/2 путей и 4/5 навыков. Пользователь не обязан редактировать список ID в TS, чтобы изменить дерево. Сначала сохранить существующий смысл, не упростить до общего `requiredLevel`.

## 4. Протокол переноса одной мини-игры

1. **Паспорт и исходный trace.** Записать entry point, render/runtime split, входные параметры, RNG/time sources, stages, allowed actions, terminal reasons, skill inputs и результат. Сохранить короткие успешный/ошибочный/прерванный replay и визуальное evidence.
2. **Зафиксировать семантику.** Rules version, units, clamp/rounding, equality boundaries, risk/quality/grade tables. Случайность и часы обернуть воспроизводимым test adapter исходника, не менять баланс по ходу порта.
3. **Общий work envelope, отдельная логика.** SessionId, actor/station, recipe/template, inventory reservation, rules/content version, seed/state, timing, sequence, effective skill bonuses, stage-specific payload. Fishing и кузня не обязаны иметь одинаковые стадии.
4. **Чистое C# исполнение.** Start/ApplyInput/Tick/Cancel/Save/Restore. Не принимать конечный score/loot от UI. Сравнить последовательные snapshots/результаты с исходником на одних fixtures, оговорив float tolerances.
5. **Подключить существующий UI.** Заменить владельца state на C# adapter, оставить узнаваемую механику/управление/feedback. Под latency чувствительную игру измерить фактическое время input и render; перенос, который математически совпал, но стал неуправляемым, не принят.
6. **Связать с миром.** Station capability, материалы, инструменты, дерево, XP, item-instance output. Один completion receipt выдаёт результат ровно один раз; отмена/потеря связи не освобождает ресурсы дважды.
7. **Сохранения.** Точный resume или согласованная безопасная политика паузы для чувствительной стадии, без free reroll/дублирования награды. Старый прогресс не переписывается source data.
8. **Приёмка и переключение.** UI/workflow+trace parity+негативные кейсы. Только затем убрать старый игровой TS executor из активного пути; код/fixtures остаются в архиве до общей R13 проверки.

Переиспользование mini-game renderer на TS допустимо: это presentation. Сохранить полностью самостоятельную TS мини-игру, которая вычисляет результат и отдаёт C# только `success=true`, — не полный перенос двигателя правил. Переходный режим можно иметь с маркировкой; конечную приёмку им не закрывать.

## 5. Перенос одного дерева

1. Выгрузить данные, rules и layout; построить graph/report orphan/dangling/cycle. Существующие циклы не «исправлять» удалением узлов без разбора смысла.
2. Стабильные node/branch IDs и versioned SkillTreeDefinition; PlayerSkillTreeState отдельно. Ранги, цена, prerequisites и exclusivity не теряются.
3. Перенести eligibility/spend/unlock в C#. UI показывает возвращённые `available`, `blocked`, reasons и effect previews.
4. Создать typed effect registry; каждый найденный effect type имеет handler, validation, editor и паритетный тест. Неизвестный `params` не silently ignored.
5. Проверить новое дерево без покупок и старое learned state. Если прежний skill привязан к удалённым gloves/старому заклинанию, сохранить узел/зависимости и показать explicit remap requirement. Не удалить ветку вместе с предметом.
6. Проверить, что learned skill действительно влияет на mini-game/world/craft, а refund/respec, если он существует и разрешён, снимает этот эффект без дублей. Новое право respec не выдумывать.

## 6. Дополнительные acceptance gates

| ID | Требование |
| --- | --- |
| MG-01 | Реестр покрывает все найденные standalone/embedded мини-игры и их варианты; пустые/недоступные источники явно отмечены |
| MG-02 | Для каждой игры успешный, провальный и отменённый trace сохраняет стадии/итог/стоимость при одинаковых seed/input/bonuses |
| MG-03 | Тайминг/управление и визуальный feedback проверены человеком; ввод не зависит от HTTP polling cadence |
| MG-04 | C# отвергает незаконный этап/инструмент/ресурс/повтор action sequence; UI не может выдать себе score |
| MG-05 | Save/restore/cancel/reconnect не дают reroll, двойной output, XP или возврат материалов |
| MG-06 | Навыки, качество инструмента, материал и сложность влияют согласно исходной поддержанной механике |
| MG-07 | Release работает без standalone dev сервера mini-game; source/required assets сохранены |
| TREE-01 | Все tree/branch/node IDs и meaningful edges/implicit rules сопоставлены; count diff объяснён |
| TREE-02 | Недоступный по level/points/prerequisites/exclusive group узел не изучается через прямой API |
| TREE-03 | Atomic learn: один расход очков и один unlock; повтор command ID возвращает тот же результат |
| TREE-04 | Все special rules/финальные условия проверены на границах; не заменены более простыми |
| TREE-05 | Learned branches/ranks/XP/points/flags сохраняются и корректно восстанавливаются |
| TREE-06 | Каждый сохранённый effect type проявляется в реальной мини-игре/крафте/мире; tooltip не достаточен |
| TREE-07 | Автор меняет дерево в UI, получает diagnostics и preview, без редактирования TS/C# |
| TREE-08 | Замена предмета/магии не уничтожает graph/progression, все remap refs видны |

R05 переносит первой мини-игру кузнеца и нужную часть дерева, R11 завершает остальные. Архив и полный реестр **всех** создаются уже в R00; общий session/skill контракт — R01/R05. Финальный R13 нельзя закрыть при «потом перенесём остальные мини-игры».
