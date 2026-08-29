# Browser Extensions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement full-featured Chromium browser extensions support in Glance Browser with Web Store installation, CRX unpacker, toolbar action bar, and extension popups.

**Architecture:** A centralized `ExtensionService` managing native WebView2 extensions (`CoreWebView2Profile.AddBrowserExtensionAsync()`), an embedded `CrxExtractor` for unpacking `.crx` / `.zip` files, and an Apple-grade dark flyout/popup host in `MainWindow`.

**Tech Stack:** C# .NET 10.0, WPF, Microsoft.Web.WebView2, System.IO.Compression, System.Text.Json.

**Spec:** `docs/superpowers/specs/2026-08-29-browser-extensions-design.md`

## Global Constraints

- **Platform:** Windows 10 (1607+) / Windows 11 x64.
- **Visual Design:** Strict Apple-grade monochrome black (`#09090C`), zinc (`#141418`, `#20202C`), and white (`#FFFFFF`).
- **Data Isolation:** Extension files stored locally in `%LocalAppData%\Glance\Extensions\`.
- **Zero Placeholders:** Complete functional implementation.

---

### Task 1: `ExtensionModel` and `CrxExtractor`

**Files:**
- Create: `src/Glance/Models/ExtensionModel.cs`
- Create: `src/Glance/Helpers/CrxExtractor.cs`

**Interfaces:**
- Produces:
  - `class ExtensionModel { string Id; string Name; string Version; string Description; string IconPath; string PopupPath; bool IsEnabled; bool IsPinned; string InstallDirectory; }`
  - `class CrxExtractor { static Task<ExtensionModel> ExtractAndParseAsync(string crxOrZipPath, string targetDirectory); }`

- [ ] **Step 1: Create `ExtensionModel.cs`**
Create `src/Glance/Models/ExtensionModel.cs` with full properties for metadata, icon paths, popup paths, enabled status, and pinned status.

- [ ] **Step 2: Create `CrxExtractor.cs`**
Create `src/Glance/Helpers/CrxExtractor.cs` supporting CRX2 header stripping, CRX3 header stripping, ZIP extraction, and `manifest.json` parsing.

- [ ] **Step 3: Test and build project**
Run `dotnet build src/Glance/Glance.csproj` to verify no compilation errors.

- [ ] **Step 4: Commit**
`git add src/Glance/Models/ExtensionModel.cs src/Glance/Helpers/CrxExtractor.cs`  
`git commit -m "feat(extensions): add ExtensionModel and CrxExtractor helper"`

---

### Task 2: `ExtensionService` Integration

**Files:**
- Create: `src/Glance/Services/ExtensionService.cs`
- Modify: `src/Glance/Services/LocalStorageService.cs`

**Interfaces:**
- Consumes: `ExtensionModel`, `CrxExtractor`, `LocalStorageService`
- Produces:
  - `class ExtensionService { ObservableCollection<ExtensionModel> Extensions; ObservableCollection<ExtensionModel> PinnedExtensions; Task InitializeAsync(CoreWebView2Profile profile); Task<ExtensionModel?> InstallFromCrxAsync(string path); Task<ExtensionModel?> InstallFromFolderAsync(string folderPath); Task<ExtensionModel?> InstallFromWebStoreUrlAsync(string webStoreUrl); Task ToggleExtensionAsync(string id, bool isEnabled); Task RemoveExtensionAsync(string id); Task TogglePinExtensionAsync(string id); }`

- [ ] **Step 1: Add Extension State Persistence in `LocalStorageService.cs`**
Add methods to save/load list of installed extension IDs and pinned IDs.

- [ ] **Step 2: Create `ExtensionService.cs`**
Implement WebView2 extension profile initialization, dynamic CRX download from Google CDN by extension ID, folder extraction, and lifecycle methods (`AddBrowserExtensionAsync`, `RemoveAsync`, `Enable`).

- [ ] **Step 3: Build and verify**
Run `dotnet build src/Glance/Glance.csproj`.

- [ ] **Step 4: Commit**
`git add src/Glance/Services/ExtensionService.cs src/Glance/Services/LocalStorageService.cs`  
`git commit -m "feat(extensions): implement ExtensionService with WebView2 profile integration"`

---

### Task 3: Extensions Toolbar Action Bar & Flyout UI in `MainWindow`

**Files:**
- Modify: `src/Glance/MainWindow.xaml`
- Modify: `src/Glance/MainWindow.xaml.cs`

**Interfaces:**
- Consumes: `ExtensionService`, `ExtensionModel`

- [ ] **Step 1: Update `MainWindow.xaml` with Extensions Button and Flyout**
Add `PinnedExtensionsBar` (horizontal stack of extension action icons), `ExtensionsBtn` (puzzle/extension icon), and `ExtensionsFlyout` (Apple-styled dark popup with extension toggles, pin buttons, remove buttons, and Web Store launcher).

- [ ] **Step 2: Implement UI Handlers in `MainWindow.xaml.cs`**
Wire up `InitializeExtensions()`, toggle extension handlers, pin/unpin handlers, file picker for `.crx` / unpacked folders, and Web Store navigation.

- [ ] **Step 3: Build and test UI**
Run `dotnet build src/Glance/Glance.csproj` and run Glance to verify the Extensions button and Flyout appear cleanly.

- [ ] **Step 4: Commit**
`git add src/Glance/MainWindow.xaml src/Glance/MainWindow.xaml.cs`  
`git commit -m "feat(extensions): add extensions toolbar action bar and flyout UI"`

---

### Task 4: Native Extension Action Popups

**Files:**
- Modify: `src/Glance/MainWindow.xaml`
- Modify: `src/Glance/MainWindow.xaml.cs`

**Interfaces:**
- Consumes: `ExtensionModel`, `CoreWebView2Environment`

- [ ] **Step 1: Add `ExtensionPopupHost` in `MainWindow.xaml`**
Add an Apple dark `Popup` containing a dedicated `WebView2` element for rendering `chrome-extension://<id>/<popup_path>`.

- [ ] **Step 2: Implement `OpenExtensionPopup(ExtensionModel ext, UIElement anchor)`**
Handle clicking on a pinned extension icon to dynamically navigate the popup WebView2 to the extension's `default_popup` URL, auto-size the popup, and display it anchored to the clicked icon.

- [ ] **Step 3: Build and test**
Run `dotnet build src/Glance/Glance.csproj`.

- [ ] **Step 4: Commit**
`git add src/Glance/MainWindow.xaml src/Glance/MainWindow.xaml.cs`  
`git commit -m "feat(extensions): implement native extension action popups"`

---

### Task 5: Chrome Web Store Download Interception & End-to-End Verification

**Files:**
- Modify: `src/Glance/MainWindow.xaml.cs`

- [ ] **Step 1: Add Download & Navigation Interceptor for `.crx` Files**
Intercept `CoreWebView2.DownloadStarting` and `NavigationStarting` when downloading `.crx` files to automatically prompt and install the extension via `ExtensionService.InstallFromCrxAsync()`.

- [ ] **Step 2: End-to-End Manual Testing**
Run Glance, install an extension (e.g. uBlock Origin / Dark Reader), test enabling/disabling, test pinned popup window, and test persistence across restarts.

- [ ] **Step 3: Commit and Push**
`git add -A`  
`git commit -m "feat(extensions): complete browser extensions subsystem"`
