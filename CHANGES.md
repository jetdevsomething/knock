# KNOCK greybox: what's changed

Everything since the first greybox commit (e9cceb2). The focus is still doors and rooms.

> ## Placeholders, not final art
> **Every model and sound in here is a placeholder**, there to make the greybox playable and testable. None of it is chosen art or audio direction:
> - **Monster models:** the free *PSX Nightmare Stalkers Vol. 1* pack (Rikhi Studio) from the Asset Store.
> - **Sounds:** the door, knock, rattle, ratchet and chase music in `Assets/Resources/Sounds`, plus the generated fallback sounds in code.
> - **Player body:** a capsule with a face, eye and torch.
>
> Expect all of these to be swapped out.

## Setup: get the monster pack (not in the repo)

The pack's licence doesn't allow republishing its files, and this repo is public, so `Assets/RikhiStudio` is in `.gitignore`. Without it the monster has no body.

1. In Unity, open **Window > Package Manager > My Assets**, then add and download **PSX Nightmare Stalkers Vol. 1** (free).
2. The pack's main import is built for URP, and that breaks this project. Import only the built-in edition: inside the pack, extract `AlternativePipelines/BuiltIn.unitypackage` and import that.
3. Run **KNOCK > Rebuild Monster Bodies From Pack**. Usually the committed prefabs in `Assets/Monsters` pick up the models without this step; running it makes sure.

## Doors
- **The lock means someone's behind the door:** a door can only be locked from inside a room with someone in it.
- Shutting a door on yourself halfway through the doorway no longer drops you through the map. You're pushed out of the doorway, and a fall-catch net puts you back if you fall.
- The door-opening sound no longer cuts off when you walk through quickly. Sounds follow you through doorways.
- Fixed:
  - Doors showing black while open.
  - Lines of several open doors showing black holes: views go one doorway deeper.
  - Light from the sky leaking through door cracks.

## Monster
- **Bodies from the placeholder pack:** 7 creatures, each in a Default and a Corrupted look, makes 14 bodies. The Moth Widow is left out. The host picks one at random each run, never the same twice in a row, and every player sees the same one.
- **Animations:** idle, walk, chase, attack when it catches someone, and spawn at the start of each run.
- **Fits through doors:** anything taller than 2 m is scaled down (doorways are 2.3 m). This is **Max Height** on the `KnockMonster` prefab.
- **Turns almost instantly:** 1440°/s, so it no longer walks sideways while turning. This is **Turn Speed** on the prefab.
- **Rattles before knocking:** on a door it can't open, it tries the handle (heard on both sides, the same sound a player's rattle makes), waits, then knocks.
- **Jump scare at the door:** while waiting at a door it stands right behind it (0.45 m), facing the door, so whoever opens it is face to face with it.
- It still hunts by sound, and sometimes barges in instead of waiting for an answer.

## Players and torches
- **The player is a prefab** (`Resources/Net/KnockPlayer`), with Body, Face, Eye and Eye/Torch you can move in the editor.
- **Torch winding:** hold C to wind it, with the ratchet sound.
- **Looking up and down is synced,** so other players see your head and torch tilt.
- **Other players' torches show on your screen,** clear of their own body.
- **Torches shine through doorways in both directions:** yours into the room a doorway shows, and theirs into your room. Beams no longer stop dead at doorways.
- Your own body no longer shows in or shadows your own torch: the square you used to see is gone.

## Lighting and look
- **Room lamps are random per room,** mostly dark. They range from 0 to 0.5 and are skewed toward 0. Some rooms are off entirely.
- Smooth light falloff across rooms, with soft shadows from players and the monster.
- **No sky, sky reflections or directional light:** only lamps and torches.
- Room numbers on the floor are hidden. To show them, turn on **Show Room Numbers** in `KnockSettings`.
- Cel shading, dithering and blur were tried and removed.

## Tuning in one place
`Assets/Resources/KnockSettings.asset` holds the settings:
- Lighting: max brightness, darkness bias, ambient light, lamp reach, shadows.
- Volumes: chase music raised 25%.
- Monster chances: close behind, slam, barge, and the like.
- Room shuffling, and whether room numbers show.

## Rooms
- Rooms are prefabs in `Assets/Rooms`, made by **KNOCK > Build Missing Starter Rooms and Settings** (or **Rebuild Starter Rooms**, which overwrites them), with `RoomLayout` and room materials.

## Not done yet
- **Monster copying players:** later, the monster should learn how players play (knock rhythms, door habits), so as a run goes on it gets harder to tell whether a player or the monster is behind a door. Nothing is built for this yet; the monster already uses the same rattle sound as players.
- A torch two rooms away doesn't come through two doorways.
- Not yet tested with two real players on separate machines.
