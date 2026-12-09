# 06 — Modern Commercial Pharmacy Frontend Design System & RTL Standard

This specification replaces the old `Forms/` layer from scratch with a commercial-grade, **Windows 7 Pro (.NET Framework 4.8 WinForms)** Arabic RTL interface designed for speed, low eye strain, and zero layout bugs on weak hardware.

---

## 1. Visual Design System (Commercial POS Standard)

### 1.1 Color Palette
| Role | Hex | Usage |
| :--- | :--- | :--- |
| **Primary Header / Nav** | `#0B3B49` | Top bar, navigation rail, `DataGridView` column headers |
| **Primary Action (Sell / Save)** | `#147D64` | Complete Sale (`F12`), Save Invoice (`F8`), Collect Payment (`F7`) |
| **Secondary Action (Alternatives / Repeat)** | `#1D6FA5` | Swap Alternative, Repeat Last Visit (`F3`), Print |
| **App Canvas** | `#F3F6F8` | Main form background (reduces glare during 12-hour shifts) |
| **Card Surface** | `#FFFFFF` | Input cards, checkout summary, patient details |
| **Card Border** | `#D9E2EC` | Crisp 1px border (`Panel` with custom `Paint` or `Padding(1)`) |
| **Primary Text** | `#1F2933` | Labels, grid cells, totals |
| **Muted Text** | `#616E7C` | Hints, old price (`كان: X ج`), shelf location |
| **Danger / Allergy / Expired** | `#D64545` | Patient allergy banner, expired batch, out-of-stock |
| **Warning / Near-Expiry / Duplicate API** | `#D97706` | Duplicate active ingredient alert, 30–90 day expiry |

### 1.2 Typography (Windows 7 Built-In)
Use `Segoe UI` (pre-installed on Windows 7 Pro, crisp Arabic shaping):
- **Page / Bar Titles:** `Segoe UI, 13pt, Bold`
- **Labels & Grid Cells:** `Segoe UI, 10.5pt, Regular`
- **Action Buttons:** `Segoe UI, 10.5pt, Bold`
- **POS Grand Total / Change:** `Segoe UI, 18pt, Bold`

### 1.3 Application Icon
- Create `Assets/pharmacy.ico` (clean deep-teal `#0B3B49` rounded square with a crisp white medical cross / Rx motif, 16x16, 32x32, 48x48 sizes).
- Set `<ApplicationIcon>Assets\pharmacy.ico</ApplicationIcon>` in `RuralPharmacyPOS.csproj` and `this.Icon = Properties.Resources.pharmacy;` on `MainShellForm` and all dialogs.

---

## 2. Foolproof Arabic RTL Helper (`UI/RtlUiFactory.cs`)

To **permanently eliminate** the "label on the left of the input" and clipped-sidebar bugs, forbid manual `new Point(x, y)` positioning and raw `FlowLayoutPanel` defaults. Every form MUST build its input bars and cards through `RtlUiFactory`:

1. **Form Base Settings:**
   - `form.RightToLeft = RightToLeft.Yes;`
   - `form.RightToLeftLayout = true;`
   - `form.Font = new Font("Segoe UI", 10.5f);`
   - `form.BackColor = Color.FromArgb(243, 246, 248);` (`#F3F6F8`)

2. **Horizontal Input Toolbars (`CreateRtlToolbar`):**
   - Returns a `FlowLayoutPanel` with:
     - `RightToLeft = RightToLeft.Yes`
     - `FlowDirection = FlowDirection.RightToLeft`
     - `WrapContents = true` (prevents clipping on `1280x720` screens)
     - `AutoSize = true`
   - Helper `AddLabeledControl(FlowLayoutPanel bar, string labelText, Control input)`:
     - Adds `Label` **first** (`AutoSize = true`, `Margin = new Padding(4, 8, 12, 4)`), then `input` **second** (`Margin = new Padding(0, 4, 4, 4)`). Because `FlowDirection` is `RightToLeft`, the label always sits to the **right** of its input box.

3. **Two-Column Form Cards (`CreateRtlFormGrid`):**
   - Returns a `TableLayoutPanel` with `RightToLeft = RightToLeft.Yes`, `ColumnCount = 2`, `Column 0` (`AutoSize` — Label, `Anchor = AnchorStyles.Right`), `Column 1` (`Percent 100%` — Input, `Dock = DockStyle.Fill`).

4. **Commercial `DataGridView` Styling (`StyleGrid`):**
   - `RightToLeft = RightToLeft.Yes`
   - `EnableHeadersVisualStyles = false`
   - `ColumnHeadersDefaultCellStyle`: BackColor `#0B3B49`, ForeColor `White`, Font `Segoe UI 10.5pt Bold`, Height `36`
   - `RowTemplate.Height = 34`, `AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252)`
   - `AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill`
   - `AllowUserToResizeColumns = true`
   - `ShowCellToolTips = true`
   - `SelectionMode = DataGridViewSelectionMode.FullRowSelect`
   - **Double-buffering enabled** via reflection (`DoubleBuffered = true`) for smooth scrolling on weak Windows 7 PCs.
   - **Zero underscores** in any header text; always label stock as **`المخزون`**.

---

## 3. Main Application Shell (`Forms/MainShellForm.cs`)

Replace the old 10-button landing page with a **modern persistent shell** that opens directly into **Quick Sale (`F1`)** on launch:

1. **Top Status Bar (Height `48px`, BackColor `#0B3B49`):**
   - Right: **صيدلية دكتور سمير طنطاوي** + subtle subtitle `نظام الإدارة والمبيعات`
   - Center: Live clickable alert pills: **`قرب انتهاء: X`** (amber) | **`نواقص: Y`** (red) — clicking jumps straight to `F9`
   - Center-Left: **Shift Handover Sticky Note** (`ملاحظة للوردية:` clickable inline text box)
   - Left: **وضع المالك (PIN)** lock/unlock badge + **نسخ احتياطي USB** status

2. **Right Navigation Rail (Width `190px`, `Dock = DockStyle.Right`, BackColor `#102A43`):**
   - Slim, full-height vertical buttons with hotkey badges (`F1`–`F10`) + active highlight bar:
     - `F1` — الكاشير (البيع السريع) *(Active on startup)*
     - `F2` — صرف روشتة مريض
     - `F3` — تكرار آخر علاج
     - `F4` — البحث والبدائل
     - `F5` — مرتجع فاتورة
     - `F6` — المرضى والروشتات
     - `F7` — دفتر الآجل
     - `F8` — استلام مشتريات
     - `F9` — النواقص والصلاحية
     - `F10` — تقفيل الوردية
   - Bottom pinned buttons: **تحديث الأسعار** | **تخصيص الحقول**

3. **Main Content Viewport (`Dock = DockStyle.Fill`):**
   - Hosts the active `UserControl` (`PosSaleView`, `PrescriptionView`, `AlternativesView`, `PatientManagerView`, `StockReceivingView`, etc.) so switching between `F1`–`F10` is instant (<10 ms), never spawns 10 overlapping windows, and preserves an active `F1` cart when you briefly check `F4` or `F6`.
