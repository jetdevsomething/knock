# KNOCK greybox

Unity 6 (6000.3.30f1), built-in render pipeline, Netcode for GameObjects. No art: grey cube rooms, a red sphere monster, yellow cube relic pieces.

The question this build answers: **is finding each other again through re-rolling doors fun with nothing but cubes?**

## Open it

1. Unity Hub > Add > Add project from disk > pick this `Greybox` folder. Open with 6000.3.30f1.
2. On first open, the project makes its own network prefabs (`Assets/Resources/Net`) and scene (`Assets/Scenes/Greybox.unity`). If they're ever missing, use the **KNOCK** menu.
3. Open `Assets/Scenes/Greybox.unity` and press Play. Click **Host a house**.

## Test with several players on one machine

Window > Multiplayer Play Mode > tick Player 2, 3, 4 > press Play. Host in the main window, **Join** in the others (address 127.0.0.1).

Over a network: the host shares their IP and opens UDP port 7777. Everyone else types that IP and joins.

## Controls

| Key | Does |
| --- | --- |
| WASD, Shift, mouse | Move, run, look |
| E | Open a door, or let in whoever knocked on it |
| Hold E (2 s) | Close an open door quietly |
| G | Slam: closes at once, loud |
| Q | Knock. Tap a rhythm; it's sent when you stop |
| X | Chalk mark (on the door, not the route) |
| F / hold C | Torch on/off / wind the torch (loud) |
| F1 | Debug: every room's doors and where they lead |
| Esc | Free the mouse |

## What's in

- **12 rooms, 2Ã¢â‚¬â€œ4 doors each, big number on the floor.** Room 0 is the foyer.
- **Door model: "lock = someone's behind it"** (also shown on the start screen).
  - A shut door decides where it leads when you walk within 4 m of it (or try or knock on it): it pairs with a random shut, undecided door in another room. It keeps that until it's opened.
  - Nobody in the room behind it: unlocked, open it freely. A living player or the monster in that room: locked, and trying it rattles the handle on both sides.
  - Knocking on a door is heard on the door it's paired with. Whoever hears the knock can open their side, locked or not.
  - The lock follows who's in the far room, and clicks when it changes, so you hear someone arrive or leave.
  - Closing a door breaks the link on both sides at once. Next time it opens somewhere new, never back into the room it just closed on.
  - A door you close is **shut from your side**: it won't reopen from that side (no re-rolling by spamming it) until whoever shut it leaves the room, or someone opens it from the other side. Knocks on it can still be let in.
  - Open doors show the linked room through the doorway, and you walk straight into it. Only the side that opened the door shows a door leaf, so each doorway has one door, and both sides see that one leaf swing shut.
- **The monster moves through the house by the door rules:**

  | Door | What it does |
  | --- | --- |
  | Open | Walks through, and sometimes closes it behind it |
  | Shut, unlocked | Opens it and goes through, sometimes leaving it open |
  | Locked by a player (a living player behind it, or shut by a player) | Can't open it, only knocks |

  Every 15Ã¢â‚¬â€œ30 s it heads for one of its doors. It only knocks or opens a door it's standing at. Every 35Ã¢â‚¬â€œ60 s it walks to a door leading to a player's room and knocks with the rhythm it has heard most (slightly off-beat). Let it in and it comes after you. Hesitate, and 60% of the time it **bursts the door open** after 4Ã¢â‚¬â€œ8 s and comes straight through. Knock on a door into its room and it walks over, opens it and comes after you. It chases anyone in its room, or anyone it can see through an open doorway within 14 m. It follows you along any chain of open doors; shut one and it's cut off, and the chase music stops. When it closes a door behind it, it slams it 35% of the time. It stands still for 1 s before any chase. After a kill it goes for anyone else in the room. All of these numbers are in the settings asset.
