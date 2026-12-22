# KNOCK — master design file

Working title. Last updated 22 Dec 2026.

- Live design doc (for comments): https://claude.ai/artifact/VBMmNmfwbbnxnRG54tc9gt
- Art direction and moodboard: [art-inspo.html](art-inspo.html)

---

## 0. Where the ideas came from

These are the original ideas from the chat between Phteven and kamajī, kept so nothing gets lost.

| Idea | From | Where it lives now |
| --- | --- | --- |
| Doors are the main unique thing. A closed door leads somewhere different next time. | Phteven | §3 Door system |
| Someone left in the room can open the same door and end up somewhere else, so you can bump into a friend you lost 4 minutes ago. | Phteven | §3, rule 2 |
| A closed door is locked and only opens if someone knocks from the other side. Alive players, dead players and the monster all knock. | Phteven | §3, §4 Knocking |
| Keep moving: dark rooms, battery running out, the longer you stay the creepier it gets, stuff starts changing. | Phteven | §7 Pressure systems |
| Worry that knocking gets repetitive and limits monster variety. Ideas: knock copiers, blind monsters (soft close vs slam), monsters hiding as furniture. | Phteven | §5 Threat roster |
| Keys for doors. Multiple hallways. | kamajī | §3 Door verbs and Landmarks |
| Needs a special sauce. Voice chat, co-op, up to 4 or 6, singles too. | kamajī | §8 Co-op |
| Proximity chat, 100%. | Phteven | §8 |
| Needs an objective, an end game, progression and a reason to play again. | kamajī | §6, §9 |
| Spawn outside, walk through the front door. Levels: mansion, nunnery, hospital, school. | kamajī | §6 Houses |
| Nunnery: find the cursed cross in 4 pieces. | kamajī | §6 |
| Amnesia / déjà vu: forget where you've searched. The doors changing helps that. | kamajī + Phteven | §7 Déjà vu |
| Block it out first: code and basic meshes, no art. | Phteven | §11 Greybox |
| PSX style is great for horror, think early Valve / Black Mesa. | Phteven | §10 Art |
| PSX needs a tier up, more like PS2. | kamajī | §10 Art |
| Start with a wind-up torch, then upgrade. | Voice call | §7 Battery |
| Don't split at the start. The monster chases one player, and the only escape is locking yourself in a room. | Voice call | §2 How the group splits |
| Change the rules each run. | Voice call | §9b House moods |

---

## 1. The pitch

**KNOCK** is a 1–6 player co-op horror game set in haunted buildings whose doors lead somewhere new every time they close. A closed door locks, and only a knock from the other side opens it. Your friends knock, your dead friends knock, and the thing hunting you knocks too.

**The fantasy:** you are lost in a house that won't stay still. You lost your friend four minutes ago, and the only way back to them is to open a door to a knock you can't verify.

**The special sauce:** the door is both your map and your only way to reach each other. Most horror games ask "where is the monster?" KNOCK asks "who is on the other side of this door?" every thirty seconds, and learning the layout doesn't help, because the layout keeps changing.

**The clip people share:** two players in prox chat on either side of a shut door. One says "knock twice if it's you". Two knocks come back. Neither of them knocked.

---

## 2. The spine

**Separate, search, knock, reunite, escape.** Every system either pulls the group apart or gives them a risky way back together. If a feature does neither, it gets cut.

### The core choice

**Every door asks you to choose between safety and connection.** Leave a door open and the route back stays, along with your friends, but anything can follow you. Close it and you're safe, but that route is gone for good. The rest of the game exists to make that choice harder each time.

### How the group splits

**The group starts together, and the monster splits it.** Nobody gets separated at random. When the monster appears, it picks one player and chases them. The only escape is to get into a room and shut the door. That saves you, but it re-rolls the door, so you've cut yourself off from everyone else. The split feels earned and is always the player's own choice.

- **No huddling forever.** The monster turns up often enough that every group gets split at least once in the first 10 minutes.
- **One player at a time.** The others hear the chase on prox chat but can't follow without leaving the door open: the core choice under pressure.
- **Reunions undo the chase.** Finding each other again is the reward for surviving it.

### Pillars

