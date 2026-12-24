# App Settings Have One Write Path

Every **App Setting** the user can change takes one path: the setting publishes its change, its write-through writes the settings record, and one shared, coalesced save follows. This extends ADR-0020, which gave that path to the settings a menu toggles, to the rest.

The 24 settings only the Settings window changes, and nothing else follows, move from `SettingsViewModel` to `GlobalSettingsViewModel.Extra`, one object that is null until `InitializeExtraSettings()` makes it and starts its write-throughs. They cost nothing before that, as when they were on `SettingsViewModel`, which is null until the Settings window is first opened. `SettingsViewModel` keeps the window's navigation, search and commands. The 13 settings `InitializeExtraSettings()` already started stay where they are; every Main Window follows four of them (fade buttons, Screen Margin, Side-by-Side direction and titlebar style) from activation on, so those cannot be null.

The setting is the one writer of its stored value. That includes the theme, the color theme, the backdrop and the language: `ThemeManager` applies what the record says, `LanguageService` loads the language it is given, and neither writes the record. `SettingsViewModel` follows these four and the image scaling, and calls the service that applies each. A change of the image scaling reaches the viewer of every tab in every Main Window, and both images of a Side-by-Side pair.

One `CoalescedSave`, made with the `CoreViewModel`, is handed to the global settings, the gallery settings, `DirectoryOrders` and the toolbar. A sort that changes the Default File Order and an edit of the toolbar write the record themselves and ask it for a save, so a sort before the first image saves without making the settings (ADR-0057).

Before this, only the global and the gallery settings were saved at once. `SettingsViewModel` compared 20 bindables every frame from the first time the Settings window opened until PicView exited, and that first opening started eight saves of values nobody had changed. Thirteen of its settings, the color theme and the language were saved when the window closed. The Default File Order and the toolbar layout waited for another save or for App Shutdown.

## Outside the path

- The config location, which moves files and can fail, keeps `SetConfigLocationAsync`.
- What App Start works out for itself is not a change by the user: the system theme and accent, the first language, and the replacement of a negative Screen Margin. It writes the record and starts no save.
- The settings with no place in PicView's interface are only read: the file count that hides the gallery, the two preload counts and the print preview.
- Window Settings are stored when their window closes (ADR-0038).

## Considered Options

- **Leave the settings on `SettingsViewModel`** and share only the write and the save. It does not exist until the Settings window is opened, so the place of a setting would depend on which window edits it.
- **Make the 24 with the global settings.** Every viewer could follow the image scaling itself, but 24 bindables and their subscriptions would be made at every launch for a window most launches never open.
- **24 nullable properties** in place of one nullable object. Every reader would check each of them for null.
- **Save half a second after the last change**, so dragging a slider saves once. The save would have to be flushed at App Shutdown, and a late one could write back the file Reset Settings just deleted. A drag costs a few small writes, since at most one save runs and one waits.
- **A static save on `SettingsManager`.** Nothing would have to be handed over, but every test that sorts or edits the toolbar would write a file.

## Consequences

- Opening the Settings window writes nothing and starts no save, and closing it saves only its own placement.
- One exception stays as it was: a value edited by hand past the end of its slider is pulled to the slider's limit when the window opens. That is a change, so it is stored and saved.
- A drop-down with no selection stores nothing, and neither does its last choice when it comes back.
- A new setting that only the Settings window changes is one bindable and one write-through on `Extra`. One an Action can change, or a Main Window follows, is on `GlobalSettingsViewModel` (ADR-0034), as avoiding zooming out is, which the Compare Bar follows for its Zoom Out button.
- `Extra` also exists once a crop or the keybindings view has called `InitializeExtraSettings()`. A screen that binds to it calls that before it is made, since `Extra` does not announce that it was set.
- The controls bound to `Extra` bind two-way, because no Action writes those settings.
- Picking another theme stops following the system theme, and picking a color stops matching the system accent, even when it is the color already shown.
- Turning on unrestricted panning still turns off navigating by clicking and avoiding zooming out, and turning it off does not bring them back. It is written after them, so no save holds it together with one of them.
- App Shutdown waits for the shared save to finish before it resets the settings or exits.
- A test fails when an App Setting is assigned outside the files that may write the record, as `WindowSettingRecordReadsTests` does for reads of Window Settings.
- The toolbar layout is saved at once but not followed: a second Main Window still shows its own until it is made again, and its next edit still overwrites the first window's.
