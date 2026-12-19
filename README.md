<img src="icon.png" alt="Exile Assist" width="82">

# Exile Assist

A Windows x64 overlay for Path of Exile 2 with price checks, a campaign guide and map pins.

## Exile Assist v0.8.3 for Windows x64

- **F5 · Campaign** follows area changes from the game log. Review steps and permanent rewards, choose a route and save progress by character. Confirm boss kills and rewards manually.
- **F10 · Map pins** marks up to six locations on the expanded map. Press F10 on a pin to make it the gold #1. **F11** clears all pins. Tracking pauses during Alt+Tab and tries to restore the pins on your return.
- **F8 → App** brings league selection, scan keys, price refresh, updates and exit into the overlay. Appearance controls adjust the compact top bar and campaign guide.
- **F9** scans prices and **F6** changes currency. Choose F7 in App if another tool uses F9.

[Download the latest Windows release](https://github.com/scream1ng/exile-assist/releases/latest) · [Report an issue](https://github.com/scream1ng/exile-assist/issues)

## Start playing

1. Exit earlier copies and check your other hotkeys. Some tools bind F9 to the game exit command.
2. Extract the Windows x64 ZIP to a writable folder. Keep **OCR** beside **ExileAssist-F9.exe** and run the executable as a normal user. This is an unsigned release.
3. Check your league in **F8 → App**. Use the English client in Windowed Fullscreen or Windowed mode.

| Shortcut | In game |
| --- | --- |
| F5 | Open the campaign checklist |
| F10 / F11 | Pin or promote a location / clear all pins |
| F9 | Scan the current view |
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

Map tracking is experimental. Keep the expanded map at a constant zoom. F11 stops map capture. See [privacy details](PRIVACY.md).
