# Google Account Manager

A compact Windows 10+ desktop application built with C#, .NET 8 WPF, and simple MVVM. Phase 5D adds quick manual balance checking and an official-integration feasibility report to the existing account, social profile, AI service, manual balance, daily generation, and optional local-download organizer.

## Run

Install the .NET 8 SDK on Windows, then run these commands in PowerShell:

```powershell
cd 'C:\PROJECTs\gmail account manager'
dotnet build
dotnet run --project .\GoogleAccountManager.csproj
```

## Structure

- `Views/`: main window, five separate page user controls, and account dialogs.
- `ViewModels/`: navigation state, property notifications, and page presentation data.
- `Models/`: immutable account, social profile, navigation, and detected browser profile records.
- `Controls/`: reusable outline icon, empty state, circular account avatar, and image/resource converters.
- `Resources/`: centralized palette, styles, vector icons, and page templates.
- `Services/`: SQLite repositories, input validation, managed avatar files, read-only browser metadata detection, browser launching, modal dialogs, and native title-bar appearance.

Overview opens by default. All six sidebar entries support mouse and keyboard navigation. The sidebar stays 232 device-independent pixels wide. The main content wraps and scrolls vertically as needed, with an 880 by 560 minimum window size. Native Windows controls handle minimize, maximize, restore, resize, and close. Windows 10 versions supporting immersive dark mode also get a dark native title bar.

## Local accounts

Open Google Accounts and choose **+ Add Google Account**. Email is required; display name and multiline notes are optional. Save remains disabled for missing, malformed, or already-added email addresses. Leading and trailing whitespace is removed. Duplicate email matching is case-insensitive, with a unique normalized key enforced by SQLite as well as form validation. Google Workspace and other valid Google account email domains are allowed.

Records contain a GUID, email, optional display name and notes, UTC creation time, optional managed avatar path, and nullable browser assignment fields. SQLite creates its directory and table automatically at startup:

```text
%LOCALAPPDATA%\GoogleAccountManager\accounts.db
```

Accounts load once into a shared observable collection. A completed save updates both the account list and Overview count immediately. Navigation does not reload or duplicate records. Account rows show an avatar or initials, the display name or email prefix, an email address with a full-address tooltip, and a **Local account** label. The existing main content scrollbar supports long lists. These are manually entered records, with no Google authentication.

Click an account card or activate it with the keyboard to open **Account Details**. Details show the saved notes and local creation date. **Edit Account** prepopulates the form, rejects duplicate email addresses belonging to other records, and preserves the original GUID and creation timestamp. Cancel discards edits.

