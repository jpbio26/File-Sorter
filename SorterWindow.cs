using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Display scaling. The app is system-DPI aware (app.manifest); all fixed pixel sizes go through Px()
// so layouts scale with Windows display scaling (100/125/150%...). Fonts are point-based and scale by
// themselves. Override is a test hook that simulates another scale on the current monitor.
public static class UiScale {
    static float system = -1;
    public static float? Override;
    public static float System {
        get {
            if (system < 0) { try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) system = g.DpiX / 96f; } catch { system = 1; } }
            return system;
        }
    }
    public static float Factor { get { return Override ?? System; } }
    public static int Px(int value) { return value == 0 ? 0 : Math.Max(1, (int)Math.Round(value * Factor)); }
    public static Size Px(int width, int height) { return new Size(Px(width), Px(height)); }
    public static Padding Px(int left, int top, int right, int bottom) { return new Padding(Px(left), Px(top), Px(right), Px(bottom)); }
    public static Font Font(float points, FontStyle style = FontStyle.Regular) { return new Font("Segoe UI", points * Factor / System, style); }
}

public static class AppTheme {
    public static bool Dark;
    public static Color Page { get { return Dark ? Color.FromArgb(49, 61, 79) : Color.FromArgb(241, 245, 251); } }
    public static Color Surface { get { return Dark ? Color.FromArgb(64, 78, 99) : Color.White; } }
    public static Color Text { get { return Dark ? Color.FromArgb(248, 250, 252) : Color.FromArgb(30, 41, 59); } }
    public static Color Muted { get { return Dark ? Color.FromArgb(211, 222, 238) : Color.FromArgb(71, 85, 105); } }
    public static Color Border { get { return Dark ? Color.FromArgb(118, 136, 161) : Color.FromArgb(190, 203, 222); } }
    public static Color DisabledFill { get { return Dark ? Color.FromArgb(70, 81, 100) : Color.FromArgb(230, 235, 242); } }
    public static Color DisabledText { get { return Dark ? Color.FromArgb(192, 204, 222) : Color.FromArgb(88, 100, 118); } }
    public static Color Accent = Color.FromArgb(32, 107, 209);
    public static void Apply(Control c) {
        c.BackColor = c is TextBox || c is ComboBox || c is DataGridView || c is PictureBox ? Surface : Page;
        c.ForeColor = Text;
        var button = c as Button;
        if (button != null) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Dark ? Color.FromArgb(150, 169, 194) : Color.FromArgb(157, 176, 202); button.BackColor = (string)button.Tag == "primary" ? Accent : Surface; button.ForeColor = (string)button.Tag == "primary" ? Color.White : Text; }
        if (button != null) { button.FlatAppearance.MouseOverBackColor = Dark ? Color.FromArgb(80, 99, 126) : Color.FromArgb(224, 237, 254); if ((string)button.Tag == "primary") button.FlatAppearance.MouseOverBackColor = Color.FromArgb(24, 86, 174); if ((string)button.Tag == "danger") { button.BackColor = Color.FromArgb(174, 43, 58); button.ForeColor = Color.White; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(144, 33, 46); } }
        if (c is Label && Convert.ToString(c.Tag) == "muted") c.ForeColor = Muted;
        var grid = c as DataGridView;
        if (grid != null) {
            grid.EnableHeadersVisualStyles = false; grid.BackgroundColor = Surface; grid.GridColor = Dark ? Color.FromArgb(102, 119, 142) : Color.FromArgb(219, 227, 239);
            grid.ColumnHeadersDefaultCellStyle.BackColor = Dark ? Color.FromArgb(77, 93, 117) : Color.FromArgb(226, 235, 248);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.BackColor = Surface; grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = Dark ? Color.FromArgb(49, 106, 174) : Color.FromArgb(211, 230, 255);
            grid.DefaultCellStyle.SelectionForeColor = Text;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Dark ? Color.FromArgb(58, 71, 91) : Color.FromArgb(246, 249, 253);
        }
        foreach (Control child in c.Controls) Apply(child);
        c.Invalidate();
    }
}
public class ClearButton : Button {
    public ClearButton() { UseMnemonic = false; }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (!Enabled) {
            e.Graphics.Clear(AppTheme.DisabledFill);
            using (var pen = new Pen(AppTheme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, AppTheme.DisabledText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
// Standard checkbox, but disabled text uses the theme's readable disabled color instead of the
// system gray, which is nearly invisible on the dark background.
public class ThemedCheckBox : CheckBox {
    protected override void OnPaint(PaintEventArgs e) {
        if (Enabled) { base.OnPaint(e); return; }
        e.Graphics.Clear(BackColor);
        Size glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled);
        CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(Padding.Left, (Height - glyph.Height) / 2), Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled);
        var text = new Rectangle(Padding.Left + glyph.Width + 3, 0, Math.Max(0, Width - glyph.Width - 3 - Padding.Left), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, text, AppTheme.DisabledText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}
// Tab control painted with the app theme, including the strip beside the tabs (the native strip
// stays light gray in Dark theme).
public class ThemedTabControl : TabControl {
    public ThemedTabControl() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(AppTheme.Page);
        Rectangle page = DisplayRectangle; page.Inflate(2, 2);
        using (var fill = new SolidBrush(AppTheme.Page)) e.Graphics.FillRectangle(fill, page);
        using (var pen = new Pen(AppTheme.Border)) e.Graphics.DrawRectangle(pen, page.X, page.Y, page.Width - 1, page.Height - 1);
        for (int i = 0; i < TabCount; i++) {
            Rectangle r = GetTabRect(i); bool active = i == SelectedIndex;
            using (var fill = new SolidBrush(active ? AppTheme.Surface : AppTheme.Page)) e.Graphics.FillRectangle(fill, r);
            using (var pen = new Pen(AppTheme.Border)) e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Font, r, active ? AppTheme.Text : AppTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (active) using (var pen = new Pen(AppTheme.Accent, UiScale.Px(3))) e.Graphics.DrawLine(pen, r.Left + 1, r.Bottom - UiScale.Px(2), r.Right - 2, r.Bottom - UiScale.Px(2));
            if (active && Focused && ShowFocusCues) { var focus = r; focus.Inflate(-UiScale.Px(4), -UiScale.Px(4)); ControlPaint.DrawFocusRectangle(e.Graphics, focus, AppTheme.Text, AppTheme.Surface); }
        }
    }
}
// Thumbnail box with a readable placeholder when there is nothing to show.
public class PreviewBox : PictureBox {
    string placeholder = "Select a row to preview";
    public string Placeholder { get { return placeholder; } set { placeholder = value; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (Image == null && !String.IsNullOrEmpty(placeholder)) {
            var area = ClientRectangle; area.Inflate(-UiScale.Px(6), -UiScale.Px(6));
            TextRenderer.DrawText(e.Graphics, placeholder, Font, area, AppTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        using (var pen = new Pen(AppTheme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
public class SmoothGrid : DataGridView {
    public string EmptyMessage = "No files loaded\nChoose a source folder, then Load / Preview.";
    public SmoothGrid() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); if (Rows.Count != 0) return;
        int gap = UiScale.Px(16);
        Rectangle area = new Rectangle(gap, ColumnHeadersHeight + gap, Math.Max(0, Width - gap * 2), Math.Max(0, Height - ColumnHeadersHeight - gap * 2));
        TextRenderer.DrawText(e.Graphics, EmptyMessage, Font, area, AppTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}
public class ConfirmRecycleDialog : Form {
    public ConfirmRecycleDialog(List<ScannedFile> files) {
        Text = "Final confirmation - Recycle selected files"; AutoScaleMode = AutoScaleMode.None; Size = UiScale.Px(760, 470); MinimumSize = UiScale.Px(520, 340);
        StartPosition = FormStartPosition.CenterParent; Font = UiScale.Font(10); ShowInTaskbar = false;
        var layout = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(20)), RowCount = 3, ColumnCount = 1};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); Controls.Add(layout);
        var intro = new Label {Text = "Are you sure? Review every selected file below.\nOnly these " + files.Count + " file(s) will be sent to the Recycle Bin. Similar names/images can contain different content.", AutoSize = true, Margin = UiScale.Px(0, 0, 0, 10)};
        layout.Controls.Add(intro, 0, 0); layout.SizeChanged += (s, e) => intro.MaximumSize = new Size(Math.Max(UiScale.Px(200), layout.ClientSize.Width - layout.Padding.Horizontal), 0);
        layout.Controls.Add(new TextBox {Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Text = String.Join(Environment.NewLine + Environment.NewLine, files.Select(f => Path.GetFileName(f.Path) + Environment.NewLine + f.Path))}, 0, 1);
        var buttons = new FlowLayoutPanel {Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = UiScale.Px(0, 10, 0, 0)};
        var cancel = new ClearButton {Text = "Cancel", AutoSize = true, MinimumSize = UiScale.Px(96, 36), Padding = UiScale.Px(8, 0, 8, 0), DialogResult = DialogResult.Cancel};
        var confirm = new ClearButton {Text = "Confirm: Recycle files", Tag = "danger", AutoSize = true, MinimumSize = UiScale.Px(96, 36), Padding = UiScale.Px(8, 0, 8, 0), DialogResult = DialogResult.OK};
        buttons.Controls.Add(cancel); buttons.Controls.Add(confirm); layout.Controls.Add(buttons, 0, 2);
        AcceptButton = cancel; CancelButton = cancel; Shown += (s, e) => cancel.Focus(); AppTheme.Apply(this);
    }
}
public static class DeleteConfirmations {
    public static bool Confirm(List<ScannedFile> files, Func<bool> first, Func<bool> final) { return files.Count > 0 && first() && final(); }
}

public partial class SorterWindow : Form {
    TextBox source = new TextBox(), output = new TextBox();
    ComboBox theme = new ComboBox(), mode = new ComboBox(), dateField = new ComboBox(), granularity = new ComboBox();
    CheckBox groupSorted = new ThemedCheckBox {Text = "Group inside a Sorted folder", Checked = true, AutoSize = true};
    Label destination = new Label {Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted"}, status = new Label {Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft};
    TableLayoutPanel folderInputs = new TableLayoutPanel(); TabControl tabs = new ThemedTabControl();
    List<Label> pathLabels = new List<Label>(); List<Button> browseButtons = new List<Button>();
    System.Windows.Forms.Timer folderTimer = new System.Windows.Forms.Timer {Interval = 300};
    int folderVersion, loadVersion; bool planning, planInvalid, replanRequested;
    Dictionary<TabPage, string> tabStatus = new Dictionary<TabPage, string>();
    ThumbnailCache thumbnails = new ThumbnailCache(24);
    TableLayoutPanel mainLayout, headerLayout, sortLayout, duplicateLayout, reviewLayout, historyLayout, cleanupLayout, updatesLayout;
    FlowLayoutPanel themeLine, sortOptions, sortActions, duplicateOptions, duplicateActions, leftActions, rightActions, historyActions, cleanupActions;
    Control heading, leftPreviewPanel, rightPreviewPanel;
    SplitContainer duplicateSplit;
    bool layoutReady, adapting;
    double splitRatio = .55;
    TabPage historyPage = new TabPage("History & Undo"), cleanupPage = new TabPage("Cleanup Tools");
    TabPage sortPage = new TabPage("Sort & Rename"), duplicatePage = new TabPage("Duplicates"), updatesPage = new TabPage("Updates");
    DataGridView files = NewGrid(), duplicates = NewGrid(), historyGrid = NewGrid();
    Button selectSortAll, selectSortNone, restoreHistory, refreshHistory;
    List<SortOperationRecord> historyEntries = new List<SortOperationRecord>();
    List<DuplicateViewRow> duplicateRows = new List<DuplicateViewRow>();
    System.Windows.Forms.Timer previewTimer = new System.Windows.Forms.Timer {Interval = 140};
    int leftPreviewVersion, rightPreviewVersion;
    SemaphoreSlim previewDecode = new SemaphoreSlim(1, 1);
    ToolTip tips = new ToolTip {InitialDelay = 400, ReshowDelay = 150, AutoPopDelay = 10000};
    bool disposedResources;
    Task pendingPlan;
    Button load, batch, reset, renameOnly, move, open, scan, cancelScan, delete, openFile, openMatch, clearChecks, checkUpdateButton, installUpdateButton, saveRepositoryButton, cancelUpdateButton;
    TextBox repoEditor, releaseNotes; Label updateStatus, installedVersionLabel; ProgressBar updateProgress; GitHubRelease availableUpdate; bool checkingUpdate, installingUpdate; CancellationTokenSource updateCancellation;
    CheckBox deleteLeftBox, deleteRightBox; bool updatingComparisonChecks;
    ComboBox filter = new ComboBox(), matches = new ComboBox();
    CheckBox includeSubfolders = new ThemedCheckBox {Text = "Include subfolders in duplicate scan", Checked = true, AutoSize = true};
    CheckBox checkNames = new ThemedCheckBox {Text = "Similar names", Checked = true, AutoSize = true};
    CheckBox checkExact = new ThemedCheckBox {Text = "Exact contents", Checked = true, AutoSize = true};
    CheckBox checkImages = new ThemedCheckBox {Text = "Similar images", Checked = true, AutoSize = true};
    PreviewBox leftImage = new PreviewBox {SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill}, rightImage = new PreviewBox {SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Placeholder = "The matching file appears here"};
    TextBox leftInfo = new TextBox {Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None}, rightInfo = new TextBox {Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None};
    Label duplicateHint = new Label {Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted"};
    Label sortHint = new Label {Text = "Edit New name without the extension. Select rows for batch rename; otherwise it applies to all loaded files.", Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted"};
    ProgressBar progress = new ProgressBar {Dock = DockStyle.Fill};
    System.Windows.Forms.Timer themeTimer = new System.Windows.Forms.Timer {Interval = 2000};
    List<MovePlan> loaded; ScanResult scanResult; string plannedOutput; bool busy, updating, rendering;
    HashSet<string> checkedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    CancellationTokenSource cancellation;
    bool? appliedTheme;
    // User preferences belong in LocalAppData, never in the EXE/install folder
    // (which may be read-only under Program Files or replaced during updates).
    string themePreference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileSorterFAC", "theme.txt");
    string legacyThemePreference = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".filesorter-theme");
    readonly Action<string> previewRequest;
    public SorterWindow(bool rememberTheme = true, Action<string> previewRequest = null) {
        this.previewRequest = previewRequest;
        // Sizes are scaled explicitly with UiScale.Px (AutoScaleMode.None) so 100/125/150% scaling is
        // deterministic and testable; point-based fonts scale with Windows on their own.
        AutoScaleMode = AutoScaleMode.None;
        AccessibleName = "File Sorter FAC main window";
        AccessibleDescription = "Organize and review files before any changes. Use Control plus 1 to 5 to change tabs, Control plus L to select the source folder.";
        KeyPreview = true;
        KeyDown += (sender, args) => {
            if (args.Control && args.KeyCode == Keys.L) {
                source.Focus(); source.SelectAll(); args.SuppressKeyPress=true; args.Handled=true;
            } else if (args.Control && args.KeyCode >= Keys.D1 && args.KeyCode <= Keys.D5) {
                int tab=(int)args.KeyCode-(int)Keys.D1;
                if (tab < tabs.TabPages.Count) tabs.SelectedIndex=tab;
                args.SuppressKeyPress=true; args.Handled=true;
            }
        };
        Text = AppInfo.Name + " v" + AppInfo.Version; Size = UiScale.Px(1160, 860); MinimumSize = UiScale.Px(620, 480); Font = UiScale.Font(10); DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = UiScale.Px(22, 14, 22, 10), ColumnCount = 1, RowCount = 5};
        mainLayout = layout;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(58))); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(108))); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(8))); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(30))); Controls.Add(layout);
        var header = new TableLayoutPanel {Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty}; header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiScale.Px(270))); header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        headerLayout = header;
        var heading = new FlowLayoutPanel {Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty};
        this.heading = heading;
        heading.Controls.Add(new Label {Text = "File Sorter FAC", Font = new Font("Segoe UI Semibold", 16 * UiScale.Factor / UiScale.System), AutoSize = true, Margin = Padding.Empty});
        heading.Controls.Add(new Label {Text = "Organize your files. Review every change before it happens.", AutoSize = true, Tag = "muted", Margin = Padding.Empty}); header.Controls.Add(heading, 0, 0);
        themeLine = new FlowLayoutPanel {Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty}; Setup(theme, new string[] {"System", "Light", "Dark"}, 0, 150); themeLine.Controls.Add(theme); themeLine.Controls.Add(new Label {Text = "Theme", AutoSize = true}); header.Controls.Add(themeLine, 1, 0); layout.Controls.Add(header, 0, 0);
        folderInputs.Dock = DockStyle.Fill; folderInputs.ColumnCount = 3; folderInputs.RowCount = 3; folderInputs.Margin = Padding.Empty;
        folderInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiScale.Px(120))); folderInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); folderInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiScale.Px(108)));
        folderInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(40))); folderInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(40))); folderInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(28)));
        AddPath("Source folder", source, 0); AddPath("Save into", output, 1);
        source.AccessibleName="Source folder"; source.AccessibleDescription="Folder to scan, sort or clean. Control plus L focuses this field.";
        output.AccessibleName="Destination folder"; output.AccessibleDescription="Optional folder for sorting output.";
        tabs.AccessibleName="FAC feature tabs"; tabs.AccessibleDescription="Use Control plus 1 through 5 to switch between features.";
        folderInputs.Controls.Add(destination, 0, 2); folderInputs.SetColumnSpan(destination, 3); layout.Controls.Add(folderInputs, 0, 1);
        tabs.Dock = DockStyle.Fill; tabs.Multiline = true; tabs.Font = Font; tabs.ItemSize = UiScale.Px(175, 36); tabs.SizeMode = TabSizeMode.Fixed; tabs.Margin = UiScale.Px(0, 6, 0, 0);
        tabs.TabPages.Add(sortPage); tabs.TabPages.Add(historyPage); tabs.TabPages.Add(cleanupPage); tabs.TabPages.Add(duplicatePage); tabs.TabPages.Add(updatesPage); layout.Controls.Add(tabs, 0, 2); layout.Controls.Add(progress, 0, 3); layout.Controls.Add(status, 0, 4);
        progress.Margin = UiScale.Px(0, 3, 0, 0);
        BuildSort(); BuildHistory(); BuildCleanup(); BuildDuplicates(); BuildUpdates();
        status.AccessibleName = "Status"; source.AccessibleName = "Source folder"; output.AccessibleName = "Save into (optional)"; theme.AccessibleName = "Theme"; mode.AccessibleName = "Sort by"; dateField.AccessibleName = "Date to use"; granularity.AccessibleName = "Date folder size"; filter.AccessibleName = "Show matches"; matches.AccessibleName = "Matching file";
        tips.SetToolTip(load, "Load top-level files and preview every destination. No files are changed."); tips.SetToolTip(batch, "Rename selected rows, or all files when no rows are selected. Changes the preview only."); tips.SetToolTip(reset, "Restore every original name in the preview."); tips.SetToolTip(renameOnly, "Apply new names without moving files. Asks for confirmation."); tips.SetToolTip(move, "Move only checked files using displayed names and destinations. Asks for confirmation."); tips.SetToolTip(open, "Open the destination folder in File Explorer."); tips.SetToolTip(delete, "Only checked files are selected. Two confirmations are required. Files go to the Recycle Bin."); tips.SetToolTip(groupSorted, "Use a Sorted wrapper, or place categories directly in the destination."); tips.SetToolTip(includeSubfolders, "Applies to duplicate scanning. Sorting always uses top-level files only.");
        tips.SetToolTip(scan, "Find potential duplicates in the source and its sort destination. Nothing is selected or deleted."); tips.SetToolTip(cancelScan, "Stop the scan. No files are changed."); tips.SetToolTip(clearChecks, "Uncheck every file."); tips.SetToolTip(checkNames, "Related file names. Contents are compared and shown."); tips.SetToolTip(checkExact, "Identical bytes, verified with SHA-256."); tips.SetToolTip(checkImages, "Similar picture structure. Potential matches only; review the previews."); tips.SetToolTip(filter, "Changing the view clears every deletion checkbox."); tips.SetToolTip(mode, "How files are grouped into folders."); tips.SetToolTip(theme, "System follows the Windows app theme.");
        // Tooltips are refreshed when the pointer arrives instead of on every status update (cheaper during fast updates).
        status.MouseEnter += (s, e) => tips.SetToolTip(status, status.Text); destination.MouseEnter += (s, e) => tips.SetToolTip(destination, destination.Text);
        tabs.Deselecting += (s, e) => { if (e.TabPage != null) tabStatus[e.TabPage] = status.Text; };
        folderTimer.Tick += (s, e) => { folderTimer.Stop(); SuggestGroupingAsync(); };
        leftImage.Cursor = rightImage.Cursor = Cursors.Hand; leftImage.AccessibleName = "Enlarge selected image"; rightImage.AccessibleName = "Enlarge matching image";
        leftImage.Click += (s,e) => { var file = leftImage.Tag as ScannedFile; if (file != null) PreviewFile(file.Path); };
        rightImage.Click += (s,e) => { var file = rightImage.Tag as ScannedFile; if (file != null) PreviewFile(file.Path); };
        tips.SetToolTip(leftImage,"Click to enlarge. Use the mouse wheel to zoom."); tips.SetToolTip(rightImage,"Click to enlarge. Use the mouse wheel to zoom.");
        previewTimer.Tick += (s, e) => { previewTimer.Stop(); ShowPair(); };
        source.TextChanged += FoldersChanged; output.TextChanged += FoldersChanged;
        groupSorted.CheckedChanged += SettingsChanged; mode.SelectedIndexChanged += SettingsChanged; dateField.SelectedIndexChanged += SettingsChanged; granularity.SelectedIndexChanged += SettingsChanged;
        includeSubfolders.CheckedChanged += ScanSettingsChanged; checkNames.CheckedChanged += ScanSettingsChanged; checkExact.CheckedChanged += ScanSettingsChanged; checkImages.CheckedChanged += ScanSettingsChanged;
        try {
            int preference;
            string existing = File.Exists(themePreference) ? themePreference : legacyThemePreference;
            if (rememberTheme && File.Exists(existing) && Int32.TryParse(File.ReadAllText(existing), out preference) && preference >= 0 && preference <= 2) theme.SelectedIndex = preference;
        } catch { }
        theme.SelectedIndexChanged += (s, e) => {
            ApplyTheme();
            try {
                if (rememberTheme) {
                    Directory.CreateDirectory(Path.GetDirectoryName(themePreference));
                    File.WriteAllText(themePreference, theme.SelectedIndex.ToString());
                }
            } catch { }
        };
        tabs.SelectedIndexChanged += (s, e) => {
            string saved; status.Text = tabStatus.TryGetValue(tabs.SelectedTab, out saved) && !String.IsNullOrEmpty(saved) ? saved : tabs.SelectedTab == cleanupPage ? "Scan empty folders or locate large files. Nothing is deleted automatically." : tabs.SelectedTab == historyPage ? "Select a completed move to restore it to its original location." : tabs.SelectedTab == duplicatePage ? "Choose detection options, then Scan duplicates. Checkboxes select files for deletion." : tabs.SelectedTab == updatesPage ? "Set a public GitHub repository and check for stable releases." : "Load / Preview files, then edit New name. Double-click Original filename to preview.";
            ApplyResponsiveLayout();
        };
        themeTimer.Tick += (s, e) => { if (theme.SelectedIndex == 0) ApplyTheme(); }; themeTimer.Start(); ApplyTheme(); UpdateDestination(); UpdateButtons();
        status.Text = "Choose a source folder, then Load / Preview. Save into can be left blank.";
        FormClosing += (s, e) => { if (busy) { e.Cancel = true; MessageBox.Show(this, "Wait for the current operation to finish, or cancel the scan.", "File Sorter FAC", MessageBoxButtons.OK, MessageBoxIcon.Information); } };
        layoutReady = true; SizeChanged += (s,e) => ApplyResponsiveLayout(); mainLayout.SizeChanged += (s,e) => ApplyResponsiveLayout(); tabs.SizeChanged += (s,e) => ApplyResponsiveLayout();
        Shown += (s,e) => { Rectangle area = Screen.FromControl(this).WorkingArea; int gap = UiScale.Px(24); if (Width > area.Width-gap || Height > area.Height-gap) Size = new Size(Math.Min(Width,area.Width-gap),Math.Min(Height,area.Height-gap)); ApplyResponsiveLayout(); var ignored = CheckForUpdates(false); };
        ApplyResponsiveLayout();
    }
    protected override void Dispose(bool disposing) {
        if (disposing && !disposedResources) {
            disposedResources = true; themeTimer.Dispose(); previewTimer.Dispose(); folderTimer.Dispose(); tips.Dispose(); leftPreviewVersion++; rightPreviewVersion++; DisposePictures(); thumbnails.Clear(); if (cancellation != null) cancellation.Dispose(); if (updateCancellation != null) {updateCancellation.Cancel(); updateCancellation.Dispose();} if (cleanupToken != null) cleanupToken.Cancel();
        }
        base.Dispose(disposing);
    }
    static DataGridView NewGrid() {
        var grid = new SmoothGrid {Dock = DockStyle.Fill, RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, ShowCellToolTips = true, StandardTab = true};
        grid.RowTemplate.Height = UiScale.Px(30); grid.ColumnHeadersHeight = UiScale.Px(34);
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False; grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersDefaultCellStyle.Padding = UiScale.Px(4, 0, 4, 0); grid.DefaultCellStyle.Padding = UiScale.Px(4, 0, 4, 0);
        return grid;
    }
    static void Column(DataGridView grid, string name, string title, float weight, bool editable) {
        int i = grid.Columns.Add(name, title); grid.Columns[i].FillWeight = weight; grid.Columns[i].ReadOnly = !editable; grid.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
    }
    static void Setup(ComboBox combo, string[] values, int selected, int width) {
        combo.Items.AddRange(values); combo.SelectedIndex = selected; ThemeCombo(combo, width);
    }
    // Owner-drawn list so Dark theme applies to the dropdown and disabled text stays readable.
    static void ThemeCombo(ComboBox combo, int width) {
        combo.DropDownStyle = ComboBoxStyle.DropDownList; combo.Width = UiScale.Px(width); combo.DrawMode = DrawMode.OwnerDrawFixed; combo.ItemHeight = UiScale.Px(24);
        combo.DrawItem += (s, e) => {
            if (e.Index < 0) return; bool disabled = !combo.Enabled, closedBox = (e.State & DrawItemState.ComboBoxEdit) != 0, selectedItem = !disabled && !closedBox && (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(disabled ? AppTheme.DisabledFill : selectedItem ? AppTheme.Accent : AppTheme.Surface)) e.Graphics.FillRectangle(b, e.Bounds);
            var text = e.Bounds; text.X += UiScale.Px(3); text.Width -= UiScale.Px(3);
            TextRenderer.DrawText(e.Graphics, Convert.ToString(combo.Items[e.Index]), combo.Font, text, disabled ? AppTheme.DisabledText : selectedItem ? Color.White : AppTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) e.DrawFocusRectangle();
        };
        combo.EnabledChanged += (s, e) => combo.Invalidate();
        combo.HandleCreated += (s, e) => FitComboHeight(combo); combo.FontChanged += (s, e) => FitComboHeight(combo);
    }
    // The native height of an owner-drawn list is ItemHeight plus its border. Matching it to the
    // height layout panels request stops every layout pass from resizing the native combo box
    // (each resize was about 1.5 ms, which made checkbox clicks and window resizing slower).
    internal static void FitComboHeight(ComboBox combo) {
        if (!combo.IsHandleCreated) return;
        int line = TextRenderer.MeasureText("Ag", combo.Font).Height, border = combo.Height - combo.ItemHeight;
        int item = Math.Max(line + 2, combo.PreferredSize.Height - border);
        if (combo.ItemHeight != item) combo.ItemHeight = item;
    }
    Button Button(FlowLayoutPanel row, string text, EventHandler action, bool primary = false) {
        var b = new ClearButton {Text = text, AutoSize = true, MinimumSize = UiScale.Px(90, 36), Margin = UiScale.Px(0, 3, 8, 3), Padding = UiScale.Px(8, 0, 8, 0), Cursor = Cursors.Hand, Tag = primary ? "primary" : ""};
        b.Click += action; row.Controls.Add(b); return b;
    }
    void AddPath(string title, TextBox box, int row) {
        var label = new Label {Text = title, AutoSize = true, Anchor = AnchorStyles.Left, Margin = UiScale.Px(0, 0, 8, 0)}; pathLabels.Add(label); folderInputs.Controls.Add(label, 0, row);
        box.Anchor = AnchorStyles.Left | AnchorStyles.Right; box.BorderStyle = BorderStyle.FixedSingle; box.Margin = UiScale.Px(0, 0, 10, 0); folderInputs.Controls.Add(box, 1, row);
        var b = new ClearButton {Text = "Browse...", Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty, Cursor = Cursors.Hand, AccessibleName = "Browse for " + title.ToLowerInvariant()}; browseButtons.Add(b); folderInputs.Controls.Add(b, 2, row);
        tips.SetToolTip(b, "Choose the " + title.ToLowerInvariant() + ".");
        b.Click += (s, e) => { using (var d = new FolderBrowserDialog {Description = title, SelectedPath = Directory.Exists(box.Text.Trim()) ? box.Text.Trim() : ""}) { if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath; } };
    }
    void BuildSort() {
        var panel = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(12)), ColumnCount = 1, RowCount = 5};
        sortLayout = panel;
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(44))); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(32))); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(46))); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(28))); panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); sortPage.Controls.Add(panel);
        var options = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty};
        sortOptions = options;
        options.Controls.Add(new Label {Text = "Sort by", AutoSize = true}); Setup(mode, new string[] {"File type", "Date", "File type, then date"}, 0, 190); options.Controls.Add(mode);
        Setup(dateField, new string[] {"Date created", "Date modified"}, 0, 160); Setup(granularity, new string[] {"Day", "Month", "Year"}, 1, 110); options.Controls.Add(dateField); options.Controls.Add(granularity); panel.Controls.Add(options, 0, 0);
        tips.SetToolTip(dateField, "Used by Date sorting. Creation dates can reflect when a file was copied or downloaded."); tips.SetToolTip(granularity, "Folder size for date sorting: day (2026-11-18), month (2026-11) or year (2026).");
        groupSorted.Anchor = AnchorStyles.Left; panel.Controls.Add(groupSorted, 0, 1);
        var actions = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty};
        sortActions = actions;
        load = Button(actions, "Load / Preview", async (s, e) => await LoadFiles(), true);
        selectSortAll = Button(actions, "Select all", (s,e) => SetSortSelection(true));
        selectSortNone = Button(actions, "Clear selection", (s,e) => SetSortSelection(false));
        batch = Button(actions, "Batch rename...", async (s, e) => await BatchRename()); reset = Button(actions, "Reset names", async (s, e) => await ResetNames());
        renameOnly = Button(actions, "Rename only", async (s, e) => await ApplyFiles(false));
        move = Button(actions, "Rename & Sort", async (s, e) => await ApplyFiles(true), true);
        open = Button(actions, "Open output", (s, e) => OpenPath(plannedOutput)); panel.Controls.Add(actions, 0, 2);
        panel.Controls.Add(sortHint, 0, 3);
        files.Columns.Add(new DataGridViewCheckBoxColumn {Name="include", HeaderText="Sort?", FillWeight=9, ReadOnly=false, SortMode=DataGridViewColumnSortMode.NotSortable}); Column(files, "original", "Original filename", 23, false); Column(files, "newname", "New name (editable)", 23, true); Column(files, "ext", "Extension", 9, false); Column(files, "target", "Sort destination", 32, false); Column(files, "state", "Status", 13, false);
        files.AccessibleName = "Files to sort"; files.VirtualMode = true;
        files.Columns["include"].ToolTipText = "Uncheck files you do not want to move. No change occurs until confirmation."; files.Columns["original"].ToolTipText = "Current name. Double-click to preview."; files.Columns["newname"].ToolTipText = "New name without the extension. Double-click or press F2 to edit."; files.Columns["target"].ToolTipText = "Where the file will be moved by Rename & Sort."; files.Columns["state"].ToolTipText = "Ready, numbered for a name conflict, or a problem to fix.";
        // Virtual rows: the grid reads from sortRows on demand, so loading and replanning thousands
        // of files does not create or update thousands of row objects on the UI thread.
        files.CellValueNeeded += (s, e) => {
            if (sortRows == null || e.RowIndex >= sortRows.Count) return; var row = sortRows[e.RowIndex];
            switch (e.ColumnIndex) { case 0: e.Value = row.Included; break; case 1: e.Value = Path.GetFileName(row.Plan.Source); break; case 2: e.Value = row.NewName; break; case 3: e.Value = Path.GetExtension(row.Plan.Source); break; case 4: e.Value = row.Target; break; case 5: e.Value = row.State; break; }
        };
        files.CellValuePushed += (s, e) => { if (sortRows != null && e.RowIndex < sortRows.Count) { if (e.ColumnIndex == 0) sortRows[e.RowIndex].Included = Convert.ToBoolean(e.Value); if (e.ColumnIndex == 2) sortRows[e.RowIndex].NewName = Convert.ToString(e.Value); } };
        files.RowErrorTextNeeded += (s, e) => { if (sortRows != null && e.RowIndex < sortRows.Count) e.ErrorText = sortRows[e.RowIndex].Error ?? ""; };
        files.CellToolTipTextNeeded += (s, e) => {
            if (sortRows == null || e.RowIndex < 0 || e.RowIndex >= sortRows.Count) return; var row = sortRows[e.RowIndex];
            e.ToolTipText = e.ColumnIndex == 1 ? row.Plan.Source + "\nDouble-click to preview." : e.ColumnIndex == 2 ? row.NewName + Path.GetExtension(row.Plan.Source) + "\nDouble-click or press F2 to edit." : e.ColumnIndex == 4 ? row.Target : e.ColumnIndex == 5 && !String.IsNullOrEmpty(row.Error) ? row.Error : "";
        };
        files.CellBeginEdit += (s, e) => { if (planning || busy) e.Cancel = true; };
        files.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2; files.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 2) files.BeginEdit(true); };
        files.CellDoubleClick += (s,e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 0 && e.ColumnIndex != 2 && sortRows != null && e.RowIndex < sortRows.Count) PreviewFile(sortRows[e.RowIndex].Plan.Source); };
        files.CurrentCellDirtyStateChanged += (s,e) => { if (files.IsCurrentCellDirty) files.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        files.CellEndEdit += async (s, e) => { if (e.ColumnIndex == 2) await ReplanRows(); else UpdateButtons(); };
        files.CellValueChanged += (s,e) => { if(e.ColumnIndex == 0) UpdateButtons(); }; files.DataError += (s, e) => { e.ThrowException = false; status.Text = "Invalid value. Please edit the file name again."; }; panel.Controls.Add(files, 0, 4);
        files.Columns["newname"].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        files.CellFormatting += (s, e) => { if (e.ColumnIndex == 5 && e.Value != null) { string text = Convert.ToString(e.Value); if (text.Contains("Invalid") || text.Contains("Failed") || text.Contains("Changed")) e.CellStyle.ForeColor = AppTheme.Dark ? Color.FromArgb(255, 173, 173) : Color.FromArgb(163, 27, 48); else if (text.Contains("conflict")) e.CellStyle.ForeColor = AppTheme.Dark ? Color.FromArgb(255, 216, 141) : Color.FromArgb(141, 87, 0); } };
    }
    // One row of the Sort & Rename preview (virtual grid model).
    internal class SortRow {
        public MovePlan Plan; public string NewName, Target, State = "Ready", Error; public bool Included = true;
    }
    List<SortRow> sortRows;
    internal string SortSource(int index) { return sortRows[index].Plan.Source; }
    void BuildDuplicates() {
        var panel = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(12)), ColumnCount = 1, RowCount = 4};
        duplicateLayout = panel;
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(34))); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(44))); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(28))); panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); duplicatePage.Controls.Add(panel);
        var options = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty}; options.Controls.Add(checkNames); options.Controls.Add(checkExact); options.Controls.Add(checkImages); options.Controls.Add(includeSubfolders); panel.Controls.Add(options, 0, 0);
        foreach (Control c in options.Controls) c.Margin = UiScale.Px(0, 4, 14, 4);
        duplicateOptions = options;
        var actions = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty}; scan = Button(actions, "Scan duplicates", async (s, e) => await Scan(), true); cancelScan = Button(actions, "Cancel scan", (s, e) => { if (cancellation != null) { cancellation.Cancel(); cancelScan.Enabled = false; status.Text = "Canceling scan..."; } });
        duplicateActions = actions;
        clearChecks = Button(actions, "Clear checks", (s, e) => { checkedFiles.Clear(); RenderDuplicates(); RefreshComparisonChecks(); status.Text = "All deletion checkboxes cleared. No files have been deleted."; });
        delete = Button(actions, "Delete selected (0)", async (s, e) => await DeleteSelected());
        delete.Tag = "danger";
        Setup(filter, new string[] {"All potential matches", "Exact duplicate", "Similar name", "Similar image"}, 0, 200); filter.Margin = UiScale.Px(0, 7, 8, 3); actions.Controls.Add(filter);
        filter.SelectedIndexChanged += (s, e) => { bool had = checkedFiles.Count > 0; checkedFiles.Clear(); RenderDuplicates(); if (scanResult != null) status.Text = "Showing " + filter.SelectedItem + " (" + duplicateRows.Count + " file(s))." + (had ? " Deletion checkboxes were cleared." : ""); };
        panel.Controls.Add(actions, 0, 1);
        duplicateHint.Text = "Checkbox = select for deletion. Similar name/image is only a potential match. Nothing is deleted automatically."; panel.Controls.Add(duplicateHint, 0, 2);
        duplicates.Columns.Add(new DataGridViewCheckBoxColumn {Name = "delete", HeaderText = "Delete?", FillWeight = 9, ReadOnly = false, SortMode = DataGridViewColumnSortMode.NotSortable});
        Column(duplicates, "file", "Filename", 22, false); Column(duplicates, "kind", "Detection", 23, false); Column(duplicates, "location", "Full path", 35, false); Column(duplicates, "size", "Size", 11, false);
        duplicates.VirtualMode = true; duplicates.MultiSelect = false; ((SmoothGrid)duplicates).EmptyMessage = "No duplicate results\nChoose detection options, then Scan duplicates.";
        duplicates.CellValueNeeded += (s, e) => { if (e.RowIndex >= duplicateRows.Count) return; var row = duplicateRows[e.RowIndex]; switch (e.ColumnIndex) { case 0: e.Value = checkedFiles.Contains(row.File.Path); break; case 1: e.Value = Path.GetFileName(row.File.Path); break; case 2: e.Value = row.Detection; break; case 3: e.Value = row.File.Path; break; case 4: e.Value = FormatSize(row.File.Length); break; } };
        duplicates.CellValuePushed += (s, e) => { if (rendering || e.ColumnIndex != 0 || e.RowIndex < 0 || e.RowIndex >= duplicateRows.Count) return; string path = duplicateRows[e.RowIndex].File.Path; if (Convert.ToBoolean(e.Value)) { if (!DuplicateSelection.CanSelect(scanResult == null ? null : scanResult.Files, checkedFiles, path)) { status.Text = "Keep at least one identical copy. Uncheck another copy first."; duplicates.InvalidateCell(0,e.RowIndex); RefreshComparisonChecks(); return; } checkedFiles.Add(path); } else checkedFiles.Remove(path); status.Text = checkedFiles.Count + " file(s) checked. No files have been deleted."; UpdateButtons(); RefreshComparisonChecks(); };
        duplicates.CellToolTipTextNeeded += (s, e) => { if (e.RowIndex >= 0 && e.RowIndex < duplicateRows.Count) { var row = duplicateRows[e.RowIndex]; e.ToolTipText = e.ColumnIndex == 0 ? "Check to select this file for deletion (Recycle Bin)." : e.ColumnIndex == 2 ? row.Detection + "\n" + row.Explanation : e.ColumnIndex == 4 ? row.File.Length.ToString("N0") + " bytes" : row.File.Path; } };
        duplicates.AccessibleName = "Duplicate scan results"; duplicates.Columns["delete"].ToolTipText = "Check only files you want to send to the Recycle Bin. Nothing is checked automatically."; duplicates.Columns["kind"].ToolTipText = "Exact duplicate = identical bytes. Similar name/image = potential match only.";
        duplicates.CellFormatting += (s, e) => { if (e.ColumnIndex == 2 && e.Value != null) e.CellStyle.ForeColor = Convert.ToString(e.Value).StartsWith("Exact") ? (AppTheme.Dark ? Color.FromArgb(168, 215, 255) : Color.FromArgb(28, 91, 159)) : (AppTheme.Dark ? Color.FromArgb(255, 216, 141) : Color.FromArgb(141, 87, 0)); };
        duplicates.EditMode = DataGridViewEditMode.EditOnEnter;
        duplicates.CurrentCellDirtyStateChanged += (s, e) => { if (duplicates.IsCurrentCellDirty) duplicates.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        duplicates.CellDoubleClick += (s,e) => { if (e.RowIndex >= 0 && e.ColumnIndex > 0 && e.RowIndex < duplicateRows.Count) PreviewFile(duplicateRows[e.RowIndex].File.Path); };
        duplicates.KeyDown += (s,e) => { if (e.KeyCode == Keys.Enter && duplicates.CurrentCell != null && duplicates.CurrentCell.ColumnIndex > 0) { var file = CurrentFile(); if (file != null) PreviewFile(file.Path); e.Handled = true; e.SuppressKeyPress = true; } };
        duplicates.SelectionChanged += (s, e) => { if (!rendering) { previewTimer.Stop(); previewTimer.Start(); } };
        var split = new SplitContainer {Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = UiScale.Px(1000, 500), SplitterDistance = UiScale.Px(295), Panel1MinSize = UiScale.Px(80), Panel2MinSize = UiScale.Px(140), SplitterWidth = UiScale.Px(7), Margin = Padding.Empty}; split.Panel1.Controls.Add(duplicates); panel.Controls.Add(split, 0, 3);
        duplicateSplit = split; split.SplitterMoved += (s,e) => { if (!adapting && split.Height > split.SplitterWidth) splitRatio = (double)split.SplitterDistance / (split.Height-split.SplitterWidth); };
        tips.SetToolTip(split, "Drag to resize the results and the previews.");
        var review = new TableLayoutPanel {Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = UiScale.Px(0, 6, 0, 0)};
        reviewLayout = review;
        review.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); review.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); review.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.Px(46))); review.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leftActions = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty}; openFile = Button(leftActions, "Open selected file", (s, e) => { var f = CurrentFile(); if (f != null) PreviewFile(f.Path); }); deleteLeftBox = new ThemedCheckBox {Text = "Delete left file", AutoSize = true, Margin = UiScale.Px(8, 11, 0, 0)}; deleteLeftBox.CheckedChanged += (s,e) => { if (!updatingComparisonChecks) ChangeComparisonCheck(CurrentFile(), deleteLeftBox.Checked); }; leftActions.Controls.Add(deleteLeftBox); review.Controls.Add(leftActions, 0, 0);
        rightActions = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty}; ThemeCombo(matches, 275); matches.DropDownWidth = UiScale.Px(600); matches.Margin = UiScale.Px(0, 7, 8, 3); matches.SelectedIndexChanged += (s, e) => ShowMatch(); rightActions.Controls.Add(matches);
        openMatch = Button(rightActions, "Open match", (s, e) => { var f = matches.SelectedItem as MatchItem; if (f != null) PreviewFile(f.File.Path); }); deleteRightBox = new ThemedCheckBox {Text = "Delete right file", AutoSize = true, Margin = UiScale.Px(8, 11, 0, 0)}; deleteRightBox.CheckedChanged += (s,e) => { if (!updatingComparisonChecks) { var f = matches.SelectedItem as MatchItem; ChangeComparisonCheck(f == null ? null : f.File, deleteRightBox.Checked); } }; rightActions.Controls.Add(deleteRightBox); review.Controls.Add(rightActions, 1, 0);
        tips.SetToolTip(openFile, "View the selected file. Images open at original resolution."); tips.SetToolTip(openMatch, "View the file chosen in the match list."); tips.SetToolTip(matches, "Files that match the selected row. Choose one to compare.");
        leftPreviewPanel = PreviewPanel(leftImage,leftInfo); rightPreviewPanel = PreviewPanel(rightImage,rightInfo);
        review.Controls.Add(leftPreviewPanel, 0, 1); review.Controls.Add(rightPreviewPanel, 1, 1); split.Panel2.Controls.Add(review);
    }
    static Control PreviewPanel(PictureBox picture, TextBox info) {
        var p = new TableLayoutPanel {Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = UiScale.Px(0, 0, 8, 0)}; p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiScale.Px(150))); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        picture.Margin = UiScale.Px(0, 0, 8, 0); info.Margin = Padding.Empty; p.Controls.Add(picture, 0, 0); p.Controls.Add(info, 1, 0); return p;
    }
    void ApplyTheme() {
        bool dark = theme.SelectedIndex == 2;
        if (theme.SelectedIndex == 0) try { using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize")) dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0; } catch { }
        if (appliedTheme == dark) return; appliedTheme = dark; AppTheme.Dark = dark; AppTheme.Apply(this);
    }
    void UpdateDestination() {
        dateField.Enabled = !busy && mode.SelectedIndex != 0; granularity.Enabled = !busy && mode.SelectedIndex != 0;
        try { destination.Text = String.IsNullOrWhiteSpace(source.Text) ? "Destination: choose a source folder. Save into is optional; existing category folders are reused." : "Destination: " + Path.GetFullPath(SortEngine.OutputFolder(source.Text.Trim(), output.Text.Trim(), groupSorted.Checked)); }
        catch { destination.Text = "Destination: choose valid source and destination folders."; }
    }
    bool detectionPending;
    void FoldersChanged(object s, EventArgs e) {
        if (updating) return;
        // Existing-layout detection reads the disk, so it runs once typing pauses, off the UI thread.
        folderVersion++; detectionPending = true; folderTimer.Stop(); folderTimer.Start();
        ClearLoaded(); ClearScan(); UpdateDestination(); status.Text = "Folder changed. Load files or scan duplicates again.";
    }
    string GroupingFolder() { return String.IsNullOrWhiteSpace(output.Text) ? source.Text.Trim() : output.Text.Trim(); }
    async void SuggestGroupingAsync() {
        int version = folderVersion; string folder = GroupingFolder(); bool suggestion;
        try { suggestion = await Task.Run(() => SortEngine.SuggestGrouping(folder)); } catch { return; }
        if (IsDisposed || version != folderVersion || busy) return; // outdated: the folder changed again
        detectionPending = false; ApplyGroupingSuggestion(suggestion);
    }
    // Load and Scan wait for a pending detection so the grouping choice is never applied afterwards.
    async Task FlushFolderDetection() {
        if (!detectionPending) return;
        folderTimer.Stop(); int version = ++folderVersion; string folder = GroupingFolder(); bool suggestion = true;
        try { suggestion = await Task.Run(() => SortEngine.SuggestGrouping(folder)); } catch { }
        if (version == folderVersion) { detectionPending = false; ApplyGroupingSuggestion(suggestion); }
    }
    void ApplyGroupingSuggestion(bool suggestion) {
        if (groupSorted.Checked == suggestion) return;
        try { updating = true; groupSorted.Checked = suggestion; } finally { updating = false; }
        UpdateDestination();
    }
    async void SettingsChanged(object s, EventArgs e) { if (updating) return; if (loaded != null) await ReplanRows(); else UpdateDestination(); }
    void ScanSettingsChanged(object s, EventArgs e) { ClearScan(); status.Text = "Scan options changed. Scan again."; }
    void ClearLoaded() {
        loadVersion++; loaded = null; sortRows = null; planInvalid = false; plannedOutput = null;
        if (files.IsCurrentCellInEditMode) files.CancelEdit();
        // Rows.Clear() is a bulk clear; lowering RowCount removes displayed virtual rows one at a time (about 20 s for 3,000 rows).
        files.Rows.Clear(); ((SmoothGrid)files).EmptyMessage = "No files loaded\nChoose a source folder, then Load / Preview."; files.Invalidate(); progress.Value = 0; UpdateButtons();
    }
    void ClearScan() { previewTimer.Stop(); leftPreviewVersion++; rightPreviewVersion++; scanResult = null; checkedFiles.Clear(); duplicateRows.Clear(); duplicates.Rows.Clear(); matches.Items.Clear(); DisposePictures(); thumbnails.Clear(); leftInfo.Text = rightInfo.Text = ""; ResetPlaceholders(); UpdateButtons(); }
    // Thumbnails belong to the bounded cache, which disposes them; the boxes only display them.
    void DisposePictures() { leftImage.Tag = rightImage.Tag = null; leftImage.Image = null; rightImage.Image = null; }
    void ResetPlaceholders() {
        leftImage.Placeholder = scanResult == null ? "Scan, then select a row to preview" : "Select a row to preview";
        rightImage.Placeholder = "The matching file appears here";
    }
    void SetBusy(bool value) {
        busy = value; source.ReadOnly = output.ReadOnly = value; foreach (var b in browseButtons) b.Enabled = !value; duplicates.Enabled = !value;
        mode.Enabled = groupSorted.Enabled = !value; includeSubfolders.Enabled = checkNames.Enabled = checkExact.Enabled = checkImages.Enabled = filter.Enabled = !value;
        if (cleanupScan != null) cleanupScan.Enabled = !value;
        if (largeMinimum != null) largeMinimum.Enabled = !value;
        if (emptyGrid != null) emptyGrid.Enabled = !value;
        if (largeGrid != null) largeGrid.Enabled = !value;
        if (recycleEmpty != null) recycleEmpty.Enabled = !value;
        if (recycleLarge != null) recycleLarge.Enabled = !value;
        if (openLarge != null) openLarge.Enabled = !value;
        if (cleanupWarnings != null) cleanupWarnings.Enabled = !value && cleanupResult != null && cleanupResult.Warnings.Count > 0;
        if (emptyGrid != null) UpdateCleanupActions();
        if (restoreHistory != null) restoreHistory.Enabled = !value && historyGrid.SelectedRows.Count == 1 && Convert.ToString(historyGrid.SelectedRows[0].Cells["state"].Value)=="Moved";
        Cursor = value ? Cursors.AppStarting : Cursors.Default;
        UpdateDestination(); UpdateButtons();
    }
    void UpdateButtons() {
        bool has = loaded != null && loaded.Count > 0;
        if (load == null || delete == null) return;
        load.Enabled = !busy; batch.Enabled = reset.Enabled = !busy && has; selectSortAll.Enabled = selectSortNone.Enabled = !busy && has; renameOnly.Enabled = move.Enabled = !busy && has && !planInvalid && sortRows != null && sortRows.Any(r => r.Included);
        open.Enabled = !busy && plannedOutput != null && Directory.Exists(plannedOutput);
        scan.Enabled = !busy; cancelScan.Enabled = busy && cancellation != null && !cancellation.IsCancellationRequested; delete.Enabled = !busy && checkedFiles.Count > 0;
        string deleteText = "Delete selected (" + checkedFiles.Count + ")"; bool rewrap = delete.Text.Length != deleteText.Length; delete.Text = deleteText; if (rewrap) ApplyResponsiveLayout(); clearChecks.Enabled = !busy && checkedFiles.Count > 0; openFile.Enabled = openMatch.Enabled = !busy && CurrentFile() != null;
        if (details != null) details.Enabled = !busy && scanResult != null && scanResult.Warnings.Count > 0;
    }
    internal async Task LoadFiles() {
        if (files.IsCurrentCellInEditMode) files.EndEdit();
        if (loaded != null && HasNameEdits() && MessageBox.Show(this, "Reload and discard the filename edits?", "Reload files", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        ClearLoaded(); SetBusy(true); status.Text = "Loading files..."; int version = loadVersion;
        try {
            await FlushFolderDetection();
            string src = source.Text.Trim(), dst = SortEngine.OutputFolder(src, output.Text.Trim(), groupSorted.Checked); int m = mode.SelectedIndex, d = dateField.SelectedIndex, g = granularity.SelectedIndex;
            var plans = await Task.Run(() => SortEngine.Plan(src, dst, m, d, g, true));
            if (IsDisposed || version != loadVersion) return; // replaced by a newer request
            loaded = plans; plannedOutput = Path.GetFullPath(dst);
            sortRows = plans.Select(p => new SortRow {Plan = p, NewName = Path.GetFileNameWithoutExtension(p.Source), Target = p.Target, Included = true}).ToList();
            ((SmoothGrid)files).EmptyMessage = "No files to sort\nThis folder has no top-level files. Subfolders, hidden and system files are skipped.";
            files.RowCount = sortRows.Count; files.ClearSelection(); files.Invalidate();
            status.Text = loaded.Count == 0 ? "No top-level files to sort in this folder." : loaded.Count + " file(s) loaded. Double-click New name to edit. Files have not changed.";
        } catch (Exception ex) { Error("Cannot load files", ex); }
        finally { SetBusy(false); }
    }
    bool HasNameEdits() { return sortRows != null && sortRows.Any(r => r.NewName != Path.GetFileNameWithoutExtension(r.Plan.Source)); }
    Dictionary<string, string> ReadNames() {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in sortRows) names[row.Plan.Source] = RenameEngine.ValidateName(row.NewName, Path.GetExtension(row.Plan.Source)); return names;
    }
    // Requests are coalesced: an edit made while a plan runs triggers one more pass with the latest names.
    internal Task ReplanRows() {
        replanRequested = true;
        if (pendingPlan == null || pendingPlan.IsCompleted) pendingPlan = ReplanLoop();
        return pendingPlan;
    }
    async Task ReplanLoop() { while (replanRequested) { replanRequested = false; await RefreshPlan(); } }
    async Task RefreshPlan() {
        if (loaded == null || sortRows == null || busy) return; UpdateDestination(); bool invalid = false;
        int version = loadVersion; var rows = sortRows;
        SetBusy(true); planning = true; status.Text = "Updating preview...";
        try {
            string src = source.Text.Trim(), dst = SortEngine.OutputFolder(src, output.Text.Trim(), groupSorted.Checked), outputPath = Path.GetFullPath(dst);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows) {
                row.Error = null;
                try { names[row.Plan.Source] = RenameEngine.ValidateName(row.NewName, Path.GetExtension(row.Plan.Source)); row.State = "Ready"; }
                catch (Exception ex) { invalid = true; row.Error = ex.Message; row.State = "Invalid name"; row.Target = ""; }
            }
            if (!invalid) {
                int m = mode.SelectedIndex, d = dateField.SelectedIndex, g = granularity.SelectedIndex;
                var plans = await Task.Run(() => SortEngine.Plan(src, dst, m, d, g, true, names));
                if (IsDisposed || version != loadVersion || rows != sortRows) return; // outdated result
                var bySource = plans.ToDictionary(p => p.Source, StringComparer.OrdinalIgnoreCase);
                foreach (var row in rows) {
                    MovePlan proposed;
                    if (!bySource.TryGetValue(row.Plan.Source, out proposed) || proposed.Length != row.Plan.Length || proposed.Modified != row.Plan.Modified) { row.Error = "Source changed; load files again."; row.State = "Changed"; invalid = true; continue; }
                    row.Target = proposed.Target;
                    if (Path.GetFileName(proposed.Target) != names[row.Plan.Source]) row.State = "Numbered (conflict)";
                }
            }
            plannedOutput = outputPath;
            status.Text = invalid ? "Fix the marked names or reload changed files before applying." : "Preview updated. Name conflicts in the sort destination receive a number; existing files are kept.";
        } catch (Exception ex) { invalid = true; status.Text = ex.Message; foreach (var r in rows) r.Error = ex.Message; }
        finally { planning = false; if (version == loadVersion) { planInvalid = invalid; files.Invalidate(); } SetBusy(false); }
    }
    async Task ResetNames() { if (sortRows == null) return; foreach (var r in sortRows) r.NewName = Path.GetFileNameWithoutExtension(r.Plan.Source); files.Invalidate(); await ReplanRows(); }
    async Task BatchRename() {
        if (loaded == null || sortRows == null) return; if (files.IsCurrentCellInEditMode) files.EndEdit(); await ReplanRows();
        if (sortRows == null) return;
        var targets = files.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < sortRows.Count).OrderBy(i => i).Select(i => sortRows[i]).ToList();
        bool all = targets.Count == 0; if (all) targets = sortRows.ToList();
        using (var dialog = new Form {Text = "Batch rename - " + targets.Count + " file(s)" + (all ? " (all loaded files)" : ""), AutoScaleMode = AutoScaleMode.None, Size = UiScale.Px(640, 360), MinimumSize = UiScale.Px(520, 340), StartPosition = FormStartPosition.CenterParent, Font = Font, ShowInTaskbar = false, MinimizeBox = false}) {
            var p = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(20)), RowCount = 5, ColumnCount = 2}; p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiScale.Px(130))); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 5; i++) p.RowStyles.Add(i == 3 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize)); dialog.Controls.Add(p);
            var pattern = new TextBox {Text = "Filename_{number}", Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = UiScale.Px(0, 5, 0, 5), AccessibleName = "Rename pattern"};
            var start = new NumericUpDown {Minimum = 0, Maximum = 1000000, Value = 1, Width = UiScale.Px(130), Margin = UiScale.Px(0, 5, 0, 5), AccessibleName = "Start at"}; var digits = new NumericUpDown {Minimum = 1, Maximum = 8, Value = 3, Width = UiScale.Px(130), Margin = UiScale.Px(0, 5, 0, 5), AccessibleName = "Number digits"};
            p.Controls.Add(new Label {Text = "Pattern", AutoSize = true, Anchor = AnchorStyles.Left}, 0, 0); p.Controls.Add(pattern, 1, 0); p.Controls.Add(new Label {Text = "Start at", AutoSize = true, Anchor = AnchorStyles.Left}, 0, 1); p.Controls.Add(start, 1, 1); p.Controls.Add(new Label {Text = "Number digits", AutoSize = true, Anchor = AnchorStyles.Left}, 0, 2); p.Controls.Add(digits, 1, 2);
            var sample = new Label {Dock = DockStyle.Fill, Padding = UiScale.Px(0, 8, 0, 0)}; p.Controls.Add(sample, 0, 3); p.SetColumnSpan(sample, 2);
            var first = targets[0].Plan;
            Action update = () => { try { sample.Text = "Tokens: {number}, {name} (original name), {date} (modified date)\nExample: " + RenameEngine.Pattern(pattern.Text, first.Source, first.Modified.ToLocalTime(), (int)start.Value, (int)digits.Value) + Path.GetExtension(first.Source) + "\nExtensions are kept. This changes the preview only."; sample.ForeColor = AppTheme.Text; } catch (Exception ex) { sample.Text = ex.Message; sample.ForeColor = AppTheme.Dark ? Color.FromArgb(255, 173, 173) : Color.FromArgb(163, 27, 48); } };
            pattern.TextChanged += (s, e) => update(); start.ValueChanged += (s, e) => update(); digits.ValueChanged += (s, e) => update();
            var actions = new FlowLayoutPanel {Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty}; var apply = Button(actions, "Preview names", (s, e) => {
                try { var values = targets.Select((r, i) => RenameEngine.Pattern(pattern.Text, r.Plan.Source, r.Plan.Modified.ToLocalTime(), (int)start.Value + i, (int)digits.Value)).ToList(); for (int i = 0; i < targets.Count; i++) targets[i].NewName = values[i]; dialog.DialogResult = DialogResult.OK; dialog.Close(); } catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Invalid pattern", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }, true); var cancel = Button(actions, "Cancel", (s, e) => { dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }); dialog.AcceptButton = apply; dialog.CancelButton = cancel; p.Controls.Add(actions, 0, 4); p.SetColumnSpan(actions, 2); AppTheme.Apply(dialog); update(); dialog.ShowDialog(this);
        }
        files.Invalidate(); await ReplanRows();
    }
    async Task ApplyFiles(bool sorting) {
        if (loaded == null || sortRows == null) return; if (files.IsCurrentCellInEditMode) files.EndEdit(); await ReplanRows();
        if (planInvalid || sortRows == null || loaded == null) return;
        List<MovePlan> plans;
        var selected = new HashSet<string>(sortRows.Where(r => r.Included).Select(r => r.Plan.Source), StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0) { status.Text = "Select at least one file to apply."; return; }
        SetBusy(true); status.Text = "Checking files before applying...";
        try {
            var names = ReadNames(); var snapshots = loaded.Where(p => selected.Contains(p.Source)).ToList(); await Task.Run(() => { foreach (var p in snapshots) FileSafety.Verify(p); });
            if (sorting) {
                string src = source.Text.Trim(), dst = plannedOutput; int m = mode.SelectedIndex, d = dateField.SelectedIndex, g = granularity.SelectedIndex;
                plans = await Task.Run(() => SortEngine.Plan(src, dst, m, d, g, true, names));
                var originals = loaded.ToDictionary(l => l.Source, StringComparer.OrdinalIgnoreCase); var targets = sortRows.ToDictionary(r => r.Plan.Source, r => r.Target, StringComparer.OrdinalIgnoreCase);
                if (plans.Count != loaded.Count || plans.Any(p => !originals.ContainsKey(p.Source) || originals[p.Source].Length != p.Length || originals[p.Source].Modified != p.Modified)) throw new IOException("Folder changed. Load files again.");
                if (plans.Any(p => targets[p.Source] != p.Target)) throw new IOException("Destinations changed. Click Load / Preview to review the updated destinations.");
                plans = plans.Where(p => selected.Contains(p.Source)).ToList();
            } else {
                plans = loaded.Where(p => selected.Contains(p.Source)).Select(p => new MovePlan {Source = p.Source, Target = Path.Combine(Path.GetDirectoryName(p.Source), names[p.Source]), Length = p.Length, Modified = p.Modified}).ToList(); await Task.Run(() => RenameEngine.ValidatePlans(plans));
                if (plans.All(p => p.Source == p.Target)) { status.Text = "No names have changed."; return; }
            }
            status.Text = "Ready to apply. Waiting for confirmation...";
        } catch (Exception ex) { Error("Cannot apply changes", ex); return; }
        finally { SetBusy(false); }
        int changedCount = sorting ? plans.Count : plans.Count(p => p.Source != p.Target);
        if (MessageBox.Show(this, sorting ? "Move " + plans.Count + " file(s) using the names and destinations shown?\n\nFiles leave the source folder. Existing files are never overwritten." : "Rename " + changedCount + " file(s) in the original folder?\n\nFiles will stay in their current folder. Extensions are preserved.", sorting ? "Rename & Sort" : "Rename only", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) { status.Text = "Canceled. No files changed."; return; }
        SetBusy(true); progress.Maximum = Math.Max(1, plans.Count); progress.Value = 0; int ok = 0, failed = 0;
        try {
            if (!sorting) { status.Text = "Renaming " + changedCount + " file(s)..."; ok = await Task.Run(() => RenameEngine.Apply(plans)); ClearLoaded(); status.Text = ok + " file(s) renamed in place. Preview cleared."; }
            else {
                var rows = sortRows.ToDictionary(r => r.Plan.Source, StringComparer.OrdinalIgnoreCase);
                foreach (var p in plans) {
                    var row = rows[p.Source];
                    try {
                        var entry = SortHistory.Stage(p);
                        try { await Task.Run(() => SortEngine.Move(p)); SortHistory.Complete(entry); row.State = "Moved"; ok++; }
                        catch (Exception ex) { try { SortHistory.Fail(entry, ex.Message); } catch { } throw; }
                    } catch (Exception ex) { row.State = "Failed"; row.Error = ex.Message; failed++; }
                    progress.Value = Math.Min(progress.Maximum, progress.Value + 1);
                    if ((ok + failed) % 20 == 0 || ok + failed == plans.Count) { status.Text = "Moving files: " + (ok + failed) + " / " + plans.Count + (failed > 0 ? " (" + failed + " failed)" : ""); files.Invalidate(); }
                }
                loadVersion++; loaded = null; planInvalid = false;
                sortRows = sortRows.Where(r => r.State != "Moved").ToList();
                if (sortRows.Count == 0) sortRows = null;
                files.Rows.Clear(); if (sortRows != null) files.RowCount = sortRows.Count; files.Invalidate();
                ((SmoothGrid)files).EmptyMessage = "All files moved\nLoad / Preview again to sort more files.";
                RefreshHistory();
                status.Text = ok + " moved; " + failed + " failed. " + (failed == 0 ? "Preview cleared." : "Only failures remain. Hover Status for details; Load / Preview before retrying.");
            }
            ClearScan();
        } catch (Exception ex) { loaded = null; status.Text = "Operation stopped. Reload before retrying."; Error("Operation stopped", ex); ClearScan(); }
        finally { progress.Value = 0; SetBusy(false); }
    }
    async Task Scan() {
        if (!checkNames.Checked && !checkExact.Checked && !checkImages.Checked) { MessageBox.Show(this, "Choose at least one detection option.", "Scan duplicates", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        ClearScan(); cancellation = new CancellationTokenSource(); SetBusy(true); progress.Style = ProgressBarStyle.Marquee; status.Text = "Starting scan...";
        await FlushFolderDetection();
        string src = source.Text.Trim(), dst; bool recursive = includeSubfolders.Checked, names = checkNames.Checked, exact = checkExact.Checked, images = checkImages.Checked;
        try { dst = SortEngine.OutputFolder(src, output.Text.Trim(), groupSorted.Checked); }
        catch (Exception ex) { cancellation.Dispose(); cancellation = null; progress.Style = ProgressBarStyle.Blocks; SetBusy(false); Error("Cannot scan", ex); return; }
        var token = cancellation.Token; var started = System.Diagnostics.Stopwatch.StartNew();
        var notifier = new Progress<string>(text => { if (busy && cancellation != null && !cancellation.IsCancellationRequested) status.Text = text; }); long lastReport = 0;
        try {
            var found = await Task.Run(() => DuplicateEngine.Scan(src, dst, recursive, names, exact, images, token, text => { long now = started.ElapsedMilliseconds; if (now - Interlocked.Read(ref lastReport) > 150) { Interlocked.Exchange(ref lastReport, now); ((IProgress<string>)notifier).Report(text); } }));
            DisplayScanResult(found); status.Text = "Scanned " + scanResult.Files.Count + " file(s) in " + (started.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s: " + scanResult.Pairs.Count + " match(es), " + scanResult.Warnings.Count + " warning(s). No files selected or deleted.";
            if (scanResult.Warnings.Count > 0) { duplicateHint.Text = "Some files could not be compared. Click Scan details below to review warnings."; ShowWarningsButton(); }
        } catch (OperationCanceledException) { ClearScan(); status.Text = "Scan canceled. No files changed."; }
        catch (Exception ex) { Error("Scan failed", ex); }
        finally { cancellation.Dispose(); cancellation = null; progress.Style = ProgressBarStyle.Blocks; progress.Value = 0; SetBusy(false); }
    }
    Button details;
    void ShowWarningsButton() {
        if (details == null) {
            var parent = openFile.Parent as FlowLayoutPanel;
            details = Button(parent, "Scan details", (s, e) => {
                if (scanResult == null) return;
                using (var d = new Form {Text = "Scan details - " + scanResult.Warnings.Count + " warning(s)", AutoScaleMode = AutoScaleMode.None, Size = UiScale.Px(800, 440), MinimumSize = UiScale.Px(420, 300), StartPosition = FormStartPosition.CenterParent, Font = Font, ShowInTaskbar = false}) {
                    d.Controls.Add(new TextBox {Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Text = String.Join(Environment.NewLine, scanResult.Warnings)}); AppTheme.Apply(d); d.ShowDialog(this);
                }
            });
            tips.SetToolTip(details, "Files that could not be read or compared."); AppTheme.Apply(details); ApplyResponsiveLayout();
        }
    }
    internal void DisplayScanResult(ScanResult result) { ClearScan(); scanResult = result; RenderDuplicates(); }
    void RenderDuplicates() {
        rendering = true;
        try {
            duplicates.Rows.Clear();
            duplicateRows = scanResult == null ? new List<DuplicateViewRow>() : DuplicateView.Build(scanResult.Pairs, filter.SelectedIndex == 0 ? null : Convert.ToString(filter.SelectedItem));
            ((SmoothGrid)duplicates).EmptyMessage = scanResult == null ? "No duplicate results\nChoose detection options, then Scan duplicates." : scanResult.Pairs.Count == 0 ? "No potential duplicates found\nScanned " + scanResult.Files.Count + " file(s)." + (scanResult.Warnings.Count > 0 ? " Some files could not be compared; see Scan details." : "") : scanResult.Warnings.Count > 0 ? "No matches in this view\nSome files could not be compared. Review Scan details." : "No matches in this view\nChoose All potential matches to see every result.";
            duplicates.RowCount = duplicateRows.Count; duplicates.Invalidate();
            duplicateHint.Text = scanResult == null ? "Checkbox = select for deletion. Similar name/image is only a potential match. Nothing is deleted automatically." : duplicateRows.Count + " file(s) shown. Check only the files you want to recycle. Row highlighting does not select for deletion.";
        } finally { rendering = false; ResetPlaceholders(); UpdateButtons(); ShowPair(); }
    }
    void SetSortSelection(bool value) {
        if (sortRows == null || busy) return;
        if (files.IsCurrentCellInEditMode) files.EndEdit();
        foreach (var row in sortRows) row.Included = value;
        files.Invalidate(); UpdateButtons(); status.Text = sortRows.Count(r => r.Included) + " of " + sortRows.Count + " files selected for sorting.";
    }
    void BuildHistory() {
        var layout = new TableLayoutPanel {Dock=DockStyle.Fill, Padding = new Padding(UiScale.Px(12)), ColumnCount=1, RowCount=3};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(45)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(56)));
        historyPage.Controls.Add(layout); historyLayout = layout;
        var actions = new FlowLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty}; historyActions = actions;
        refreshHistory = Button(actions,"Refresh history",(s,e)=>RefreshHistory());
        restoreHistory = Button(actions,"Restore selected",async (s,e)=>await RestoreSelectedHistory(),true);
        layout.Controls.Add(actions,0,0);
        historyGrid.ReadOnly=true; historyGrid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        historyGrid.VirtualMode=true; historyGrid.MultiSelect=false; ((SmoothGrid)historyGrid).EmptyMessage="No sorting history yet\nFiles moved with Rename & Sort are listed here.";
        Column(historyGrid,"date","Date",17,false);
        Column(historyGrid,"source","Original path",32,false);
        Column(historyGrid,"destination","Moved to",32,false);
        Column(historyGrid,"state","State",13,false);
        historyGrid.CellValueNeeded += (s,e) => {
            if (e.RowIndex < 0 || e.RowIndex >= historyEntries.Count) return;
            var entry = historyEntries[e.RowIndex];
            e.Value = e.ColumnIndex == 0 ? (object)entry.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") :
                      e.ColumnIndex == 1 ? (object)entry.Source :
                      e.ColumnIndex == 2 ? (object)entry.Target : entry.State;
        };
        historyGrid.CellToolTipTextNeeded += (s,e) => {
            if (e.RowIndex < 0 || e.RowIndex >= historyEntries.Count) return;
            var entry = historyEntries[e.RowIndex];
            e.ToolTipText = e.ColumnIndex == 3 ? (entry.Error ?? "") :
                                e.ColumnIndex == 1 ? entry.Source : e.ColumnIndex == 2 ? entry.Target : "";
        };
        layout.Controls.Add(historyGrid,0,1);
        layout.Controls.Add(new Label {Text="Only completed moves can be restored. A changed file or occupied original path prevents restore. History is saved in LocalAppData.",Dock=DockStyle.Fill,AutoEllipsis=true,Tag="muted"},0,2);
        historyGrid.SelectionChanged += (s,e)=> { if (restoreHistory != null) restoreHistory.Enabled = !busy && historyGrid.SelectedRows.Count == 1 && Convert.ToString(historyGrid.SelectedRows[0].Cells["state"].Value) == "Moved"; };
        RefreshHistory();
    }
    void RefreshHistory() {
        if (historyGrid == null || historyGrid.IsDisposed || historyGrid.Columns.Count == 0) return;
        try {
            // A single journal read and one virtual row-count change, instead of one
            // DataGridViewRow allocation for every historical operation.
            var entries = SortHistory.All();
            historyEntries = entries;
            historyGrid.Rows.Clear();
            historyGrid.RowCount = entries.Count;
            historyGrid.ClearSelection();
            if (restoreHistory != null) restoreHistory.Enabled=false;
        } catch (Exception ex) { if (status != null) status.Text="Cannot read history: "+ex.Message; }
    }
    async Task RestoreSelectedHistory() {
        if (busy || historyGrid.SelectedRows.Count != 1) return;
        int rowIndex = historyGrid.SelectedRows[0].Index;
        if (rowIndex < 0 || rowIndex >= historyEntries.Count) return;
        string id = historyEntries[rowIndex].Id;
        if (MessageBox.Show(this,"Restore the selected file to its original location? Existing files will NOT be overwritten.\n\n" + Convert.ToString(historyGrid.SelectedRows[0].Cells["source"].Value), "Undo sorting", MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
        SetBusy(true);
        try { await Task.Run(()=>SortHistory.Restore(id)); ClearLoaded(); ClearScan(); status.Text="Restored to original path. Undo history updated."; }
        catch (Exception ex) { Error("Could not restore",ex); }
        finally { SetBusy(false); RefreshHistory(); }
    }
    static string FormatSize(long bytes) { return bytes >= 1048576 ? (bytes / 1048576.0).ToString("0.0") + " MB" : bytes >= 1024 ? (bytes / 1024.0).ToString("0.0") + " KB" : bytes + " B"; }
    ScannedFile CurrentFile() { return duplicates.CurrentRow == null || duplicates.CurrentRow.Index >= duplicateRows.Count ? null : duplicateRows[duplicates.CurrentRow.Index].File; }
    class MatchItem {
        public ScannedFile File; public string Reason;
        public override string ToString() { return Path.GetFileName(File.Path) + " | " + Path.GetDirectoryName(File.Path); }
    }
    void ShowPair() {
        if (rendering) return; previewTimer.Stop(); leftPreviewVersion++; rightPreviewVersion++; DisposePictures(); matches.Items.Clear(); leftInfo.Text = rightInfo.Text = ""; ResetPlaceholders();
        var f = CurrentFile(); if (f == null || scanResult == null) { UpdateButtons(); RefreshComparisonChecks(); return; }
        ShowPreview(leftImage, leftInfo, f, "Selected file");
        matches.BeginUpdate(); foreach (var p in duplicateRows[duplicates.CurrentRow.Index].Matches) matches.Items.Add(new MatchItem {File = p.Left == f ? p.Right : p.Left, Reason = p.Reason}); matches.EndUpdate();
        if (matches.Items.Count > 0) matches.SelectedIndex = 0; UpdateButtons(); RefreshComparisonChecks();
    }
    void ShowMatch() {
        rightPreviewVersion++; rightImage.Tag = null; rightImage.Image = null; rightInfo.Text = "";
        var item = matches.SelectedItem as MatchItem; if (item != null) ShowPreview(rightImage, rightInfo, item.File, item.Reason); RefreshComparisonChecks();
    }
    async void ShowPreview(PreviewBox picture, TextBox label, ScannedFile file, string reason) {
        picture.Tag = file;
        bool left = picture == leftImage; int version = left ? ++leftPreviewVersion : ++rightPreviewVersion;
        string imageInfo = file.Width > 0 ? " | " + file.Width + " x " + file.Height + " px" : "";
        label.Text = reason + Environment.NewLine + Path.GetFileName(file.Path) + Environment.NewLine + FormatSize(file.Length) + imageInfo + Environment.NewLine + "Modified: " + file.Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + Environment.NewLine + file.Path;
        if (!DuplicateEngine.IsImage(file.Path)) { picture.Placeholder = "No image preview\n" + (Path.GetExtension(file.Path).TrimStart('.').ToUpperInvariant() + " file").Trim(); label.Text += Environment.NewLine + "Use Open to review this document or other file."; return; }
        // Cached thumbnails make moving back and forth through results instant and avoid re-reading files.
        string key = ThumbnailCache.Key(file); Bitmap cached = thumbnails.Get(key);
        if (cached != null) { picture.Image = cached; return; }
        picture.Placeholder = "Loading preview...";
        await previewDecode.WaitAsync();
        try {
            if (IsDisposed || version != (left ? leftPreviewVersion : rightPreviewVersion)) return; // a newer selection replaced this one
            cached = thumbnails.Get(key);
            if (cached == null) {
                Bitmap thumbnail = await Task.Run(() => ThumbnailLoader.Load(file.Path, UiScale.Px(420)));
                if (IsDisposed) { thumbnail.Dispose(); return; }
                thumbnails.Add(key, thumbnail, leftImage.Image, rightImage.Image); cached = thumbnail;
            }
            if (version != (left ? leftPreviewVersion : rightPreviewVersion)) return;
            picture.Image = cached;
        } catch { if (!IsDisposed && version == (left ? leftPreviewVersion : rightPreviewVersion)) { picture.Placeholder = "Preview unavailable"; label.Text += Environment.NewLine + "Image preview unavailable. Try Open to use the full viewer or your default app."; } }
        finally { previewDecode.Release(); }
    }
    void BuildUpdates() {
        var panel = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(16)), ColumnCount = 1, RowCount = 9}; updatesLayout = panel;
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 9; i++) panel.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        updatesPage.Controls.Add(panel);
        installedVersionLabel = new Label {Text = "File Sorter FAC (File Automation & Cleanup) — v" + AppInfo.Version + Environment.NewLine + "Created by " + AppInfo.Author, AutoSize = true, UseMnemonic = false, Font = UiScale.Font(12), Margin = UiScale.Px(0, 0, 0, 10)};
        panel.Controls.Add(installedVersionLabel, 0, 0);
        panel.Controls.Add(new Label {Text = "GitHub repository (public owner/repo or HTTPS URL):", AutoSize = true, Margin = UiScale.Px(0, 5, 0, 5)}, 0, 1);
        repoEditor = new TextBox {Dock = DockStyle.Top, Text = ReleaseClient.ReadRepository(), Margin = UiScale.Px(0, 0, 0, 8)};
        panel.Controls.Add(repoEditor, 0, 2);
        var buttons = new FlowLayoutPanel {AutoSize = true, Dock = DockStyle.Top, WrapContents = true};
        saveRepositoryButton = Button(buttons, "Save repository", (s, e) => {
            try { ReleaseClient.SaveRepository(repoEditor.Text); repoEditor.Text = ReleaseClient.ReadRepository(); availableUpdate = null; installUpdateButton.Enabled = false; updateStatus.Text = "Repository saved. Check for updates to see the newest release."; }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"Repository configuration",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        });
        checkUpdateButton = Button(buttons, "Check for Updates", async (s,e) => await CheckForUpdates(true));
        installUpdateButton = Button(buttons, "Update Now", async (s,e) => await DownloadAndInstall()); installUpdateButton.Enabled = false;
        cancelUpdateButton = Button(buttons, "Cancel download", (s,e) => { if (updateCancellation != null) updateCancellation.Cancel(); }); cancelUpdateButton.Enabled = false;
        panel.Controls.Add(buttons, 0, 3);
        releaseNotes = new TextBox {Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Text = "Release notes will appear after checking GitHub Releases."};
        panel.Controls.Add(releaseNotes, 0, 4);
        updateProgress = new ProgressBar {Dock = DockStyle.Top, Height = UiScale.Px(14), Margin = UiScale.Px(0, 10, 0, 6)};
        panel.Controls.Add(updateProgress, 0, 5);
        updateStatus = new Label {Text = "Only stable GitHub Releases with verified SHA-256 assets can be installed.", AutoSize = true, Margin = UiScale.Px(0, 3, 0, 10)};
        panel.Controls.Add(updateStatus, 0, 6);
        panel.Controls.Add(new Label {Text = "Updates require FileSorter.exe and FileSorter.exe.sha256 in the GitHub Release. Your existing executable is backed up to FileSorter.exe.previous.", AutoSize = true, MaximumSize = UiScale.Px(650, 0), Tag = "muted"},0,7);
        panel.Controls.Add(new Label {Text = "If updating fails, see FAC-update-error.txt beside the installed EXE. Use releases from a repository you trust; checksums are not a code-signing substitute.", AutoSize = true, MaximumSize = UiScale.Px(650, 0), Tag = "muted"},0,8);
    }
    async Task CheckForUpdates(bool manual) {
        if (checkingUpdate || installingUpdate || IsDisposed) return;
        string repo = ReleaseClient.ReadRepository();
        if (String.IsNullOrWhiteSpace(repo)) { if (manual) updateStatus.Text = "Save a public GitHub repository first."; return; }
        checkingUpdate = true; checkUpdateButton.Enabled = false; installUpdateButton.Enabled = false; updateStatus.Text = "Checking GitHub Releases...";
        try {
            var release = await Task.Run(() => ReleaseClient.GetLatest(repo));
            if (IsDisposed) return;
            if (!ReleaseClient.IsNewer(release.Tag)) {
                availableUpdate = null; updateStatus.Text = "You're up to date (v" + AppInfo.Version + ").";
                releaseNotes.Text = "Latest stable release: " + release.Tag;
                return;
            }
            availableUpdate = release; releaseNotes.Text = "Available: " + release.Tag + Environment.NewLine + Environment.NewLine + (release.Notes ?? "No release notes.");
            installUpdateButton.Enabled = true; updateStatus.Text = "Update " + release.Tag + " is available. Review the notes before installing.";
            if (!manual && MessageBox.Show(this,"File Sorter FAC " + release.Tag + " is available. Open the Updates tab?", "New release", MessageBoxButtons.YesNo, MessageBoxIcon.Information,MessageBoxDefaultButton.Button2) == DialogResult.Yes) tabs.SelectedTab = updatesPage;
        } catch (Exception ex) { if (!IsDisposed) {availableUpdate = null; updateStatus.Text = "Update check failed: " + ex.Message; if (manual) MessageBox.Show(this,ex.Message,"Cannot check for updates",MessageBoxButtons.OK,MessageBoxIcon.Warning); } }
        finally { checkingUpdate = false; if (!IsDisposed) checkUpdateButton.Enabled = true; }
    }
    async Task DownloadAndInstall() {
        if (availableUpdate == null || checkingUpdate || installingUpdate || busy) return;
        if (MessageBox.Show(this, "Download and install verified File Sorter FAC " + availableUpdate.Tag + "? The application will close and restart. Save other work first.", "Confirm update",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        installingUpdate = true; installUpdateButton.Enabled = false; checkUpdateButton.Enabled = false; saveRepositoryButton.Enabled = false; cancelUpdateButton.Enabled = true;
        updateCancellation = new CancellationTokenSource(); updateProgress.Value = 0;
        updateStatus.Text = "Downloading and verifying the release...";
        try {
            var progressReporter = new Progress<int>(v => { if (!IsDisposed) updateProgress.Value = Math.Max(0,Math.Min(100,v)); });
            string downloaded = await Task.Run(() => ReleaseClient.DownloadVerified(availableUpdate,progressReporter,updateCancellation.Token));
            if (IsDisposed) return;
            updateStatus.Text = "Verified SHA-256. Preparing safe restart..."; cancelUpdateButton.Enabled = false;
            ReleaseClient.LaunchHelper(downloaded);
            Close();
        } catch (Exception ex) { if (!IsDisposed) { updateStatus.Text = "Update failed: " + ex.Message; MessageBox.Show(this, ex.Message,"Update not installed",MessageBoxButtons.OK,MessageBoxIcon.Warning); } }
        finally { installingUpdate = false; if (!IsDisposed) {installUpdateButton.Enabled = availableUpdate != null; checkUpdateButton.Enabled = saveRepositoryButton.Enabled = true; cancelUpdateButton.Enabled = false;} }
    }
    void RefreshComparisonChecks() {
        if (deleteLeftBox == null || deleteRightBox == null) return;
        updatingComparisonChecks = true;
        try {
            var left = CurrentFile(); var right = matches.SelectedItem as MatchItem;
            deleteLeftBox.Enabled = !busy && left != null;
            deleteRightBox.Enabled = !busy && right != null;
            deleteLeftBox.Checked = left != null && checkedFiles.Contains(left.Path);
            deleteRightBox.Checked = right != null && checkedFiles.Contains(right.File.Path);
        } finally { updatingComparisonChecks = false; }
    }
    void ChangeComparisonCheck(ScannedFile file, bool selected) {
        if (file == null || busy) return;
        if (selected && !DuplicateSelection.CanSelect(scanResult == null ? null : scanResult.Files, checkedFiles, file.Path)) {
            status.Text = "Cannot select every identical copy for deletion. Keep at least one.";
            RefreshComparisonChecks(); return;
        }
        if (selected) checkedFiles.Add(file.Path); else checkedFiles.Remove(file.Path);
        duplicates.Invalidate(); UpdateButtons(); RefreshComparisonChecks();
        status.Text = checkedFiles.Count + " file(s) selected for Recycle Bin. No files deleted.";
    }
    async Task DeleteSelected() {
        duplicates.EndEdit(); if (scanResult == null || checkedFiles.Count == 0) return;
        var selected = scanResult.Files.Where(f => checkedFiles.Contains(f.Path)).ToList();
        if (!DuplicateSelection.LeavesCopy(scanResult.Files, checkedFiles)) { MessageBox.Show(this, "At least one identical copy must remain in every duplicate group.", "Keep a copy", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        if (!DeleteConfirmations.Confirm(selected,
            () => MessageBox.Show(this, "Send " + selected.Count + " selected file(s) to the Recycle Bin?\n\nSimilar names/images may be different files. Unchecked files will stay.", "Warning 1 of 2 - Selected duplicates", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK,
            () => { using (var d = new ConfirmRecycleDialog(selected)) return d.ShowDialog(this) == DialogResult.OK; })) { status.Text = "Deletion canceled. No files changed."; return; }
        SetBusy(true); int recycled = 0; bool finished = false;
        try {
            status.Text = "Verifying selected files before recycling...";
            var drives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await Task.Run(() => { DuplicateEngine.VerifyForDeletion(selected); foreach (var f in selected) RecycleService.CheckSupported(f.Path, drives); });
            foreach (var f in selected) {
                status.Text = "Recycling " + (recycled + 1) + " / " + selected.Count + ": " + Path.GetFileName(f.Path);
                await RunSta(() => RecycleService.Send(f, IntPtr.Zero, drives)); recycled++;
            }
            ClearScan(); ClearLoaded(); status.Text = recycled + " file(s) sent to Recycle Bin."; finished = true;
        } catch (Exception ex) {
            ClearScan(); ClearLoaded(); status.Text = recycled + " recycled; operation stopped. Scan again."; Error("Recycling stopped", ex);
        } finally { SetBusy(false); }
        if (finished) { await Scan(); status.Text = recycled + " recycled. " + status.Text; }
    }
    static Task RunSta(Action action) {
        var completion = new TaskCompletionSource<bool>(); var t = new Thread(() => { try { action(); completion.SetResult(true); } catch (Exception ex) { completion.SetException(ex); } }); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); return completion.Task;
    }
    void OpenPath(string path) { if (String.IsNullOrWhiteSpace(path)) return; try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) {UseShellExecute = true}); } catch (Exception ex) { Error("Cannot open", ex); } }
    void Error(string title, Exception ex) { status.Text = title + ": " + ex.Message; MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
}

// Small LRU cache of preview thumbnails (bounded count, each at most about 420 px). It owns the
// bitmaps and disposes them on eviction or Clear; bitmaps currently on screen are never evicted.
public class ThumbnailCache {
    readonly int capacity; readonly Dictionary<string, LinkedListNode<KeyValuePair<string, Bitmap>>> map = new Dictionary<string, LinkedListNode<KeyValuePair<string, Bitmap>>>(StringComparer.OrdinalIgnoreCase);
    readonly LinkedList<KeyValuePair<string, Bitmap>> order = new LinkedList<KeyValuePair<string, Bitmap>>();
    public ThumbnailCache(int capacity) { this.capacity = Math.Max(4, capacity); }
    public int Count { get { return map.Count; } }
    public static string Key(ScannedFile file) { return file.Path + "|" + file.Length + "|" + file.Modified.Ticks; }
    public Bitmap Get(string key) {
        LinkedListNode<KeyValuePair<string, Bitmap>> node; if (!map.TryGetValue(key, out node)) return null;
        order.Remove(node); order.AddFirst(node); return node.Value.Value;
    }
    public void Add(string key, Bitmap bitmap, params Image[] inUse) {
        LinkedListNode<KeyValuePair<string, Bitmap>> existing;
        if (map.TryGetValue(key, out existing)) { order.Remove(existing); map.Remove(key); if (!inUse.Contains(existing.Value.Value) && existing.Value.Value != bitmap) existing.Value.Value.Dispose(); }
        map[key] = order.AddFirst(new KeyValuePair<string, Bitmap>(key, bitmap));
        for (var node = order.Last; map.Count > capacity && node != null; ) {
            var previous = node.Previous;
            if (!inUse.Contains(node.Value.Value) && node.Value.Value != bitmap) { order.Remove(node); map.Remove(node.Value.Key); node.Value.Value.Dispose(); }
            node = previous;
        }
    }
    public void Clear() { foreach (var item in order) item.Value.Dispose(); order.Clear(); map.Clear(); }
}
