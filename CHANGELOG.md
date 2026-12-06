# Changelog

## 0.5.8

- Fixed: the Flame Altars window key could do nothing at all. If you gave it a key in Kiln menu > Keys and pressing it
  in play did not open the window, it should now. `/altars` and the pause menu's **Flame Altars** entry worked before
  and still do.
- Pressing `F5` (or your pin key) while looking at a placed altar could do nothing, without any message. When it
  still does nothing, Kiln's log (`kiln/logs/kiln.log`) now says why, for example that you were in combat, or that the
  crosshair was on something next to the altar rather than the altar itself. The same goes for the window key. Please
  send that log with your report.
- The log also names the window key and the pin keys you have set, at the start and when you change them.
- Thanks to HadToRegister for both reports.
- Still needs Kiln 0.2.0-dev.32.14 or later. Put 0.5.8 on the server and every player.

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