1. **The house is the enemy.** Rooms stay where they are, but the connections between them don't.
2. **Trust is a resource.** Every knock is a bet. Checking who's knocking costs time, light or safety.
3. **Separation is the default.** Monster chases split the group up, and finding each other again is the emotional high point.
4. **Keep moving.** Standing still drains the battery, rots the room and brings the threat closer.
5. **Forgetting is a mechanic.** No map. The house reuses rooms and lies about them.

### Loops

- **Room loop (30–90 s):** open a door, sweep the room with your torch, search, decide whether to stay or move, close the door behind you. The door re-rolls.
- **House loop (25–35 min):** walk in, find the relic pieces, survive, regroup, put the relic together, get out.
- **Campaign loop:** clear a house, unlock the next (mansion, nunnery, hospital, school), bring back lore and tools, replay on a new seed.

### A run, start to finish

The run splits the group early and pulls it back together at the end. Each phase starts when its gate is passed, not by the clock. Times are targets for 4 players.

| Phase | Time | What happens | Players feel | Gate to next phase |
| --- | --- | --- | --- | --- |
| Arrival | 0–3 min | Everyone walks in together and the front door slams. Fresh doors open normally while the group learns. | Curious, together | The first door closes |
| Scatter | 3–10 min | A chase splits the group, and slammed doors cut them off. First knocks; first codes get made up. | Lost | The first relic piece is found |
| Hunt | 10–20 min | Threats wake up and the Caller starts copying codes. Rooms rot, batteries run low, first deaths. | Doubt | Half the pieces are being carried |
| Pull | 20–28 min | Carried pieces bend the doors toward the foyer. The group converges and carriers get hunted. | Hope, then panic | The last piece goes in |
| Assembly | final 2–5 min | Every door re-rolls at once. Stragglers get knocked back in, then everyone leaves. | Reunion, or not | — |

### Decisions that carry the spine

| Decision | Careful option | Bold option | What it costs |
| --- | --- | --- | --- |
| Close the door behind you? | Leave it open | Shut it | Open lets the threat follow. Shut cuts off your friends. |
| Answer a knock? | Listen and use the keyhole first | Open it now | Checking costs time. Opening blind might let the threat in. |
| Soft close or slam? | Soft close | Slam | Soft takes 2 s you might not have. A slam tells the house where you are. |
| Keep searching this room? | Leave early | Search it all | Leaving may miss a piece. Staying lets the room rot. |
| Turn on your torch? | Search in the dark | Light the room | Dark means you miss things. Light drains the battery and wakes the Draught. |
| Who carries the pieces? | Spread them out | One carrier | Spread out, the foyer pull is weak. One carrier becomes the target. |
| Use the group's code? | Make a new one | Knock the usual one | A new code confuses friends. The old one may have been learned by the Caller. |

### The feature test

A feature belongs only if it does at least one of these:

1. **Separates people:** slams, bells that re-roll doors, the Lodger.
2. **Gives a risky way back together:** knock codes, walkie-talkies, the foyer pull.
3. **Makes a door decision harder:** the Caller, wedges, room rot.

Fails the test: a minimap, a "searched" marker, a list of who's alive, quest arrows. Each one removes a decision.

### Stories we want players to tell

- "I opened the door for Sam and it wasn't Sam."
- "I'd given up on Jo, then she knocked our code from the cellar."
- "I've been in that nursery four times. I swear there was one cot fewer."
- "I slammed it right in its face and it was still there when I opened it again."
- "I was dead, and I knocked them all the way to the foyer."

If playtests don't produce stories like these, the spine isn't working.

---

## 3. The door system

A house is a fixed pool of about 30–40 handmade rooms joined by doors whose links break whenever they close. Rooms keep their state (opened drawers, moved furniture, blood). Only the routes between them change.

### Rules

1. **Every door has two sides, and each side belongs to one room.** While open, it joins them.
2. **Closing a door breaks the link on both sides.** Whoever is left behind can open that same door and end up somewhere else.
3. **A shut door is locked.** It only opens when something knocks on it from the other side.
4. **Knocking is a call.** A knock on a shut door gets sent by the house to another shut door somewhere else. Whoever is at that door hears it. If they open it, the two rooms are joined. The house weights where knocks go toward other players, the threat, and unexplored rooms.
5. **The house answers if no one else does.** If nobody opens your door, the house opens it after about 20–60 s, into a worse room the longer you waited. This stops solo players and lone survivors getting stuck.
6. **Fresh doors are free.** A door nobody has closed yet opens normally. Once shut, it joins the system.

