# Roadmap (AKA "I have to stop tweaking this")

## New Resources
* Display half-cut trees (fallen logs, whole and half) that players left behind when their bags got full
* Pin cleanup for houses, farms, villages and shipwrecks (remove pin from map when all children have been destroyed)
* Within 10m of a "Free Wood!" (abandoned house, farm, etc.) structure: show all pieces that still exist

## Map & Navigation
* The ability to switch between category modes: categorized as they are now, or ordering by game progression (ie. meadows/the early game (pre-Eikthyr), black forest, swamp, etc).
* The ability to create named profiles (that players can save and load) for on/off states and custom labels

## GUI
* Consider rewriting the whole GUI to use UI Toolkit instead of IMGUI
* Modify GUI skin to look exactly like the rest of the game
* Add a scrollbar to left column for people running lower than 774 vertical resolution

## Under the Hood
* Consider smarter filtering/removal/caching of weird duplicated (phantom) flametal spires
* CSV/TSV-based resource definition table: editable in Excel, parsed and error-checked during compile
* The ability to override pin types for resources that don't use icons (ie. using the hammer icon instead of a dot icon; via config file only, won't be available in GUI)
* GUI_DrawWindow: move all button/label/etc strings into Constants or Layout
* GUI_DrawWindow: "No keystroke filtering; invalid input is rejected silently at commit": implement invalid character filtering for integer input fields
* Config version field: consider adding before second public release. The mod already handles missing config keys gracefully (new resources appear automatically with defaults), but a version field would allow detecting structural changes such as renamed categories or changed IDs, and handling them gracefully rather than silently ignoring orphaned keys. Relevant when the Deep North biome update requires table additions

## When Pigs Fly
* Maybe-possibly add full localization one day, if this mod somehow becomes incredibly popular