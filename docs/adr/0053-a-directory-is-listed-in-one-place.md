# A Directory Is Listed in One Place

Every listing of a directory in its **File Order** goes through one module, `DirectoryListing` (`PicView.Core/FileSorting`), and gives one **Listing**: the files, the ordering they are in, the directory they were listed from, whether its subfolders' files are among them, and the order taken from the file manager, if one was. A tab's Load, App Start before the first image shows (`QuickLoad`, for an opened folder and for Side-by-Side) and Batch Resize all list through it, so a directory is listed the same way wherever it is listed.

Its interface is small. `AroundAsync(file, root, reuse)` lists the files around a file: those of the root when the file is inside it, by path, and among its files, else those of the file's own folder. `FolderAsync(folder, reuse)` lists an opened folder. `OrderingFor(directory)` is the ordering a directory lists with now, which the tab's `CurrentOrdering` asks for, to sort and insert between listings, and `DatesInEffect` is the date cache the Date rule picks, which the tab's background read fills. Behind them sits what was copied before: asking the file manager (ADR-0050), taking another tab's Listing while it is current (ADR-0049), the root rule, and the ordering made from the directory's File Order, the platform's name comparison, the Date rule and the dates read (ADR-0051, ADR-0052). `ListingReuse` says whether another tab's Listing may be taken and which tab asks: a relist reads the disk, a tab's Load leaves its own Listing out, and App Start and Batch Resize take any.

`TabServices.DirectoryListing` makes one from the services each time it is read. It holds no state, so a copy of the services made with `with` lists with its own parts. `CoreViewModel.DirectoryListing` gives the same, or one with the Default File Order and no dates before the services are composed. The module moves no work off the caller's thread: the Load already runs off it, and QuickLoad and Batch Resize run it on the thread pool. `LoadOptions.Listing` carries a caller's Listing to the Load in place of four fields (`Files`, `ListedWith`, `ListedDirectory`, `FollowedOrder`), and `IPlatformSpecificService.GetFiles`, three identical adapters and eight fakes, is gone: the platform gives only its name comparison.

Before this, the tab's ordering was internal to Core, so QuickLoad and Batch Resize, in PicView.Avalonia, wrote their own, and the copies drifted. QuickLoad's Side-by-Side copy listed the remembered start-up directory without the Load's root guard. With `SourceOpener.GetStartUpDirectory` matching by substring, a last file in `Photos 2023` with `Photos` remembered opened beside `Photos`'s first image, the tab took `Photos` as its Listed Directory, and the file's model was cached under another file's path. The copies also sorted without the dates read and, at App Start, with the wrong date fallback, so the tab sorted again once its dates were read, and Batch Resize listed a Date order differently from the tab. `GetStartUpDirectory` now matches by path too, through `DirectoryListing.IsInside`.

## App Start stays as fast

ADR-0005 shows the window and the image before navigation, so opening feels fast. The module keeps that order and cost. QuickLoad lists at the same two points as before, a single image still lists after it shows, and the module adds no disk or shell work but one: a second read of the file's own folder when the remembered start-up directory's listing lacks the file, the case that showed the wrong pair before. The reuse check finds no tab at App Start, and no date has been read yet, so both cost a lookup. `StartUpListingBenchmark` (`PicView.Benchmarks`) measures QuickLoad's old copy against the module on a folder of 100 and of 2,700 files; see Consequences.

## Considered Options

- **Make the tab's ordering public and delete `GetFiles`.** It fixes the fallback and the dates, but not the root guard, nor the copies of following and of reuse, which would drift again.
- **A static function given the parts on each call.** Every caller would put together `DirectoryOrders`, both `FileDates`, the comparison and the watcher, which is the copy this removes.
- **Keep the reuse in `TabLoad`.** Only the Load reused, so the follow-then-list steps would stay written twice, and Batch Resize could not take a tab's Listing.
- **Batch Resize lists in the directory's order without asking the file manager.** Ruben chose one rule everywhere.
- **The module runs its work on the thread pool itself.** Every Load and relist, which already run off the window's thread, would hop threads for nothing; callers know their thread.
- **Keep one `DirectoryListing` on `TabServices`.** A record's `with` copies its fields, so a test's copy with other `Orders` or `Dates` would list with the old ones.

## Consequences

- App Start lists as fast as before. `StartUpListingBenchmark` on an M-series Mac, short run: 247 µs for QuickLoad's old copy and 248 µs through the module for 100 files, 7.9 ms and 7.0 ms for 2,700 files, both within the run's error, with about 0.2 KB more allocated through the module.
- A new caller lists a directory with one call and gets the Listing a tab would.
- Batch Resize follows the file manager with Follow System Sorting on, takes a tab's Listing and sorts by the dates read. Its file list fills while its window opens, since listing may wait on the file manager: `BatchResizeViewModel.Prefill` is `PrefillAsync`, and its listing delegate is asynchronous.
- App Start's folder and Side-by-Side listings sort by the dates read so far, with the Date rule's fallback, so the tab no longer corrects them after its read.
- QuickLoad's listing is covered: `AppLifecycleTests` opens, Side-by-Side, the last file in a folder named like the remembered start-up directory.
- Tested with `DirectoryListingTests` on temp folders, with a fake file manager and fake date source: the Default File Order, the root rule both ways and the folder named like the root, following and not, and the dates taken under the Date rule. The reuse is tested through the Load (`TabLoadTests`, `TabOwnershipTests`). The Windows and Linux apps were built, not run.
- Supersedes in part ADR-0050 (where the Load asks, and QuickLoad's untested asks), ADR-0051 (App Start's ordering without dates) and ADR-0052 (the tab's `OrderingWith`, and the `GetFiles` consequence).