Cycle: door is shut → you knock → the house routes it → a player opens (rooms linked) **or** nobody does and the house opens it into a worse room → someone closes it → link breaks on both sides → door is shut.

### Door verbs

| Verb | Sound | Effect |
| --- | --- | --- |
| Soft close | Quiet | Breaks the link. Blind threats don't notice. About 2 s. |
| Slam | Loud, carries | Breaks the link instantly and jams the door for about 10 s. Tells every listener where you are. |
| Knock | Depends on material | Sends a call (rule 4). Players can tap rhythms. |
| Listen | None | Ear to the wood: hear muffled prox chat and sounds behind it, if linked. |
| Keyhole | None | See a slice of the other side. Slow, and your back is exposed. |
| Wedge | Quiet | Props a door open so it never re-rolls. Few carried; some threats kick them out. |
| Key | Click | Opens a shut door to a random room with no answer needed. Rare. |
| Chalk | Scratch | Marks the door, not the route, so the mark may point at a room that isn't there any more. |

### Landmarks

- **Hallways** never change their own layout; only the doors off them re-roll.
- **The foyer** is the front-door hub where the relic is assembled. The house sometimes sends a knock there on purpose, as a mercy.

---

## 4. Knocking

A knock is the game's main social act: a request to be let in from someone you can't see.

| Knocker | Can knock | Can open | Tells |
| --- | --- | --- | --- |
| Living player | Yes, free rhythms | Yes | Answers in prox chat if you listen. Knows the group's code. |
| Dead player | Yes, costs presence | No | Can't talk to the living. Knocks sound slightly hollow. Guides only by knocks and flickering lights. |
| Threat | Yes, copies rhythms it has heard | Some types | Gets a rhythm slightly wrong under pressure. Goes quiet when you listen. |
| The house | One flat knock | Yes (rule 5) | Never answers in rhythm. Honest, but gives a worse room. |

Why it stays fresh:

- **Players invent the language.** Groups make their own codes. Threats learn codes by hearing them, so groups must keep changing.
- **Checking always costs something.** Listening is slow, the keyhole exposes your back, asking makes noise.
- **Dead players stay in the game.** A dead friend can save you, or doom you by accident, because their knock sounds like the threat's.

Parked: a threat that replays short clips of a player's own voice. Needs a consent toggle. Not in the prototype.

---

## 5. Threat roster

Each threat attacks a different door verb. Each house runs two or three from the pool, plus its own signature threat.

| Threat | Attacks | How it works | Counter | Looks wrong because |
| --- | --- | --- | --- | --- |
| The Caller | Knocking | Copies rhythms and knocks with them. Opens the door itself if answered. | Change the code; listen first. | Arm too long; knuckles worn to wood. |
| Hush | Slamming | Blind, hunts by sound. Slams and shouts pull it to you. | Soft close; whisper. | No face texture; head turns faster than body. |
| The Furnishing | Searching | Disguised as furniture in the room. Moves when no torch is on it. | Keep light on it; back out. | One joint that shouldn't bend. |
| The Lodger | Staying | Appears in rooms people stay in too long. The end of room rot. | Keep moving. | Sits where you were, facing away, slightly low-poly. |
| The Doorman | Wedging | Moves through the door network, kicks out wedges. | Spread wedges; use keys. | Ring of keys that fit nothing. |
| The Draught | Light | Drains the nearest torch. Only visible in the dark. | Torch off; move by touch. | A shape where the dust moves wrong. |

---

## 6. Objective and houses

**Find the pieces of a cursed relic, put it together in the foyer, and leave through the front door.** You spawn outside, walk up the drive and step in. The front door slams, and the run starts.

- **Pieces pull the house.** The more pieces carried, the more often doors open onto the foyer, but carriers draw the signature threat.
- **Assembly is the climax.** The last piece makes every door re-roll at once. Anyone outside the foyer has to be knocked back in.
- **Fail state:** the run ends when every living player is dead. The dead keep playing as knockers until then.

