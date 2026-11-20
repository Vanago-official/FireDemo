# Архітектура FireDemo

## Шари
```
UI ─────────────► Core (стан гри, події, GameContext, інтерфейси для HUD)
                   ▲
Net ───────────────┤
Player ──► Interaction ──► Tools (ITool, ToolHolder)
   ▲            ▲
   │            │
Фічі: Fire ◄── Health ◄── Electric ──► Water
       ▲                     │           │
       └─────────────────────┴───────────┘
```
- **Core** не залежить ні від чого в проєкті.
- **Ядро** (`Core`, `Net`, `Player`, `Interaction`, `Tools`) не знає про фічі. Фічі підключаються
  до ядра через інтерфейси (`IInteractable`, `IReleaseHandler`, `ITool`, `IToolGauge`, `IContinuousAimTool`, `IHandsBlocker`,
  `IMovementModifier`, `IMovementConstraint`, `IMovementPush`, `ILookDisturbance`, `IRagdollForce`, `ILocalPlayerStatus`) і події `GameEvents`.
- **Фічі** можуть залежати від ядра і від інших фіч, але без циклів:
  `Health → Fire`, `Water → Fire`, `Rope → Player`, `Electric → Fire, Water, Health, Rope`, `Extinguish → Fire, Water, Electric, Health`, `Hose → Extinguish, Fire, Water, Electric, Health, Rope`, `Axe → Health, Hose`, `Impact → Health, Axe`, `Avatar → Player, Interaction, Health, Impact`.
- `UI` читає дані через `GameContext` та інтерфейси; посилання на системи фіч (напр. `FireSystem`) — серіалізовані поля.

## Мережа (Netcode for GameObjects 2.x)
- Топологія: **host** (сервер + гравець) і до 3 **клієнтів**. Unity Transport, UDP, порт `7777`. Підключення за IP.
- Авторитет: **сервер**. Клієнт надсилає намір через `[Rpc(SendTo.Server, InvokePermission = Owner)]`
  (`InteractRpc`, `PickupRpc`, `PrimaryRpc`…), сервер перевіряє (дальність, стан гравця) і змінює стан.
- Стан — `NetworkVariable` / `NetworkList` на сервері; події — `Rpc`. VFX і звук кожна машина рахує сама зі стану.
- **Рух гравця** — owner-authoritative (`NetworkTransform`, AuthorityMode = Owner, повний поворот).
  Фізичний стан (нокдаун) теж симулює власник (`PlayerPhysicsBody`); сервер лише задає стан і шле імпульс RPC.
- **Предмети** симулює сервер (`NetworkRigidbody`). Предмет у руках — NetworkObject-дитина гравця,
  позу в руках кожна машина ставить сама в `LateUpdate`. Так само збитого товариша «на плечі» ставить кожна машина.
- RPC може прийти раніше за зміну `NetworkVariable` — код, що залежить від обох, чекає потрібного стану
  (імпульс нокдауну, телепорт біля швидкої).

