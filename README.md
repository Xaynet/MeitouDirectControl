# Meitou Direct Control

A mod for [MeitouClient](https://github.com/VlcekM/MeitouClient) (Kenshi): move your character with WASD, with the camera locked in third person behind them.

> **Version 0.21.4.** Requires MeitouClient >= 0.46.2. Feedback and bug reports are appreciated: open an [issue](https://github.com/Xaynet/MeitouDirectControl/issues).

## Installation

1. Download `MeitouDirectControl-<version>.zip` from the [Releases](https://github.com/Xaynet/MeitouDirectControl/releases) page and extract it into `Kenshi/mods/`. You should end up with `Kenshi/mods/MeitouDirectControl/meitou.json`.
2. Enable the mod in the Meitou launcher, start the game with **Main menu**, then load your save from the menu. Don't use **Continue** the first time: it restarts with only the mods recorded in the save. Once you have saved with the mod enabled, Continue works.
3. Select one of your characters and press **G**: a notice shows the version of the mod in use.

If something goes wrong, the mod's messages are in `log.txt`, next to the Meitou executable.

## Controls

| Key | Action |
|---|---|
| G | Turns direct control on or off |
| W A S D | Move the character relative to the camera (these are the camera keys set in the game) |
| Mouse, wheel | Turn the camera, zoom in or out |
| E | Interact with what is under the crosshair: a tap does the action shown, holding opens the list of the others |
| Facing a body or a container | A list of the contents appears, with each item's icon and sell value: wheel to scroll, E takes the item, R takes everything except worn gear, F opens the full game window, T opens the other actions. If it is theft the list is red and the keys do the same things, but E, R and F have to be held |
| List open | Wheel or W / S to scroll, E to confirm; Esc, right click or A / D to cancel |
| Q | Attacks the next target: first whoever is attacking you, then hostiles in sight within 30 metres |
| Left click | On a hostile character: attacks them. On your own characters it does nothing while the pointer is locked, so you never switch by accident. Elsewhere, as in the base game |
| Middle click | Pings the point under the crosshair, or the character on it, for you, your faction and your allies |
| Tab (held) | Action wheel: move the mouse towards an entry and release; the mouse wheel changes page. *Orders*: Heal, Block, Hold, Passive, Jobs, Ranged, Taunt, Sneak. *Companions* (only if you have squad mates): Follow, Guard, Wait, Go there, Attack, Medic, Carry, Passive, Formation; next to it is a roster of your companions and what they are doing, where Q / E move through the names and a left click selects or deselects one. *Menus*: Inventory, Stats, Map, Tech, Squad, Wiki, Rescue, Medic, Prospect, Speed. On the left is a list of the mod's keys, as you have set them. It opens on *Companions* when you aim at one of them, otherwise on the page you used last. Releasing in the centre, Esc or right click cancels |
| V | Orders your companions to act on what you point at: an enemy, they attack; a mine or machine, they work it; a construction site, they build it; a downed ally, one picks them up; a companion, they follow or wait; the ground, they go there. Held, the selected companions, or everyone if none is selected, go back to following you |
| X | Switches control to the next member of the squad |
| Alt (held) | Frees the pointer and brings the panels back; as in the base game, highlights items on the ground and characters |
| Shift+G | Clean or full interface |
| Right click | As in the base game: gives an order or walks to the point under the crosshair |
| Z | Changes speed: walk, jog, run, group |
| U | Auto-run; W or S stops it. Held, travels by itself to the place in front of you on the compass (see *Travel*) |
| N | Locks the camera on the target in front of you, or releases it |
| Shift+X | Right, left or centre shoulder |
| Shift+C | Sneak |

The mod's keys can be changed on the Controls page. Sensitivity, field of view, height, shoulder, collisions, interface size, crosshair, labels, clean interface, compass and its range, key list, companions' condition, attacked target, hit marker, left click, interaction distance and the time to hold for hostile actions are on the Mods page of the settings.

In the base game Tab changes squad. It still does while direct control is off or while you hold Alt, or if you choose another key for the wheel.

Selecting another character (portrait or number keys) switches control to them.

## Notes and limits

### Movement and camera

- Kenshi does not let anyone walk on slopes above 40 degrees, even where they look passable. Where the ground ends, the character follows the edge or stops, and the screen says "Too steep" or "Blocked". Both can be turned off in the options. If a narrow path leads up or down the slope in the direction you are pressing, the character takes it, using the game's own pathfinding.
- Moving cancels the current order, including an attack. After pressing E, release the movement keys and press them again to take control back.
- The camera reacts: it pulls back and rises in a fight, lowers when sneaking, moves closer indoors, widens the view when running, and shakes when you are hit. The mouse wheel takes priority until the situation changes. Each effect can be turned off on the Mods page.

### Travel

- Turn until the compass shows the name of a place, then hold U: the character goes there while you look around freely. A town, camp, outpost, map pin, ping or squad mate will do; a squad mate on the move is followed. The top of the screen shows the distance left and roughly how long it takes at the current game speed.
- It uses the same order as a right click on the game's map, so the game chooses the road. Your speed stays the one you set: with the group speed, whoever follows you keeps up.
- It stops about 30 metres from a place (6 from a squad mate or a ping), when you press a movement key or U, when you give another order, when someone attacks you or a companion following you gets into a fight, and when there is no way to get closer. It does not avoid enemies.

### Interaction and loot

- Hostile actions (attacking someone who isn't hostile, stealing, kidnapping, knocking out) are shown in red and are confirmed by holding E for half a second ("Hold to confirm" on the Mods page changes it).
- The value in the quick loot list is for the whole stack and is the game's plain "Sell value": each trader then applies their own prices. Its colour tells how much it is worth for the space it takes: from worst to best grey, white, yellow, light green and green, one step lower if the item is too heavy for its value. Under the large picture you find size, weight, and value per cell and per kg, in red when the item is heavy for what it is worth. The "Good value per cell" option sets where yellow starts, and the other steps move with it.
- "Load" under the large picture is what you carry now and what you would carry after taking the item. If that puts you in a heavier class (Lightweight, Moderate, Heavy, Overloaded: the names the inventory window uses), the line changes colour and the new class is written below. Items that end up in a backpack you are wearing can weigh less than that.
- Quick loot appears within 3.5 metres, never in combat, and only for downed bodies and unlocked containers. It also works while paused (if the body is too far to reach, the items are taken when the game resumes) and in multiplayer. The game decides space, weight, theft and witnesses. Items marked "full" do not fit in your inventory: the mod does not try to take them, because the game would record the theft anyway. If the game refuses an item, for example because somebody saw you stealing, a message says so and you can try again. When the list is missing, a line under the prompt says why.

### Combat

- Combat is still Kenshi's automatic combat.
- When your character is playing dead, press E to get up. The movement keys don't do it, so you never stand up among enemies by accident. Until then you can still use the wheel: Heal treats your own wounds without getting up, and orders to companions and the menus work as usual.
- While you attack, the target's name and distance appear at the top, and the target gets a red arrow and outline.
- The crosshair flashes when your target is hit, by you or by a companion.
- Red arrows around the crosshair show attackers who are off screen: at the top if they are ahead, at the bottom if behind, larger when close.
- The staying power bar shows how close a character is to going down. It follows the vital part (head, chest, stomach) or the blood level nearest to the knock-out threshold, not the average of the wounds. The figure beside it, shown when they are hurt, tells you where. Your own bar appears only with the clean interface: otherwise the game's panels already show your health.

### Companions

- Orders go to the companion under the crosshair; otherwise to those selected in the roster, at any distance (the selection also applies to V); with nobody selected, to the whole squad within 200 metres. The first row, "Whole squad", clears the selection.
- With the group speed (Z, or Speed on the wheel) you run no faster than the slowest companion who is following you, and a little slower if they fall behind. Only selected companions count, or anyone following you if nobody is selected. Selecting does not make them follow: hold V or use Follow. Companions who are fighting, working, down, crawling or more than 200 metres away are not waited for, and the limit is lifted while you fight.
- After Attack, Medic or Carry, whoever was following you goes back to following you. Attack only accepts hostile enemies or your own target. An unconscious companion takes no orders; if you are knocked out, you can still give them.
- Companions who mine or work carry on until you call them back (hold V). The game decides how many can work at a machine together.
- A notice tells you when a companion who was working stops. Turn it off with "Idle companions" on the Mods page.
- Formation on the wheel picks the next one: Random, Military or Caravan, which the game applies to your whole faction. With the game's options "Formation drag" and "Advanced squad formations" both on, it changes the shape of your squad only: Line, Box, Circle, Wedge or Column. The squad lines up behind its leader, or behind whoever the leader follows.
- With the clean interface, a list on the left shows how your squad mates are, worst first, up to 6. The bar works like yours: it empties as they get close to passing out. Next to the name is what is wrong (down and for how long, bleeding, crippled, starving, fighting). Those who are well are dimmed, and only shown when they are within 200 metres or following you. In multiplayer the server stops sending companions who are very far away: if they follow you, they are listed as "Far away". Turn the list off with "Companions' condition" on the Mods page.
- When you switch to a companion who was following you, your previous character and the others follow them. Anyone fighting or working carries on.
- Heal on the wheel treats the wounded, non-hostile character under the crosshair, otherwise yourself. It needs the right kit, the game won't treat someone who is fighting, and moving interrupts it.
- Rescue and Medic on the Menus page look once for an ally to help. To make them permanent jobs, use Shift and the game's own button.

### Interface

- With the clean interface, time, money and speed appear at the bottom right for a few seconds when money or speed changes. Crimes and bounties stay at the bottom left for as long as they last.
- The compass only shows places your map already knows: the 6 nearest within 2 km (change it with "Compass range"), plus your outposts, map pins and pings at any distance, and squad mates (green, or red when down). The farther a place is, the smaller and fainter its mark. Inhabited places are white, ruins and places you have not visited yet grey, enemy places, camps and nests red. To travel farther, put a pin on the map. A name appears when the place is in front of you.
- Pings are the game's own and last 15 seconds: "attack" on a hostile, "help" on a downed ally, "over here" anywhere else. They also show on the compass, and work in single player too.

### Compatibility

- In multiplayer, the server and all players need the same mod. V is also the push-to-talk key there: change one of the two on the Controls page (a notice reminds you). The target marker, attacker arrows, health bars, quick loot and companions returning after an order work there too.
- Windows and Linux. macOS is not supported.
- The mod uses some of Meitou's internals: a future game update may require a new version of the mod.

## Building

Requires the .NET 11 SDK.

```
dotnet build src/MeitouDirectControl.csproj -c Release
dotnet run --project tests/ControlMath.Tests.csproj
```

The finished mod is written to `dist/MeitouDirectControl`. For another version of the game add `-p:MeitouVersion=x.y.z`.

The wheel images (`mod/wheel.png`) are drawn by `art/wheel.py`, which needs Python with Pillow.

## License

GPL-3.0-or-later, like MeitouClient. See [LICENSE](LICENSE).