| House | Relic | Pieces | Signature threat | Twist |
| --- | --- | --- | --- | --- |
| Mansion | Heirloom music box | 3 | The Widow: follows the music box tune | Tutorial. Doors only re-roll on a slam until the first piece is found. |
| Nunnery | The cursed cross | 4 | The Abbess: moves only while the bell tolls | Every toll re-rolls all shut doors. A vow of silence shrinks prox chat range. |
| Hospital | A heart's four chambers, in jars | 4 | The Night Nurse: rounds through every room in fixed order | Power cycles. The lift is a fixed hub. The intercom carries false knocks. |
| School | The class photo, faces cut out | 6 | The Substitute: takes roll call; answer from where you are | Numbered classrooms off a locker hallway. The school bell re-rolls doors. |

Campaign plays the houses in this order. Afterwards any house can be played on a random seed.

---

## 7. Pressure systems

None of these show as a meter on screen. They show in the world.

**Battery and the wind-up torch.** Everyone starts with a wind-up torch. It never runs out for good, but cranking it is loud, so recharging tells Hush and the other sound hunters where you are. You need light to search but not to listen or use the keyhole, so light is what you spend to search. Upgrades come between houses: a quieter crank, a bigger battery, then a proper battery torch. Spare batteries stay rare and drain faster in rotting rooms, so the upgrade never removes the tension. When everything fails: matches and lightning.

**Room rot.** A timer per room, from when someone enters until it's empty again.

1. **Unease (~45 s):** a painting tilts, a chair faces you, the clock stops.
2. **Wrongness (~90 s):** footsteps overhead, a second set of breathing, a knock on a door nobody touched.
3. **Rot (~150 s):** the room changes shape: a door becomes wall, furniture moves, the Lodger arrives. The image breaks into PSX mode.

**Déjà vu.** No map, no searched marker. The house sends you back to rooms you've been in, sometimes a near-copy that's slightly off (the same nursery with one extra cot). Chalk is the only memory tool, and the house occasionally smudges, moves or copies marks.

---

## 8. Co-op, prox chat and solo

Target 4 players, up to 6 supported. The door network scales by adding rooms. Solo is a full mode.

- **Prox chat from day one.** Same room: clear. Through a shut door: muffled, and only if someone listens at it. Through walls: nothing. Whispering halves range and Hush can't hear it.
- **Walkie-talkies:** rare, house-wide voice. They crackle, drain battery, and threats hear every transmission.
- **Death makes you a knocker.** The dead drift between rooms, see threats, talk to other dead, and help the living only through knocks and flickering lights, spending limited presence.
- **Coming back:** assembling the relic revives the dead for the next house.
- **Solo:** fewer rooms, more keys, the house answers faster. The question shifts from "is that my friend?" to "is anything out there friendly?"

---

## 9. Progression and replay