In Edit Account, choose a PNG or JPEG to preview a profile picture, or choose **Remove picture** to return to initials. No image file is saved until the account edit is saved. A managed, centered square copy (up to 512 pixels) is stored in `%LOCALAPPDATA%\GoogleAccountManager\Avatars\`, with the account GUID in its filename. The circular display scales without distortion. The original source file is not required afterward. Missing or unreadable pictures display initials; unsupported/corrupt selections show a friendly message. Image selection is limited to 32 MB and reasonable decoded dimensions.

For accounts without linked social profiles, **Remove Account** opens an explicit confirmation with Cancel as the default. Confirming removes only that local organizer record and its owned avatar; it does not delete a Google account or modify browser data. Accounts with linked social profiles are protected from deletion, both in the UI and by SQLite foreign keys. Remove or reassign those links in Social Profile Details before deleting the account. Successful edits, picture replacement/removal, and deletion clean up the previous managed picture. File-permission failures show a notice rather than hiding the outcome; the database record remains authoritative. Failed database writes remove newly prepared pictures and leave the original record unchanged.

## Social profiles

On Social Profiles, choose **+ Add Social Profile** and select a saved Google account, platform (YouTube, Facebook, Instagram, TikTok, or Other), profile name, and complete HTTP/HTTPS URL. Username/handle and multiline notes are optional. Leading and trailing whitespace is removed. Required fields, unsafe URL schemes, malformed URLs, and URLs containing credentials are rejected; failed saves preserve entered values. An exact platform/trimmed-URL duplicate under the same Google account is blocked in both the form and database. URL paths remain case-sensitive; the same URL may be stored under a different parent account or platform.

No-account empty states link directly to Google Accounts. Saved profiles are grouped by their parent Google account, showing platform icons, names, optional handles, and the parent's browser assignment. Account Details shows only that account's linked profiles; its Add button preselects the current account. Both Overview counts update immediately. Social records reference the permanent account GUID, so editing an account email keeps its links intact. Navigation reuses cached observable state, and saved profiles reload after restarting.

Click a social profile row, or activate it with the keyboard, to open **Social Profile Details**. The separate **Open Profile** button opens the browser without opening another details window. Details show the profile name, platform, optional handle, selectable URL, assigned Google account and browser, notes, and local creation date.

**Edit Profile** prepopulates the saved values. Platform, name, handle, URL, notes, and picture can be changed; the parent account, profile GUID, creation timestamp, and Google browser assignments remain unchanged. Duplicate checking excludes the current record. Cancel discards all unsaved edits and picture selections. Save updates the social page, Google Account Details, and open profile details immediately.

Choose a PNG or JPEG in Edit Profile to preview a circular picture. A centered square copy, up to 512 pixels, is saved under `%LOCALAPPDATA%\GoogleAccountManager\SocialAvatars\` with the social GUID in its versioned filename. Pictures remain usable after the original image is moved or removed. Replace Image and Remove Image apply only when the edit is saved. Missing or corrupted pictures fall back to the platform icon. Original user files are never deleted. A failed database update cleans up the newly prepared copy and retains the old saved path; replaced pictures are cleaned up only after the database update succeeds. Cleanup failures show a notice.

**Change Google Account** shows the current account and a dropdown with saved names and emails. Choose a different account and confirm the transfer. A destination containing the same platform and exact URL is rejected. Reassignment changes only the parent GUID: the social GUID, picture, notes, URL, and creation time remain unchanged. All lists update immediately, and subsequent Open Profile actions use the destination account's current browser assignment. If it has no assignment, the existing assignment-required message is shown.

**Remove Profile** requires explicit confirmation, with Cancel as the default. Confirmation deletes only the selected local social record and then its owned picture. It updates both account lists, Overview counts, and empty states. Database failures retain the record in the UI. Removing or transferring the final linked profile releases the source Google account's deletion protection. Online accounts remain unchanged.

**Open Profile** uses the parent account's currently assigned browser and existing profile. The saved URL is validated again and passed as a separate third `ProcessStartInfo.ArgumentList` item after the profile-directory and new-window switches. Missing assignments show guidance to assign a browser first; missing browsers/profiles show a friendly error. There is no default-browser or default-profile fallback. The application does not verify which social identity is signed in and does not switch identities, authenticate, scrape, or call platform APIs. Other supports manually entered custom-platform URLs.

## AI service accounts

Open **AI Credits Monitor**, between Warmup Tracker and Settings, and choose **+ Link AI Account**. Select Dola AI or Google Flow and an existing Google account. The display label is optional and trimmed. Only one link per service per Google account is allowed; the same service may be linked under other accounts. The dialog shows the selected account's current browser assignment and warns if it is missing or unavailable. Linking is allowed before browser assignment.

Each compact row shows its service/custom label, parent Google account, browser profile, remaining balance, optional allowance/progress, accuracy status, last manual balance update, and videos marked today. Separate actions open the service, mark a successful video, update the balance, and view Details. Linked AI Services in Google Account Details shows that account's current balance/count summaries; its Link button preselects that account. Lists load at startup and update immediately without manual refresh.

Service definitions and exact URLs are centralized in `Services/AiServiceDefinitions.cs`. Dola uses `https://www.dola.com/chat/create-image`; Google Flow uses `https://labs.google/fx/tools/flow`. There is no editable URL field or stored website address. Open Service resolves the record and its current parent/browser assignment and reuses BrowserLauncherService with the built-in URL as a separate ArgumentList entry. Missing assignments direct the user to Account Details; unavailable profiles show an error. There is no default-browser/profile fallback. The application does not authenticate or verify the signed-in service identity.

