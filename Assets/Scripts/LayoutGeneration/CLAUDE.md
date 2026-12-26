# Layout generation

Turns a seed into a `RoomLayout`: a grid of `RoomAbstract`, each assigned an authored `RoomInfo`, wired
together by `ExitAbstract` doors, with items placed so the run is completable in order.

## Determinism is the constraint

Generation is driven by a seeded `MicrosoftRandom`. **The order in which random numbers are consumed is
part of the output.** Reordering two calls, or adding one on a path that used to skip it, changes every
seed even when the code is otherwise equivalent. Refactors here are verified against
`Assets/Editor/Tests/LayoutGoldenBaseline.txt` - a text digest of generated layouts across 47
(mode, seed) cases - which must stay byte-identical unless a behaviour change is intended.

A **password** encodes mode + seed + achievements + item order. It is the reproducible unit and the form
bugs get reported in.

## Entry points

- `LayoutGenerator.GenerateStandardLayout(seed, achievements)` - the whole pipeline, synchronously.
- `LayoutGenerator.PopulateLayout(...)` - the main body, and the path all modes except Boss Rush take.
- `LayoutGenerator.ClassicBossRush(...)` / `LayoutGeneratorBossRush` - separate pipelines that place no
  item order, shops or minor items.

Several of these return `IEnumerable` and are stepped by the caller. **This is cooperative multitasking
for the loading screen's frame budget, not debug scaffolding** - the yields are load-bearing. Progress
reporting goes through `ILayoutObserver` rather than inline logging.

## The vocabulary

Authored data, read from `Resources/RoomData` (see the repo root `CLAUDE.md` - it is generated):

- `RoomInfo` - one authored room: size, environment, exits, traversal paths, room type.
- `ExitLimitations` - one authored door. `toExit` is what it costs to reach this door *from inside its
  own room*; `unsafeEntry` marks the doors a player falls away from on entry and cannot climb back to.
- `TraversalPath` - an obstacle splitting a room in two, with a `from` side and a `to` side.
  `reciprocal` says whether the ability is spent in both directions.
- `RoomCatalog` / `RoomLists` - the catalogue, bucketed by environment and room type. Order is preserved
  and load-bearing: generation draws by weighted index.

Generated data:

- `RoomAbstract` - a placed room. `gridPosition` is its **top-left** cell; local `(0,0)` is the
  **bottom** cell. This trips people up constantly.
- `ExitAbstract` - a placed door, carrying the `TraversalRequirements` generation settled on.
- `TraversalCapabilities` - what the player can do at a point in the item order.
  `TraversalRequirements.CapabilitesSufficient` answers whether they clear a given gate.

## Where the code lives

`LayoutGenerator.cs` holds the entry points and `PopulateLayout`'s stage order and retry loop. Each stage is
a static method taking the layout, the seeded random, the catalogue and the observer explicitly, so it can run
on its own:

| File | What it answers |
|---|---|
| `LayoutSegmentGeneration` | One environment's segment - hub, branches, spokes, linking paths, save room - and `ConnectSegments` |
| `LayoutFinalBoss` | `AddMegaBeast`, `AddBeastRemnants` |
| `LayoutSpecialRooms` | Shops, shrines, teleporters, bonus items and minor items, each pathed off a branch room |
| `LayoutFinishing` | `ReplaceRooms`, `FinishLayout` - the passes over a finished layout |
| `RoomTraversalExtensions` | Can a player move through this room, and out of that door? |
| `LayoutReachabilityExtensions` | `layout.Explore()` - walk the finished layout as a player would |
| `LayoutPathingExtensions` | Route-finding between points on the grid |
| `LayoutPathFilling` | `AddRoomsToPath` - filling a route with rooms, wiring and gating it; `ConnectRooms` - the rooms between two existing rooms |
| `LayoutPlacementExtensions` | Choosing and fitting rooms into space |
| `ItemGates` | Item rooms with a gate between the doors and the item (`RoomInfo.itemGate`). Bonus items only, never a gate on the way in |
| `LayoutPassThroughExtensions` | Links a dead-end gated item room to a same-index room, ungated, directly or through up to three placed rooms |
| `SpecialRoomPolicy` | Which rooms are eligible to be shops, shrines, saves, teleporters |
| `LayoutExtensions` | `GetSuitableRequirements` - what a door will demand, given capabilities |
| `LayoutAuthoring` | Hand-building a layout: place, move, remove, re-roll rooms; join doors in pairs |
| `LayoutAuthoringValidation` | What is wrong with a hand-built layout - structure, then the same walk the tests assert |

The in-game map maker (`Assets/Scripts/MapMaker/`) is a view over `MapMakerSession`, which holds the layout,
catalogue, selection, undo and redo, validation and every edit, built on `LayoutAuthoring`;
`MapMakerSessionTests` cover it. It edits an ordinary `RoomLayout` and saves the save game's own json. Maps save
to `CustomMaps.Folder` (`Maps/` under persistentDataPath), which New Game > Custom Map lists in game.
Maps that ship with the game go in `Assets/StreamingAssets/Maps/` - copy a saved map there; `BuiltInMapTests`
holds each to the current rooms and the validator. A run on a custom map carries the map's path (or
`builtin:<name>`) in `SaveGameData.customMap`, which turns off achievements and stats and
skips generation. `LayoutAuthoringTests` holds the validator to zero errors on generated seeds; a hand-built
layout is not exempt from any rule a generated one meets. `RoomThumbnails` (Editor) renders a room scene to a
PNG in `Layout Info/RoomThumbnails/` - per room from the Room inspector's Export Thumbnail, or in bulk from the
Layout Generation menu.

The in-game map maker (`MapMaker.unity`, opened from the File screen) generates through `PopulateLayout` with
a pattern it has already copied and swapped, passing `swapEnvironments: false` so the generator's own
achievement coin flips do not undo the player's environment choices. It records the pattern's name in
`RoomLayout.patternName`, since `LayoutPattern.id` is not unique. Clearing and re-rolling an environment
generates a whole fresh map from that pattern, item order and swaps, and moves across the rooms standing in
the environment's region (`EnvironmentReroll`); the generator itself knows nothing of it. Playtests run in
`SaveGameManager.PlaytestSlot` and return to the map maker.

## Two kinds of test, asking different questions

- `LayoutGeneratorGoldenTests` - *did generation change?* Digest diff against the baseline.
- `LayoutReachabilityTests` - *is what generation produced playable?* Walks 60 seeds and asserts no
  unreachable rooms, every traversal item collectable, none obtainable out of order, no soft locks, and
  no room reachable earlier than its `expectedCapabilitiesIndex`.

A layout can be seed-stable and unfinishable, so both are needed.

`Tools > Layout > Audit Unsafe Entry Flags` checks the authored `unsafeEntry` data for gaps. It decides
nothing at runtime; generation reads the flag and only the flag.

## Excluded everywhere

Glitch and BeastGuts rooms are reached by other means and are left out of reachability reporting,
soft-lock candidates and goal states. Save rooms have no bearing on traversal and should not be
considered at all.
