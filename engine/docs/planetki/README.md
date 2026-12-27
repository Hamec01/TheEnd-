# Наработки из PlanetKI

Материалы нашей стратегии [PlanetKI](https://github.com/Hamec01/planetKI) (снимок `2880747f`, 12.10.2026).
**Это только справочник.** Игра и редактор ничего отсюда не берут: ни кода, ни чисел. Когда дойдёт дело до какой-то
системы — берём отсюда мысль, решаем, как она выглядит в THE END, и пишем заново.

- `design/` — все документы проекта без изменений (кое-где только проще имя файла; `dock_*` — бывшая папка `dock`).
- `source/` — исходники Godot (`.gd`), где эти системы уже были сделаны: точные числа и порядок действий.
- Картинки, сцены и экраны интерфейса не перенесены — они остались в самом PlanetKI.

## Что где искать

| Система | О чём | Документ | Исходник |
|---|---|---|---|
| Звери | 24 вида и детёныша: жизнь, урон, броня, нрав; стаи, выводки, бегство, приручение | `ANALYSIS_AND_DESIGN_QUESTIONS` §6, `PlanetKI_Combat_Weapons_Experience_v2`, `PlanetKI_Hunt_House.txt` | `simulation/wild_animal`, `simulation/wildlife_manager` |
| Живые жители | потребности, память, реакции на события, отношения, семьи | `NPC_ALIVE_SYSTEM_TZ`, `PlanetKI_Living_Settlement_TZ_v2` | `simulation/citizen_npc`, `npc_relationship_graph`, `npc_event_reactor` |
| Психика и поступки | стресс, уныние, озлобление, помешательство; кражи, драки, месть по своей воле | `NPC_ALIVE_SYSTEM_TZ` | `simulation/npc_psyche`, `npc_intentions` |
| Разговоры | разговор вождя с жителем | — | `simulation/npc_dialogue` |
| Поселение | жильё, стройка, труд, склады, перевозка, еда | `PlanetKI_Stage1_Living_Settlement_Implementation_TZ`, `PlanetKI_P01_NPC_Hut_Woodcutter_TZ`, `dock_buildings` | `simulation/settlement`, `building_*`, `economy_sim`, `task_service` |
| Профессии | лесоруб, охотник, рудокоп, скорняк, ремесленник: весь цикл работы | `PlanetKI_Woodcutter_Camp`, `PlanetKI_Foraging_Post_Agriculture`, `PlanetKI_Hunt_House.txt` | `simulation/professions/*` |
| Ресурсы природы | узлы, истощение, восстановление леса | `dock_Res` | `simulation/map_resource_manager` |
| Население | возраст, рождаемость, смерть, переселение | `dock_population` | `simulation/population_sim` |
| Законы и власть | законы, режимы, совет старейшин, заговор и переворот, поступки правителя | `dock_law` | `simulation/law_system`, `elder_council`, `coup_plot`, `ruler_deeds` |
| Религия и культура | веры, расколы, память народа | `dock_relig` | `simulation/religion_system`, `culture_memory` |
| Бой и снаряжение | единый расчёт урона, брони, навыков оружия; генералы, армии | `PlanetKI_Combat_Weapons_Experience_v2`, `dock_combat`, `dock_units` | `combat/*`, `simulation/army_system` |
| Государства | дипломатия, вассалы, поведение соперников | `dock_diplomacy`, `dock_ai-bot` | `simulation/faction` |
| События | цепочки событий, из которых растёт народ | `STAGE1_CIVILIZATION_EVENTS_v3_SOURCE_OF_TRUTH`, `dock_happend` | `events/*` |
| Мир | биомы, создание карты и звёздной системы | `dock_WORLD-GENERATION` | `world/*` |
| Общее | решения, этапы, развитие, экран | `GAME_DESIGN_DECISIONS`, `dock_ROADMAP`, `dock_upgrades`, `dock_UI-WIREFRAME-SPEC` | `simulation/tech_tree` |

Документы местами спорят друг с другом: это рабочие черновики разных дней. Для этапа 1 сами авторы главным считали
`STAGE1_CIVILIZATION_EVENTS_v3_SOURCE_OF_TRUTH`.
