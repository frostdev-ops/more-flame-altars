# More Flame Altars

![More Flame Altars](art/nexus_banner_1920x480.png)

More Flame Altars (bases) for your world, from the first Flame level on. Optionally more water sources, and bigger
build areas around every altar. A Flame Altar can be placed up to 32 m from your character (the game's own is 8 m). And
a placement preview: while you place an altar, see its build area, its neighbours' areas and whether it would merge
with their base, then pin it and look from above. Look at an altar that already stands and press `F5` to see its
build area from above the same way.

> **Which version?** This README describes 0.5.14, which needs Kiln 0.2.0-dev.32.24 or later and ships as one `.kiln`
> file. On Kiln 0.2.0-dev.32.14 to 0.2.0-dev.32.23, use **0.5.7**; on Kiln 0.2.0-dev.31.35 to 0.2.0-dev.32.13, use
> **0.5.4**, both from [Releases](https://github.com/frostdev-ops/more-flame-altars/releases).
> On Kiln 0.2.0-dev.29.18 to 0.2.0-dev.31.34, use **0.4.4** (no placement preview).
> On Kiln 0.2.0-dev.28 to 0.2.0-dev.29.17, use **0.3.0** (no build
> area setting). Still on Kiln 0.2.0-dev.27? Use **0.1.0**: 16 Flame Altars at every Flame level (see
> [0.1.0, for Kiln 0.2.0-dev.27](#010-for-kiln-020-dev27)).

The game ties the number of Flame Altars to the world's Flame level: a new world allows 2, and the game only reaches 16
at Flame level 11. By default this mod allows 16 at every level, so you can found all your bases from the start. Or keep
the game's progression and add a few on top. With `buildArea`, levels 1-3 can be up to twice as wide, deep and high
as the game's; every side is capped at **239 m**, so levels 4-5 stop growing at 149%.

| Flame level | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 and up |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Altars, the game | 1 | 2 | 4 | 6 | 8 | 10 | 11 | 12 | 13 | 14 | 15 | 16 |
| Altars, this mod (default) | 16 | 16 | 16 | 16 | 16 | 16 | 16 | 16 | 16 | 16 | 16 | 16 |
| Altars, `extraAltars: 2` with `altars: 1` | 3 | 4 | 6 | 8 | 10 | 12 | 13 | 14 | 15 | 16 | 16 | 16 |
| Water sources, the game | 1 | 1 | 1 | 1 | 5 | 10 | 20 | 30 | 40 | 50 | 50 | 50 |

(The game's numbers as read from server build 26430253.)

## Needs

Use Kiln 0.2.0-dev.32.24 or later on the server and on every player's game. Both sides read the altar limits, and
Kiln supplies the base menu guard on each player's game. Kiln's modpack hands the mod to players who join a Kiln
server. A player's game loads it with no extra setting in a world you host and when you join a server that runs it.

## Install

Since 0.5.8 More Flame Altars is one file, `more-flame-altars-<version>.kiln` (the zip on Nexus and in
[Releases](https://github.com/frostdev-ops/more-flame-altars/releases) holds just that file).

- **Kiln Launcher:** double-click the `.kiln`, drag it onto the launcher, or pick it with **Add mods**, then switch it
  on in your profile.
- **Dedicated server with Kiln:** copy the `.kiln` into the server's `kiln/mods/` folder and restart the server.

**Updating.** Install the new `.kiln` the same way, or replace the old file: don't keep two versions side by side. If
you copied 0.5.7 or earlier in by hand, delete its `more-flame-altars` folder from `kiln/mods/` (a folder wins over a
`.kiln` with the same id). The mod changes the game's data at the start, so restart the server or your game after an
update. Your settings live outside the mod, in Kiln's config folder (below), and are kept.

## Settings

`kiln/config/more-flame-altars.json` (or the mod's settings in Kiln's in-game menu), outside the mod's own file: an
update or a reinstall keeps them. The game's table is changed once,
when the game or the server starts, so a change applies at the next start. With `beyondSixteen` on, a change to the
Flame Altar settings (`altars`, `extraAltars`, `beyondSixteen`, `mergeBases`) applies at once instead, also when you
switch `beyondSixteen` on: the mod's hook then answers the game's altar limit from the settings as they are saved, and
`mergeBases` takes effect at the game's next rebuild of its bases (the mod asks for one). Water sources, the build
area and the placing reach always wait for the next start.

| Setting | Default | What it does |
|---|---|---|
| `altars` | 16 | At least this many Flame Altars at every Flame level (1 to 16; up to 128 with `beyondSixteen`). |
| `extraAltars` | 0 | Added to the game's own number at every level, up to 16 (127 with `beyondSixteen`). |
| `waterSources` | 0 | At least this many water sources at every level (0 to 50; 0 leaves the game's numbers). |
| `extraWaterSources` | 0 | Added to the game's own number of water sources at every level, up to 50. |
| `beyondSixteen` | false | **Experimental, may crash your game.** Allows more than 16 Flame Altars, up to 128. See below. |
| `mergeBases` | true | **Experimental**, only with `beyondSixteen`. With more than 16 altar zones in the world, all altars become one base, so altars past 16 are real base area. Off: altars past 16 are build-only. See below. |
| `buildArea` | 100 | Every Flame Altar's build area, in percent of the game's (100 to 200), with each side capped at 239 m. Levels 4-5 stop growing at 149%. 100 keeps the game's sizes. See [Bigger build areas](#bigger-build-areas). |
| `placeReach` | 32 | How far from your character a Flame Altar can be placed, in metres (8 to 64; 8 is the game's own). Applies at the next start. See [Placing reach](#placing-reach). |
| `placementPreview` | true | Your game only, applies at once. The [placement preview](#placement-preview) while you hold a Flame Altar. `Ctrl+F5` switches it. |
| `previewOutlines` | true | Your game only, applies at once. The preview's outlines and names of the altars near it. `Shift+F5` switches it. |
| `placeDepth` | 0.5 | Your game only. How deep an altar placed from the pin goes into the ground, in metres: 0.5 as by hand, 0 on top of the ground, below 0 above it. `R` / `F` while pinned change it, and the last choice is kept here. See [Height and facing](#placement-preview). |
| `placeFacing` | You | Your game only. Which way an altar placed from the pin faces: `You` (toward your character, the nearest of the four directions), `North`, `East`, `South` or `West`. `Q` / `E` while pinned turn it, and the last choice is kept here. |
| `topView` | FaceUp | Your game only. Which way is up in the view from above: `FaceUp` (what was ahead of you is at the top, so the mouse and the keys move things the same way) or `NorthUp` (north at the top, as up to 0.5.9). Applies the next time the view opens. |

A level never gets less than the game gives it. With every setting at its lowest the mod changes nothing.

## Bigger build areas

A Flame Altar's build area is a cube around it. Its size depends on the altar's level, not on the Flame level, and
`buildArea` scales it on all three sides, then caps **each side independently at 239 m**. Existing settings of
150-200% are capped automatically when 0.4.2 loads; the saved percentage stays so levels 1-3 can still scale fully.
The window, `/altars` console output and a once-per-start log warning explain the cap.

> **Data-loss warning:** Before 0.4.1, build areas at levels 4-5 above 150% lost saved building blocks; 0.4.1 capped
> them at 240 m, and 0.4.2 at 239 m, which is safe wherever the altar stands. If blocks are missing, restore a backup
> from before the change. Update the server and **every player** to 0.4.2 before loading the world.

| Altar level | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| One side, the game | 40 m | 80 m | 120 m | 160 m | 160 m |
| One side, `buildArea: 150` | 60 m | 120 m | 180 m | 239 m | 239 m |
| One side, `buildArea: 200` (the most) | 80 m | 160 m | 239 m | 239 m | 239 m |

- **When it applies:** at the next start of the server (or of your game, when you host). From then on every altar has
  the bigger area: new ones and the ones already placed (seen on the lab server with level-1 altars; every altar level
  reads the same table).
- **Why 239 m per side:** the game saves a base's terrain and building blocks in 16 m chunks, and keeps at most
  4,096 of them per base (16 × 16 × 16: a 256 m cube). Past that it skips chunks without a word, scattered across the
  whole base, near the altar too, and they are gone after the next restart: about 17% of them at 254.4 m and 40% at
  288 m. Nothing wraps to a smaller area; it only looks that way. At exactly 240 m, an altar whose side happens to sit
  on the 16 m chunk grid can touch 17 chunks along that side and still lose some (seen on a lab server; 0.4.1's cap).
  Any side under 240 m touches at most 16 chunks wherever the altar stands, so 0.4.2 caps each side at 239 m.
  Levels 1-3 still reach 200% (80/160/239 m); levels 4-5 stop at 149% (239 m). Bigger areas also grow saves and reach
  neighbouring altars sooner; altars whose areas touch or overlap are one base in the game.
- **Lowering it again** (or removing the mod) shrinks every area at the next start. What lies outside the smaller area
  is then no longer base terrain: the game stops saving it, and after the next save and restart the terrain there is
  back to the world's own ground (seen on the lab server). Building blocks are terrain to the game, so **blocks you
  placed outside the smaller area go too**; placed items such as furniture are saved anywhere. Lower it only when
  nothing you built stands outside the smaller areas.
- **Every player needs the mod with the same setting.** The setting changes the game's table on each side; a player's
  game started with other settings warns in `/altars`.

## Placing reach

The game places a Flame Altar only within **8 m** of your character: its own rule for this item (its item data's
`maxDistance`, measured from your character to the middle of the altar's footprint). `placeReach` raises it, **32 m by
default**, up to 64 m.

- **When it applies:** at the next start of the server (or of your game, when you host or play alone). The mod
  changes the altar's item data before the game reads it, as it does the balancing table. The `/altars` window shows
  the reach your world runs with now ("Placing reach: within 32 m of your character").
- **Aiming yourself:** the game's own crosshair reaches at most **31 m** along your view, whatever the setting (the
  game holds its length within 7 to 31 m, measured from near the camera, not from your character), so with the
  default you can place an altar wherever your crosshair finds the ground, up to about 31 m.
- **From the pin** ([placement preview](#placement-preview), `F5`): the pinned altar can be farther than your
  crosshair reaches, up to the reach less half a metre (31.5 m with 32). The hint shows how far it is ("20.3 of
  31.5 m from you") and turns red past it. A pin moves at most 16 m from where you pinned it, so the default leaves
  room for that full move away from you only from a spot up to 15 m away: pinned farther out (the crosshair reaches
  31 m), moving it away from you turns it red past 31.5 m, and it is not placed there. A pin starts within the
  crosshair's 31 m and moves at most 16 m, so it reaches about 47 m from you at most: a reach above about 48 m adds
  nothing for it.
- **On a server, the server's value decides** what it places, and its players' previews use it. Every player's own
  game sets its own cursor from its own `placeReach` at its start, so set the same in every player's game: a player
  whose game has a shorter reach cannot aim as far, one with a longer reach sees a spot the server then refuses. The
  preview's hint and the `/altars` window say when your game's reach is not the server's. Kiln also compares the two
  at the join, as for `buildArea`: another `placeReach` than the server's gives the warning "boot content of More
  Flame Altars ... differs" (a server with `"modSync": "refuse"` turns that player away). A server with More Flame
  Altars older than 0.5.2 places within the game's 8 m, and a 0.5.2 game's preview uses that 8 m there.
- **8** keeps the game's own reach (the mod then leaves the item alone).
- **Another mod that changes the Flame Altar's reach** through Kiln (a resource patch of the same item's
  `maxDistance`): Kiln does not combine two mods' changes of one field, and the mod later in the load order is kept
  out of the start (its boot content is refused). Set `placeReach` to 8 here and the other mod's reach applies.

## Placement preview

While you hold a Flame Altar to place it, the mod shows where its build area would be and what it would do to your
bases. It is on by default, in your own game only (`placementPreview`, `Ctrl+F5`).

- **Where you aim:** the new altar's build area at its first level, as a box around the spot under your crosshair, and
  the build areas of the altars near it as dashed outlines, each with the name you gave its altar (else "Flame Altar"),
  its size, its level and its distance. `Shift+F5` switches the outlines and names (`previewOutlines`).
- **Larger hints (since 0.5.11):** preview and inspection hints, nearby labels and the height and facing card use larger
  text with no setting changes required. Long lines wrap within the screen, very long lists of merging bases end in an
  ellipsis (up to four lines for the headline and two for upgrades) so the placement check and controls stay visible,
  and the height and facing card moves up to leave room for them.
- **The hint** at the bottom of the screen: "Separate base", "Would merge with LakeShire into one base", "Would join
  LakeShire and Hollow into one base", or "At the edge of LakeShire: may merge" within 1.5 m of touching (the exact
  spot the game snaps to decides). The second line says whether an upgrade would reach another base ("Upgraded to altar
  level 3, it would also merge with LakeShire") or how far the nearest base is. Altars whose areas touch or overlap are
  one base in the game; with `mergeBases` and more than 16 altar zones every altar is one base, and the hint says so.
  An unnamed base is named by where it lies ("the base 85 m north-east").
- **Pin it and look from above:** `F5` (controller: the right stick pressed) holds the spot and moves the view straight
  above it. Only the picture moves: your character and the game's own camera stay where they are. You see the starting
  area and the area of every upgrade level (2 to 5) with their sizes, the nearby altars, and the circle the altar may
  move in (16 m). Moving the altar leaves the view where it is; the altar sits on the ground the server finds under it,
  on hills too and on the floor under a roof, and the hint and the colours follow it: blue a base of its own, amber a
  merge, red where it can't go (no ground, out of your reach, or the world's altar limit). **Your reach** is the
  world's [placing reach](#placing-reach) (32 m by default, the game's own 8 m without it, or on a server with More
  Flame Altars older than 0.5.2), measured to the middle of the altar's footprint, so the hint shows how far the pinned
  spot is ("20.3 of 31.5 m from you") and turns red past the reach less half a metre (31.5 m with 32, 7.5 m with the
  game's 8 m); to place farther, unpin, walk closer and pin again. On a controller the left stick still walks your
  character while pinned: the distance is then asked as often as for a moving altar. The pin ends by itself when
  you put the altar away, open a game menu, die or end up far from it; in the text chat it stays, and the keys are the
  chat's while you type.
- **A placed altar's build area (since 0.5.6):** look at a nearby Flame Altar outside combat (no altar in your hand) and
  a short hint says `F5 · See this altar's build area`. `F5` (controller: the right stick pressed) moves the view
  straight above it, as for a pinned altar: its build area now, bold, with its level and size; the larger areas of its
  next levels, lighter; and the altars near it as dashed outlines with their names, amber when they are in the same
  base, blue for other bases, grey when abandoned. The hint names its base (a name from one of its altars, else "Flame
  Altar") and says how many more altars share its base, or how far the nearest other base is. Pan with `W` `A` `S` `D`
  or the arrow keys (controller: d-pad or right stick), zoom with the wheel or `PageUp` / `PageDown` (`LB` / `RB`);
  `F5`, `Esc`, a click or `B` go back. Nothing in the world changes. It ends by itself as a pin does (a game menu,
  death, combat, a Flame Altar in hand) and when the altar is removed or its updates stop for 10 seconds
  (for example, after you travel far away). Right-stick click is also the game's lock-on button; change this key in
  Kiln menu > Keys > More Flame Altars if you prefer. It follows the preview's switch (`Ctrl+F5`) and
  outlines (`Shift+F5`), and uses the existing preview messages from More Flame Altars 0.5.0 or later on the server.
  Use matching versions: Kiln normally checks the mod files when joining. If a server allows different versions,
  0.5.0–0.5.5 can supply the areas; an older server supplies none, so there is no inspection hint. The idea is
  HadToRegister's: he carried a spare altar only to see an area.
  Known limitation in joined games: looking at another object right beside an altar can also show that altar's hint;
  the current picker matches the hit position, not a verified altar entity.
- **Placing:** `Space`, a left click or `A` places the altar at the pinned spot through the game's own building input,
  so the game's placement checks apply as for your own click (an altar inside or next to another altar's area is
  allowed: the game has no rule against it). `Esc`, a right click, `B` or `F5` cancel. A toast says whether the altar
  was placed, and when not, what the mod knows of why: out of your reach, no ground, the altar limit, your own aim (see
  below), or the game's other checks, which it does not tell mods (enemies nearby, a no-build area around villagers,
  beds or camps, something in the way, steep ground). Every attempt and its outcome is also a line in `kiln.log`
  ("pinned place #1: ..."), so a report can be read from the log. A moved altar is placed only once the server has
  found the ground at its spot (a moment after it stops).
- **Height and facing (since 0.5.7):** a pinned altar goes half a metre into the ground and faces the nearest of north,
  east, south and west toward you, as the game's own cursor places one, so its build area stays a square. (0.5.0 to
  0.5.6 placed it on top of the ground, turned straight at where you stood: at an angle that was a 45-degree altar and
  a diamond-shaped area.) A card at the right of the screen shows the altar from the side in the ground, with marks for
  on the ground, as by hand and 1 m down, and a compass of the four ways it can face; an arrow at the pin on the map
  shows the chosen direction. `R` raises and `F` lowers it a quarter metre at a time, from 1 m above the ground to
  2 m into it; `Q` and `E` turn the facing arrow and compass a quarter left or right ("Facing you" is one of the four
  stops). The see-through placement ghost belongs to the game's own cursor and does not turn while pinned, and the altar
  is placed facing the arrow (the height and facing card says so on screen). On a controller,
  press the left stick: the d-pad then sets the height (up/down) and turns it (left/right); press it again to move the
  altar. These key presses and the left-stick click are kept from the game while pinned. Your last choice is kept in
  your settings (`placeDepth`, `placeFacing`; any depth can be set there) for the next pin. The reach the hint shows
  is measured to the altar under the ground, and the game still checks the spot when you place:
  a depth or height it does not accept is refused like any other spot. A pinned altar is not snapped to the game's
  half-metre grid, so it can stand up to a quarter metre higher or lower than one placed by hand at the same spot.
  The idea is HadToRegister's.
- **The view from above faces the way you looked** when you pinned (or opened a placed altar's area), not always
  north: what was ahead of you is at the top. So the game's own altar under your aim moves with the mouse the way the
  keys move things on the screen. (0.5.0 to 0.5.9 had north at the top: facing south, the mouse moved it the opposite
  way.) To keep north at the top, set `topView` to `NorthUp`.
- **Keep your mouse still while pinned:** the view from above is the picture only; the mouse still turns your
  character's own (hidden) aim, and the game judges part of a placement (the spot is valid, nothing in the way, not
  too steep) with what is under that aim. Pan with the arrow keys. On a controller the right stick turns that aim as
  it pans the view (the stick's motion still reaches the game), so pan only a little. If the aim leaves the
  ground, the hint says so and placing waits: unpin, aim and pin again.
- **Planning only:** the upgrade outlines show sizes; nothing is upgraded, protected, paid or counted.
- **Multiplayer and dedicated servers:** the zones, names, sizes, the ground and the altar count come from the server's
  part of the mod, so a joined player sees what the server will decide. A server without More Flame Altars 0.5.0 sends
  none: the preview then shows only the new altar's area and says so (and a moved pin can only be placed back where it
  was pinned). The server answers only around your own character: the ground within 64 m, the altars near a point
  within 300 m of you. Kiln's default lets a player with another version of the mod join, with a warning (a server
  with `"modSync": "refuse"` turns them away): a 0.4.4 player on a 0.5.0 server plays as before without the preview,
  and the `/altars` window works for both, since its messages are 0.4.4's (the preview has a channel of its own). Still,
  update the server and every player.

| Pinned | Keyboard and mouse | Controller |
|---|---|---|
| Pin, unpin | `F5` | right stick pressed (`RS`) |
| Move the altar | `W` `A` `S` `D` | d-pad |
| Pan the view | arrow keys | right stick |
| Zoom | wheel | the level steps (`LB` / `RB`) |
| Fit the next smaller / larger level's area | `PageUp` / `PageDown` | `LB` / `RB` |
| Place | `Space` or left click | `A` |
| Higher / deeper (a quarter metre) | `R` / `F` | `LS` pressed, then d-pad up / down |
| Turn a quarter left / right | `Q` / `E` | `LS` pressed, then d-pad left / right |
| Back to where it was pinned | `Backspace` | `X` |
| Outlines and names on or off | `Shift+F5` | `Y` |
| Cancel | `Esc`, right click or `F5` | `B` |

Every key can be changed in the Kiln menu's **Keys** page (`More Flame Altars`), except the clicks and `Esc`. The keys
of a pinned altar only work while it is pinned, so in play `W`, `Space` and the rest are the game's as always; they also
rest while the Flame Altars window is open (since 0.5.1). Kiln matches modifiers exactly, so `Shift+A` on the preview
switch is not the pinned altar's `A`. A switch (`Ctrl+F5`, `Shift+F5`) put on the very same key as a key that works at
that moment (a pinned altar's key, the pin key) rests there, and a toast says which key wins. Each switch says
"Placement preview on/off" (or the outlines') and is saved (since 0.5.2; before, it did nothing in single player or a
world you host). On a
controller the left stick still walks your character while the altar is pinned (Kiln can't hold it yet); the view and
the pin stay where they are.

What it can't do yet, and why: the outline follows the spot under the crosshair, not the game's own placement ghost
(Kiln can't read the ghost yet), so at a base's edge the exact spot can differ by a little; and "can go here" covers the
ground, your reach and the altar limit, while the game checks the rest when you place. Placing from the pin goes
through Kiln's building input, which sends the pinned spot but keeps your own cursor's verdict for the spot under your
aim (the game's server takes four checks from it); until Kiln judges the pinned spot itself, keep the aim on the
ground where you pinned. The view from above needs Kiln's
local camera (`camera.local_pose`, `camera.rendered_snapshot`), placing from the pin Kiln's building input
(`client.building_input`); where one of them is off on a game build, that part stays off and the hint says why. The map
shows no outlines (Kiln can't draw shapes on the game's map yet).

## More than 16 altars (experimental)

**Back up your world before raising the limit.** This experimental setting can crash the game. Only admins
can enable it, and it is off by default. Every player needs the mod. Kiln clients follow the server's limit
and merge settings when joining and when those settings change.

Even empty altar zones can use terrain storage. Check **World Capacity Info > Voxels** before adding more
bases. A red meter warns that space is low. It cannot predict whether a particular wall will fit. If new
blocks disappear, even below 100%, stop building and keep your older backups. The setting allows up to
128 altars. The space each zone needs depends on the world.

The game is built for 16 bases. Its own code allows at most 16 Flame Altars whatever its table says, and the part of the
game that runs bases (comfort, crafting from base chests, beds and homes for survivors, animals, the journal's base
list) keeps 16 zones and 16 bases. With `beyondSixteen` on, the mod lifts the first limit through Kiln's hooks, up to
128. What happens past 16 depends on `mergeBases`:

- **`mergeBases` on (the default with `beyondSixteen`):** once the world has more than 16 altar zones, the mod gives the
  game's base system room for all of them and makes **all altars one base**. Every altar is then base area: comfort,
  crafting from base chests, survivor beds, animals and the rest work at all of them. The price: the journal lists one
  base, every base chest is shared by all altars, and comfort, beds and the rest are one base's. With 16 zones or fewer
  the game's own separate bases stay. The technique is XHL's (see Credits); the code is the mod's own.
  **Fixed in 0.4.3:** from 0.3.0 to 0.4.2, with `beyondSixteen` and `mergeBases` on, a world of 2 to 16 bases (16
  altar zones or fewer, whatever the altar limit) had only the Magic chests (and, by the same code, wells) of the
  game's base 0 as base storage: everywhere else the sorter found no receiving chests and stations could not take
  from them. Base 0 is whichever altar the game numbers first, often not your first altar, and the numbers change as
  altars are placed or taken away. A merged world (more than 16 zones, one base) kept its chests. One of the mod's
  hooks on the game's base checks changed values the game keeps in registers around that check; 0.4.3 hooks it so
  that it leaves them alone.
  The base menus have room for 32 Flame Altars per base. An overflow can crash the client in a merged world or
  when more than 32 altars stand in one base's zones. Kiln's client guard caps that menu list at 32. Comfort, base
  chests and beds still use the game's base system. Thanks to Katzen_Opa for the original report that led to the
  guard in More Flame Altars 0.4.4.
- **`mergeBases` off:** the game's 16 bases stay. Altars 17 and up let you build, but they are not bases: no comfort, no
  crafting from base chests, no survivor beds, no animals, no journal entry; which altars those are follows the order
  the game lists them in, which can change after a reload.

### More than 16 altar zones: what to do

- **Update the server and every player to Kiln 0.2.0-dev.32.24 or later** (0.5.8's minimum; the guard is in Kiln
  since 0.2.0-dev.32.14). If a client's guard is unavailable,
  More Flame Altars logs the reason from `limits.altar_ui_guard` in that player's `kiln.log`. A client with the guard
  off can still crash when a base holds more than 32 altars. With the guard active, Kiln logs the first time it leaves
  an altar out of a full menu list.
- **Switching off while merged is refused.** While more than 16 altar zones are one merged base, `beyondSixteen` and
  `mergeBases` cannot be switched off while the world runs: `/altars`, `/altars set` and the console refuse it with
  the reason, and a change in Kiln's settings menu or in the file is set back (when the file cannot be written, both
  still count as on until the next start). Switching off would split the merged base into the game's 16 bases at
  once, and the altars past those 16 would lose comfort, base chests and survivor beds. To go back to separate bases,
  remove Flame Altars until 16 altar zones or fewer are left (the merge then ends by itself) and switch them off. Or
  stop the server first, then set them off in `kiln/config/more-flame-altars.json` and start it again (an edit made
  while the server still runs, as some host panels do before their restart, is set back); in a world you host: close
  it, switch them off in Kiln's menu > Mods > More Flame Altars > Config, and host it again. The game then makes its
  own 16 bases from the altar zones, and the altars past them are build-only. The `/altars` window says which case
  your world is in.
- **A player's own settings:** a game that joins a server follows the server's altar limit and merge, so its altar
  settings do not have to match. `waterSources`, `buildArea` and `placeReach` are read from each game's own settings
  at its start; keep those the same as the server's (Kiln menu > Mods > More Flame Altars > Config, then restart the
  game). The join warning "boot content ... differs" means the two settings files differ in a setting the mod applies
  at the start (the altar settings count there too); a server with `"modSync": "refuse"` turns such a player away
  instead.

Known risks, plainly:

- Merging changes the game's base system on the server and on every player's game. A mistake there can crash the game.
- Other mods' "unlimited altars" switches are reported to crash the game past about 36 altars. A likely cause is the
  base menus' room for 32 altars per base (fixed for this mod in 0.4.4). Static reading found no overflow in the game's
  zone code up to 255 zones; the parts that iterate altar entities (spawn points, map markers, fast travel) were not
  checked.
- The game's zone list sent to players is a single network message; past about 43 zones the server logs that it is
  big, and past the session's message limit (unknown) a player may miss zone updates.
- A player's game draws at most 32 zone borders at once; past 32 in view some borders are not drawn.
- With `mergeBases`, the zone list has room for every zone, and the game's own base rebuild then tries to make a base
  record for each separate zone past 16, which has no room and would overwrite the zone list. The mod skips those
  records; that check is tested on a lab server, the rest of a merged world is not.

Altars that touch or overlap count as one base in the game already ("extension altars").

50 water sources is the most the game's own table gives, so the mod stays at or below it.

## Joined games

When you join a server, the server decides its world: the altar numbers (`altars`, `extraAltars`, `beyondSixteen`),
whether more than 16 altar zones are one base (`mergeBases`), water sources, the build area and the reach it places
within. Your own settings for those only count in worlds you host. Your game's own, also on a server: the placement
preview's switches, your cursor's placing reach and the build-area table your game started with (each game reads
`placeReach` and `buildArea` at its own start, so keep them the same as the server's).

The `/altars` window says this in two blocks when you are joined: **Server decides**, with the server's values, and
**Your game**, with yours, and next to each other whether the server has merged its bases and whether your game has.
`kiln.log` gets one line on joining with the same.

**Fixed in 0.5.3:** a player who joined a server that merges more than 16 altar zones into one base kept seeing the
game's separate bases (16 altars where the host saw 33) until an altar was placed or removed: the game builds its bases
before it hears about the server's merge, and the mod only rebuilt bases it had seen being built. Every player's game
now watches its base rebuilds from its start (switched off: the game's own code runs), so it rebuilds them as one base
as soon as the server says so. If your game could not watch them in time (a mod reloaded while in a world), the window
and the log say "Rejoin to see the server's merged bases". Thanks to AlphaNovaLight for the report.

## /altars

Type `/altars` in the chat. With the mod in your game, a window opens: the world's Flame level, the altars and water
sources placed and allowed, the build area, the numbers at every Flame level and altar level, and the mod's settings,
each with when it applies. Admins (permission
`more-flame-altars.manage`) can change the settings there (see [Settings](#settings) for when they apply: the altars
at once with `beyondSixteen` on, otherwise at the next start of the server, or of your game when you host) and set the
world's Flame level. The window also has the `beyondSixteen` and `mergeBases` switches, with their warnings. Everyone else sees the same window, read only.

**No chat?** A single-player game has none. Since 0.5.1 the same window opens two more ways:

- **The pause menu:** press `Esc` and choose **Flame Altars**. When the pause menu has no room for mods' entries, Kiln
  lists it in the Kiln menu under **Mods > Menu entries** instead.
- **A key:** Kiln menu > **Keys** > More Flame Altars > "Flame Altars window". It has no key by default (the letters the
  game leaves free are other mods' keys, and a Kiln key is taken from the game and from them), so pick one there. It
  works in play, not while the chat or a game menu is up; pressed again, it closes the window. Since 0.5.8, when a
  press reaches the mod but opens nothing, `kiln.log` says why (at most once every 2 seconds for that key). Kiln itself
  still keeps typing in a text field and keys used by its own menu from reaching mods.

Both ask the server exactly as `/altars` does: everyone sees the window, and only players with
`more-flame-altars.manage` can change anything (in your own single-player or hosted world, that is you). On a server
that still runs 0.5.0 they open the window too; on a server without the mod a toast says it needs it there.

Admin commands, also from the server console: `/altars set <altars|extraAltars|waterSources|extraWaterSources|beyondSixteen|mergeBases|buildArea|placeReach> <value>`
(use 0 or 1 for `beyondSixteen` and `mergeBases`, 100 to 200 for `buildArea`, 8 to 64 metres for `placeReach`) and `/altars flame <level>`. They use the same `more-flame-altars.manage` permission
as the window. From the console, `/altars` prints a one-line summary.

## How it works

The numbers are lists in the game's balancing table (`keen::BalancingTable`: `altarsPerFlameLevel` and
`waterSourcesPerFlameLevel`, one number per Flame level; `buildzoneSizesPerAltarLevel`, the build area's cube at each
altar level). The game reads that table once, at its start, so the mod
changes it in Kiln's boot phase (`Mod.OnBoot`, a resource patch), before the game reads it. The placing reach is the
Flame Altar's own item data (`keen::ItemInfo` of `Prop_Building_T0_FlameAltar_Small_Build_Base`, the only item that
places an altar: `equipment.maxDistance` and `maxHorizontalDistance`, 8 m in the game), changed the same way in a
second resource patch; the game's cursor checks read it at every step, on the server and in every player's game. The
patches do not rewrite the game's files or your save: remove the mod and the next start has the game's numbers again. Changing the
world's Flame level through `/altars` does change world progress and is saved by the game.

When a base area is new or grows, the game copies the terrain of its whole box into the terrain it saves, in one step: up
to 68,921 blocks of 4 m at level 4. The mod hooks the game's update of the terrain (`TerrainSnapshotHook.cs`) and hands it
that box in pieces of about 4 ms each; the game's own code copies them. A new altar's first area is small and is left as
it is, and so are most altars at a world's start, where nobody waits for a step but the bases wait for their turn.

## What is checked

0.5.14, offline (`tests/Offline`): the look at the settings once a second allocates nothing while they are unchanged (0.5.13:
about 3.8 KB each time). On a dedicated server (Kiln 0.2.0-dev.33.38, three bot players standing still) the mod took about
0.002 ms of a server step with 0.5.13 and with this change.

0.5.13, on real dedicated servers (build 27410843 under Wine, Kiln 0.2.0-dev.33.35, a bot player, `tests/StepLab`), five
runs of 0.5.12 and three of 0.5.13 with 5, 33 and 43 altars (28 of them at level 4) and with nine altars side by side: the
longest server step of an upgrade to level 4 was 96 to 152 ms (half of them above 119), and 78 to 133 ms of it were the
terrain's copy. With 0.5.13 half of them are below 36 ms and the copy takes at most 12 ms of a step; the longest steps left
are the game's autosave every 30 seconds and the shared test machines. The area is copied after one to three seconds. How
many altars the world has makes no difference. Terrain built and dug while an upgrade was on its way was there afterwards
(20 of 20 changes) and after a restart (41 of 41). While no altar changes, the hook costs nothing measurable. Offline
(`tests/Offline`): every block of areas from 40 to 239 m copied once, terrain that is not loaded yet, the mod unloaded in the
middle, a start with 128 altars, and 0 to 3 empty bytes at the end of every message. **Not seen in a real game:** the pause a
player sees in a world of their own, where the same computer also draws the terrain, and the start of a world with many
upgraded altars.

0.5.12, offline (`tests/Offline`): checks that the pinned height and facing card renders the facing-arrow note
(`Arrow sets facing (ghost won't turn)`) on at most two lines without clipping or overlap across 1280×720, 1920×1080 and
2560×1440, UI scales, controller modes and wide fonts, and updates release and `.kiln` package checks. **Not seen in a
real game:** the hint in play.

0.5.11, offline (`tests/Offline`, 5500 checks): checks the preview and inspection drawings at 1280×720, 1920×1080 and
2560×1440 across UI scales (including high-DPI capping), using simulated text measurements. It covers long base names,
both long merge and upgrade lists, the F5 prompt and timed help lifecycle, placed-altar inspection, nearby and level
labels in both views, keyboard/controller/custom key layouts, wide-font gauge clearance on the height and facing card,
whitespace and Unicode grapheme wrapping across the 512-unit measurement bound, and the `.kiln` package metadata.
**Not seen in a real game:** actual font metrics, crowded world labels, camera alignment, contrast and physical
controller prompts in play.

0.5.10, offline (`tests/Offline`, 4883 checks; the 0.5.8 window-request path that failed in Debug
builds since 0.5.8 passes again): in a world you host, a crosshair hit on a part of an altar (HadToRegister's object
41239, 0.3 m from Flame Altar 41238) picks that altar, another player's altar opens as it does joined, a hit naming
another altar's own id must still be at that altar, and ground, far objects and ties pick none. A refused pin press near
an altar gets an on-screen hint (aim at the altar, or out of combat), at most one in 8 s; nothing for the controller's
lock-on click in combat, nothing while the character's state has no fresh reading, nothing away from altars. The view from above
has the way the player looked at the top, checked with Kiln's own camera projection for seven headings: the mouse
turning the character's aim left, right and forward moves the game's altar left, right and up on the screen, the same
way as the move and pan keys, and the zoom still fits an area turned 45 degrees; 0.5.9's north-up view, facing south,
moved it the opposite way. `topView` `NorthUp` keeps the old view. No lab: a lab's bot player has no game client, so
it has no crosshair, toasts or camera, and a lab server is never a world a player hosts. **Not seen in a real game:** F5
at a placed altar in a hosted world, the hint and the turned view on screen.

0.5.9, offline (`tests/Offline`, 4777 checks): the Flame Altars window asks for Kiln's classic look (it is the only
window the mod creates), so it keeps the 580 x 720 pixels and the text size it had in 0.5.7. A guard fails for a build
made for mod API 0.2.35 or later if a window, screen or panel is created without asking for it. **Not seen in a real
game:** how the window looks on screen. No in-game check was run for 0.5.9.

0.5.8, offline (`tests/Offline`, 4764 checks): the window key and pin keys stay switched on in the mod, but leave the
game its input in the same situations as before. Checks cover the screen rules, a missed screen change, and a chat
screen opening while the mod is updating the window key. They also check the reasons for refusing a press: the
preview is off, a menu or the Flame Altars window is open, your character is busy or cannot be read, or the crosshair
has no suitable target. Simulated presses check that a missing world or ground point is logged, that keyboard and
controller notices have separate 2-second limits, and that changing a key changes its logged name. Window requests
expire after 10 seconds without repeated presses restarting the wait; on-time replies open the window, late replies
do not, and `/altars` can still open it. These are checks without a running game, not proof that Kiln delivers every
press. **Not seen in a real game:** which check stopped HadToRegister's `F5` in Fort Kelvin, and whether his window
key now opens the window. No in-game check was run for 0.5.8. The `.kiln`: it holds exactly `kiln.mod.json` at its
root, `MoreFlameAltars.dll` and `.pdb`, `mod-icon.png`, `sigdb/client.json` and `sigdb/server.json` (no `eml/`), its
manifest keeps `"boot": true`, its DLL is the checked build's, and the release zip holds only it. That Kiln runs a boot
mod's `OnBoot` and resource patches from a `.kiln` as from a folder was read in Kiln 0.2.0-dev.32.24's source and
tests, not seen in a game yet.

0.5.7, offline (`tests/Offline`, 4583 checks): the pinned altar's default height (half a metre under the
ground, the game's own pivot) and facing (one of the four directions, never a diagonal, the exact quarter turns handed
to the game), the height steps and travel (a depth past it from the settings kept), the turns and "facing you", the pin
keeping both through moves and the reset, the probe's height on the wire (after everything a 0.5.6 server reads,
refused only when not a number or out of the world, including the game's zero padding on messages) and the reach to the
altar under the ground. Changing height discards the old reach check and late answers for it. The choice is kept in the
player's config on the mods' tick and loaded again on the next start; an older config gets the defaults. The supplied
item data does not establish which side of the altar model is its visual front: "Facing you" and the arrow use its local
forward direction (+Z), not a verified front of the model. No in-game check was run for 0.5.7.

0.5.6, offline (4489 checks): which placed altar the crosshair is on (the server's id in a world you
host, with a matching nearest hit surface; a joined game uses an entity hit within 2.5 m of the altar and from
a metre below its foot to 5 m above it, the nearer of two unless tied; never a terrain hit, stale ray or ray past 31 m), the areas
drawn (its area now as the server sends it, its next levels' around the same centre, an area of no known level alone),
the hint's words, combat/menu gating, stale-data and removed-altar closure with input released, unknown-player
request refusal, and the generated manifest's `updates` (GitHub releases of frostdev-ops/more-flame-altars, the zip
`more-flame-altars-<version>.zip`) and `url` (the Nexus page). On a lab server (Kiln 0.2.0-dev.32.16, dedicated
server 26430253) with a bot player: `tests/LabTest`'s `Placed_altars_near_a_player` placed three altars near the bot
(two in one base, one apart); a lab peer standing in for the bot's game asked the zones on the preview's channel as the
mod's game does, and the answer, read with the mod's own code (`tests/Offline --lab-zones`), picked the altar under a
hit on its pedestal, drew its five levels from its own, coloured the altar of its base amber and the other blue, said
"One base with 1 more altar", picked nothing 3 m away, got no answer 400 m from the bot, and lost the removed altar's
zone. The review rerun passed 12 checks, including a burst of 20 zone requests (3 answers), refusal after the bot
travelled away, and the inspection gate using the build's named states (idle and each blocked state tested on managed
copies of the bot snapshot, without changing the game). MFA's seven symbols and one constant resolved against all
seven supported game builds, including server 27094742 and client 27093864; the new feature adds no raw game symbols.
Kiln 0.2.0-dev.32.16 loaded the manifest with no warning and `kiln lint` found nothing. Not checked, a real game
only: the hint and the view from above themselves (the drawing, the camera, the keys and the clicks).

0.5.5 passed 4,381 offline regression checks. These include the generated manifest's version and Kiln dependency,
the player-facing changelog, and the client warning with a missing, off, pending or available `limits.altar_ui_guard`
capability: one warning when unavailable, none on a dedicated server, and no repeats on settings ticks. Kiln's client
guard still needs a real game check in a merged world past 32 altar zones and in a world where one of the game's own
bases holds more than 32 altars.

0.5.4, offline (`tests/Offline`, 4635 checks) and read in the game (client 27063612 and dedicated server 27054986,
static; the guard's step also on client 26430625): the base menus' fill, its set-up, the three copies of a base's menu
info, the altar list's grow callback and the resize behind it are the same code as on 26430625 but for the UI state's
offset (+0x44b810 there, +0x44ede0 now; one copy also reads an unrelated object at another offset); the altar list is
still at +0x28 of a 0xbc8-byte info (count +0x30, room for 32 at +0x38, grow callback +0x40, no allocator at +0x48),
and a full list is still grown without may-fail, which still stops the game ("No allocator set in BaseDynamicArray").
The guard's pattern fits once on each client and nowhere on the servers, and the offsets it reads from those bytes are
checked against both clients' real bytes, with every changed value refused. Every function `mergeBases` and altars
above 16 hook is the same code on the new builds as on the old ones, but the world's base zones moved (+0x15fa278 to
+0x15fbe78, client and server): the rebuild's call of the game's copy fits once on all four builds, and the offset read
from the copy is checked with each build's bytes. Not checked, a real game only: that the guard goes in on client
27063612 (`kiln.log` says so at the start) and that a base with more than 32 altars no longer stops that game.

0.5.3, offline only (`tests/Offline`, 4462 checks; no lab, no real game): a rebuild with the merge off registers the
base system and writes nothing into it, the zone list's resize stays the game's own then, switching the merge on asks
a registered system for a rebuild and a destroyed one (its resize to 0) is never written again; the watch is the
rebuild and the resize only; with the merge off the resize allocates nothing and takes no lock (it serves seven other
kinds of list in the game, temporaries among them); the rejoin note and when it shows (only in the world where the
watch came late); the settings split (no setting in both blocks) and the log line; the server's merged altar zones
after the reach on the wire: 4 more bytes, read by a copy of 0.5.2's decoder, and a 0.5.2 server's state read as "not
said". Read in the game (client 26430625, static): both functions that destroy a base system resize its zone list to 0
before they free it, so the watch forgets every destroyed system; the game calls the rebuild only when the world's
zones changed. Not checked, a real game only:

- a friend joining a world with 33 altar zones (hosted or on a server) sees one merged base without rejoining: the
  journal lists one base and comfort and base chests work at every altar;
- the window's two blocks read right when joined, and are not shown when hosting; the `joined a server` line in
  `kiln.log`;
- a game that only watches (never merges) behaves as before: placing and removing altars, base chests, comfort, and
  leaving and joining worlds several times.

0.5.2, offline only (`tests/Offline`, 4416 checks; no lab, no real game). Read in the game (client 26430625, static): the
Flame Altar's item data (`restrictDistance` on, `maxDistance` and `maxHorizontalDistance` 8 m, the same on the dedicated
server, build 26430253) and the cursor check that applies it (the straight-line distance from the character to the
centre of the altar's placement box, read from the item data at every step: client 0x292790, the hosted world's server
cursor, the dedicated server's 0x9ef2b); that the crosshair's length is that `maxDistance` held within 7 to 31 m (client
0x28cdd0); that no other check of the game's placing path holds an altar to a distance (the server's place program
has none, the server takes no distance verdict from the player's cursor, and the cursor's other "too far" check is
for beds and the creatures they house); that only one item places a Flame Altar (every item of the game data
scanned); that
the game has no rule against an altar inside
another altar's area (no cursor flag or message for it; build areas are not no-build zones); that the hosted world's
server cursor takes four checks from the player's own cursor; that a mod's config is written only on the mods' tick
thread, the server world's in a hosted game. Read in Kiln (0.2.0-dev.31.35 and dev.32.1): the reach patch is part of
the mod's boot content fingerprint, so a `placeReach` other than the server's is a "boot content differs" warning at
the join, or a refusal under `"modSync": "refuse"`, as `buildArea` is. Offline: `placeReach` (32 by default, 8 to 64, at the next start; an
older settings file gets 32), its boot patch (the altar's item data, at least the setting, none at 8), the reach at 8,
16, 31, 32, 48 and 64 m (placeable to the reach less 0.5 m, too far past it; 7.4 m placeable and 7.6 m not with the
game's 8 m; a 0.5.1 server's "placeable" at 20 m is too far in a 0.5.2 game; 31.8 m says it is past 31.5 m, not within
32 m), the reach on the wire both ways with copies of the older versions' decoders (a 0.5.2 server's window state,
zones and probes read by a 0.5.0 to 0.5.2-as-reviewed game; an older server's read as the game's 8 m; an older window's
save keeps the saved reach), the character's
own aim (none, on the pin, off it), what a
place request comes to (Kiln's states, the zones, a server without zones, Kiln losing track), the toasts' words, the
switches written on the mods' tick (nothing on the calling thread, each press one flip, outlines too) and a switch on
the same key as a working key (`Shift+A` is not `A`, `Ctrl+F5` is not `F5`). **Not seen in a real game:** placing from
the pin (our first try, 0.5.1, was refused by the game past 8 m; 0.5.2 says why in `kiln.log`), the longer reach (the
boot patch of the item data, the game's cursor and the server placing at 20 or 31 m), the switches' toasts.

0.5.1, offline only (`tests/Offline`, 4268 checks; no lab, no real game): the ask for the window is a Refresh on the
wire, the same bytes as 0.5.0's but its level, and only a Refresh asks (the window's own Refresh and Flame level 1 never
open it); the plain state a 0.5.0 server sends back opens the window in the game that asked and uses the ask up, a later
state does not open it again, and an ask older than 10 s, from another world or from before leaving the server opens
nothing; the key has no default and works only in play (never in the chat or a game menu); the placement preview's
keys rest while the window is open (Kiln keeps a mod's keys working under a mod's window, so `Space` would have placed
a pinned altar from under it). Read in 0.5.0's code: a
server answers every Refresh with the state and reads no level on it, while an action it does not know would answer a
player who may not manage "Only admins may change this" and an admin nothing, so the ask is no new action. **Not seen
in a real game:** the pause menu's entry, the key, and the window opened by them.

0.5.0, offline only (`tests/Offline`, 4214 checks; no lab, no real game). The merge prediction: zones that touch count
as one base, a centimetre apart does not, the 1.5 m edge, two bases joined, the first upgrade level that reaches a
base, abandoned altars, `mergeBases`' one base, the server's sizes or the game's own; the game's grouping of a chain of
touching zones; a zone's centre relative to its altar; the view from above (fitted heights, zoom steps and the wheel
within their bounds, the altar's moves held within 16 m, the view not following them, the pan bound, reset); dashes,
screen directions and the hint texts; the preview channel's messages (round trips, and every refusal: sizes, counts,
offsets, unknown kinds, names cut at a character); the preview's settings never on the window's wire; the server's
answer with no world to read; the server's bounds (asks per second by kind, ground rays only within 64 m of the
asking player, zones only around a point within 300 m, none for a player whose position it can't read); the ground
ray's rule (from 2.2 m above the pin's last ground, higher only from inside the ground, a ray not run is unknown); a
moved pin placed only at its own spot's ground; the camera lease let go of after a refused update; the pinned keys
resting in the chat and in menus; the pin ending far away. **Not seen in a real game:** everything on screen (the outlines, the hint, the view from
above, the keys and the controller), the held-altar detection, placing through the building input, and the server's
zones and ground answers on a dedicated server.

0.4.4, statically and offline only (no lab, no real game). Statically, on the client exe (build 26430625): the
base menu fill (0x31a240) puts every altar in the base the game's base query answers for its position, into a list
with room for 32 and no allocator, and grows it without may-fail, so the game's list code stops the game ("No
allocator set in BaseDynamicArray", 0x300ffa) at the 33rd; the game's copies of a base's menu info (0xd65150,
0xd65f00, 0xd3e8e0) free their copy through the list's allocator once it is past 32, which was null with 0.4.3's
storage (0x89c600 reads it: the first crash). The game's base system itself stays at 16 zones with any number of
altar zones (its zone fill, 0x971a60, stops at the list's room). The review read the guard's site too: its pattern
is found once in the client exe and nowhere in the server exe (build 26430253), no jump of the game lands in the bytes
the hook replaces, the base index it changes is not read again on the path it sends the game to, and the menu info's
two lists of 64 stay within their room with 128 altars (the zone index list is filled with may-fail, so the game
itself stops at 64; the other is emptied for every altar and holds one entry per bit of a 64-bit mask). The game's
copies of a base's menu info take the room of the list they copy, so with the guard they stay within 32.
Offline (`tests/Offline`, 4089 checks, red on 0.4.3's code first): the guard leaves the 33rd altar out of a merged
world's base 0 and out of one of the game's 16 bases, keeps the list on the game's own room and storage so the game's
copy never frees through a null allocator, leaves bases with room and lists with an allocator alone, and is
installed on every player's game whatever its settings; switching `beyondSixteen` or `mergeBases` off while 33 zones
are merged is refused in the window and set back when it comes from the file (and, when the file cannot be written,
both still count as on for the altar limit and the players' merge), and allowed when nothing is merged.

0.4.3, on lab servers (server build 26430253, no player) with Wittie2m's settings (`altars` 16, `extraAltars` 16,
`beyondSixteen` and `mergeBases` on, `buildArea` 146), by `tests/LabTest/MagicChestTests.cs`: on Kiln
0.2.0-dev.31.13, two worlds over eight starts with 0.4.2 and then 0.4.3; on Kiln 0.2.0-dev.29.18, one new world.
Each Magic chest stands beside a charcoal kiln; "base storage" means in its base's crafting-stock list, taking deposits
(the filter the game's area deposit reads), and the game's fill moving a craft's inputs from it into the kiln:

- the game's own function that files a crafting-stock container under its base (AddToBaseStock), called on a made-up
  base system of four bases: with 0.4.2 only base 0 got its entry and bases 1 to 3 answered "in no base"; with 0.4.3
  every base gets its own;
- which altar is base 0: the game numbers its bases in its own zone order, not in the order the altars were placed,
  and renumbers them when altars come and go. A main altar placed first in a new world was base #0, then #0 or #1
  after it was taken away and put back, and #2 once three more altars stood. With 0.4.2 its chest was not base
  storage whenever it was not base #0 (the player's report, his main altar's, reproduced); only the chest of whichever
  altar was base #0 was. With 0.4.3 it is, as base #2, also after a restart;
- worlds of 5 bases: with 0.4.2, only the chest of base #0 at that moment: 1 of the grid test's 3, and the second
  altar's chest while its altar was base #0, no longer once three more altars made it #1. The same world after updating
  to 0.4.3: every chest placed under 0.4.2 is base storage (5 of 5 bases with their chest);
- a merged world (18 zones, one base): with 0.4.2 all 18 chests stayed base storage (the bug needs two bases or more);
  with 0.4.3 the same 18 after updating; with `mergeBases` off, the game's 16 bases each with its chest and the other
  2 zones in no base, as the game has it;
- Kiln 0.2.0-dev.29.18: a new world of 5 bases, every chest base storage, the main altar base #2;
- the 0.3.0 merge check (40 made-up zones as one base) passes on both Kiln versions; it calls the game's BasesContains
  through the new hook (a point in the 40th zone, answered by the hook).

The game's other caller of BasesContains files the entities of one kind under their base after every rebuild (server
0x208940); 0.4.2 filed r11 there instead of each entity's id, in base 0 too. The lab worlds hold none of that kind (the
per-base sets stayed empty), so that part is checked statically only. The sorter itself needs a player and was not run.

Offline (`tests/Offline`, 3943 checks): BasesContains is hooked at its first instruction, not detoured, and the
handler leaves the registers the game keeps across the call alone, answering only for a merged base; on a player's
game, the merge's own storage goes only to the per-base UI info's lists and the game's copies of them (any other list
of the same kind past its room keeps the game's answer), and a list of ours that the game replaced at the same address
(a copy it freed itself) is left to the game when it is resized and when the mod unloads. Statically, on both exes: of
the functions the mod hooks, only BasesContains has callers that keep values in registers across the call (r11,
xmm4, xmm5, in both of its callers); every hooked function takes its arguments in the usual registers; Kiln's mid hook
(the same code from 0.2.0-dev.29.18 to 31.13) saves and restores all 16 general registers, the flags and xmm0 to xmm15.

0.4.2 is checked offline (`tests/Offline`), without starting the game or a server: every altar level and axis at
every integer percentage from 100 to 200 stays at or below 239 m, the preview agrees with the capped patch, the
warning explains the data-loss risk, and existing 0.4.0 settings from 150 to 200 load with the cap automatically.
The 4,096-chunk save limit and the 240 m grid case were measured on a lab server (Kiln's RE report, 2026-11-23).
The package is built with the pinned Kiln 0.2.0-dev.29.18 SDK. **No new in-game or lab check was run for 0.4.1.**

**Historical 0.4.0 checks were insufficient:** only level-1 altars were placed. Reading larger values in the table
did not prove that upgraded altars could save builds safely; player reports exposed the data loss.

0.4.0, on a lab server (Kiln 0.2.0-dev.29.18 as released, server build 26430253, no player), by the lab test in
`tests/LabTest` over eleven starts of one world with `buildArea` 100, 200, 100, 250 and 200 in that order (one 250
start with `beyondSixteen`; the last start ran the packed 0.4.0 zip):

- the running game's table holds the game's sizes times the setting on all three sides at every altar level
  (`[0, 80, 160, 240, 320, 320]` m at 200), and the server's zone of every altar equals its replicated range
  (`TriggerShape`);
- a new altar gets the bigger zone at once (level 1: half 40 m at 200, 50 m at 250), and the game's own zone test counts
  a point 30 m from it as inside at 200 and a point past the border as outside;
- altars placed at 100 have the bigger zone after the next start at 200, and the game's size again after a start at
  100;
- terrain built 30 m from a level-1 altar at 200 (with Kiln's own save region released, so only the game's save could
  keep it) was still there after a restart at 200 and after the first start back at 100, and gone after the next one;
- altars whose bigger zones overlap are one base in the game's base system (13 altar zones made 8 bases).

The 0.3.0 checks below ran again in the starts with `beyondSixteen` off and passed. The 0.4.0 offline checks covered
scaling only above 100 and at most 200%, the shared boot patch, and refusing 99, 201 and settings from a 0.3.0 window;
they did not check the safe per-side limit.

0.3.0, on a lab server (Kiln 0.2.0-dev.28 as released, runtime 0.2.0-dev.28+20261114.2301cc5, server build 26430253, no
player), by the lab test in `tests/LabTest`, with four settings: `altars: 128` with `beyondSixteen` and `mergeBases`;
the defaults with `beyondSixteen` off; `altars: 24` with `beyondSixteen` and `mergeBases` off; `altars: 1`,
`extraAltars: 2` with both on:

- the running game's table holds exactly the expected numbers at all 21 Flame levels (128 at every level with
  `altars: 128`), and Kiln's `WorldProgress.LimitsAt` reports them; settings that change nothing stage nothing;
- the game's own altar-limit function, called with a made-up table, answers what the settings say through the mod's
  hook: 128 at every Flame level with `altars: 128`, and the game's min(value, 16) with `beyondSixteen` off;
- `mergeBases`: the game's own base rebuild, run on the server's real base system with a made-up world of separate
  altar zones: with 20 zones, the game tries to make 20 base records and the mod skips the 4 past 16; with 20 and with 40
  zones every zone is in the base system's list and they are one base; the game's own queries put a point in the 40th
  zone in base 0 and a point between zones in no base; with the merge off, the same world gives the game's 16 zones and
  16 bases, and the 40th zone is in no base.

Offline (`tests/Offline`): the settings accept and save 128 and refuse 129, and the message that tells players the
server's limits carries the server's merge switch. Statically, for the client exe (build 26430625): every function the mod hooks has the same bytes as on the
server, and the patterns match exactly once in both exes.

0.2.0 was checked in a real game (a world hosted from the game, Kiln 0.2.0-dev.28 test build, with the `"preview"`
line above): placing more Flame Altars than the game's number for the world's Flame level, past 16 with `beyondSixteen`
too (then capped at 32), and the `/altars` window.

**Not checked yet:**

- the 0.4.3 fix in a player's game: the sorter ("no receiving chests in range") and stations taking from Magic chests
  outside base 0, on a world hosted from the game and when joined to a dedicated server. The client exe runs the same
  code (read statically; nothing of it was run), and a player's game files the chests for its own view too, so a player
  still on 0.4.2 keeps the old view on their game even on a 0.4.3 server;
- the 0.4.3 change to the base UI lists in a player's game (offline checks only);
- anything of `buildArea` in a player's game: whether the player's game draws the bigger border and lets them build
  in it, and what a game without the mod (or with another setting) does at the old border;
- anything of 0.3.0 in a player's game: the client side of the merge (a player's base system and base UI lists), the
  raised limit past 32, and a client following the server's merge when it joins;
- placing more than 16 altars in a real game with 0.3.0, with `mergeBases` on or off, and past 32 or 36 altars: whether
  the merged base's comfort, base chests, survivors and the journal behave, and whether the game crashes;
- placing more water sources than the game's number; a joining player with and without the mod; removing the mod from
  a world that has more altars than the game's number allows (the altars should stay, and no new one can be placed
  until the Flame level allows it).

## Changes

- **0.5.11**: larger placement and inspection hints, including the F5 prompt and help, merge and upgrade details,
  placement check, nearby labels, key reminders and the height and facing card; long lines wrap and the card moves up
  to leave room for them. Thanks to HTR for the suggestion. Still needs Kiln 0.2.0-dev.32.24 or later and ships as one
  `.kiln` file. See [CHANGELOG](CHANGELOG.md).
- **0.5.10**: F5 at a placed Flame Altar opens its build area in single player and in a world you host too; a short
  on-screen hint says why when F5 at an altar can't open it; the view from above faces the way you were looking (the
  mouse and the keys move the altar the same way), with the new `topView` setting (`FaceUp` or `NorthUp`). Still needs
  Kiln 0.2.0-dev.32.24 or later and ships as one `.kiln` file. See [CHANGELOG](CHANGELOG.md).
- **0.5.9**: the Flame Altars window is drawn in the classic look again, so it has the text size and room it had in
  0.5.7 (in 0.5.8 its text came out much larger in the same window). Nothing else changed; it still needs Kiln
  0.2.0-dev.32.24 or later and ships as one `.kiln` file. See [CHANGELOG](CHANGELOG.md).
- **0.5.8**: the window key and pin keys are no longer silently switched off by the mod. When a press reaches the mod
  but cannot act, `kiln.log` says why, without repeating more than once per key every 2 seconds. The log also names the
  keys you set, and unanswered window requests expire after 10 seconds. The reported problems still need a real-game
  check. Thanks to HadToRegister for the reports. Ships as one `.kiln` file and needs Kiln 0.2.0-dev.32.24 or later
  (see [Install](#install)). See [CHANGELOG](CHANGELOG.md).
- **0.5.7**: an altar placed from the pin goes half a metre into the ground and faces north, east, south or west, as
  one placed by hand does (before, it stood on top of the ground and could be turned 45 degrees, with a diamond-shaped
  build area). While pinned, `R` / `F` set its height and `Q` / `E` turn it (controller: `LS`, then the d-pad), shown
  on a card at the side; the last choice is kept (`placeDepth`, `placeFacing`). Thanks to HadToRegister for the idea.
  See [Placement preview](#placement-preview) and [CHANGELOG](CHANGELOG.md).
- **0.5.6**: see any placed Flame Altar's build area from above: look at it and press `F5` (see
  [Placement preview](#placement-preview)); thanks to HadToRegister for the idea. The Kiln Launcher can now tell you
  when a new version is out (its `updates` follow this repository's releases) and links the Nexus page; thanks to Pawz
  for the suggestion. See [CHANGELOG](CHANGELOG.md).
- **0.5.5** uses Kiln's client guard for base menus with more than 32 Flame Altars per base. Requires
  Kiln 0.2.0-dev.32.14 or later. HadToRegister saw the "guard for bases with more than 32 Flame Altars could not be
  installed" warning on 0.5.2; 0.5.4 already fixed it, and 0.5.5 makes it permanent by using Kiln's built-in guard,
  which follows game updates. See [CHANGELOG](CHANGELOG.md).
- **0.5.4**: the game update of December 1 (client build 27063612) moved the list the base menus keep their Flame
  Altars in, and 0.5.3 no longer found the place it guards: `kiln.log` said "the guard for bases with more than 32 Flame
  Altars could not be installed", and a base with more than 32 altars could stop your game again (a merged world past
  32 altar zones, or more than 32 altars in one base's zones). 0.5.4 finds it on the new game build and the old one: it
  reads the list's place from the game's own code instead of a fixed number, checks every value it reads, and stays out
  when anything does not fit. With `mergeBases`, the merge's first sizing of a base's zone list now reads the world's
  zones where the new build keeps them (the game's own copy still asked for the room, so nothing was seen). Update every
  player; servers get the zone fix.
- **0.5.3**: joined games. A player who joined a server (or a friend's world) that merges more than 16 altar zones
  into one base saw the game's separate bases until an altar was placed or removed; every player's game now watches
  its base rebuilds from its start and merges as soon as the server says so (see [Joined games](#joined-games)), or
  says to rejoin when it could not. The `/altars` window, when joined, shows what the server decides with the server's
  values and what is your game's own, and whether each side has merged its bases; `kiln.log` gets the same in one
  line on joining. Thanks to AlphaNovaLight for the report. The mod now has its own icon in the Kiln Launcher and in
  Kiln's in-game menu (Kiln 0.2.0-dev.32.2 or newer).
- **0.5.2**: the placing reach and placing from the pin. The game places a Flame Altar only within **8 m** of your
  character (its own rule), and 0.5.0/0.5.1 counted the crosshair's 31 m and let a pin move 16 m: a spot farther than
  8 m was refused by the game with only a vague toast. New `placeReach` (32 m by default, 8 to 64, at the next start)
  raises the game's own reach for the altar, on the server and in every player's game: your crosshair places up to its
  31 m, a pinned altar up to the reach less half a metre (a full 16 m pin move away from you from a spot up to 15 m
  away with the default; see [Placing reach](#placing-reach)). Set it alike on the server and every player's game:
  Kiln's join check compares it as it does `buildArea`. The hint now shows the distance
  ("20.3 of 31.5 m from you"), turns red past the reach less half a metre and does not send the place. Your character's own aim, hidden under the view from above, must
  stay on the ground (the game judges part of the placement with it; the mouse and a controller's right stick turn
  it): the hint and the toast say when it is not. Every place attempt and its
  outcome is a line in `kiln.log`, and the toast says what the mod knows of why an altar was not placed. The preview's
  switches (`Ctrl+F5`, `Shift+F5`) did nothing in single player or a world you host (the setting was written off Kiln's
  tick thread and refused): they work there now, say "on"/"off" and log it, and a switch on the very same key as a key
  working at that moment rests with a toast (HadToRegister's report). Thanks to HadToRegister.
- **0.5.1**: the Flame Altars window without the chat (a single-player game has none): **Flame Altars** in the game's
  pause menu (`Esc`; Kiln menu > Mods > Menu entries when the pause menu has no room for it), and a key for it in the
  Kiln menu's Keys page (More Flame Altars > "Flame Altars window"; no key by default). Same window and permissions as
  `/altars`; works with a 0.5.0 server too. See [/altars](#altars).
- **0.5.0**: the placement preview (see [Placement preview](#placement-preview)): while you hold a Flame Altar, its
  build area, the nearby altars' areas with their names, and whether it would be a separate base or merge with one
  (also after an upgrade, HadToRegister's idea); `F5` pins it and looks from above, with every upgrade level's area,
  zoom steps, panning and moving the altar on the ground, and places it through the game's own placement; keyboard,
  mouse and controller. Needs Kiln 0.2.0-dev.31.35. Placement preview idea from Flame Altar Placement Preview
  (Nexus 414).
- **0.4.4**: no more game crash when one base holds more than 32 Flame Altars. A player's game keeps each base's
  altars for its base menus in a list with room for 32 and stops when a 33rd is added: a merged world crashed every
  player's game at its 33rd altar zone (0.3.0 to 0.4.3 gave that list room of the mod's own, and the game's copies of
  it then crashed), and a world of the game's own 16 bases crashed it on joining when more than 32 altars stand in
  one base's zones. 0.4.4 lists the first 32 altars of such a base on every player's game, whatever its settings, and
  no longer touches the game's base menu lists otherwise. While more than 16 altar zones are merged, switching
  `beyondSixteen` or `mergeBases` off is refused while the world runs (the window, `/altars set`, the console) and set
  back when it comes from Kiln's menu or the file; stopping the server and changing the file still works. The window
  says what to do. Update the server and every player. Thanks to Katzen_Opa for the report.
- **0.4.3**: Magic chests are base storage again in every altar's area with `beyondSixteen` and `mergeBases` on.
  Since 0.3.0 the mod's hook on one of the game's base checks broke the game's own sorting of chests into bases: in a
  world of 2 to 16 bases only the game's base 0 kept its Magic chests (and wells) as base storage, so everywhere else
  the sorter said "no receiving chests in range" and stations could not take from them. Base 0 is the game's own
  numbering, often not your first altar, and it changes as altars come and go. Merged worlds (more than 16 zones) kept
  their chests. The hook now gives the game back everything it keeps around that check. On a player's game the merge's
  storage for the base UI lists also goes only to those lists now, never to other lists of the game, and a list the game
  has replaced is left alone (before, memory could be overwritten in rare cases; never seen). Chests already placed
  work again at the next start; nothing in the save changes. Update the server and every player: a player still on
  0.4.2 keeps the old view on their own game. Thanks to Wittie2m for the report.
- **0.4.2**: the cap is 239 m per side (was 240 m). The real limit is the game's save: at most 4,096 chunks of 16 m
  per base, with the rest skipped silently and scattered across the base. At exactly 240 m an altar whose side sits on
  the chunk grid could still lose some. Levels 4-5 now stop at 149%. Update every player and the server.
- **0.4.1**: urgent data-loss fix. Every build-area side is capped at 240 m, including existing 151-200% settings.
  Levels 1-3 still scale to 200%; levels 4-5 stop at 150%. The window shows capped sizes and explains the cap, and
  `/altars` and the log warn about unsafe saved settings. Earlier versions could wrap the area and delete builds;
  if blocks are missing, restore a backup from before the change. Update every player and the server.
- **0.4.0** (Kiln 0.2.0-dev.29.18): new `buildArea`: bigger build areas around every Flame Altar, up to twice the
  game's size on every side, in the same start-up patch as the altars. The `/altars` window is laid out again: one
  section per setting with its value and when it applies, the build area at every altar level, a "not saved yet"
  hint, and the switches under Experimental. `/altars set buildArea <100-200>`. Players need 0.4.0 too (the window's
  channel is version 4).
- **0.3.0** (Kiln 0.2.0-dev.28): up to 128 Flame Altars with `beyondSixteen` (was 32). New `mergeBases` (on by default
  when `beyondSixteen` is on): past 16 altar zones all altars become one base, so altars past 16 are real base area
  (XHL's technique, our code). The mod also stops the game's base rebuild from writing a 17th base record over its zone
  list. The window and `/altars set` have the new switch; the risks are stated in the window, here and on the mod page.
  Players need 0.3.0 too (the window's channel is version 3): a 0.2.0 game and a 0.3.0 server do not talk.
- **0.2.0** (Kiln 0.2.0-dev.28): the C# version: settings, water sources, `/altars` window and commands, the
  experimental `beyondSixteen` (up to 32, build-only past 16).
- **0.1.0** (Kiln 0.2.0-dev.27): the start-up data version in `eml/`, 16 altars at every level.

## 0.1.0, for Kiln 0.2.0-dev.27

`eml/` holds the first version, released as 0.1.0: a start-up data mod (`mod.json` + `src/mod.lua`) that Kiln runs
before the game starts. It does one thing: at least 16 Flame Altars at every Flame level. No settings file, no
`/altars`, no water sources; the number is `ALTARS` at the top of `src/mod.lua` (1 to 16). Like 0.2.0, it goes on the
server and in every player's game. Do not use 0.1.0 and 0.2.0 at once: 0.2.0 replaces it.

- **Kiln Launcher:** Library, import `more-flame-altars-0.1.0.zip`, switch it on in your profile.
- **Dedicated server with Kiln:** unzip it into the server's `kiln/eml/mods/more-flame-altars/` (so that
  `kiln/eml/mods/more-flame-altars/mod.json` exists) and restart the server.

Checked on a lab server with Kiln 0.2.0-dev.27 (the running game's table had 16 at every level); placing the altars in
a player's game is not checked yet.

To make its zip: `mkdir -p dist && (cd eml && zip -r ../dist/more-flame-altars-0.1.0.zip mod.json src)`.

## Development

You need the .NET 10 SDK. Kiln's packages come from Kiln 0.2.0-dev.32.24's public SDK feed, set in `nuget.config`
(`https://frostdev.io/kiln/downloads/0.2.0-dev.32.24/sdk/feed/index.json`); everything else from nuget.org.

```sh
# dist/more-flame-altars-<version>.kiln and its release zip (the zip holds only the .kiln)
dotnet build -c Release -t:KilnPack -p:KilnPackageOutputPath=dist/
# managed regression checks; no game server needed. They check the .kiln in dist/ too: pack first
/mnt/Dongus/kiln-wave/tools/slot dotnet run --project tests/Offline -c Release
# lab check (a lab made with Kiln's tools/lab/lab.sh, Kiln 0.2.0-dev.32.24 or later in it)
lab=/path/to/lab
dotnet build -c Release -t:KilnDeploy -p:KilnServer="$lab"
(cd tests/LabTest && dotnet build -c Release -t:KilnDeploy -p:KilnServer="$lab")
kiln run --server "$lab" --wait 300 && kiln test more-flame-altars-labtest --server "$lab" && kiln run --server "$lab" --stop
# 0.5.6's lab check needs a bot player (Kiln's tools/labbot): Placed_altars_near_a_player places three altars near it,
# a lab peer standing in for its game asks the zones on more-flame-altars:preview, and the answer is read with the mod's code
kiln test more-flame-altars-labtest Placed_altars --server "$lab"
dotnet run --project tests/Offline -c Release -- --lab-zones <answer.bin> <x,y,z>
```

`art/` holds the banners and thumbnails (`art/compose.py` rebuilds them from `art/source/`, made with an image
generator; `art/source/generation_prompts.json` has the prompts).

## Credits

`mergeBases` uses the technique of XHL's "XHL-Unlimited-Flame-Altars" 2.1.0 (MIT): a larger zone list for the game's
base system, all zones as one base, and the game's base queries answered from the zone list. We read XHL's mod
statically to learn it; More Flame Altars ships none of its code. Thank you, XHL.

Placement preview idea from Flame Altar Placement Preview (Nexus 414): its feature list, not its files (we never opened
them); our design, code and texts are our own. The merge hint was HadToRegister's idea.

## License

MIT, see [LICENSE](LICENSE). Unofficial, and not affiliated with or endorsed by Keen Games.

## Support

[![Support Kiln and our mods on Ko-fi](https://frostdev.io/kiln/support/ko-fi-banner.png)](https://ko-fi.com/frostdev_ops)

Kiln and our mods are free. If they make your Enshrouded better, you can support us on [Ko-fi](https://ko-fi.com/frostdev_ops).
