using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

public partial class SorterWindow {
    internal bool CompactLayout {get; private set;}
    internal bool ShortLayout {get; private set;}
    // Scale is read once per process (UiScale caches it). The previous version created a Graphics
    // object for every scaled value, which made each resize step noticeably slow.
    static int Ui(int value) {return UiScale.Px(value);}
    static int FlowHeight(FlowLayoutPanel flow, int available) {
        available = Math.Max(80,available-flow.Padding.Horizontal); int x=0, y=0, height=0;
        foreach (Control control in flow.Controls) {
            Size preferred = control.AutoSize ? control.GetPreferredSize(Size.Empty) : control.Size;
            int width = Math.Max(control.Width,preferred.Width)+control.Margin.Horizontal, h = Math.Max(control.Height,preferred.Height)+control.Margin.Vertical;
            if (x>0 && x+width>available) {y+=height; x=0; height=0;} x+=width; height=Math.Max(height,h);
        }
        return y+height+flow.Padding.Vertical+2;
    }
    // Vertically centers text labels against the taller controls (combo boxes) on the same flow row.
    static void CenterLabels(Control flow, int controlHeight, int rightGap) {
        foreach (Control c in flow.Controls) {
            var label = c as Label; if (label == null) continue;
            int top = Math.Max(0, (controlHeight - label.PreferredHeight) / 2);
            label.Margin = new Padding(0, top + Ui(3), rightGap, Ui(3));
        }
    }
    int LineHeight(Font font) { return TextRenderer.MeasureText("Ag", font).Height; }
    string layoutKey;
    internal void ApplyResponsiveLayout() {
        if (!layoutReady || adapting || IsDisposed) return;
        // One resize raises several SizeChanged events; skip passes whose inputs have not changed.
        string key = ClientSize + "|" + tabs.SelectedIndex + "|" + tabs.DisplayRectangle.Size + "|" + duplicateHint.Text.Length + "|" + delete.Text + "|" + (details != null) + "|" + UiScale.Factor;
        if (key == layoutKey) return;
        adapting = true;
        try {
            bool compact = ClientSize.Width < Ui(820); CompactLayout = compact;
            bool shortWindow = ClientSize.Height < Ui(640); ShortLayout = shortWindow;
            MinimumSize = UiScale.Px(620, 480);
            int line = LineHeight(Font), inputHeight = source.PreferredHeight, buttonHeight = Math.Max(Ui(32), inputHeight + Ui(4));
            foreach (var combo in new ComboBox[] {theme, mode, dateField, granularity, filter, matches}) FitComboHeight(combo);
            int comboHeight = theme.Height;
            mainLayout.SuspendLayout(); headerLayout.SuspendLayout(); folderInputs.SuspendLayout();
            mainLayout.Padding = new Padding(Ui(compact?12:22),Ui(shortWindow?8:14),Ui(compact?12:22),Ui(6));
            // Header: the subtitle is hidden on short windows; fonts are never shrunk.
            Control title = heading.Controls[0], subtitle = heading.Controls[1]; subtitle.Visible = !shortWindow;
            int titleHeight = title.GetPreferredSize(Size.Empty).Height, headerHeight = Math.Max(comboHeight + Ui(6), titleHeight + (shortWindow ? 0 : subtitle.GetPreferredSize(Size.Empty).Height)) + Ui(6);
            headerLayout.ColumnStyles[1].Width = Ui(compact?215:260);
            int themeTop = Math.Max(0, (titleHeight - comboHeight) / 2); theme.Margin = new Padding(0, themeTop, 0, 0);
            foreach (var label in themeLine.Controls.OfType<Label>()) label.Margin = new Padding(0, themeTop + Math.Max(0, (comboHeight - label.PreferredHeight) / 2), Ui(8), 0);
            // Folder rows: label, text box and Browse button share one vertical center.
            int rowHeight = buttonHeight + Ui(compact?6:8), destinationHeight = line + Ui(8);
            folderInputs.ColumnStyles[0].Width = Math.Max(Ui(100), pathLabels.Max(l => l.PreferredWidth) + Ui(14));
            // Measured from the text: GetPreferredSize on a stretched button returns its current width and grew on every pass.
            folderInputs.ColumnStyles[2].Width = Math.Max(Ui(96), browseButtons.Max(b => TextRenderer.MeasureText(b.Text, b.Font).Width) + Ui(32));
            folderInputs.RowStyles[0].Height = folderInputs.RowStyles[1].Height = rowHeight; folderInputs.RowStyles[2].Height = destinationHeight;
            foreach (var b in browseButtons) b.Height = buttonHeight;
            int statusHeight = (compact ? line * 2 : line) + Ui(8);
            mainLayout.RowStyles[0].Height = headerHeight; mainLayout.RowStyles[1].Height = rowHeight * 2 + destinationHeight; mainLayout.RowStyles[3].Height = Ui(6); mainLayout.RowStyles[4].Height = statusHeight;
            Size tabSize = new Size(Ui(compact?150:180), Math.Max(Ui(34), line + Ui(14))); if (tabs.ItemSize != tabSize) tabs.ItemSize = tabSize;
            folderInputs.ResumeLayout(true); headerLayout.ResumeLayout(true); mainLayout.ResumeLayout(true); mainLayout.PerformLayout();

            int pageWidth=Math.Max(Ui(300),tabs.DisplayRectangle.Width), pageHeight=Math.Max(1,tabs.DisplayRectangle.Height);
            int padding=Ui(compact?8:12), contentWidth=pageWidth-padding*2-SystemInformation.VerticalScrollBarWidth-6; // matches the body width used by FitPage (scrollbar + inset)
            sortLayout.Padding=duplicateLayout.Padding=new Padding(padding);
            // Sort & Rename
            CenterLabels(sortOptions, comboHeight, Ui(6));
            int sortOptionsHeight=FlowHeight(sortOptions,contentWidth), sortActionsHeight=FlowHeight(sortActions,contentWidth), groupHeight=groupSorted.GetPreferredSize(Size.Empty).Height+Ui(8);
            int hintHeight=shortWindow?0:(TextRenderer.MeasureText(sortHint.Text,sortHint.Font).Width>contentWidth?line*2:line)+Ui(8); sortHint.Visible=!shortWindow;
            sortLayout.RowStyles[0].Height=sortOptionsHeight; sortLayout.RowStyles[1].Height=groupHeight; sortLayout.RowStyles[2].Height=sortActionsHeight; sortLayout.RowStyles[3].Height=hintHeight;
            int minimumGrid=files.ColumnHeadersHeight+files.RowTemplate.Height*3+Ui(6);
            FitPage(sortPage,sortLayout,pageWidth,pageHeight,sortOptionsHeight+groupHeight+sortActionsHeight+hintHeight+minimumGrid+padding*2);
            // Duplicates
            int dupOptionsHeight=FlowHeight(duplicateOptions,contentWidth), dupActionsHeight=FlowHeight(duplicateActions,contentWidth);
            int dupHint=shortWindow?0:(TextRenderer.MeasureText(duplicateHint.Text,duplicateHint.Font).Width>contentWidth?line*2:line)+Ui(8); duplicateHint.Visible=!shortWindow;
            duplicateLayout.RowStyles[0].Height=dupOptionsHeight; duplicateLayout.RowStyles[1].Height=dupActionsHeight; duplicateLayout.RowStyles[2].Height=dupHint;
            if (reviewLayout.RowCount != (compact?4:2)) {
                // Narrow windows stack the two preview cards; wide windows place them side by side.
                reviewLayout.SuspendLayout(); reviewLayout.Controls.Clear(); reviewLayout.ColumnStyles.Clear(); reviewLayout.RowStyles.Clear(); reviewLayout.ColumnCount=compact?1:2; reviewLayout.RowCount=compact?4:2;
                reviewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,compact?100:50)); if (!compact) reviewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                reviewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,Ui(46))); reviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent,compact?50:100));
                if (compact) {reviewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,Ui(46))); reviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent,50));}
                reviewLayout.Controls.Add(leftActions,0,0); reviewLayout.Controls.Add(leftPreviewPanel,0,1); reviewLayout.Controls.Add(rightActions,compact?0:1,compact?2:0); reviewLayout.Controls.Add(rightPreviewPanel,compact?0:1,compact?3:1); reviewLayout.ResumeLayout(true);
            }
            leftPreviewPanel.Margin=new Padding(0,0,compact?0:Ui(8),compact?Ui(6):0); rightPreviewPanel.Margin=Padding.Empty;
            int cardWidth=compact?contentWidth:contentWidth/2-Ui(8);
            matches.Width=Math.Max(Ui(120),Math.Min(Ui(320),cardWidth-openMatch.GetPreferredSize(Size.Empty).Width-Ui(24)));
            int leftHeight=FlowHeight(leftActions,cardWidth), rightHeight=FlowHeight(rightActions,cardWidth);
            reviewLayout.RowStyles[0].Height=compact?leftHeight:Math.Max(leftHeight,rightHeight); if (compact) reviewLayout.RowStyles[2].Height=rightHeight;
            int cardMinimum=Math.Max(Ui(84),line*4+Ui(8));
            int previewMinimum=(compact?leftHeight+rightHeight+cardMinimum*2+Ui(6):Math.Max(leftHeight,rightHeight)+cardMinimum)+reviewLayout.Padding.Vertical;
            int thumbnailWidth=Ui(compact?110:150); ((TableLayoutPanel)leftPreviewPanel).ColumnStyles[0].Width=thumbnailWidth; ((TableLayoutPanel)rightPreviewPanel).ColumnStyles[0].Width=thumbnailWidth;
            int minimumTable=duplicates.ColumnHeadersHeight+duplicates.RowTemplate.Height*2+Ui(4);
            duplicateSplit.Panel1MinSize=0; duplicateSplit.Panel2MinSize=0;
            FitPage(duplicatePage,duplicateLayout,pageWidth,pageHeight,dupOptionsHeight+dupActionsHeight+dupHint+minimumTable+previewMinimum+duplicateSplit.SplitterWidth+padding*2);
            duplicateLayout.PerformLayout();
            int total=Math.Max(1,duplicateSplit.ClientSize.Height-duplicateSplit.SplitterWidth), tableMin=Math.Min(minimumTable,total/3), previewMin=Math.Max(0,Math.Min(previewMinimum,total-tableMin));
            duplicateSplit.Panel1MinSize=tableMin; duplicateSplit.Panel2MinSize=previewMin;
            int distance=Math.Max(tableMin,Math.Min(total-previewMin,(int)(total*splitRatio))); if (duplicateSplit.SplitterDistance!=distance) duplicateSplit.SplitterDistance=distance;
            duplicates.Columns["location"].Visible=!compact; duplicates.Columns["delete"].MinimumWidth=TextRenderer.MeasureText(duplicates.Columns["delete"].HeaderText,duplicates.Font).Width+Ui(18); duplicates.Columns["file"].MinimumWidth=Ui(140); duplicates.Columns["kind"].MinimumWidth=Ui(150); duplicates.Columns["size"].MinimumWidth=Ui(76);
            files.Columns["ext"].Visible=!compact; files.Columns["ext"].MinimumWidth=TextRenderer.MeasureText(files.Columns["ext"].HeaderText,files.Font).Width+Ui(16); files.Columns["original"].MinimumWidth=Ui(130); files.Columns["newname"].MinimumWidth=Ui(130); files.Columns["target"].MinimumWidth=Ui(160); files.Columns["state"].MinimumWidth=Ui(96);
            // History, Cleanup and Updates: the same scroll-to-fit rule, so their tables and buttons stay usable on small windows.
            int historyBar=FlowHeight(historyActions,contentWidth), historyHint=line*2+Ui(12);
            historyLayout.RowStyles[0].Height=historyBar; historyLayout.RowStyles[2].Height=historyHint;
            FitPage(historyPage,historyLayout,pageWidth,pageHeight,historyBar+historyHint+GridMinimum(historyGrid)+historyLayout.Padding.Vertical);
            Size subTab=new Size(Ui(130),line+Ui(12)); if (cleanupTabs.ItemSize!=subTab) cleanupTabs.ItemSize=subTab;
            var cleanupBody=(TableLayoutPanel)cleanupTabs.TabPages[0].Controls[0]; // both sub-tabs share this layout
            int cleanupBar=Math.Max(Ui(48),FlowHeight(cleanupActions,contentWidth)+Ui(8));
            int cleanupBodyHeight=(int)(cleanupBody.RowStyles[0].Height+cleanupBody.RowStyles[2].Height)+cleanupBody.Padding.Vertical+GridMinimum(emptyGrid);
            FitPage(cleanupPage,cleanupLayout,pageWidth,pageHeight,cleanupBar+subTab.Height+Ui(20)+cleanupBodyHeight+cleanupLayout.Padding.Vertical);
            int updatesHeight=updatesLayout.Padding.Vertical+Ui(90); // release notes keep at least Ui(90)
            foreach (Control c in updatesLayout.Controls) {
                if (c==releaseNotes) continue;
                var flow=c as FlowLayoutPanel; int available=contentWidth-c.Margin.Horizontal;
                updatesHeight+=c.Margin.Vertical+(flow!=null?FlowHeight(flow,available):c is Label?c.GetPreferredSize(new Size(available,0)).Height:c.Height);
            }
            FitPage(updatesPage,updatesLayout,pageWidth,pageHeight,updatesHeight);
            layoutKey = ClientSize + "|" + tabs.SelectedIndex + "|" + tabs.DisplayRectangle.Size + "|" + duplicateHint.Text.Length + "|" + delete.Text + "|" + (details != null) + "|" + UiScale.Factor;
        } finally {adapting=false;}
    }
    static int GridMinimum(DataGridView grid) {return grid.ColumnHeadersHeight+grid.RowTemplate.Height*3+Ui(12);}
    static void FitPage(TabPage page, TableLayoutPanel body, int width, int height, int minimumHeight) {
        // When the window is too short, the tab page scrolls so every control stays reachable.
        bool scroll = minimumHeight > height;
        page.AutoScroll=true; body.Dock=DockStyle.None; body.Location=new Point(page.AutoScrollPosition.X, page.AutoScrollPosition.Y);
        body.Size=new Size(Math.Max(1,width-(scroll?SystemInformation.VerticalScrollBarWidth:0)-4),Math.Max(height-4,minimumHeight));
        page.AutoScrollMinSize=new Size(0,scroll?minimumHeight:0);
    }
    internal static bool HasImagePreview(string path) {return DuplicateEngine.IsImage(path);}
    void PreviewFile(string path) {
        if (busy || String.IsNullOrWhiteSpace(path)) return;
        if (previewRequest != null) {previewRequest(path); return;}
        if (HasImagePreview(path)) {using (var viewer=new ImageViewer(path)) viewer.ShowDialog(this); return;}
        using (var dialog=new Form {Text="File details - "+Path.GetFileName(path),AutoScaleMode=AutoScaleMode.None,Size=UiScale.Px(720,380),MinimumSize=UiScale.Px(460,300),StartPosition=FormStartPosition.CenterParent,Font=Font,ShowInTaskbar=false}) {
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(Ui(18)),RowCount=2,ColumnCount=1}; layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); dialog.Controls.Add(layout);
            string details=Path.GetFileName(path)+Environment.NewLine+Environment.NewLine+path;
            try {var info=new FileInfo(path); if (info.Exists) details+=Environment.NewLine+Environment.NewLine+"Size: "+FormatSize(info.Length)+" ("+info.Length.ToString("N0")+" bytes)"+Environment.NewLine+"Modified: "+info.LastWriteTime.ToString("yyyy-MM-dd HH:mm");} catch {}
            layout.Controls.Add(new TextBox {Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,Text=details},0,0);
            var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,Margin=new Padding(0,Ui(10),0,0)}; Button(actions,"Open in default app",(s,e)=>OpenPath(path),true); var close=Button(actions,"Close",(s,e)=>dialog.Close()); dialog.CancelButton=close; layout.Controls.Add(actions,0,1); AppTheme.Apply(dialog); dialog.ShowDialog(this);
        }
    }
}
