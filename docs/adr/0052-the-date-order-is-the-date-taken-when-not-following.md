# The Date Order Is the Date Taken When Not Following

The Date field of a **File Order** has two rules, and **Follow System Sorting** (ADR-0050) chooses between them. While following, a file's date is the one the file manager shows for it (ADR-0051), unchanged. While not following, it is PicView's own: the EXIF date taken of the file, and for a file with none, its creation time. So a photo copied or saved again sits where it was shot, and a screenshot or a download where it was made.

`DateRule` (`PicView.Core/FileSorting`) says which rule is in effect: `DateRule.For(orders)` follows the file manager when the setting is on and the platform has one to ask (`DirectoryOrders.CanFollow`). On Linux, which has none and hides the setting, the EXIF rule applies whatever the settings file says, so a stored `true` cannot leave Date without dates taken there.

`ExifFileDates` is the source of the EXIF rule, an `IFileDateSource` like the shell's. It pings the file with ImageMagick (`ImageSizeReader.Ping`), which reads the metadata and decodes no pixels, and takes `ExifReader.GetDateTaken` of its EXIF profile: the `DateTime` tag, then `DateTimeOriginal`, then `DateTimeDigitized`, the same value Image Information shows as Date Taken. EXIF carries no time zone, so the value is taken as local time and turned into UTC, which puts it on one timeline with the creation time. A file with no EXIF date, a date that cannot be parsed, or that is no image at all, and a container (`.b64`, `.livp`), which is not pinged, answer their creation time; a missing file answers `DateTime.MinValue` and goes before every dated file. Only a file whose times cannot be read has no answer.

The two rules keep their dates apart: `TabServices.Dates` holds those read from the file manager and `TabServices.TakenDates` those read from EXIF, each a `FileDates` for the whole application (ADR-0051). The tab's `OrderingWith` gives each ordering the cache of the rule in effect, and `ReadDates` reads into the same one, so a date read under one rule is never sorted by under the other, and both survive a toggle.

A folder is listed before its dates are read, so `FileOrdering` is told what a file without a read date takes (`DateFallback`): the earlier of creation and last write time while following, as before, and the creation time alone while not. A file with no EXIF date therefore does not move when the read ends. App Start's orderings (`QuickLoad`) are given the same fallback.

Toggling the setting changes the rule, so each tab follows `GlobalSettingsViewModel.IsFollowingSystemSorting` (`TabViewModel.FollowSettings`): a tab whose files are in a Date order sorts them again with the dates known under the new rule (`ResortAsync(redate: true)`) and then reads those not yet read. A tab in another order does nothing.

## Considered Options

- **A sort field of its own, "Date taken".** Date would stay the file manager's date everywhere. It needs a field, an Action, three menu items and a translation, and leaves two date entries that differ only on a file with EXIF. Ruben chose to reuse Date.
- **`DateTimeOriginal` first, and never `DateTime`.** Editors rewrite `DateTime` on save, so an edited photo sorts by its edit. The sort would then disagree with the Date Taken that Image Information shows for the same file; Ruben chose to keep them the same.
- **One `FileDates` that switches source with the setting.** The tab would not choose. The cache would have to be cleared or keyed by rule on every toggle, and read again after it.
- **Answer null for a file with no EXIF date and let the ordering fall back.** `FileDates` keeps only the dates it was given, so every such file would be pinged again at each Load of its folder.
- **A parser of PicView's own for the EXIF date.** It could read a few kilobytes of a JPEG and nothing else. ImageMagick's ping covers every format PicView opens, HEIC and camera RAW included, and is what Image Information reads through.
- **ADR-0051's rejected option**, reading the date taken with PicView's own reader, was rejected for copying Explorer's rule. Here it is not a copy of anything: not following is PicView's own rule, and it is the same on every platform.

## Consequences

- macOS and Linux, which read no dates before, now read them in the background in a Date order while not following, and may sort once more after the list shows.
- A ping costs more than the shell's read for some formats, camera RAW and HEIC most; a large folder of them takes longer to settle. The first image does not wait, and the dates are kept for the session and read again only for a file written since (ADR-0051).
- A photo taken in another time zone is off by the difference between that zone and the computer's, against files placed by creation time.
- With `DateTime` first, a photo an editor saved again can sort by when it was edited.
- A toggle always publishes one Listed change for a tab in a Date order, though its files may not move, and another when the read that follows changes their order.
- Turning following on also takes the file manager's order for every listed folder (ADR-0050), which may leave the Date order altogether; the re-sorts are coalesced.
- A file created or renamed while its folder is browsed is placed by the fallback until the folder is listed again, as in ADR-0051.
- An archive's pages are not read under either rule (ADR-0051).
- `IPlatformSpecificService.GetFiles` lists with the default fallback where App Start uses it for Side-by-Side; the tab's check after the read corrects a difference.
- Tested with `ExifFileDatesTests`, on JPEGs written in the test with and without an EXIF date, a file that is no image, a container and a missing file; `FileOrderingTests` for the creation-time fallback; and `TabOwnershipTests` with fake sources for both rules: which cache is asked while following and not, the setting on with no file manager, and the toggle in a Date order and in another. HEIC, camera RAW and a large real folder were not timed, and macOS and Linux were not run.
- Superseded in part by ADR-0053: the ordering and the cache of the rule in effect are `DirectoryListing.OrderingFor` and `DatesInEffect`, not the tab's `OrderingWith`, and `IPlatformSpecificService.GetFiles` is gone, so App Start's Side-by-Side listing has the rule's fallback and the dates read.
- Since the tab's side of the File Order has its own part, `TabFileOrder`, reached as `tab.Order` beside `tab.Load` and `tab.Archives`: the Date rule's follower is `TabFileOrder.FollowDateRule`, which `TabViewModel.FollowSettings` starts and the tab's close ends, and the Date rule's tests are in `TabFileOrderTests` (were in `TabOwnershipTests`).