## Ключові типи
| Тип | Де | Роль |
|---|---|---|
| `GameContext` | Core | Камера, точки спавну, стан гри, `LocalPlayer` / `LocalStatus` для HUD. Лежить на `[Network]` разом з `NetworkManager` |
| `GameEvents` | Core | `RoundStarted` (Lobby → Playing), `RoundReset` (повернення в лобі — світ у початковий стан). Лише на сервері |
| `GameStateMachine` / `GameStateController` | Core | Lobby → Playing → Results → Lobby; таймер за серверним часом; `EndRound(outcome)` для фіч |
| `PropSpawner` | Core | Сервер спавнить предмети в точках `PropPoints` і перестворює їх щораунду |
| `NetworkBootstrap` | Net | Host / Join / Leave, транспорт, спавн гравців |
| `PlayerController` / `PlayerMotor` | Player | FP-рух на `CharacterController` (чиста логіка + адаптер); інерція й занос; множники швидкості з `IMovementModifier`, знесення з `IMovementPush`, збиття прицілу з `ILookDisturbance` |
| `PlayerCamera` / `CameraSpring` / `CameraShake` | Player | Камера власника: пружина (нахил, присідання, похитування), тремтіння, згладжене кувиркання в нокдауні |
| `PlayerFeedback` | Player | Тремтіння камери: сервер → `ShakeRpc` власнику, локальні системи — напряму |
| `PlayerPhysicsBody` | Player | Режими тіла: Walking / Ragdoll / Attached |
| `PlayerInteractor` | Interaction | Промінь з очей, E — взаємодія/підбір, ЛКМ — нести, Q — скинути/кинути; поважає `IHandsBlocker` |
| `IInteractable` | Interaction | `Prompt`, `CanInteract`, `Interact(InteractionContext)` (на сервері) |
| `ToggleInteractable` | Interaction | База для двостанових об'єктів: двері, вимикачі, щитки, комп'ютер |
| `PickupItem` / `CarryableBody` | Interaction | Предмет у руки (або схований у слоті — `IsStowed`; `CanStow`) / нести перед прицілом |
| `IGrabbable` | Interaction | Схопити ЛКМ з порожніми руками: `CarryableBody` (тіло на пружині від руки), `Openable` (стулка на пружинному шарнірі) |
| `IPromptProvider` | Interaction | Підказка компонента гравця під прицілом (напр. `RopeGrabber`) |
| `InventoryState` / `InventoryRules` | Interaction | Інвентар 3 слоти: стан у `PlayerInteractor` (`NetworkVariable`), правила підбору й перемикання — чиста логіка |
| `ITool` / `ToolHolder` | Tools | Інструмент у руках: `UsageHint`, `Equip/Unequip`, `Primary/Secondary Start/Stop`, `AimUpdated` |
| `FireSystem` (+ `FireSimulation`, `FireVfx`) | Fire | Вузли вогню, поширення, гасіння `ApplyCooling`; стан — `NetworkList<byte>` |
| `PlayerHealth`, `PlayerCarrier`, `HealthSystem` | Health | Здоров'я, нокдаун, захист костюма, перенесення до швидкої, поразка |
| `PuddleSystem` (+ `PuddleSimulation`, `PuddleVfx`) | Water | Калюжі: розтікання, гасіння вогню; `NetworkList<PuddleState>` |
| `ElectricSystem` | Electric | Живі джерела → наелектризовані калюжі, електричний вогонь, удари струмом |
| `WaterSource` | Water | Маркер великого джерела води (кран, колодязь, ставок) |
| `SprayTool` (+ `SprayCharge`, `SprayConfig`) | Extinguish | Пульверизатор і вогнегасники: струмінь, заряд, набір води |
| `BucketTool` (+ `SplashPath`, `BucketConfig`, `SandSource`) | Extinguish | Відро: набір води / піску, вихлюп дугою |
| `WaterConduction` | Water | Струм через водойми, що торкаються |
| `HoseTool` (+ `HosePressure`, `HoseLeash`, `HoseConfig`) | Hose | Шланг: наконечник, струмінь, напір, кидки, політ відпущеного, рукав |
| `HoseConnector` (+ `HoseCoupling`, `HydrantBurst`, `HoseWater`) | Hose | Гідрант / патрубок машини: підключення, вентиль, від'єднання (E на з'єднанні), струмінь відкритого патрубка, розрив гідранта і гейзер |
| `HoseUser` | Hose | На гравці: рукав не пускає далі 15 м, допомога товариша (E / Q) |
| `AxeTool` (+ `AxeRules`, `AxeConfig`) | Axe | Сокира: удар, шкода «30% / добити», розрив гідранта, кидок із закрутом |
| `RopeSimulation` / `RopeRunner` / `RopeTube` | Rope | Фізична мотузка (рукав, дріт, шнур): verlet + колізії, зачепи й повідець (`GetLeash`), low-poly труба. Кожна машина симулює сама |
| `Breakable` | Axe | Дошки і скло вікон: ламаються ударами, `RoundReset` відновлює; подія `Broken` для уламків |
| `DebrisSystem` (+ `FragmentSlicer`, `DebrisConfig`) | Axe | Фізичні уламки-дошки (`WoodFragment`): спавн при руйнуванні, прибирання на `RoundReset` |

Системи фіч (`FireSystem`, `HealthSystem`, `PuddleSystem`, `ElectricSystem`) лежать на мережевому об'єкті `[Game]`
разом з `GameStateController`.

## Сцена і префаби
Сцену `Main` і префаби збирають editor-білдери (YAML руками не правимо):
- `M1SceneBuilder` — меню **FireDemo/Setup/Build Main Scene**: конфіги, префаб гравця, `[Network]`, `[Game]`, UI;
- `GreyboxLevelBuilder` — сіра локація, вузли вогню, електрика, точки спавну предметів (розміри — `GreyboxConfig`);
- `PropPrefabBuilder` — префаби предметів (спреї — з `SprayConfigBuilder`, `SprayVfxBuilder`); `FireVfxBuilder`, `ElectricVfxBuilder` — матеріали й ефекти.

Після перезбирання змінюється `GlobalObjectIdHash` префабів — білд і редактор для кооп-тесту мають бути з однієї версії.

## Розширення: як додати фічу
1. Нова папка `Scripts/<Фіча>/`, namespace `FireDemo.<Фіча>`. Інструменти гравця — у `Scripts/Tools/`.
2. Чиста C#-логіка + тонкий `NetworkBehaviour`/`MonoBehaviour`-адаптер. Конфіг — `ScriptableObject` у `Settings/`.
3. Інструмент — реалізуй `ITool` на префабі з `PickupItem` і `NetworkObject`; префаб — у `PropPrefabBuilder`
   (реєструється в `NetworkPrefabsList` автоматично), точка спавну — у `GreyboxLevelBuilder.BuildPropPoints`.
4. Системі сцени — компонент на `[Game]` (додати в `M1SceneBuilder`). Стан на сервері, клієнтам — `NetworkVariable`/`NetworkList`/`Rpc`.
5. Скидання раунду — підписка на `GameEvents.RoundReset` (і `RoundStarted` для стартових умов).
6. EditMode-тести на чисту логіку в `Tests/EditMode/<Фіча>/`.
7. Запис у `docs/decisions.md`, оновлення `docs/GDD.md`.

## Збірки (asmdef)
- `FireDemo` — увесь runtime-код.
- `FireDemo.Editor` — editor-утиліти й білдери (тільки Editor).
- `FireDemo.Tests.EditMode`, `FireDemo.Tests.PlayMode` — тести.
