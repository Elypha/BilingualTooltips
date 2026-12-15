# Changelog

## v1.11.0.0 - Search
<!-- announce: Search across languages with `/btt search`. -->

> If you use NPC dialogue or a language your client doesn't have, please hit **Update data**. It's now under **Resources**. The old package won't work.

### Search

- Add `/btt search`. Look up items, actions, traits, mounts, minions, duties, cosmic missions and dyes in another language.
- Part of the name will do. Case and accents don't matter, and you can type hiragana for katakana.
- Left-click the copy icon to copy the name on the left. Right-click for the one on the right.

### Tooltips

- Add tooltips for Eureka actions and for phantom job actions and traits in Occult Crescent.
- Sharper CJK text at higher UI scales. If you scale tooltips separately, set **Rendering scale** under **Tooltips** and reload the plugin.

### Other

- **Open automatically** and **Close automatically** are now separate options for NPC dialogue.
- Fix shortcuts not working while typing in a BTT window.
- Fix missing translations when the client reports a language but has no text for it.
- `/btt` now opens **Help** in a separate window. Read the guide in English, Japanese or Simplified Chinese, or use `/btt changelog` to browse past updates.
- You can now close the lookup history window from **History** too.
- Other plugins can now look up game text in all seven languages via [IPC](IPC.md).

## v1.9.0.0 - All seven languages (2026-12-11)
<!-- announce -->

> This update needs a new resource package. Please hit **Update data** when prompted.

### Languages

- Add Traditional Chinese and Korean. That's all seven now.
- Item and action tooltips, duty names and cosmic mission names can now use languages your client doesn't have.
- CJK text in tooltips now works even if the game font doesn't have the characters.

### NPC dialogue

- Fix NPC dialogue matching the wrong line, especially in French. I even picked up a bit of French for this one.
- Update the dialogue data, now including the Gold Saucer (yes, Mini Cactpot too).
- A yellow `?` means the match is uncertain. A red `!` means the line is missing from the package. Click either to copy a report. You can turn both off in settings.
- Your name and gender now follow your current character by default.
- Fix your full name showing up where only your first or last name belongs.
- The window now keeps its size between lines. Scroll to read the rest.
- Fix the window not showing up again when talking to the same NPC.
- Fix **Show source text** and **Show match details** doing nothing.

### Tooltips and windows

- Fix item tooltips growing taller every second while the item is on cooldown.
- Fix gaps and overlapping text with Price Insight and SimpleTweaks.
- Fix plugin shortcuts also triggering game keybinds.
- Plugin windows now show during cutscenes too.

## v1.7.6.0 (2026-07-06)

- Fix the config window popping up for a data update even with NPC dialogue turned off.

## v1.7.5.0 (2026-07-05)

- Fix the action tooltip layout broken in v1.7.4.0.

## v1.7.4.0 (2026-07-05)

- Fix the alignment of text below the divider in item tooltips.

## v1.7.3.0 (2026-07-05)

- Fix NPC dialogue not matching when the game wraps a line in English, French or German.
- Keep long tooltips from running off the bottom of the screen.
- You can now set the gaps above and below the divider in pixels.

## v1.7.1.0 - NPC dialogue and lookup history (2026-07-04)
<!-- announce -->

> Please check your settings after updating. Some have been renamed or removed.

- Add bilingual NPC dialogue. Toggle the window with `/btt dialogue`. Simplified Chinese is available for dialogue too.
- Replace the multilingual panel with lookup history. Use `/btt history` to see what you've looked up and how often. `/btt ml` still works.
- Add bilingual mission names in Cosmic Exploration. These have their own language setting.
- Add support for mounts, minions, lost actions in Bozja and Zadnor, and more Deep Dungeon items.
- Remove `/btt enabled`. You can still show translations only while holding a hotkey.

## v1.6.0.1 (2026-05-01)

- Update to API 15.

## v1.6.0.0 (2025-12-27)

- Fit lo......ng item and action names on one line. You can set the maximum width in pixels.

## v1.5.0.0 (2025-12-19)

- Add support for Deep Dungeon items and actions.
- Add support for main commands, e.g. Party Finder.
- Update to API 14.

## v1.4.3.0 (2025-11-17)

- Fix some settings not being saved.

## v1.4.2.0 (2025-10-21)

- Stop unsupported items and actions from flooding the log with errors.

## v1.4.1.0 (2025-08-28)

- Setting the name language to **Off** no longer hides the translated description, and vice versa.

## v1.4.0.0 (2025-08-26)

- Add support for event items.
- Fix missing item descriptions.

## v1.3.0.1 (2025-08-12)

- Update to API 13.
- Fix a memory leak on unload.

## v1.2.2.0 (2025-03-28)

- Fix translated duty names showing up in the wrong window when the Duty Finder is open. Thanks Glyceri!
- Update to API 12.

## v1.2.1.0 (2024-12-17)

- Fix missing translations for duty names starting with "The".

## v1.2.0.0 - Duty names (2024-12-15)

- Show duty names in both languages when browsing duties and when the queue pops.
- Add `/btt ml` and separate hotkey options for opening and updating the multilingual panel.
- Fix missing translations when either the name or the description is empty or turned off.

## v1.1.0.0 - Multilingual panel (2024-12-14)

- Add a multilingual panel for items and actions. All four languages at once, in any order you like.
- Fix the wrong translation for general actions such as Return.

## v1.0.2.0 (2024-11-18)

- Update for patch 7.1 and API 11.

## v1.0.1.0 (2024-09-16)

- Fix item and action names staying bilingual after you let go of the hotkey.

## v1.0.0.0 - Action tooltips (2024-09-16)

- Add support for actions, traits and general actions.
- Tidy up the config window.
- Fix the colour settings doing nothing.

## v0.2.1.1 (2024-08-31)

- Add `/btt c` as a shortcut for `/btt config`.
- Fix the translated item name sticking around in hotkey mode.

## v0.2.0.0 (2024-08-29)

- Choose the language and colour separately for item names and descriptions.
- Adjust the position of the original and translated names.
- Show translations only while holding a hotkey.
- Add `/btt enabled` to toggle the plugin. Also takes `true` or `false`.

## v0.1.0.1 (2024-08-27)

- Fix the translated item name staying on screen after unloading the plugin.

## v0.1.0.0 (2024-08-26)

- Show item names and descriptions in two languages. You paid SE for four. Might as well use them.
