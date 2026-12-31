<img src="icon.png" alt="Exile Assist" width="82">

# Exile Assist

A Windows x64 overlay for Path of Exile 2 with price checks, a campaign guide and map pins.

## Exile Assist v0.8.11 for Windows x64

- On an Expedition Remnant, **F9** also shows which runes carry over to later Remnants. Each rune in a gold slot gets a tier: SS, S, A, SIT (situational) or LOW. Violet marks the best rune to carry, green the best price. Tiers are community opinion.
- **F9** shows a second row with Divine to Chaos and Chaos to Exalted estimates. Press F9 again or Esc to close it. F6 changes the display currency without taking a new screenshot. F8 → Prices shows when the league rates were checked.
- Map pins move together, using faster tracking while walking and a single frame of prediction when the map is obscured.
- **F5 → Permanent Bonuses** shows 34 campaign rewards and unlocks across Acts 1–6. Choose an act, filter to unconfirmed entries and click a row for reward values and options. Use the square to confirm or undo.
- **Recommended** includes every checklist entry. The coach warns near each act exit if rewards are still unconfirmed. F5 opens that act’s bonuses during the warning.
- Existing character progress carries over. The Blind Beast kill and the Sulphite Potion have separate steps. Check the potion if you already used it.
- **F10** adds a blue Exalted pin. Press F10 on the same pin to cycle through gold Chaos, orange Divine and back to blue. Numbers stay in placement order. The six-pin cap is gone. Tap **F11** over a pin to remove it. Hold **F11** for one second to clear all.

The game log identifies areas. You confirm rewards manually. Map tracking is experimental and depends on visible outlines. Keep the same zoom. Many visible markers can affect performance.

Use **F8 → Check for updates**, or extract the full ZIP and run **ExileAssist-F9.exe**. This portable build is unsigned.

[Download the latest Windows release](https://github.com/scream1ng/exile-assist/releases/latest) · [Report an issue](https://github.com/scream1ng/exile-assist/issues)

## Start playing

1. Exit earlier copies and check your other hotkeys. Some tools bind F9 to the game exit command.
2. Extract the Windows x64 ZIP to a writable folder. Keep **OCR** beside **ExileAssist-F9.exe** and run the executable as a normal user. This is an unsigned release.
3. Check your league in **F8 → App**. Use the English client in Windowed Fullscreen or Windowed mode.

| Shortcut | In game |
| --- | --- |
| F4 | Tick off the step on screen. Press again within five seconds to undo |
| F5 | Open the campaign checklist |
| F10 | Pin or change a marker colour |
| Tap F11 | Remove the pin under the cursor |
| Hold F11 for one second | Clear all pins |
| F9 | Toggle scan prices and exchange rates |
| F6 | Cycle Auto → Exalted → Chaos → Divine |
| F8 | Open or close overlay settings |
| Esc | Close menus or dismiss prices |

**Auto** starts on first launch and once when upgrading from 0.5. Later choices persist. Orange represents Divine, gold represents Chaos and blue represents Exalted. Auto uses the highest denomination worth at least one unit and falls back to Exalted for small values. Runeshape rewards show the whole stack. A label of **3× → 8.1** means 8.1 total. Exchange cards show unit prices.

**Gem stash** — Sort by Gem Level and press F9. Price labels appear beside visible level headings. Each recognised uncut Skill, Spirit or Support gem type receives its own per-item estimate. Hover and rescan if the heading is hidden or the icon is unclear.

## Data and updates

OCR runs locally. Screenshots stay on your PC. The app requests cached economy estimates directly from [poe.ninja](https://poe.ninja/docs/api). In-game offers can differ. Some effects, partially hidden names and quantities can confuse OCR. Verify expensive trades in game.

**F8** shows the running version and a **Check for updates** button. A verified update restarts Exile Assist automatically once scans and price labels clear and the tray menu closes. **Restart now** skips the short wait. Press F8 after the restart to confirm the installed version.

Stable app updates are checked on startup and every six hours. The app validates the release URL, version, size and GitHub SHA-256 digest before staging the runtime files. Choosing **Exit Exile Assist** in the tray installs a staged update and leaves the app closed. Disable automatic checks in F8 → App or the tray. Updates trust this repository and GitHub. Builds are unsigned. The current upgrade path uses the Windows portable folder layout.

[Build and replay](BUILD.md) · [Test coverage](TEST-CHECKLIST.txt) · [Credits and notices](Notices/References.txt)

Independent community project. No affiliation with Grinding Gear Games or poe.ninja.

## Licence and security

Exile Assist's original code is available under the [MIT licence](LICENSE). Third-party code, OCR data, fonts, market data, names and game artwork retain their respective rights and terms. See [third-party notices](Notices/References.txt).

[Security checks](https://github.com/scream1ng/exile-assist/actions/workflows/security.yml) · [Security and signing policy](SECURITY.md) · [Privacy](PRIVACY.md)

Map tracking is experimental. Keep the expanded map at a constant zoom. Holding F11 for one second stops map capture. See [privacy details](PRIVACY.md).