In AI Service Details, **Unlink Account** requires confirmation, with Cancel as the default. It removes only that local association after a successful database write. Online accounts, Google records, avatars, social records, and browser profiles are unchanged. Google accounts with linked AI services cannot be removed until those services are unlinked; SQL foreign keys also enforce this protection. Loading/unlink errors preserve existing data and offer friendly guidance.

Balances and successful-generation counts remain manual. Optional local folder monitoring counts downloads separately; it does not inspect service websites or prove credit consumption. No scraping, extensions, generation history, private APIs, browser automation, cookie access, website monitoring, or notifications are added. Warmup Tracker retains its existing placeholder behavior in this checkout.

## Check an AI balance on the website

In **AI Service Details**, choose **Check Balance** beside **Update Balance**. It opens the registered official Dola AI or Google Flow website in the linked Google account's currently assigned browser profile. Check the allowance on the website, then use Update Balance to record it locally. Check Balance and the retained Open Service action open the same official site; neither reads a balance or changes any saved value, status, timestamp, generation count, or download setting. Missing assignments and unavailable browsers/profiles use the existing errors, with no fallback.

**Automatic sync unavailable** indicates that neither registered service has a configured authorized credit integration. Public official documentation did not verify a supported consumer-credit synchronization API for either service. This does not establish that an API cannot exist. Flow documents a manual profile-menu balance check and a Google Takeout content export; that export does not document live credit balance or refresh retrieval. See [the Phase 5D investigation](artifacts/phase5d-integration-feasibility.md) for checked sources, access limitations, and next steps.

No database changes, provider polling, browser automation, or unused synchronization framework are introduced. A future approved provider can supply the Details availability flag while keeping launch behavior and manual balance persistence separate.

## Manual AI balances and video counters

Choose **Update Balance** on a linked AI card or inside AI Service Details. Enter a nonnegative remaining amount and optional total allowance, using Credits (up to two decimal places with a decimal point) or Generations (whole numbers). No allowance or reset schedule is assumed. Remaining zero is a known zero; blank remaining means **Unknown — Balance not configured**. **Clear Balance** clears the form fields; Save commits that change and Cancel discards it. Editing or clearing a balance preserves the daily video count. Positive totals with known remaining amounts enable a compact progress bar; absent/zero totals do not show progress or percentages. Amounts above an optional allowance remain visible, with the progress bar capped at full width.

**+ Mark Video Generated** opens an explicit confirmation naming the service and parent account. Confirm only for a completed successful video. The optional consumed amount uses the saved balance unit; it is never prefilled with an assumed cost. Cancel is the default. Confirmation increments today's aggregate count once. A supplied amount is subtracted only from a known remaining balance and changes its status to **Estimated**. Consumption exceeding the balance is rejected without changing either balance or counter; correct the balance first. Unknown remaining amounts stay unknown even when a cost is supplied.

Leaving consumption blank only increments the counter and leaves the saved balance unchanged. Known balances then show a persisted potentially-outdated warning, which remains until a new manual balance is saved. A manual correction sets **Manually Entered**, clears that warning, and updates the last-manual-update timestamp; generation marks preserve that timestamp. These statuses never imply API verification or website synchronization.

Only one daily aggregate is stored per AI service. The computer's local calendar date defines today. Date changes display zero without restoring credits or rewriting the balance; the next confirmed video begins the new day's aggregate. The window refreshes the local date on activation/navigation and at the next local midnight using a UI-only calendar timer. That timer stops when the window closes and performs no database access or service monitoring. Balances, current-day counts, units, statuses, timestamps, and warnings survive process exit/restart. Unlinking a service removes its local balance row in the same SQLite transaction through its foreign key.

