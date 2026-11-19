# Архітектура FireDemo

## Шари
```
UI ──────────► Core (події, стан гри) ◄────────── Фічі (Fire, Water, Tools/*)
                  ▲                                   │
Player ──► Interaction ──► ITool ◄────────────────────┘
   │
   └──► Net (NetworkManager, LAN-підключення)
```
- **Core** не залежить ні від чого в проєкті.
- **Фічі** залежать від Core/Interaction, але Core не знає про фічі.
- Зв'язок між системами — через події в Core (`GameEvents`) або інтерфейси, а не прямі посилання.

## Мережа (Netcode for GameObjects)
- Топологія: **host** (сервер + гравець) і до 3 **клієнтів**. Транспорт — Unity Transport, UDP, порт `7777`.
- Підключення: IP хоста вводиться в меню. (Опція пізніше: LAN-discovery через broadcast.)
- Авторитет: **сервер**. Клієнт надсилає намір (`InteractServerRpc`, `UseToolServerRpc`), сервер перевіряє і змінює стан.
- Рух гравця: owner-authoritative (`NetworkTransform` з авторитетом власника) — щоб не було затримки керування.
- Фізичні предмети: симулюються на сервері (`NetworkRigidbody`); коли гравець тримає предмет — сервер рухає його до «рук».
- Стан систем (вогонь тощо): `NetworkVariable` / `NetworkList` на сервері; VFX і звук — локально з цього стану.

## Ключові типи бази
| Тип | Де | Роль |
|---|---|---|
| `GameContext` | Core | Доступ до сервісів сцени (конфіги, менеджери) без синглтонів |
| `GameEvents` | Core | Статичні C#-події (`FireStarted`, `ToolUsed`…) для слабкого зв'язку |
| `GameStateMachine` | Core | Lobby → Playing → Results; сервер керує, клієнти отримують через `NetworkVariable` |
| `NetworkBootstrap` | Net | Host/Join/Leave, налаштування транспорту, спавн гравців |
| `PlayerController` | Player | Рух FP на `CharacterController`, ввід через Input System |
| `PlayerInteractor` | Interaction | Raycast від камери, пошук `IInteractable`, підбір/кидок |
| `IInteractable` | Interaction | `CanInteract(player)`, `Interact(player)` |
| `ITool` | Tools | `Equip`, `Unequip`, `PrimaryStart/Stop`, `SecondaryStart/Stop` |
| `ToolHolder` | Tools | Тримає активний `ITool` гравця, передає йому ввід |

## Розширення: як додати фічу
1. Нова папка `Scripts/<Фіча>/`, namespace `FireDemo.<Фіча>`.
2. Конфіг — `ScriptableObject` у `Settings/`.
3. Якщо це інструмент — реалізуй `ITool` + префаб з `NetworkObject`, зареєструй префаб у `NetworkPrefabsList`.
4. Мережевий стан — на сервері; клієнтам — `NetworkVariable`/`Rpc`.
5. EditMode-тести на чисту логіку в `Tests/EditMode/<Фіча>/`.
6. Запис у `docs/decisions.md`, оновлення `docs/GDD.md`.

## Збірки (asmdef)
- `FireDemo` — увесь runtime-код.
- `FireDemo.Editor` — editor-утиліти (тільки Editor).
- `FireDemo.Tests.EditMode`, `FireDemo.Tests.PlayMode` — тести.
