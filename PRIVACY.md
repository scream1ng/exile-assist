# Exile Assist privacy

Pressing F9 captures the visible game area for local text and icon recognition. The Windows overlay does not upload or save screenshots, recognised text or inventory contents. F8 shows up to five text samples from the last scan in memory until replaced or the app exits. The separate developer Replay tool writes annotated images to a local folder when explicitly run.

While F10 pins are active, Exile Assist samples the visible game client up to 50 times per second during movement and 25 when stationary. Map references and pin locations stay in memory. Tracking pauses when the game loses focus. Hold F11 for one second to clear the pins and stop map tracking.

The campaign guide reads the local game log for area and level changes. Optional quest hints check on-screen text locally every six seconds while eligible. The app saves character profiles, progress and the selected log path locally. Do not post your game log in a public issue.

The app stores preferences and cached market information under `%LOCALAPPDATA%\ExileAssist\F9`. Close the app and remove that folder to clear local settings and cached prices.

The app requests public prices from [poe.ninja](https://poe.ninja/) using the selected league and market category. It contacts [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) to check releases and download updates. These services can receive your IP address, request time and client information, including the app version. Disable automatic update checks from F8 → App or the tray menu. Market requests are independent of that setting.

Exile Assist has no analytics service and requires no game login. GitHub issues are public. Remove account details, chat and identifying information from any screenshots you choose to share.