- **Seeds:** handmade room modules; the pool, door links, threat mix and piece locations are random per run. Weekly shared seed.
- **Tools unlock:** each cleared house adds a starting tool: stethoscope (listen further), keyhole lens (wider view), brass wedge (Doorman can't kick it), better chalk.
- **Lore:** journal pages, letters and door makers' marks across all houses. Every cursed building was fitted with doors by the same carpenter. His story is the long-term hook.
- **Nightmares:** optional modifiers like no chalk, half battery, or deaf mode (prox chat face to face only). House moods (§9b) add a changing rule on top.
- **Cosmetics:** torches, coats, knock sounds. A custom knock sound also makes you easier to recognise.

---

## 9b. House moods

**Every run, the house is in a mood: one rule that bends the core mechanics for that night.** The mood isn't announced; working out what's different is part of the scare. The foyer shows its name once the run is over.

- **Normal runs** have one mood.
- **Harder runs** stack two or three and pay better rewards, such as torch upgrade parts.
- **Each house has its own likely set** (first pass): the nunnery leans to Silent Night and Static, the hospital to Blackout and Last Light.

| Mood | What changes |
| --- | --- |
| Silent Night | Every knock also alerts the monster. |
| Mimic | The monster can copy your friends' voices on prox chat. Needs a consent toggle. |
| Brittle Doors | Slammed doors break and stay open for good, so they stop re-rolling. |
| Long Night | Batteries drain twice as fast, but spares are more common. |
| Blackout | No torches. You see only by lightning flashes and candles. |
| Echo | Every room changes behind you once you leave, even if the door stays open. |
| Heavy Knock | A door needs three knocks to open: slower and louder. |
| Wrong Number | Doors sometimes send you back into a room you've already been in. |
| Cold House | Standing still freezes you, so you have to keep moving. |
| Two Hunters | A second monster roams the house, but both are weaker. |
| Locked In | Doors only open from the outside, so you need a friend to free you. |
| Static | Prox chat crackles and cuts out, worse near the monster. |
| Hollow Rooms | Some rooms are fake and empty, wasting time and battery. |
| Last Light | The team shares one battery; whoever holds it decides who sees. |

---

## 10. Art direction

Full moodboard with palettes, door studies and references: [art-inspo.html](art-inspo.html).

**PS2-era detail lit with early-Source light, and it slips into PSX when the house lies to you.** kamajī's higher tier is the base look; Phteven's PSX is a mechanic that tells players they can't trust what they see.

| Element | Rule |
| --- | --- |
| Geometry | Props ~300–3,000 tris, characters up to ~8,000. Chunky bevels, readable silhouettes. No vertex wobble in the base look. |
| Textures | 256–512 px, photo-sourced and painted over, bilinear with mipmaps. Point filtering in PSX mode. |
| Light | Baked lightmaps plus one dynamic torch per player with real shadows. No ambient fill. Fog for depth. |
| Post | Light grain, dithered gradients, minimal bloom. No SSR or heavy depth of field. |
| PSX break | Vertex snapping and wobble, affine texture warp, 15-bit colour, ~320×240 render. Fades in over 1–2 s. Only during déjà vu and rot stage 3. |
| Doors | Hero asset: most detail, real weight, animated handle, own sound set, a distinct design per house. |
| Palettes | Mansion oxblood and brass; nunnery chalk and candle; hospital sodium and tile green; school faded primaries. |
| Threats | Same detail as the world, one thing wrong each. No gore needed. |
| Audio | Half the art. Knocks sound different per door material. |

Not doing: full PSX all the time, photorealism, heavy bloom or lens effects, on-screen meters or a minimap.

References: the art page lists 104 real references in 13 groups (Source-era light, mansions, convents, hospitals, schools, the PSX break, shifting rooms, threats, light and batteries, sound, closest competitors, films and books, real buildings). Each names the exact level or scene to study and links to look it up and watch it.

---

## 11. Greybox prototype

The greybox is the first playable build with no art: grey cube rooms, sphere monster, cube pickups. It answers one question: **is finding each other again through re-rolling doors fun with nothing but cubes?** Each room has a big number on the wall so testers can say "I've been in 7 already".

- [ ] 12 cube rooms, each with 2–4 doors and a number on the wall
- [ ] Door link state machine: open, shut, re-roll on close, soft close vs slam
- [ ] Knock routing and answering (rule 4), plus the house answering after a delay (rule 5)
- [ ] Networked play for 2–4 players, with prox chat muffled through shut doors
- [ ] A sphere threat that copies knocks (the Caller)
- [ ] Torch battery, and room rot shown as walls changing colour
- [ ] 3 cube pickups to bring back to a fixed foyer

**Done when:** 4 testers play 15 minutes, each is reunited with someone at least twice, and at least one reunion makes someone shout.

---

## 12. Open questions

| Question | Options | Lean |
| --- | --- | --- |
| Can you open a shut door on your own? | Never / keys only / house answers after a delay | House answers, plus rare keys |
| Does the far side re-roll when you close a door? | Both sides / your side only | Both sides |
| Can dead players lie? | Always helpful / free to troll / house slowly takes them over | Free to troll, each knock costs presence |
| Player cap | 4 / 6 | Tune for 4, allow 6 |
| Who are the players? | Estate clearers / paranormal insurers / the carpenter's descendants | Undecided |
| Engine | Unity / Unreal / Godot | Undecided; whichever makes prox chat easiest |
| Title | KNOCK / Shut / Other Side | KNOCK for now |
| Voice-replay threat | Yes with consent toggle / no | Later, after the greybox |
