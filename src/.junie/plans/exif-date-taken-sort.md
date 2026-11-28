---
sessionId: session-261128-200909-10at
---

# Requirements

### Overview & Goals
The existing **Date** sort (`SortFilesBy.Date`, menu item "Date", action `SortFilesByDate`) gets a second meaning, chosen by the **Follow System Sorting** setting:

- **Off:** PicView's own rule. A file's date is its EXIF date taken; a file with no readable EXIF date uses its file creation time.
- **On:** unchanged. The date the file manager shows (Explorer's Date column on Windows, the earlier of creation and last write time elsewhere), as described in ADR-0051.

### Scope
**In scope**
- An EXIF date reader in `PicView.Core`, working on Windows, macOS and Linux.
- Choosing the date rule per the setting whenever a tab builds its ordering.
- Re-sorting Date-ordered folders when the setting is toggled.
- Unit tests and a new ADR.

**Out of scope**
- No new menu item, `SortFilesBy` value, keybinding, setting or translation key.
- `ExifReader.GetDateTaken` is used unchanged (`DateTime`, then `DateTimeOriginal`, then `DateTimeDigitized`), so the sort agrees with the Date Taken field in Image Information.
- Archive pages keep sorting by their entry's modified time.
- No on-disk cache of dates between runs; no hand-written EXIF parser (ImageMagick ping is used).
- Other sort fields and the file-manager following itself (`DirectoryOrders`, `ExplorerSort`, `FinderSort`).

### User Stories
- As a photographer with Follow System Sorting off, I want "Date" to order photos by when they were taken, so copies and re-saved files sit where they were shot.
- As a user with mixed folders, I want files without EXIF to be placed by creation time, so screenshots and downloads still interleave sensibly.
- As a user with Follow System Sorting on, I want the folder to keep matching my file manager as it does today.

### Functional Requirements
1. With following off, sorting by Date orders files by EXIF date taken; ascending is oldest first, descending newest first.
2. A file with no EXIF date, an unparsable one, or one that cannot be read as an image is placed by its creation time. A file whose creation time is also missing goes before every dated file.
3. EXIF dates and creation times are compared on one timeline: the EXIF value is treated as local time and converted to UTC.
4. The folder lists immediately by creation time; EXIF dates are read in the background and the list re-sorts once, only if the order changed. The shown file stays shown.
5. Dates read are kept for the session and re-read only when a file's last write time changes.
6. With following on **and** a file manager available on the platform, Date behaves exactly as before. On a platform with no file manager source (Linux), the EXIF rule always applies, whatever the stored setting says.
7. Toggling the setting re-sorts every tab that is in a Date order under the new rule; tabs in another order are untouched.
8. Ties keep the existing tie-breakers (name, then full path).

### Non-Functional Requirements
- No file is opened on the UI thread or per comparison; reads run on pool threads, at most eight at a time, as today.
- The first image is not delayed by date reading.

# Technical Design

### Current Implementation
- `PicView.Core/FileSorting/FileOrdering.cs`: `DateOf(file)` returns `knownDate(file)` when present, else the earlier of creation and last write time (`DateTime.MinValue` when either is missing).
- `PicView.Core/FileSorting/FileDates.cs`: session cache over one `IFileDateSource`, keyed by path and last write time; `ReadAsync` reads in parallel, `Known` feeds `FileOrdering`.
- `PicView.Core.WindowsNT/FileSorting/ShellFileDates.cs`: the only source today (`System.ItemDate`). macOS and Linux have none.
- `PicView.Core/Navigation/TabServices.cs`: `Dates` holds the one `FileDates`; composed in `PicView.Avalonia/StartUp/AppLifecycle.cs` (`ComposeServices`).
- `PicView.Core/ViewModels/TabViewModel.cs`: `OrderingWith` passes `Services.Dates.Known`; `ReadDates` starts the background read and asks `ResortAsync(redate: true)` when `IsSorted` fails; `FollowSettings` subscribes to shared settings.
- `PicView.Avalonia/StartUp/QuickLoad.cs`: builds two `FileOrdering`s at App Start without dates.
- `PicView.Core/Exif/ExifReader.GetDateTaken(IExifProfile)` and `PicView.Core/ImageDecoding/ImageSizeReader.Ping(MagickImage, string)` already exist.

### Key Decisions
- **Reuse the Date field.** The setting selects the rule; nothing changes in menus, settings values or translations (user's choice).
- **Two caches, tab picks.** `TabServices` holds one `FileDates` per source; dates read under one rule never mix with the other and both survive toggles (user's choice).
- **The EXIF source returns the creation time itself when there is no EXIF date.** `FileDates` only caches non-null answers, so returning null for every EXIF-less file would re-ping it on every load.
- **`FileOrdering` gets an explicit fallback rule** for files not read yet, so a folder lists by creation time first and EXIF-less files do not move after the read.
- **"Following" means setting on and `DirectoryOrders.CanFollow`.** A stale `true` on Linux, where the toggle is hidden, must not lock users out of the EXIF rule.
- **ImageMagick ping, not a custom parser.** It covers every format PicView opens (JPEG, HEIC, PNG, WebP, RAW) and matches Image Information.

### Proposed Changes
1. **EXIF source.** `ExifFileDates.DateOf(path)` skips containers (`ImageSizeReader.IsContainer`), pings the file, reads `ExifReader.GetDateTaken(magick.GetExifProfile())`, and converts a found date with `DateTime.SpecifyKind(date, DateTimeKind.Local).ToUniversalTime()`. Any ping failure or missing date yields `File.GetCreationTimeUtc(path)`, mapped to `DateTime.MinValue` for the missing-file sentinel. It returns null only when the creation time itself cannot be read (`IOException`, `UnauthorizedAccessException`).
2. **Fallback rule in `FileOrdering`.** `DateOf` keeps `knownDate` first, then applies the rule: `EarlierOfCreatedAndWritten` (today's code, the default so existing callers and tests are unchanged) or `CreationTime` (reuses `TimeOf(file, SortFilesBy.CreationTime)`). Archive entry comparison is untouched.
3. **Rule selection.** `DateRule.For(orders)` answers whether the file manager's rule applies. `TabViewModel.OrderingWith` uses it to pick `Services.Dates` or `Services.TakenDates` and the matching fallback; `ReadDates` reads into the same cache. A tab without services uses the fallback for the stored setting and no cache.
4. **Composition.** `AppLifecycle.ComposeServices` adds `TakenDates = new FileDates(new ExifFileDates())`. The `TabServices` default stays a source-less `FileDates`, so tests read no real files unless they ask to.
5. **App Start.** The two `FileOrdering`s in `QuickLoad` pass `DateRule.For(core.Services?.Orders).Fallback`, so the first listing already uses the right fallback. `IPlatformSpecificService.GetFiles` is left as is; the tab's post-read `IsSorted` check corrects any difference.
6. **Toggle.** In `TabViewModel.FollowSettings`, a new subscription on `settings.IsFollowingSystemSorting.Skip(1)`: when the iterator's order is `SortFilesBy.Date`, call `ResortAsync(redate: true)` and then `ReadDates()`. It runs after the write-through (`InitializeActionSettings`), as the existing subscriptions do. Turning on still triggers `DirectoryOrders.FollowAllAsync` from `AppLifecycle`; resort requests are already coalesced.
7. **Docs.** New `docs/adr/0052-...md` recording the two rules and why ADR-0051's rejected option now applies when not following; one-line pointers in ADR-0050/0051; update the `SortFilesBy.Date` and `IFileDateSource` doc comments and `GLOSSARY.md` if it defines the Date field.

### Data Models / Contracts
```csharp
// PicView.Core/FileSorting/FileOrdering.cs
public enum DateFallback { EarlierOfCreatedAndWritten, CreationTime }

public sealed class FileOrdering(FileOrder order, Func<string, string, int> compareNames,
    Func<FileInfo, DateTime?>? knownDate = null,
    DateFallback dateFallback = DateFallback.EarlierOfCreatedAndWritten)

// PicView.Core/FileSorting/ExifFileDates.cs
public sealed class ExifFileDates : IFileDateSource
{
    public DateTime? DateOf(string path); // EXIF date taken (UTC), else creation time (UTC)
}

// PicView.Core/FileSorting/DateRule.cs
public readonly record struct DateRule(bool FollowsFileManager)
{
    public static DateRule For(DirectoryOrders? orders); // setting on && orders?.CanFollow == true
    public DateFallback Fallback { get; }                // Earlier... when following, else CreationTime
}

// PicView.Core/Navigation/TabServices.cs
public FileSorting.FileDates TakenDates { get; init; } = new();
```

### File Structure
- Added: `PicView.Core/FileSorting/ExifFileDates.cs`, `PicView.Core/FileSorting/DateRule.cs`
- Added: `PicView.Tests/FileSorting/ExifFileDatesTests.cs`
- Added: `docs/adr/0052-the-date-order-is-the-date-taken-when-not-following.md`
- Modified: `PicView.Core/FileSorting/FileOrdering.cs`, `FileDates.cs` (comments), `SortFilesBy.cs` (comment)
- Modified: `PicView.Core/Navigation/TabServices.cs`, `PicView.Core/ViewModels/TabViewModel.cs`
- Modified: `PicView.Avalonia/StartUp/AppLifecycle.cs`, `PicView.Avalonia/StartUp/QuickLoad.cs`
- Modified: `PicView.Tests/FileSorting/FileOrderingTests.cs`, `PicView.Tests/Navigation/TabOwnershipTests.cs`, `PicView.Tests/Navigation/TestTabServices.cs`

### Architecture Diagram
```mermaid
graph LR
  Set[FollowSystemSorting + CanFollow] --> Rule[DateRule]
  Tab[TabViewModel.OrderingWith / ReadDates] --> Rule
  Rule -->|following| FM[TabServices.Dates]
  Rule -->|not following| EX[TabServices.TakenDates]
  FM --> Shell[ShellFileDates]
  EX --> Exif[ExifFileDates]
  Exif --> Ping[ImageSizeReader.Ping + ExifReader.GetDateTaken]
  Tab --> Ord[FileOrdering knownDate + DateFallback]
```

### Risks
- **Ping cost.** Camera RAW and HEIC ping slower than JPEG; a large folder may take a few seconds to settle. The read is in the background and cached, so only the one re-sort is delayed.
- **macOS and Linux gain a background read** in Date order where none ran before, plus one possible re-sort.
- **Time zones.** EXIF dates carry no zone; treating them as local time is correct for photos taken in the current zone and off by the zone difference otherwise.
- **`DateTime` tag first** (kept by choice) means an edited photo can sort by its edit time.
- **Existing tab tests** in `TabOwnershipTests` ("The Date order takes the dates the file manager shows") assume the file-manager rule with the setting off; they must turn following on with a fake `IFolderOrderSource`, or they will exercise the EXIF path instead.
- A file created, renamed or given a new Date Taken while its folder is browsed is placed by the fallback until the folder is listed again (existing ADR-0051 consequence).

# Testing

### Validation Approach
Build the solution and run the affected xUnit suites from `PicView.Tests` (`dotnet test` filtered to `FileSorting`, `Navigation` and `StartUp`). All checks are automated; no UI run is needed.

### Key Scenarios
- `ExifFileDates.DateOf` on a JPEG written in the test with an EXIF date returns that date converted from local time to UTC.
- `ExifFileDates.DateOf` on an image without EXIF returns the file's creation time (UTC).
- `FileOrdering` with `DateFallback.CreationTime` orders unread files by creation time even when last write time is earlier; the default fallback keeps today's order.
- A tab in Date order with following off reads from `TakenDates` only, re-sorts once after the read, and keeps the shown file.
- A tab in Date order with following on and a fake file manager reads from `Dates` only (existing tests, adapted).
- Toggling the setting while a tab is in Date order re-sorts it under the other rule and starts a read from the other cache.

### Edge Cases
- Non-image or corrupt file, `.b64` / `.livp` container: creation time, no exception.
- Missing file or unset creation time: `DateTime.MinValue`, sorted before dated files.
- Setting on but no file manager source (`CanFollow` false): EXIF rule applies.
- Toggling while a tab is in a non-Date order: no re-sort, no read.
- Extraction folder of an archive: no EXIF read; pages keep entry order.
- Second tab on a folder already read: no second re-sort.

### Test Changes
- Add `PicView.Tests/FileSorting/ExifFileDatesTests.cs`.
- Extend `FileOrderingTests.cs` with the creation-time fallback cases.
- In `TabOwnershipTests.cs`: adapt the existing Date-order region to run with following on, and add EXIF-rule and toggle tests using a fake `IFileDateSource` as `TakenDates`.
- Extend `TestTabServices.cs` (and `ComposeServices` helpers) with a `takenDates` parameter.

# Delivery Steps

### ✓ Step 1: Add the EXIF date source and the creation-time fallback in Core
`PicView.Core` can answer a file's EXIF date taken with a creation-time fallback, and `FileOrdering` can sort unread files by creation time.

- Add `PicView.Core/FileSorting/ExifFileDates.cs` implementing `IFileDateSource`:
  - Skip containers via `ImageSizeReader.IsContainer`.
  - Ping with `ImageSizeReader.Ping` and read `ExifReader.GetDateTaken(magick.GetExifProfile())` (unchanged tag order).
  - Convert a found date from local time to UTC.
  - On no date or any ping failure, return the creation time in UTC (`DateTime.MinValue` when unset); return null only when file times cannot be read.
- In `FileOrdering.cs`, add the `DateFallback` enum and the optional `dateFallback` constructor parameter (default `EarlierOfCreatedAndWritten`), and branch on it in `DateOf` after `knownDate`.
- Update the doc comments on `SortFilesBy.Date`, `IFileDateSource` and `FileDates` to describe both rules.
- Add `PicView.Tests/FileSorting/ExifFileDatesTests.cs` (EXIF date, no EXIF, non-image, container, missing file).
- Extend `FileOrderingTests.cs` with creation-time fallback cases and confirm the default is unchanged.
- Run the `FileSorting` tests.

### ✓ Step 2: Pick the date rule from Follow System Sorting in tabs and at App Start
With following off, a Date-ordered tab lists by creation time and re-sorts by EXIF date taken; with following on it behaves as before.

- Add `PicView.Core/FileSorting/DateRule.cs` with `DateRule.For(DirectoryOrders?)` (setting on and `CanFollow`) and its `Fallback`.
- Add `TakenDates` to `TabServices` (source-less by default) and compose it with `new FileDates(new ExifFileDates())` in `AppLifecycle.ComposeServices`.
- In `TabViewModel`:
  - `OrderingWith` selects `Services.Dates` or `Services.TakenDates` and the matching `DateFallback` through `DateRule`.
  - `ReadDates` reads into the same selected cache; the extraction-folder guard stays.
- In `QuickLoad.cs`, pass the rule's fallback to both `FileOrdering` constructions.
- Extend `TestTabServices.cs` and the `ComposeServices` test helpers with a `takenDates` parameter.
- In `TabOwnershipTests.cs`, run the existing Date-order region with following on and a fake `IFolderOrderSource`, and add tests that with following off only `TakenDates` is asked, the list re-sorts once, and the shown file is kept; add the `CanFollow` false case.
- Run the `Navigation` and `StartUp` tests.

### ✓ Step 3: Re-sort Date-ordered tabs when the setting is toggled, and record the decision
Toggling Follow System Sorting moves every Date-ordered tab to the other date rule, and the change is documented.

- In `TabViewModel.FollowSettings`, subscribe to `settings.IsFollowingSystemSorting.Skip(1)`: when the iterator's order is `SortFilesBy.Date`, call `ResortAsync(redate: true)` and then `ReadDates()`; add the subscription to the combined disposable.
- Add tests in `TabOwnershipTests.cs`: toggling off and on re-sorts a Date-ordered tab under the other rule and reads from the other cache; a tab in another order is neither re-sorted nor read.
- Write `docs/adr/0052-the-date-order-is-the-date-taken-when-not-following.md` (rule, fallback, tag order, time-zone handling, `CanFollow` gate, consequences, what was tested).
- Add one-line pointers to it in ADR-0050 and ADR-0051, and update `GLOSSARY.md` if it defines the Date field.
- Run the full `PicView.Tests` suite.