## Optional video download monitoring

Open AI Service Details and use **Download Monitoring**. Monitoring is disabled by default. Enabling it asks for an existing accessible local folder if none has been selected. Select/Change Folder can also configure the folder while monitoring is paused. Each AI account needs a distinct non-overlapping folder; duplicates and parent/child assignments are rejected, including assignments retained by paused accounts. The selected physical local path is shown. Network paths, symbolic links, and junction folders are not supported because they make attribution ambiguous.

Only new direct-child MP4, MOV, WEBM, and MKV files are candidates. Existing files, older files moved in, subdirectories, non-video extensions, empty files, and temporary browser-download names are ignored. Temporary downloads renamed to a supported final name are considered only after their size and last-write time stay stable across repeated checks and an exclusive accessibility probe succeeds (four samples 750 ms apart by default). The application reads filesystem attributes for completion checks and session-only identity deduplication, never video contents or embedded media metadata. It never copies, edits, moves, uploads, or deletes a video.

Monitoring counts are separate from **Videos marked today**. A detected download never changes credit amounts, accuracy status, outdated flags, last manual update, or the manual-generation counter. Downloads saved elsewhere will not be counted; browser profile assignment does not identify the source of a download, and the application does not change browser download settings.

Uncheck Enable Download Monitoring to pause it while retaining the selected folder and today's aggregate. Folder loss, permission errors, watcher overflow, or database failures show an error and stop that watcher. Restart establishes a new session and ignores files already present; files downloaded while paused or while the app was closed are not counted retroactively. Settings and the current local-date aggregate survive restart. Saved enabled watchers initialize when the app starts; local-midnight UI refresh resets only the displayed daily count. All watchers stop on exit, and accepted count writes finish before the window closes. No tray, Windows startup entry, hidden process, or detailed filename history is added.

## Browser profiles

Open Account Details and choose **Change Profile**. Select Brave Browser, Google Chrome, or Microsoft Edge, then choose an existing profile. Friendly names and actual folder names are shown separately. **Save** assigns that browser/profile pair to the local account; **Cancel** discards the selection. The same browser profile may be assigned to multiple account records. **Remove assignment** marks the assignment for removal when saved, without changing browser files.

This is a manual association. Browser profiles can contain multiple signed-in Google accounts. The application does not verify or automatically select a Google identity.

Detection checks common per-user, Program Files, and Program Files (x86) executable installations and these standard user data locations:

```text
%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data
%LOCALAPPDATA%\Google\Chrome\User Data
%LOCALAPPDATA%\Microsoft\Edge\User Data
```

Only direct `Default` and `Profile N` folders are considered. Friendly names come from `profile.info_cache` in `Local State`; an existing Preferences file is used only as an existence check for fallback discovery. Preferences contents, cookies, saved passwords, tokens, and history are never read. Missing or malformed metadata falls back to valid profile folder names. Nonstandard portable installations and redirected user-data locations are outside this phase.

**Open Browser** on Details or an assigned account card starts the detected executable with two separate `ArgumentList` entries: `--profile-directory=<actual folder>` and `--new-window`. The card action is separate from opening Details. The launcher rechecks the executable and folder before starting the browser; it never creates profiles, uses private/debug modes, or terminates existing browser processes. These switches use Chromium's [profile directory and new-window options](https://github.com/chromium/chromium/blob/main/chrome/common/chrome_switches.h).

Deleted/moved profiles or missing browsers leave their saved assignments intact, display **Profile unavailable**, and disable launch after detection refresh. There is no silent switch to Default. Choose **Refresh Detection** in the selection dialog or return to the application to refresh the metadata snapshot; there is no polling or background service. Friendly profile renames update from metadata without rewriting the account record.

