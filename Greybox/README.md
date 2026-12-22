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
| E | Open a fresh door, or answer a knock |
| Hold E (2 s) | Close an open door quietly |
| G | Slam: instant, jams the door 10 s, loud |
| Q | Knock. Tap a rhythm; it's sent when you stop |
| Hold R | Listen at a shut door that's being knocked on |
| X | Chalk mark (on the door, not the route) |
| F / hold C | Torch on/off / wind the torch (loud) |
| F1 | Debug: every room's doors and where they lead |
| Esc | Free the mouse |

## What's in

- **12 rooms, 2–4 doors each, big number on the floor.** Room 0 is the foyer.
- **Doors re-roll.** Open doors show the linked room through the doorway, and you walk straight into it. Closing breaks the link on both sides. Fresh doors open normally the first time.
- **Knocking is a call.** A knock on a shut door is routed by the host to a shut door somewhere else, strongly favouring rooms with other players. Whoever opens it joins the two rooms. If nobody answers in 15–30 s, the house opens it into a worse (pre-rotted) room.
- **The monster splits the group.** After 60–75 s, then every 70–110 s, it bursts into the room with the most players and chases one. It follows through open doors and loses you when you shut one. It knocks on doors near players with the rhythm it has heard most, slightly off-beat. Answer it and it comes through.
- **Listening** tells you whether a knock is breathing, cold air (a dead player) or something wet and patient.
- **Room rot** at 45 / 90 / 150 s: walls redden, the lamp fails, and at the end the monster comes.
- **Wind-up torch.** Drains in about 45 s, faster in rotting rooms. Winding it is loud and draws the monster if it's in your room or next door through an open doorway.
- **Death.** Dead players turn grey, keep 6 knocks of presence, and drift through doors with E. If everyone dies, the house resets.
- **Goal.** 3 relic pieces in random rooms. Carried pieces pull the house's unanswered doors toward the foyer. Bring all 3 to the foyer to escape. The end screen shows reunions and time.

## Not in yet

- **Prox chat (Vivox).** Needs the project linked to a Unity Cloud project (Edit > Project Settings > Services) before it can be wired in.
- Wedges, keys, walkie-talkies, house moods, the assembly climax (all doors re-roll at once), torch upgrades, dead players' revival on the next house.

## Tuning

All timings and speeds are in `Assets/Scripts/K.cs`. They're shorter than the design targets so tests move quickly.

## Code map

| File | What it does |
| --- | --- |
| `House.cs` | Host-owned rules: door links, knock routing, rot, relic pieces, reunions, win and loss |
| `MonsterNet.cs` | The monster's brain (host only) and its visuals |
| `PlayerNet.cs` | A player as everyone sees them |
| `LocalPlayer.cs` | Your own movement, walking through doorways, door verbs, torch |
| `LevelBuilder.cs`, `RoomView.cs`, `DoorView.cs` | Building and drawing the rooms from the seed |
| `PortalRenderer.cs` | Draws the linked room inside open doorways |
| `Hud.cs`, `Sfx.cs`, `KIn.cs`, `Bootstrap.cs` | Text on screen, placeholder sounds, input, Host/Join menu |
