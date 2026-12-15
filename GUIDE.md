# BilingualTooltips

The game is already translated into seven languages. Might as well use more than one.

BilingualTooltips puts the game's own text in a second language on tooltips, duty and mission names, and NPC dialogue, and lets you search names across all seven.

The second language defaults to Japanese. Open settings with `/btt c` or the cog above to pick your own, or set anything you don't need to **Off**.

## Tooltips

Item and action tooltips are configured separately, and names and descriptions each have their own language setting. To see translated skill names without doubling the tooltip height, set **Name** under **Action tooltip** to your language and set **Description** to **Off**.

**Action tooltip** also covers traits, mounts, minions, general actions, and special-content actions such as Deep Dungeons, Bozja, Eureka and Occult Crescent.

- Tick **Enable shortcut** if you only want the second language while holding a key combination.
- If you scale tooltips separately from the rest of your HUD, set **Rendering scale** under **Tooltips** to match and reload the plugin.

## Game UI

**Duty finder names** adds a second language while you browse the Duty Finder and when the queue pops.

**Cosmic mission names** has its own language setting. If your Cosmic Exploration missions are still showing Japanese after you changed Duty Finder, that's why.

## Search

Open `/btt search` to look up items, actions, traits, mounts, minions, duties, cosmic missions and dyes between any two languages.

Pick the language you're typing in on the left and the one you want on the right, regardless of your client language. Any part of the name works - case, accents and kana type don't matter.

> Mind which side is which: `Medica` is Reseda from English to German, and Esuna the other way round.

Click the arrows to swap the two languages, or drag the divider between them to resize. On a result row, left-click the copy icon for the left name and right-click for the right one.

## Lookup history

Every item, action, duty, cosmic mission and matched NPC line BTT translates is kept in `/btt history` (or `/btt ml`). If you see something in-game you can't type, hover over it and grab it from here.

Select an entry to view it in all available languages. The number in brackets is how many times you've looked it up. Turn on **Copy mode** to copy a single language or everything at once.

Choose which sources to keep, set **Max entries** or turn history off under **History**.

## NPC dialogue

NPC dialogue translation is off by default. Under **NPC dialogue**, tick **Enable**, leave **Input language** on **Auto** and pick a **Target language**. You'll need the resource package from **Resources** for this, even if your client already has both languages.

BTT translates regular NPC dialogue boxes, including cutscenes. It doesn't cover speech bubbles, choice prompts or combat callouts. Longer lines scroll with the mouse wheel, and your character's name and gender are filled in automatically (you can override them under **Render profile**).

- Turn on **Show source text** to read both languages in the same window.
- **Open automatically** and **Close automatically** are separate, so you can keep the overlay open between lines or open it only when you want it.
- To log matched lines in `/btt history` without showing the overlay, leave **Enable** ticked and untick **Enable overlay**.

BTT matches each line against the game's dialogue files rather than translating on the fly. When a line fits more than one entry or isn't in the package yet, a marker appears next to the close button:

- Yellow `?`: uncertain match, the translation may be off.
- Red `!`: line not found in the resource package.

Click either marker to copy a report (links are under **Support**), or hide them with **Show match warnings**.

## Languages and resources

BTT uses official game text across all seven languages: Japanese, English, German, French, Simplified Chinese, Traditional Chinese and Korean. Because regional versions aren't always on the same patch, brand-new content may be missing a translation until the package catches up.

- The global client includes Japanese, English, German and French.
- The Simplified Chinese, Traditional Chinese and Korean clients each include only their own language.

For any language your client doesn't have - and for NPC dialogue in any language - open **Resources** and click **Update data**. One download covers all seven languages, and BTT only loads the ones you actually use into memory.
