# Global Settings Are Made After the First Image Renders

The one `GlobalSettingsViewModel` is no longer made with the `CoreViewModel` at App Start. Core holds one stable, process-scoped `GlobalSettingsAccess` instead, handed to every Main Window through its view model and to every tab through `TabServices`. Reading its `Current` (null until activated), `IsActive` or one of its read-only scalars never makes anything. Before activation the scalars read the settings record. These are the values the first window needs: Side-by-Side direction, fade buttons, file history, full path in the title, subdirectories, following system sorting, taskbar progress, Screen Margin (with the negative replacement of 45) and the three config-location flags. After activation they read the published bindables and announce each change, so a one-way binding such as `ParentWindowContext.AppSettings.IsSideBySideRightToLeft` follows without rebuilding a DataContext.

`Activate()` is idempotent and safe from any thread. It makes the settings from the current record, copies `Orders.CanFollow`, starts `InitializeActionSettings()`, subscribes to the language changes App Start handed over and rephrases at once (the language event does not replay), then publishes the instance and runs every waiting `WhenActive` registration exactly once. A registration made while activation runs, as from a worker creating a tab's iterator, is neither missed nor run twice. Each follower keeps `Skip(1)`, so publishing causes no save, relist, watch restart, fit or permission prompt.

`AppLifecycle` owns when activation happens, through `FirstFrameActivation`. It is armed before any source opens. The foreground `ImageViewer`'s main image reports each successful draw while armed: a `PicBox` draw, or for an animation the compositor handler's first drawn frame, marshalled to the UI thread. The first report from the active tab's real image in a visible Main Window, with nonzero bounds, waits for the composition batch's `Rendered` task and then activates on the UI thread, after checking the candidate again. A start that ends in the start-up menu, a failure or no image activates once that state has rendered (`Settle`, called when the start's open completes in any way and when the menu is shown). A Last Session's background tabs never activate. App Shutdown disarms, and an association-only invocation never arms.

## Explicit demand activates early

Waiting strictly for the frame could delay a requested settings operation indefinitely, during a slow download or while minimized. So an explicit user demand activates the settings first: toggling a global setting (`ToggleHelper`, `FunctionsMapper`), changing the config location, opening Settings or Keybindings, and starting a crop. Activation then attaches every follower before the toggle lands, so a toggle made before the first frame is neither lost nor doubled. A timer, a menu that is merely shown or an ordinary binding never activates.

## Considered Options

- **`Lazy<GlobalSettingsViewModel>` behind the existing getter.** Service composition or the first window would evaluate it.
- **Pass null until ready.** `DropDownMenuViewModel` and `TabTitles` substitute a constant and never reconnect.
- **Defer early toggles in their handlers until the frame.** Strict ordering, but an indefinite wait during a slow decode. Rejected in favor of explicit demand activating early.
- **Activate on window `Opened` or dispatcher idle.** The shell can still be blank during a slow decode, so neither proves an image was shown.

## Consequences

- No `GlobalSettingsViewModel` constructor, write-through or follower runs on the first-image path. The tab no longer calls `InitializeActionSettings()`; it follows its window's settings at once and the global ones through `WhenActive`.
- Settings-only screens bind to `CoreViewModel.GlobalSettings` or `MainWindowViewModel.GlobalSettings`. Both read `AppSettings.Current` and are null until activated, so each such screen activates before it is made.
- A new option shown only in an editor adds nothing to `GlobalSettingsAccess`. A setting that changes the first pixels, size, title or input gets a record-backed scalar, and a test shows the first frame reflects the saved value.
- Supersedes ADR-0034's "App Start calls it once the first Main Window is opened" and "A tab calls `InitializeActionSettings()` before it follows". The write-throughs start at activation, and a change made before activation through any path other than explicit demand still writes nothing. `InitializeExtraSettings()` keeps its callers.
- Supersedes ADR-0020's "made eagerly over the loaded record" and the handing of the concrete view model through `TabServices`.
- Keeps ADR-0005's window-first order and ADR-0007's process ownership. Keeps ADR-0014's and ADR-0019's ownership of display and loading, and the per-window boundaries of ADR-0038, ADR-0040 and ADR-0041.
- Not yet measured: whole-application startup before and after this change, and the cost of the extra composition batch commit.
