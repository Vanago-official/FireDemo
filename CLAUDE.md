# FireDemo — AI working rules

## Goal
Playable 2–3 minute demo of one mechanic inspired by *Flame and Blame* (RetroStyle Games):
an unruly physics-driven fire hose plus spreading fire, first-person view, one small level.
Original art, names and audio only. Copy the mechanic, never the game's look or assets.

## Out of scope
Online/local co-op, menus, progression, save system.

## Tech
- Unity 6000.3.29f1 (6.3 LTS) — do not upgrade without asking.
- URP, new Input System, C# only.
- Project lives on NTFS (`/mnt/data/UnityProjects/FireDemo`); Linux editor.

## Folder layout
- `Assets/_Project/Scripts/{Player,Hose,Fire,Water,Core}` — namespace `FireDemo.<Folder>`
- `Assets/_Project/{Prefabs,Scenes,Materials,VFX,Audio,Settings}`
- `Assets/_Project/Tests/{EditMode,PlayMode}`
- `docs/` — GDD, decisions log

## Code rules
- Tunable numbers live in `ScriptableObject` configs, never hard-coded.
- No singletons; pass references via inspector or a small `GameContext`.
- Fire/water logic must be testable without physics (pure C# classes + EditMode tests).
- Edit scenes/prefabs only through Unity MCP or editor scripts, never by hand-editing YAML.

## Workflow
- One milestone = one task = one commit. Plan first, wait for approval, then code.
- After a change: no compile errors in Console, EditMode tests pass.
- Record non-obvious choices in `docs/decisions.md`.

## Milestones
- M1 First-person controller, greybox scene
- M2 Fire system: Fuel/Burning/BurntOut, spread, VFX
- M3 Water stream: hit detection, extinguish, steam
- M4 Hose physics: jointed segments, recoil, can be ripped from hands
- M5 Level: house, timer, win condition
- M6 Polish: audio, ragdoll, camera shake, build
