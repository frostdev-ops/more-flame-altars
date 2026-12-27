# Changelog

## 0.5.14

- **A little less work for the server while nobody changes anything.** The mod looks once a second whether its settings
  were changed. Until now it wrote itself a new list of all settings for that each time, which the server then had to
  clear away again. It now compares them without that list. This is a small clean-up: on a server of ours the mod's own
  part of a server step was about 0.002 milliseconds before and after, so you should not notice a difference.
- Nothing else changed: altars, build areas, the preview and every setting should work as in 0.5.13.
- Still needs Kiln 0.2.0-dev.32.24 or later on the server and every player. Replace the old `.kiln` file with the new one. Your settings stay the same.

## 0.5.13

- **Shorter pause at altar upgrades.** When an altar goes up a level, the game copies the terrain of its whole new build
  area into the world's saved terrain in one step, and everything in the world waits for it. On our test servers that step
  took 0.1 to 0.15 seconds at level 4. The mod now lets the game do it in small pieces over one to three seconds, and the
  world goes on meanwhile. If your world stands still for a moment at an upgrade, this should make that much shorter; tell
  us if it does not. Building in the new area works at once, as before.
- **Messages between server and game: up to three empty bytes at the end are no longer read as another setting.** The game
  fills its messages up like that. This concerns servers and players on different versions of the mod.
- Still needs Kiln 0.2.0-dev.32.24 or later on the server and every player. Replace the old `.kiln` file with the new one. Your settings stay the same.

## 0.5.12

- **Pinned facing hint clarifies that the arrow decides.** While an altar is pinned, `Q` and `E` (or the controller
  d-pad) turn the preview arrow and compass, not the game's own see-through placement ghost; the altar is placed facing
  the arrow. The height and facing card now says so on screen while pinned.
- Still needs Kiln 0.2.0-dev.32.24 or later on the server and every player. Replace the old `.kiln`
  file with the new one. Your settings stay the same.

## 0.5.11

- The experimental setting for more than 16 altars now warns that empty zones use terrain storage.
  Check **World Capacity Info > Voxels** before adding more bases. Blocks can disappear before it reaches 100%.

- **Larger placement and inspection hints.** The F5 prompt and help, merge and upgrade details,
  placement check, nearby labels, key reminders and the height and facing card are easier to read.
  Long messages wrap and the card moves up to leave room for them. Thanks to HTR for the suggestion.
- Still needs Kiln 0.2.0-dev.32.24 or later on the server and every player. Replace the old `.kiln`
  file with the new one. Your settings stay the same.

## 0.5.10

- **F5 at a placed Flame Altar now opens its build area in single player and in a world you host.** Since 0.5.6 it
  only worked when joined to a server: in your own world the crosshair lands on a part of the altar, which has its own
  id, and the mod only accepted the altar's id. It now goes by where the crosshair is, as it already did on servers. The
  "F5 · See this altar's build area" hint shows again when you look at an altar.
- When F5 (or your controller key) at an altar can't open its build area, a short message on the screen now says why
  and what to do: point the crosshair at the altar itself, or wait until you're out of combat. At most one every few
  seconds; away from altars, and for the controller's lock-on click in combat, the key stays quiet. The reason still
  goes to `kiln.log`.
- **The view from above now faces the way you were looking**, instead of always having north at the top. Moving the
  mouse turns your character's own (hidden) aim, and the game's altar under that aim used to move the opposite way on
  screen when you faced south. Now the mouse moves it left, right, up and down the same way as the arrow keys and
  `W` `A` `S` `D`. The compass on the side card and the facing arrow turn with the view. If you liked north at the top,
  the new setting `topView` (`FaceUp` or `NorthUp`) keeps it.
- Thanks to HadToRegister for both reports.
- Still needs Kiln 0.2.0-dev.32.24 or later, on the server and every player. To update, replace the `.kiln` file with
  the new one.

## 0.5.9

- **The Flame Altars window has its old text size back.** In 0.5.8 the text came out much larger in the same-sized
  window, so the tables were cramped. It looks and fits as it did in 0.5.7 again. Same window, same contents:
  nothing was moved or removed.
