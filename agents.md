# PicView Development Guidelines

## Build & Configuration

- **Solution**: `PicView.slnx` in the `src/` root.
- **Target framework**: `net11.0` (with `net11.0-windows10.0.22621` for Win32 project). Language version set to `preview`.
- **Platforms**: `x64` and `arm64` only — all projects specify `<Platforms>x64;arm64</Platforms>`.
- **AOT**: The project is configured for Native AOT (`PublishAot`, `Trimming=full`, `IsAotCompatible`). Keep code AOT-compatible (no reflection-heavy patterns).
- **Directory.Build.props** (solution root) sets shared properties: `Nullable=enable`, and version info.
- **Linux**: supported on X11 and Wayland. [docs/linux.md](docs/linux.md) has the packages, what they need and what differs on Wayland. `PicView.Avalonia.Linux` cannot be referenced by the tests, so logic that needs a test goes in `PicView.Core.Linux` or the shared projects.

### Building the test project only (recommended on Windows)

```powershell
cd src
dotnet build PicView.Tests\PicView.Tests.csproj
```

## Testing

### Framework & Setup

- **Framework**: xUnit.v3 with `Microsoft.NET.Test.Sdk`.
- **Avalonia UI tests**: `Avalonia.Headless.XUnit` is available for tests that need the Avalonia rendering pipeline.
- **Test project**: `PicView.Tests/PicView.Tests.csproj` — references `PicView.Core` and `PicView.Avalonia`.
- **Global usings** (`GlobalUsings.cs`): `xunit.v3`, `SettingsManager` (static), `System.Collections.Generic`, `System`.
- **InternalsVisibleTo**: `PicView.Core` exposes internals to `PicView.Tests`.

### Running Tests
Run all tests:

```powershell
cd src
dotnet test PicView.Tests\PicView.Tests.csproj
```

Run a specific test by fully qualified name:

```powershell
dotnet test PicView.Tests\PicView.Tests.csproj --filter "FullyQualifiedName=PicView.Tests.FileFunctionTest.TestTemporaryFiles"
```

Run tests in a specific class:

```powershell
dotnet test PicView.Tests\PicView.Tests.csproj --filter "FullyQualifiedName~PicView.Tests.Navigation.SharedImageCacheTests"
```

Run the input allocation tests in Release. A Debug build makes every async state machine a class that allocates, so they skip themselves there (`-p:Optimize=true` does not help, since an incremental build does not recompile for it):

```powershell
dotnet test PicView.Tests\PicView.Tests.csproj -c Release --filter "FullyQualifiedName~PicView.Tests.Input.InputAllocationTests"
```

Tests that use Debug-only members (such as `UpdateManager.ForceUpdate`) go inside `#if DEBUG`, so the test project still builds in Release. 

Methods that are only used in Unit tests go inside `#if DEBUG`, so the Release build is unaffected.

### Adding New Tests

1. Create a `.cs` file in `PicView.Tests/` (or a subdirectory for organization, e.g., `Navigation/`).
2. Use file-scoped namespace `PicView.Tests` (or `PicView.Tests.SubFolder`).
3. No need to import `Xunit` — it's in `GlobalUsings.cs`.
4. Use `[Fact]` for simple tests, `[Theory]` with `[InlineData]` for parameterized tests.
5. If settings are needed, call `SetDefaults()` in the constructor.

Example test:

```csharp
using PicView.Core.FileHandling;

namespace PicView.Tests;

public class TempFileTests
{
    [Fact]
    public void TempDirectory_CreateAndDelete_ShouldSucceed()
    {
        var created = TempFileHelper.CreateTempDirectory();
        Assert.True(created);
        Assert.True(Directory.Exists(TempFileHelper.TempFilePath));

        var path = TempFileHelper.TempFilePath;
        TempFileHelper.DeleteTempFiles();
        Assert.False(Directory.Exists(path));
    }
}
```

## Code Style
For coding conventions and best practices or code-reviews, refer to `docs/CodeStyle.md`.

## Project Structure

