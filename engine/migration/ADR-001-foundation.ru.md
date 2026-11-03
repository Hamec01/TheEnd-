# ADR-001 — изолированная основа проекта

Дата: 22.10.2026. Объём: MIG-003…006, SYS-01/02/35. Статус: реализовано для пустого проекта; не решение о переносе всего RPG-каталога.

## Решение

Источник транспортных типов — `schemas/v1/foundation.schema.json`, JSON Schema 2020-12. Репозиторный `foundation-schema-gen 1.0.0` генерирует C# records и TS interfaces, включая встроенную неизменённую схему. Python 3.11.9, .NET SDK 10.0.402, Node 24.15.0, TypeScript 5.9.3. Генератор не требует сторонних Python пакетов. Неподдержанные keywords останавливают генерацию; не возникает fallback any/object.

Подмножество: closed objects со всеми required полями, explicit nullable primitive, ref, array, scalar, enum, minimum/maximum, min/maxLength, min/maxItems, pattern. Nullable reference-unions и arbitrary unions пока не поддерживаются. C# wire enum пока строго проверяемые строки, TS — literal unions; доменные enum при расширении маппятся явно. Runtime validators C#/TS интерпретируют одну generated schema. `--check` входит в engine/check.ps1. Wire fixture проходит JS JSON → C# → JSON → TS validator.

Стабильные project/session IDs — GUID с префиксом; Space/Chunk IDs отдельны. Имена и пути не используются вместо ID. Один world-main, origin chunk index, произвольные положительные bounds до 1 000 000 м; 64 м — технический размер чанка, не результат benchmark. В v1 нет placements и фактического streaming; origin entry не объявляется загруженной геометрией всей карты.

## Владельцы записи

| Данные | Writer / хранение |
| --- | --- |
| Новый ProjectDocument, revision, undo/redo, receipts | C# ProjectRepository; project.json внутри каталога с ID |
| Подложка | C# импорт content-addressed PNG/JPEG до 64 МБ; staging не меняет проект. Attach — обычная revisioned editor.batch |
| Опубликованный ContentPackage | C# PackageSessions; отдельная директория packages/package-hash, отдельная копия ассетов |
| GameSave, clock, RNG state, receiptIds | C# PackageSessions; отдельная saves/session-id.json |
| Старые definitions, mining, trees, character saves | Прежние writers без переключения; их импорт/перезапись этой вертикалью отсутствует |
| Sidebar/preferences | Существующий TS UI, не ProjectDocument |

Корень по умолчанию `%LOCALAPPDATA%/TheEnd/projects`; `THEEND_PROJECTS_ROOT` задаёт другой корень до запуска. HTTP-клиент не принимает произвольный filesystem path. Проверка ID и канонических asset URI исключает выход за корень. Новый endpoint family `/api/foundation/*` сосуществует с legacy bridge; общие contracts не импортируют village DTO.

Editor batch валидируется целиком до изменения project/history. Команда с expectedRevision отклоняется при конфликте. Accepted и rejected receipts сохраняются; тот же ID/тот же payload возвращает прежний результат, другой payload с тем же ID отклоняется. Undo/Redo создают новую монотонную ревизию, история переживает перезапуск. Пока история/receipts не compact-ятся: production размер/политика retention остаются работой до широкого использования.

Запись: уникальный temp рядом с target → Flush(true) → замена rename → cleanup temp при ошибке. Невалидные данные/неудачная запись не запускают template fallback. Ошибка до замены оставляет прежний файл. Не заявляется гарантия аппаратного сохранения metadata при внезапном отключении питания.

Пакет hash = SHA-256 от rulesVersion + канонической generated DTO serialization; asset hash входит в DTO. Повторная публикация возвращает тот же пакет. Load проверяет schema, project refs, hash и bytes ассетов. JSON с неизвестными полями отклоняется, исходный файл не перезаписывается. Authoring draft с будущими RPG-узлами пока не поддержан: их импорт должен появиться отдельным editor storage расширением, до active Publish.

Play читает копию immutable package. Серверный PeriodicTimer 30 Hz меняет worldTick независимо от HTTP/UI; пауза явная. Это только clock/save foundation, не принятый игровой scheduler R04. RNG state сохраняется, игровые RNG потребители ещё не перенесены. Ledger envelope предусмотрен; проверена идемпотентность редакторных команд, не объявлена готовой экономическая exactly-once транзакция. Load проверяет package ID/hash, rules/schema. Stop не пишет в authoring.

## Почему инфраструктура развивается при неполном R00

В file-mode активный каталог доступен и не изменяется. Два browser origin выгружены read-only; БД остаётся непрочитанной после отдельной неуспешной read-only попытки. До полного R00 нельзя очищать/переключать существующие хранилища. Независимая вертикаль создаёт только новые пустые проекты в отдельном корне; это техническая корректировка последовательности без изменения поведения старой игры. Неполный gate не замаскирован под verified.

## Проверки и дальнейшая граница

FoundationChecks: restart/replay/rejected receipts, stale revision, atomic batch, Undo/Redo, missing/null/unknown/enum/version, path escape, write failure, reference staging, immutable package, clock pause, save/restart/load, wrong package/corruption. TS validator проверяет C# roundtrip fixture. Реальный browser workflow и HTTP сценарий описаны в audit/MIG-003-006.ru.md.

Дальнейший объём — по единственному roadmap: завершение R00 provenance/полноты, затем gate R02 host/GPU. Не расширять VillageGameplay вместо общего проекта. Архитектура не принимает решений о кольцах, управлении боем, балансе и смерти персонажа.