## Database migration

The repository adds only missing nullable columns: `AvatarPath` for Phase 2B and `BrowserType` / `BrowserProfileDirectory` for Phase 2C. The existing table and records are preserved. Before altering an existing database, it creates an adjacent `accounts.db.<UTC timestamp>-<unique ID>.bak` with SQLite's online backup API and verifies its integrity. A writer reservation and schema recheck prevent two instances from applying the same migration. IDs and creation timestamps are never overwritten by edits. Assignment writes change only the browser pair; ordinary account edits preserve stored assignments. Unknown external assignment metadata remains loadable and can be reassigned or cleared.

Phase 3A adds a separate `SocialProfiles` table without recreating GoogleAccounts. It stores Id, GoogleAccountId, Platform, ProfileName, nullable Username, ProfileUrl, nullable Notes, and CreatedAtUtc. Every application connection enables foreign keys. `GoogleAccountId` references GoogleAccounts(Id) with `ON DELETE RESTRICT`; a unique account/platform/URL index prevents exact duplicates and an account/creation-time index supports grouping. Existing schema and indexes are checked before use. The same verified-backup migration process preserves all existing account records, avatars, and browser assignments.

Phase 3B adds only nullable `SocialProfiles.AvatarPath TEXT`, through the same verified-backup migration. It preserves existing table records, account relationships, foreign keys, and indexes. Social edits update only editable columns; reassignment updates only GoogleAccountId. All collection changes follow successful database writes.

Microsoft.Data.Sqlite is the only direct NuGet dependency. SQL values are parameterized. File access failures, database locks, and unreadable data show friendly messages; failed saves keep the dialog open and entered values intact. Loading failures offer **Try again**. The application does not reset or delete a damaged database.

The database is an ordinary local SQLite file and is not encrypted by this application. No passwords, cookies, or authentication tokens are requested. Avoid putting credentials in notes.

Phase 5A adds only `AiServiceAccounts` with Id, GoogleAccountId, ServiceType, nullable DisplayLabel, and CreatedAtUtc. It uses the same verified-backup migration without recreating existing tables. A unique parent/service index permits one association per service per Google account; a restrictive foreign key prevents silently deleting linked parent accounts. Service URLs are not stored in records. No credit, generation-history, or monitoring tables are created.

Phase 5B adds `AiCreditBalances`, one row per AI service. Nullable RemainingAmount and TotalAllowance use invariant decimal TEXT to avoid floating-point rounding. The row also contains the balance unit/status, last manual and last change timestamps, aggregate count/local date, and an outdated-balance flag. The backed-up migration fills missing rows as Unknown without altering existing links. Linking creates both the association and its initial Unknown balance atomically; confirmed unlink uses `ON DELETE CASCADE` for that association's balance only. Manual corrections and generation marks read/modify/write within a writer transaction, preventing negative balances or lost increments. No generation history is stored.

Phase 5C adds only `AiDownloadMonitoring`, keyed by the existing AI service GUID, with Enabled, nullable FolderPath, DailyDownloadCount, nullable DailyCountDateLocal, and UpdatedAtUtc. The verified-backup migration backfills disabled rows without changing existing credit/account/social data. Linking inserts its disabled setting in the same transaction as the service and Unknown credit row. Confirmed unlink cascades only that association's local monitoring and balance rows. Settings and aggregate increments use parameterized writer transactions; configuration/session checks reject stale callbacks after pause or folder changes. Filenames, download history, and media contents are never persisted.

## Phase 5D scope

Warmup Tracker and Settings retain their existing behavior. OAuth, automatic sign-in, automatic account discovery, Google or social APIs, analytics, follower counts, downloaded profile photos, posting/scheduling, timers, notifications, background operation after app exit, and automated browsing are not implemented. Removing an eligible local account never removes its browser profile. Navigation selection lasts only for the current session; account records, custom pictures, browser assignments, and social links survive restarts.
