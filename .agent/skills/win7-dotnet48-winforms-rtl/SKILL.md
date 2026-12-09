---
name: win7-dotnet48-winforms-rtl
description: Enforces Windows 7 Pro SP1 compatibility (.NET Framework 4.8, WinForms, x86/Prefer 32-bit) and native Arabic RTL layout on every form and control.
---
# Windows 7 Pro (.NET 4.8) & Arabic RTL WinForms Standard

## Mandatory Project & Runtime Rules
1. **Target Framework:** `.NET Framework 4.8` (`TargetFrameworkVersion` = `v4.8`) with `PlatformTarget` = `x86` (or `AnyCPU` with `Prefer32Bit` = `true`) so the binary runs identically on 32-bit and 64-bit Windows 7 Pro SP1.
2. **Forbidden APIs & Frameworks:** NEVER use `.NET 6/7/8/9`, `WPF`, `WinUI 3`, `Electron`, `WebView2`, `Microsoft.Data.Sqlite` 7+, or any Windows 10/11-only WinRT API.
3. **Lightweight UI:** Use native `System.Windows.Forms` with double-buffering enabled (`DoubleBuffered = true`) on `DataGridView` and custom panels so weak dual-core PCs render without flicker.
4. **Native Arabic RTL:** Every `Form` and `UserControl` MUST set:
   - `this.RightToLeft = RightToLeft.Yes;`
   - `this.RightToLeftLayout = true;` (on Forms)
   - `Font = new Font("Segoe UI", 11F, FontStyle.Regular);` (or `Tahoma`, both pre-installed on Windows 7).
5. **Naive-User Ergonomics:**
   - All buttons, column headers, dialogs, and error messages must be in clear Egyptian Arabic.
   - Bind `KeyPreview = true` on `MainDashboardForm` and POS forms so `F1`–`F10` hotkeys work reliably even when a `TextBox` has focus.
