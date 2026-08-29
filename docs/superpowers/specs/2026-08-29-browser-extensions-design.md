# Architecture Design: Browser Extensions Subsystem for Glance

**Date:** 2026-08-29  
**Status:** Approved by User  
**Author:** Islom Sadriddinov Farhod O'g'li  
**Scope:** Architectural Subsystem (Extensions Management, Web Store / CRX Unpacker, Toolbar Action Bar, Extension Popups)

---

## 1. Overview & Objective

Provide full-featured Chromium browser extensions support in Glance Browser, allowing users to:
1. Seamlessly install extensions from the official Chrome Web Store or by opening/dragging `.crx` files and unpacked extension folders.
2. Toggle extensions on/off dynamically at runtime without restarting the browser.
3. Display pinned extension icons in the top navigation toolbar.
4. Render native extension action popups (e.g., uBlock Origin dashboard, Dark Reader toggle, translation panels).
5. Manage installed extensions through an Apple-grade minimalist dark UI flyout and manager.

---

## 2. Core Architecture & Components

### 2.1. `ExtensionService` (`src/Glance/Services/ExtensionService.cs`)
- **Responsibilities:**
  - Manages extension lifecycle interacting with Microsoft WebView2 `CoreWebView2Profile.AddBrowserExtensionAsync()` and `GetBrowserExtensionsAsync()`.
  - Persists installed extension metadata and pinned states in `LocalStorageService`.
  - Unpacks `.crx` / `.zip` archives into `%LocalAppData%\Glance\Extensions\{ExtensionId}\` by stripping CRX2/CRX3 headers.
  - Downloads `.crx` directly from Google CDN (`https://clients2.google.com/service/update2/crx?response=redirect&prodversion=120.0&acceptformat=crx2,crx3&x=id%3D{extId}%26uc`).
  - Provides methods:
    - `Task InitializeAsync(CoreWebView2Profile profile)`
    - `Task<ExtensionModel?> InstallFromCrxAsync(string crxFilePath)`
    - `Task<ExtensionModel?> InstallFromFolderAsync(string folderPath)`
    - `Task<ExtensionModel?> InstallFromWebStoreUrlAsync(string url)`
    - `Task ToggleExtensionAsync(string extensionId, bool isEnabled)`
    - `Task RemoveExtensionAsync(string extensionId)`
    - `Task TogglePinExtensionAsync(string extensionId)`

### 2.2. `ExtensionModel` (`src/Glance/Models/ExtensionModel.cs`)
- **Properties:**
  - `string Id`: Unique Chromium Extension ID (32-character lowercase hex string).
  - `string Name`: Human-readable name from `manifest.json`.
  - `string Version`: Extension version.
  - `string Description`: Extension description.
  - `string IconPath`: Local path to the highest resolution icon (128px, 48px, or 16px).
  - `string PopupPath`: Relative or full path to `default_popup` HTML file (if defined in manifest).
  - `bool IsEnabled`: Runtime active state.
  - `bool IsPinned`: Whether the extension icon appears directly in the toolbar.
  - `string InstallDirectory`: Absolute directory path where extension files reside.

### 2.3. CRX Unpacker & Extractor (`src/Glance/Helpers/CrxExtractor.cs`)
- Detects format:
  - Raw ZIP format (`PK\x03\x04`).
  - CRX2 format (`Cr24` magic with header offset).
  - CRX3 format (`Cr24` magic with protobuf header length).
- Extracts clean directory into target destination and reads `manifest.json`.

### 2.4. Top Navigation Action Bar & Popups (`MainWindow.xaml` & `MainWindow.xaml.cs`)
- **Toolbar Extension Host:**
  - Pinned extensions `ItemsControl` displaying vector/bitmap icons with hover effects.
  - Main Extension Manager Button (`ExtensionsBtn`) triggering the Apple-grade flyout.
- **Extension Popup Container (`ExtensionPopupHost`):**
  - High-performance WPF `Popup` containing a lightweight `WebView2` instance dedicated to rendering `chrome-extension://<id>/<popup_path>`.
  - Dynamically resizes to match the extension popup's intrinsic dimensions.
  - Automatically dismisses on outside click.

### 2.5. Extension Flyout UI
- Displays list of active extensions with Apple-style toggle switches, pin buttons, and overflow context menus (Remove, Options).
- Quick action buttons:
  - `+ Load Unpacked / CRX` (OpenFileDialog)
  - `Open Chrome Web Store` (Navigates active tab to `chromewebstore.google.com`)

---

## 3. Data Flow

```mermaid
sequenceDiagram
    participant User
    participant UI as MainWindow / Extensions Flyout
    participant Service as ExtensionService
    participant Unpacker as CrxExtractor
    participant WV2 as CoreWebView2Profile

    User->>UI: Selects CRX file or clicks Install from WebStore
    UI->>Service: InstallFromCrxAsync(path) / InstallFromWebStoreUrlAsync(url)
    Service->>Unpacker: ExtractToDirectory(crxPath, targetDir)
    Unpacker-->>Service: Target Directory Path & Manifest Info
    Service->>WV2: AddBrowserExtensionAsync(targetDir)
    WV2-->>Service: CoreWebView2BrowserExtension instance
    Service->>UI: Update Installed & Pinned Extension Icons
```

---

## 4. Error Handling & Edge Cases

1. **Manifest V2 vs Manifest V3 Compatibility:**
   - Both `manifest_version: 2` (browser_action / page_action) and `manifest_version: 3` (action) are supported.
2. **Invalid / Corrupted CRX:**
   - Detailed user-friendly toast / dialog if a file is malformed or lacks a valid `manifest.json`.
3. **Extension Popup Sizing:**
   - Injects resize observer script into popup WebView to seamlessly size the WPF popup to match extension content.

---

## 5. Verification Plan

1. **Unit / Integration Tests:**
   - Verify `CrxExtractor` correctly unpacks raw ZIP and CRX3 archives.
   - Verify `ExtensionService` loads manifest and registers extension with WebView2 profile.
2. **Manual End-to-End Tests:**
   - Install **uBlock Origin** via CRX / Web Store -> verify ad blocking works and toolbar popup opens.
   - Install **Dark Reader** -> verify dark mode toggling across web pages.
   - Pin/unpin extensions from toolbar and verify state persistence across restarts.