- **Room rot** at 45 / 90 / 150 s: walls redden, the lamp fails, and at the end the monster comes and knocks.
- **Wind-up torch.** Drains in about 45 s, faster in rotting rooms. Hold C to wind it: each stroke is a ratchet click cut from `ratchet.mp3` (its first 6 peaks, in the recording's rhythm). At 90% it plays the 'almost full' click and it reaches 100% with the 'full' one; from empty that's about 6 strokes, then those two. Winding is loud and draws the monster if it's in your room or up to two rooms away through open doors.
- **Death.** Dead players become ghosts: only other dead players can see them. They keep 6 knocks of presence, and drift through doors with E. If everyone dies, the house resets.
- **Goal.** 3 relic pieces in random rooms. Bring all 3 to the foyer to escape.
- **Sounds.** Door open, quiet close (creak) and slam use the recordings in `Assets/Resources/Sounds`. While the monster chases you, the chase track (`chase-tension.mp3`, set in the settings asset) fades in over 0.5 s for you only, loops with its silent tail cut off, and stops when the run ends. Knocks use one knock cut from `door knock.mp3`, played on each beat of a rhythm. Trying a locked or shut door plays about 1.6 s of `door-rattle.mp3` on both sides, so the other room hears the handle. Lock clicks and the rest are still made in code. Rooms are 60 m apart in the world, so a sound in another room is carried through open doors: you hear it from the doorway on your side, quieter for each room further away (up to 3 doors). With no open way between you, you don't hear it. Every sound, music included, is levelled to the same loudness when it loads (`Sfx.cs`), set low enough for earphones, with sudden peaks (slams, hits) limited. Overall volume starts at 60% and the music sits at 75% of the other sounds; press - and = in game to change your volume, which is remembered.
- **HUD and menus scale with screen height** (1Ãƒâ€” at 720p, 1.5Ãƒâ€” at 1080p, 2Ãƒâ€” at 1440p). The end screen shows reunions and time.

## Not in yet

- **Prox chat (Vivox).** Needs the project linked to a Unity Cloud project (Edit > Project Settings > Services) before it can be wired in.
- Wedges, keys, walkie-talkies, house moods, the assembly climax (all doors re-roll at once), torch upgrades, dead players' revival on the next house.

## Tuning

Every timing, speed and sound level is in **`Assets/Resources/KnockSettings.asset`** (menu **KNOCK > Select Settings**). Edit it in the Inspector, including during Play mode: the change applies at once (rules run on the host), and it's kept when you stop, as with any asset. Timings are shorter than the design targets so tests move quickly.

## Rooms

The house is the list of room prefabs in the settings asset; the first one is the foyer. Each room sits 60 m from the next, so a room can be any shape up to about 50 m across. Starter rooms are in `Assets/Rooms`: a foyer, square, L, U, round, long hall, closet, T, pillar hall, octagon, zigzag and cross.

A room prefab is ordinary walls, floor and furniture, with a `RoomLayout` component on its root. Select one to see its floor areas (green), doors (yellow, with an arrow into the room) and spawn spots (cyan). To make a new room, duplicate a starter prefab, edit it, and add it to the list. The rules are in `RoomLayout.cs`:

- A door is an empty transform at floor level in the middle of a 1.3 m x 2.3 m gap in a wall, its blue axis pointing into the room. The door, portal and lock are added when the game runs.
- Floor areas are boxes covering where you can walk. Overlap them for L, U and other shapes: the monster walks between areas through their overlap, so it goes round corners instead of through walls.
- The lamp flickers and the `Rot Tint` renderers redden as the room rots.

**KNOCK > Build Missing Starter Rooms and Settings** makes any starter room or settings asset that's missing and never touches one that exists. **KNOCK > Rebuild Starter Rooms** overwrites the starter prefabs, and loses your edits to them. Rooms you made yourself are never touched.

## Code map

| File | What it does |
| --- | --- |
| `House.cs` | Host-owned rules: where doors lead, locks, knocks, rot, relic pieces, reunions, win and loss |
| `MonsterNet.cs` | The monster's brain (host only) and its visuals |
| `PlayerNet.cs` | A player as everyone sees them |
| `LocalPlayer.cs` | Your own movement, walking through doorways, door verbs, torch |
| `KnockSettings.cs` | The settings asset: tuning numbers and the list of rooms |
| `RoomLayout.cs` | The component on a room prefab: its doors, floor areas, spawns, lamp |
| `LevelBuilder.cs`, `RoomView.cs`, `DoorView.cs` | Placing the room prefabs, room rot, the doors |
| `Editor/RoomPrefabBuilder.cs` | Makes the starter room prefabs and the settings asset |
| `PortalRenderer.cs` | Draws the linked room inside open doorways |
| `Hud.cs`, `Sfx.cs`, `KIn.cs`, `Bootstrap.cs` | Text on screen, placeholder sounds, input, Host/Join menu |


## The player prefab

`Assets/Resources/Net/KnockPlayer.prefab` holds the player's look: **Body**, **Face**, **Eye** (where your camera sits) and **Eye/Torch** (the torch light). Move or retune the torch there: its offset from the Eye is kept when it moves onto your camera, and its intensity is the full-battery brightness. Your own body is hidden from you, shadows included. **KNOCK/Add Rig to Player Prefab** puts back any part that's missing.

## Lighting

In the settings asset, under **Lighting**:

- **Room Light Max** (0.5) and **Room Light Bias** (3): each room's lamp gets a random brightness from 0 to the max, the same for every player in the same house. The bias pushes most rooms towards dark: at 3, about a quarter of the rooms have no lamp at all and half are under 1/8 of the max. 1 spreads them evenly.
- **Ambient Light** (0.3): the light everywhere, even in dark rooms.
- **Lamp Reach** (1.4): how far each lamp reaches as a share of the room's size; above 1 the light fades smoothly to the walls.
- **Lamp Shadows** and **Lamp Shadow Strength**: soft shadows from players, the monster and furniture. Your own body casts a shadow from the lamps, but your torch passes through it.

There is no sky: its reflections used to light the edges of doors.

Your torch shines through open doorways into the next room: while each doorway's view is drawn, a copy of your torch sits where it would be on the far side.

Room numbers on the floor are off (**Show Room Numbers** in the settings asset, under House); the HUD still says which room you're in.

## The monster's body

The monster uses the **PSX Nightmare Stalkers Vol. 1** pack (Rikhi Studio, built-in render pipeline edition, in `Assets/RikhiStudio`). `Assets/Monsters` holds a body prefab for every creature and appearance except the Moth Widow: 7 creatures x Default/Corrupted = 14. Each is the pack's model, animator and presentation, without the pack's own AI, combat, health or navigation; `MonsterNet` moves it and plays its IDLE, WALK, CHASE, ATTACK (on a kill) and SPAWN (each run) clips. The host picks a body at random each run, never the same twice in a row. The list and the turn speed are on the `KnockMonster` prefab; **KNOCK/Rebuild Monster Bodies From Pack** remakes them.