- Nothing else changed. Still needs Kiln 0.2.0-dev.32.24 or later, on the server and every player. To update, replace the
  `.kiln` file with the new one.

## 0.5.8

- The Flame Altars window key and pin keys (`F5` / right-stick click, unless you changed them) are no longer silently
  switched off by the mod. When a press reaches the mod but cannot open the window or pin an altar, Kiln's log
  (`kiln/logs/kiln.log`) says why: for example, the preview is off, you are in combat, or there is no ground point to pin.
  Repeated notices are limited to one per key every 2 seconds. Please send that log with your report.
- The keys still leave the game its input in chat and menus. `/altars` and the pause menu's **Flame Altars** entry
  still open the same window. An unanswered request for the window expires after 10 seconds; pressing again while
  waiting does not extend that wait, and a late reply does not open it unexpectedly.
- The log also names the window key and the pin keys you have set, at the start and when you change them.
- The reported keys doing nothing have not been checked in a real game yet; this change adds the reasons needed to
  investigate them, rather than claiming their cause is fixed.
- Thanks to HadToRegister for both reports.
- **More Flame Altars now ships as a single `.kiln` file.** Install or update it in one step: double-click it, drag
  it onto the Kiln launcher, or copy it into `kiln/mods/`. Your settings (`kiln/config/more-flame-altars.json`) are
  kept. If you copied an older More Flame Altars in by hand, delete its `more-flame-altars` folder from `kiln/mods/`,
  or the old folder is used instead of the new file. Restart the server or your game after installing it, as before.
- Needs Kiln 0.2.0-dev.32.24 or later (was 0.2.0-dev.32.14). Put 0.5.8 on the server and every player. On Kiln
  0.2.0-dev.32.14 to 0.2.0-dev.32.23, stay on 0.5.7.

## 0.5.7

- Flame Altars placed from the view from above (F5) now go half a metre into the ground, like the ones you place
  yourself. Before, they stood on top of the ground.
- They also face straight north, east, south or west, the way the game turns altars, so the build area stays a
  square. Before, standing at an angle to the spot could turn the altar 45 degrees, and its build area showed as a
  diamond.
- New: choose the height and the facing before you place. While the altar is pinned, `R` and `F` raise and lower it
  a quarter metre at a time (from 1 m above the ground to 2 m into it), and `Q` and `E` turn it. On a controller,
  press the left stick, then use the d-pad. A card at the side shows the altar in the ground and a compass, and an
  arrow on the map shows which way it will face. Your last choice is kept for next time (`placeDepth` and
  `placeFacing` in the settings). The game still checks the spot when you place.
- Thanks to HadToRegister for the idea, and for spotting the turned altar.
- Still needs Kiln 0.2.0-dev.32.14 or later. Put 0.5.7 on the server and every player.

## 0.5.6

- See any placed Flame Altar's build area from above. Look at an altar that already stands and press F5 (controller:
  press the right stick). Outside combat, you see its build area now, the bigger areas of its next levels, and the
  altars around it with their names, the ones in the same base in amber. Move the view with WASD or the arrow keys, zoom with the wheel,
  and press F5 or Esc to go back. No more carrying a spare altar just to check an area. Thanks to HadToRegister for
  the idea.
- The Kiln Launcher can now tell you when a new version of More Flame Altars is out, and links to its Nexus page.
  Thanks to Pawz for the suggestion.
- Still needs Kiln 0.2.0-dev.32.14 or later. Put 0.5.6 on the server and every player.

## 0.5.5

- Uses Kiln's built-in client guard for base menus with more than 32 Flame Altars per base.
  Requires Kiln 0.2.0-dev.32.14 or later on the server and every player's game.
- HadToRegister saw the "guard for bases with more than 32 Flame Altars could not be installed"
  warning on 0.5.2; 0.5.4 already fixed it, and 0.5.5 makes it permanent by using Kiln's built-in guard,
  which follows game updates.
- Keeps the live altar limit, live settings changes, and joined-world limit and base-merge sync.

Earlier releases are documented in the README's Changes section.
