# Exile Assist F9 0.8.10

This is the source for the portable, unsigned Windows x64 release. The app uses .NET 10, WPF, a WinForms notification icon, SkiaSharp, Tesseract and Leptonica. There is no installer, browser, trade client or cloud OCR service. The included runtime is for running the app. A developer rebuilding from source needs a .NET 10 SDK and access to NuGet.

## Rebuild

Run the following commands from the repository root. The build used SDK 10.0.405. The two external OCR DLLs in the published OCR directory must remain alongside the executable in that subdirectory. The debug symbols are unnecessary for running the app.

    dotnet restore App/ExileAssist.csproj -r win-x64 --locked-mode
    dotnet publish App/ExileAssist.csproj --no-restore -c Release -r win-x64 --self-contained true -o publish
    dotnet run --project Tests -c Release -- ./test-output

The tests need no game or external account. To run the optional online rune quote check, append --network to the test command. The normal test path uses local data and a simulated HTTP handler.

## Replay an image

Run from the repository root. For Windows, first build Replay and copy the entire published OCR directory into Replay/bin/Release/net10.0/. Linux uses a local or system libtesseract.so.5. The replay utility accepts a directory with PNG or WebP screenshots and writes annotated test images to the chosen output directory. Only this developer utility writes screenshots. The Windows tray app never calls it.

    dotnet build Replay -c Release
    dotnet run --project Replay -c Release --no-build -- ./input ./rendered

Replay uses the saved catalogue. The developer checks use QA_EXPECTED=1 for named fixtures and QA_SCALES=1 for optional size tests. Names rune, exchange, bag, essences and expedition select output crops and optional assertions in Replay only. The scanner sees the full unlabelled frame and receives no filename or expected position. Personal screenshots are not included.

## Price display
 
F6 cycles display units and reprices the current results without another capture. Rewards.cs finds pale parchment rows and reads names and quantities separately for each reward. Runeshape labels always use stack totals. REWARD_QA=1 enables reward checks for the three original test fixtures.

Runeshapes.cs marks the runes that carry over. It fits the rune frames in each row, finds the gold-bordered slots and takes the rune names from Data/Runeshapes.tsv (reward label, then runes in slot order). The symbols themselves are not recognised. The table comes from the PoE2DB combinations index and follows the order of cases 1–324 in Replay/Rewards.tsv. Update both together.

F8 opens a non-activating settings window drawn by Model/Menu.cs. F9 closes it before capturing the game. The display currency and inventory preference are stored in %LOCALAPPDATA%/ExileAssist/F9/display.txt. Cards.cs finds repeating selector borders and reads a cell at a time. Recognised cards reuse the original item icon and quantity, then draw the complete name and a per-item price inside the card. The price layer uses the unrounded stack value for unit selection. Each quote carries its own Divine and Exalted exchange rates. Replay uses the recorded catalogue timestamp for reproducible pricing. QA_BOARD=1 exports a compact sample of the matched cells from a replay.

## Runtime design

* App/Program.cs registers one scan hotkey only while the exact game title is foreground. Esc and mouse dismissal are active during a check or in the menu. Capture.cs reads a single game client rectangle. Results from earlier jobs are discarded when the player exits, switches league, clicks, scrolls, resizes, changes focus or starts another check.
* Model/Ocr.cs reads English text locally and retries tight crops for amounts. Recognition.cs joins adjacent lines before resolving a name and uses only confirmed variants and quantities. IconIndex.cs estimates slot coordinates from visible borders and compares colour patterns, with a separate test for tier marks. A hidden or clipped mark can still lead to a wrong result.
* LiveRenderer.cs draws a transparent price layer shared by the app and test runner. In-game positions depend on the input frame. There is no fixed price scene.
* Economy.cs loads the 15 exchange and 9 stash overview feeds, matches by ID and converts using the Chaos rate in the same response. The first-run snapshot is for Conquerors of Wraeclast. It is checked on first launch. Changes to the available category list require updating Feeds.
* FirstRun.json contains dated, reduced public responses. Icons.zip contains 624 picture files, of which 620 are square templates. New names and quotes enter on refresh. New or non-square pictures need name recognition until the image index is rebuilt.

## Market access and privacy

This build checks the public poe.ninja economy API directly from the PC. It shares a disk cache between runs on that Windows account. Each league has its own directory. There is no shared server across PCs. The timer checks every 30 minutes and each manual scan checks freshness. Fresh data needs no network call. At most two requests run together. A successful check lasts at least an hour. Conditional requests, retry delays and a 24-hour expiry limit stale prices. A new price for an already identified item can update the same annotation without another capture.

Connections identify the application and version. The optional EXILEASSIST_PUBLIC_CONTACT environment variable is used only if explicitly supplied to provide a public operator contact in the User-Agent. Do not put private data there. The default contact is the GitHub issue tracker. A shared cache is recommended for wider deployments by https://poe.ninja/docs/api.

See Notices/References.txt for dependencies and asset origins.

## Runeshape regression suite

Run on Linux with libtesseract5 and fonts-dejavu-core. For a complete F9 simulation use the following commands.

    export OMP_THREAD_LIMIT=1 QA_FONT=/usr/share/fonts/truetype/dejavu/DejaVuSerif.ttf
    dotnet restore Replay --locked-mode
    dotnet build Replay -c Release --no-restore
    for h in 900 1080 1440 2160; do
        dotnet run --project Replay -c Release --no-build -- --rewards "./test-output/$h" "$h" --full
    done

Omit --full for the faster release check of row detection, OCR, matching and badge layout. The full pass also runs the general screen OCR, cards, stash and icon detectors. Each audit.tsv records the expected and actual IDs and counts. A miss, wrong quantity, duplicate, wrong ID, extra quote or failed price badge fails the audit. Quote age is evaluated at the bundled snapshot time. No live prices or game interaction are tested.

Replay/Rewards.tsv uses symbol count, stack size, expected exchange ID (dash for no exact quote), and test label. Cases 1–324 are derived from the [PoE2DB combinations index](https://poe2db.tw/Runeshape_Combinations) checked on 19 December 2026. Cases 325–366 exercise all uncut gem entries in the bundled poe.ninja snapshot. Reconcile both sources when the league or catalog changes. Some generic or level-dependent rewards have no unique ID in this snapshot. A skip means that no price was attached, and does not prove that the text was read. Labels approximate the English UI, and the symbol shapes, typeface and parchment are synthetic. The TSV is only used by Replay. The app requires an exact unique market match and contains no recipe or price whitelist.

For the preview, add `-p:PreviewBuild=true` to dotnet publish. This enables the beta label and allows the stable 0.8.10 release to replace it.