| Project | Purpose                                                                                                                        |
|--|--------------------------------------------------------------------------------------------------------------------------------|
| `PicView.Core`            | Platform-independent core logic (navigation, config, file handling, image models).                         |
| `PicView.Avalonia`        | Shared Avalonia UI layer (views, controls, themes).                                                                            |
| `PicView.Avalonia.Win32`  | Windows-specific UI and platform services.                                                                                     |
| `PicView.Avalonia.Linux`  | Linux-specific UI and platform services.                                                                                       |
| `PicView.Avalonia.MacOS`  | macOS-specific UI.                                                                                                             |
| `PicView.Core.WindowsNT`  | Windows-specific core utilities.                                                                                               |
| `PicView.Core.Linux`      | Linux-specific core utilities.                                                                                                 |
| `PicView.Core.MacOS`      | macOS-specific core utilities.                                                                                                 |
| `PicView.Benchmarks`      | BenchmarkDotNet performance benchmarks.                                                                                        |
| `PicView.Tests`           | xUnit.v3 test project.                                                                                                         |

### Where things live in `PicView.Avalonia`

Each `.axaml` view goes under `Views/` and each style under `PicViewTheme/`; the namespace follows the folder.

| Folder                  | Holds                                                                                                                                                          |
|-------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Views/Main`            | Top-level views: `MainView` (the main window's content) and the views each platform's tool windows host (`SettingsView`, `AboutView`, `EffectsView`, ...).    |
| `Views/Components`      | The main components the main window is built from: `CustomTitleBar`, `ImageViewer`, `NavigableView`, `BottomBar`, `HoverBar`, `ComparisonViewer`, ... |
| `Views/Config`          | The settings pages inside `SettingsView`.                                                                                                                      |
| `Views/Gallery`         | `GalleryView` and its item views.                                                                                                                              |
| `Views/Menu`            | Menus such as the `MainMenu` and the `DropDownMenu` as well as the context menus. |
| `Views/UC/Interactable` | Smaller interactive pieces: list items, date/time pickers, `CropControl`, `TitleTextBox`, `EditableTitlebar`.                                                  |
| `Views/UC/Decorations`  | Visuals with no input of their own: icons, `SpinWaiter`, tooltips, the drag-and-drop overlay.                                                                  |
| `Views/UC/Buttons`      | Toolbar buttons and window caption buttons.                                                                                                                    |
| `Views/UC/PopUps`       | Dialogs built on `AnimatedPopUp`.                                                                                                                              |
| `Views/UC/Previews`     | Preview buttons that show what a setting's option looks like, grouped by category (the gallery's so far). |
| `CustomControls`        | C#-only controls (`Control`, `Panel` and templated-control subclasses) and the types that only serve them (event args, gallery placement). A templated control's look is its `ControlTheme` in `PicViewTheme/Controls`. |
| `PicViewTheme`          | The custom theme: `Controls/` holds one `ControlTheme` per control, built-in or custom, merged in `AllControls.axaml`; `ResourceDictionaries/` holds colors and sizes. |

The other folders are named by feature (`Crop`, `Gallery`, `Input`, `Navigation`, ...) and hold that feature's logic. `Controllers` holds logic split out of one view, named after it (`BottomBarController`).

A new toolbar button is one entry in `PicView.Core/Config/ToolbarButtonCatalog.cs`. Its id is saved in users' layouts, so it never changes once released.

In the platform projects (`PicView.Avalonia.Win32`, `.MacOS`, `.Linux`), `Views/` holds the platform's main window, one `<Name>Window` per view in `Views/Main` and the platform's own views; `WindowImpl/` holds the `IWindowProvider` and `IWindowModeAdapter` implementations.

Moving a view changes its namespace, its `x:Class` and every `xmlns` that points at it, together. Theme files are included by path from `PicViewTheme/AllControls.axaml`, so moving one changes its include too. The `DependentUpon` entries in the `.csproj` only nest files in the IDE, so the build never needs them.

### Domain docs

Single-context layout (`GLOSSARY.md` and `docs/adr/`). See `docs/agents/domain.md`.
