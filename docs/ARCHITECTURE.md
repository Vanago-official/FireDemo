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
  `Health → Fire`, `Water → Fire`, `Rope → Player`, `Electric → Fire, Water, Health, Rope`, `Extinguish → Fire, Water, Electric, Health`, `Hose → Extinguish, Fire, Water, Electric, Health, Rope`, `Axe → Health, Hose, Fire`, `Impact → Health, Axe`, `Avatar → Player, Interaction, Health, Impact`, `Audio → усі фічі` (лише слухає їх, як UI).
- Звук фічі просять через `ISoundPlayer` з Core (`GameContext.Sounds`, для мережевих об'єктів — `this.PlaySound(SoundId…)`), тож від модуля Audio не залежать.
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
| `ICheckpointState` / `ICheckpointRelease` / `CheckpointContext` (+ `WorldCheckpoint`) | Core / Checkpoint | Відкат світу на чекпойнт: стан систем, пози й динамічні предмети. Знаходяться самі на заспавнених об'єктах. Лише на сервері |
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
| `FireSystem` (+ `FireGrid`, `FireCellLayout`, `FireCoupling`, `FireArea`, `FireMaterial`) | Fire | Вузли вогню: клітинки території (`FireArea` → 0.9 м), сталі предмети (`Flammable` без фізики: меблі, двері), фізичні предмети (`FlammableBody`, слот сітки); тепло, поширення (стіни блокують, двері — динамічно, вгору сильніше), вологість, вигоряння, гасіння `ApplyCooling(…, agent)`; стан — 2 байти (стан + обвуглення) у `NetworkList<ushort>` / `NetworkVariable<ushort>` |
| `Flammable`, `FlammableBody`, `FireCharring` | Fire | Предмет, що горить (матеріал, паливо з габаритів); мережевий стан фізичного; локальний вигляд — обвуглення, жар, попіл |
| `FireVent` (+ `Axe/BurstWhenOverheated`) | Fire | Проріз, крізь який вогонь іде на поверх вище: вікно (відкрите — промінь крізь стулку нічого не зачіпає) або край атріуму (завжди відкритий). Сервер щотіку з'єднує найсильніший вогонь біля прорізу з клітинками поверхом вище (transient-зв'язок); закрите вікно над вогнем гріється й лопається (`Overheated` → адаптер в Axe б'є `Breakable`) |
| `FireEmitters`, `FireFloorChar`, `FireVfxConfig` | Fire | Локальний візуал зі стану: сам вогонь — мальована піктограма (`VFX/FireIcon.png`, електричний — `FireIconElectric.png`) на кожному вогнищі, різного розміру, поверх диму; дим та іскри — спільні системи частинок, у які скрипт сам робить `Emit` з клітинок і поверхонь предметів (густина падає з відстанню); пул точкових ламп на кластерах вогню; шар диму під стелею над кластерами; полум'я з відкритих вікон, біля яких горить; один меш сліду на підлозі (квад на клітинку, колір вершини = обвуглення/жар/волога). Шейдери — `VFX/Shaders/Fire*` |
| `BreakWhenBurnt` | Axe | Згоріле ламке (двері) розвалюється |
| `PlayerHealth`, `PlayerCarrier`, `HealthSystem` | Health | Здоров'я, нокдаун, захист костюма, перенесення до швидкої, поразка |
| `PuddleSystem` (+ `FluidSimulation`, `UnityFluidWorld`, `FluidPacket`, `FluidConfig`) | Water | Рідина з частинок: тече, зливається в калюжі, падає з країв, гасить вогонь; сервер рахує, клієнтам — дельти позицій іменованим повідомленням `FireDemo.Fluid` |
| `FluidSurfaceVfx` (+ `FluidSurfaceMesh`) | Water | Локальна поверхня води з частинок (одна сітка, краї зливаються), мокрий слід, краплі в польоті, іскри |
| `ElectricSystem` | Electric | Живі джерела → наелектризовані калюжі, електричний вогонь, удари струмом |
| `WaterImpactVfx` (+ `WetSpots`, `WaterStreamVfx`, `WaterVfxConfig`) | Water | Локальний вигляд влучань води: бризки, кола, мокрі плями з патьоками |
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
| `ISoundPlayer`, `SoundId` | Core | Програвач звуків машини: разовий звук у точці / 2D, петлі (`ISoundLoop`: гучність, висота, позиція). null — звуку немає, фічі мовчать |
| `SoundPool` (+ `SoundLibrary`, `SoundRules`) | Audio | На `[Network]`: пул голосів (24 разових + петлі), кулдаун, витіснення найменш важливого, відсікання за відстанню від камери; бібліотека `Settings/Audio/SoundLibrary` — `SoundId` → кліпи й параметри |
| `FireAudio`, `WorldAudio`, `UiAudio` | Audio | Петлі горіння на найближчих скупченнях вогню, займання/шипіння з переходів стану вузлів; фон вулиці, плюх рідини, попіл, старт/кінець раунду; кліки й наведення в меню |
| `PlayerAudio`, `ImpactAudio` | Audio | На гравці: кроки (у калюжі — хлюпають), падіння, горіння костюма, серцебиття (власнику). На фізичних предметах: стук за різким гальмуванням |
| `PerfBenchmark` | Diagnostics | Замір продуктивності в development-білді: `-benchmark` (точки вулиця/поверхи/пожежа), `-ab` — парні заміри без окремої рендер-фічі, `-presets` — кожна точка в трьох пресетах графіки. Без аргументу нічого не робить |
| `GameTicker` + `TickList` | Core | Центральний тік (`ITickable` / `ILateTickable` / `IFixedTickable`) для численних об'єктів: підписуються лише поки активні (вікна, двері, переносні тіла, мотузки, розетки, дошки завалу, звук ударів). Доступ — `GameContext.Ticker`, у мережевих об'єктів `this.Ticker()` |
| `GraphicsOptions` | Core | Налаштування графіки (чиста логіка): параметри з межами, пресети «Продуктивність / Баланс / Красиво», «Свій», збереження в `GameSettings` |
| `GraphicsApplier` + `GraphicsConfig` | Visuals | Застосовує `GraphicsOptions` до копії URP-асету, камери, Volume, сонця, туману, QualitySettings і `FireEmitters.Density`; числа тіней/туману/bloom — у конфігу |
| `GraphicsPanel` | UI | Сторінка «Графіка» (з «Налаштувань» у меню й паузі): пресети + рядки «< значення >» |

Системи фіч (`FireSystem`, `HealthSystem`, `PuddleSystem`, `ElectricSystem`, `ScenarioDirector`) лежать на мережевому об'єкті `[Game]`
разом з `GameStateController`.

### Вступ раунду (`Scripts/Scenario/`)
`ScenarioTimeline` (чиста логіка) за часом від старту раунду дає `ScenarioFrame`: Calm → Reaction (вибух: гравці стоять,
але оглядаються; камера трясеться) → Cutscene (кадри камери) → Return (камера летить у голову) → Done.
`ScenarioDirector` (сервер) пише лише час старту і «пропущено»; кожна машина рахує кадр сама за серверним часом.
Сервер у мить вибуху вибиває вікно (`Breakable.Hit`) і підпалює квартиру (`FireSystem.IgniteAt`), посуває кінець раунду на
довжину вступу. `ScenarioStage` локально рухає машини й огородження і грає частинки; `CutsceneCamera` веде камеру сцени.
Гравець дізнається про катсцену через `GameContext.Cinematic` (`ICinematicState`): `PlayerController` вимикає ввід
(`PlayerInputReader.Suspended`, лишаються пауза й огляд; огляд вимкнено, поки камера в катсцени), `PlayerCamera` трясе камеру від вибуху і не чіпає її під час катсцени, `Hud` ховається.

## Сцена і префаби
Сцену `Main` і префаби збирають editor-білдери (YAML руками не правимо):
- `M1SceneBuilder` — меню **FireDemo/Setup/Build Main Scene**: конфіги, префаб гравця, `[Network]`, `[Game]`, UI.
  **Увага:** перестворює `Player.prefab` і префаби предметів — стирає модель гравця (`Build Player Model`) і `Visual` предметів.
  Для зміни лише локації — **FireDemo/Setup/Rebuild Level** (`M1SceneBuilder.RebuildLevel`): перебудовує `Level` і `SpawnPoints`
  і перепідключає їх до наявних систем `[Game]`/`[Network]`, префаби не чіпає;
- `StreetLevelBuilder` (partial) — міська локація, вузли вогню, електрика, вода, гідранти, машини, огородження,
  точки камери катсцени, точки спавну предметів (розміри — `StreetConfig`):
  `StreetLevelBuilder.cs` — вулиця, провулок, сусіди, механіки; `Level/…Tower.cs` — будинок 20×30 м (план кожного поверху,
  атріум, ліфтова шахта, сходи, пожежна драбина, дах, меблі Kenney); `Level/…Details.cs` — деталі фасаду й вулиці, фон з
  Kenney City Kit і злиття статичних мешів по групах/поверхах (`CombineStatic`: мережеві об'єкти, тіла й джерела води не зливаються);
- `KenneyImport` — масштаб імпорту FBX паків Kenney і меню **FireDemo/Setup/Remap Kenney Materials** (URP-матеріали `Materials/Kenney`);
- `AudioBuilder` — меню **FireDemo/Setup/Build Audio**: імпорт кліпів `Audio/` (генерує `tools/audio/synth_sounds.py`), бібліотека звуків, компоненти звуку в сцені й на префабах (без мережевих компонентів — хеші префабів не змінюються). Викликається й у кінці `Build Main Scene` / `Rebuild Level`;
- `ScenarioBuilder` — вступ раунду на `[Game]` (`ScenarioDirector`, `ScenarioStage`, `CutsceneCamera`), частинки вибуху, смуги катсцени в UI;
- `PartMerger` — зливає дрібні частини, що рухаються разом (рами вікон, дошки дверей), в один меш на (батько, матеріал); викликається з `StreetLevelBuilder` і `WorldPropBuilder`, меню **FireDemo/Graphics/Merge Moving Parts**;
- `GraphicsSetup` — пост-обробка, reflection probes, **FireDemo/Graphics/Bake Occlusion Culling** (перезапікати після `Rebuild Level`); шейдер матеріалів білдерів — `MaterialShaders.Lit` (Simple Lit);
- `PropPrefabBuilder` — префаби предметів (спреї — з `SprayConfigBuilder`, `SprayVfxBuilder`); `FireVfxBuilder`, `FireEmitterBuilder`, `ElectricVfxBuilder`, `WaterVfxBuilder` — матеріали й ефекти (меню `FireDemo/Setup/Rebuild Fire Visuals` і `FireDemo/Setup/Rebuild Water Visuals` перезбирають візуал вогню й води в наявній сцені).

Після перезбирання змінюється `GlobalObjectIdHash` префабів — білд і редактор для кооп-тесту мають бути з однієї версії.

## Розширення: як додати фічу
1. Нова папка `Scripts/<Фіча>/`, namespace `FireDemo.<Фіча>`. Інструменти гравця — у `Scripts/Tools/`.
2. Чиста C#-логіка + тонкий `NetworkBehaviour`/`MonoBehaviour`-адаптер. Конфіг — `ScriptableObject` у `Settings/`.
3. Інструмент — реалізуй `ITool` на префабі з `PickupItem` і `NetworkObject`; префаб — у `PropPrefabBuilder`
   (реєструється в `NetworkPrefabsList` автоматично), точка спавну — у `StreetLevelBuilder.BuildPropPoints`.
4. Системі сцени — компонент на `[Game]` (додати в `M1SceneBuilder`). Стан на сервері, клієнтам — `NetworkVariable`/`NetworkList`/`Rpc`.
5. Скидання раунду — підписка на `GameEvents.RoundReset` (і `RoundStarted` для стартових умов).
   Відкат на чекпойнт — реалізуй `ICheckpointState` (стан) і, якщо тримаєш інші об'єкти, `ICheckpointRelease`.
6. EditMode-тести на чисту логіку в `Tests/EditMode/<Фіча>/`.
7. Запис у `docs/decisions.md`, оновлення `docs/GDD.md`.

## Збірки (asmdef)
- `FireDemo` — увесь runtime-код.
- `FireDemo.Editor` — editor-утиліти й білдери (тільки Editor).
- `FireDemo.Tests.EditMode`, `FireDemo.Tests.PlayMode` — тести.
