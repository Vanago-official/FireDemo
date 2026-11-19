# FireDemo

Кооперативна гра від першої особи про незграбних пожежників (LAN, 1–4 гравці).
Конкурсне демо, створене за допомогою AI (Claude Code + Unity MCP).

## Запуск
- Unity **6000.3.29f1**. Відкрити папку проєкту в Unity Hub (рекомендовано аргумент `-force-vulkan` на Linux з Intel GPU).
- Сцена: `Assets/_Project/Scenes/Main.unity`.

## Як грати по мережі
1. Один гравець натискає **Host**.
2. Інші вводять IP хоста і натискають **Join** (порт UDP `7777` має бути відкритий).

## Керування
WASD — рух, миша — огляд, Shift — біг, Space — стрибок, E — взаємодія, ЛКМ/ПКМ — інструмент, Esc — меню.

## Документація
- `docs/GDD.md` — дизайн
- `docs/ARCHITECTURE.md` — архітектура
- `docs/ROADMAP.md` — план
- `docs/AI_WORKFLOW.md` — як використовувався AI
- `docs/decisions.md` — журнал рішень

## Ліцензії асетів
Див. `Assets/ThirdParty/*/LICENSE*`.
