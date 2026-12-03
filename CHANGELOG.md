# Changelog

## 0.5.5

- Uses Kiln's built-in client guard for base menus with more than 32 Flame Altars per base.
  Requires Kiln 0.2.0-dev.32.14 or later on the server and every player's game.
- HadToRegister saw the "guard for bases with more than 32 Flame Altars could not be installed"
  warning on 0.5.2; 0.5.4 already fixed it, and 0.5.5 makes it permanent by using Kiln's built-in guard,
  which follows game updates.
- Keeps the live altar limit, live settings changes, and joined-world limit and base-merge sync.

Earlier releases are documented in the README's Changes section.
