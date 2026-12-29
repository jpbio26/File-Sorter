using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

public partial class SorterWindow {
    TabControl cleanupTabs;
    DataGridView emptyGrid, largeGrid;
    Button cleanupScan, cleanupCancel, recycleEmpty, recycleLarge, openLarge, cleanupWarnings;
    NumericUpDown largeMinimum;
    CleanupScanResult cleanupResult;
    // Keep selection in lightweight path sets. Virtual rows avoid thousands of WinForms
    // DataGridViewRow allocations and keep scrolling responsive on large scans.
    readonly HashSet<string> selectedEmptyFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> selectedLargeFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    CancellationTokenSource cleanupToken;
    string cleanupScanRoot;
    void BuildCleanup() {
        cleanupTabs = new ThemedTabControl {Dock=DockStyle.Fill,SizeMode=TabSizeMode.Fixed};
        var emptyPage = new TabPage("Empty folders"); var largePage = new TabPage("Large files");
        cleanupTabs.TabPages.Add(emptyPage); cleanupTabs.TabPages.Add(largePage);
        var outer = new TableLayoutPanel {Dock=DockStyle.Fill,Padding = new Padding(UiScale.Px(12)),ColumnCount=1,RowCount=2};
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        // The scan toolbar wraps into two rows on compact windows; reserve the height
        // rather than clipping buttons or forcing a horizontal scrollbar.
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(82))); outer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        cleanupPage.Controls.Add(outer); cleanupLayout = outer;
        var actions = new FlowLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty,FlowDirection=FlowDirection.LeftToRight,WrapContents=true,AutoScroll=false}; cleanupActions = actions;
        cleanupScan = Button(actions,"Scan cleanup",async (s,e)=>await ScanCleanup(),true);
        cleanupScan.AccessibleName="Scan for empty folders and large files";
        cleanupScan.AccessibleDescription="Scans the chosen source folder without deleting any files.";
        cleanupCancel = Button(actions,"Cancel scan",(s,e)=>{if(cleanupToken!=null)cleanupToken.Cancel();}); cleanupCancel.Enabled=false;
        cleanupCancel.AccessibleName="Cancel cleanup scan";
        cleanupWarnings = Button(actions,"Scan warnings",(s,e)=>{
            if (cleanupResult == null || cleanupResult.Warnings.Count == 0) return;
            using (var dialog = new Form {Text="Cleanup scan warnings",Size=UiScale.Px(760,440),MinimumSize=UiScale.Px(420,280),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,Font=Font}) {
                dialog.Controls.Add(new TextBox {Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,Text=String.Join(Environment.NewLine, cleanupResult.Warnings) + (cleanupResult.AdditionalWarnings>0 ? Environment.NewLine+cleanupResult.AdditionalWarnings+" more warnings omitted to limit memory use." : "")});
                AppTheme.Apply(dialog); dialog.ShowDialog(this);
            }
        }); cleanupWarnings.Enabled=false;
        actions.Controls.Add(new Label {Text="Min large file (MB)",AutoSize=true,Margin=UiScale.Px(10,10,5,0)});
        largeMinimum = new NumericUpDown {Minimum=1,Maximum=1048576,Value=500,Increment=100,Width=UiScale.Px(100),Margin=UiScale.Px(0,6,5,0)};
        largeMinimum.AccessibleName="Minimum large file size in megabytes";
        largeMinimum.AccessibleDescription="Choose a minimum file size, then scan again.";
        actions.Controls.Add(largeMinimum);
        // The toolbar can wrap on narrow monitors or high DPI. Resize its row to the
        // actual required height so no buttons are clipped or hidden behind the tabs.
        Action resizeToolbar = () => {
            int available = Math.Max(UiScale.Px(220), outer.ClientSize.Width - outer.Padding.Horizontal);
            int needed = Math.Max(UiScale.Px(48), FlowHeight(actions, available) + UiScale.Px(8));
            if (Math.Abs(outer.RowStyles[0].Height-needed) > 1) outer.RowStyles[0].Height=needed;
        };
        outer.SizeChanged += (sender,args) => resizeToolbar();
        outer.HandleCreated += (sender,args) => resizeToolbar();
        outer.Controls.Add(actions,0,0); outer.Controls.Add(cleanupTabs,0,1);
        emptyGrid = NewGrid(); largeGrid=NewGrid();
        BuildCleanupGrid(emptyPage,emptyGrid,true);
        BuildCleanupGrid(largePage,largeGrid,false);
        ClearCleanupResults();
    }
    void BuildCleanupGrid(TabPage page, DataGridView grid, bool empty) {
        grid.AccessibleName = empty ? "Empty folder cleanup results" : "Large file cleanup results";
        grid.AccessibleDescription = "Use the first column to select items; deletion requires two confirmations.";
        var body=new TableLayoutPanel {Dock=DockStyle.Fill,Padding = new Padding(UiScale.Px(6)),ColumnCount=1,RowCount=3};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(40)));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(48)));
        page.Controls.Add(body);
        var commands=new FlowLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty};
        if(empty) recycleEmpty=Button(commands,"Recycle selected folders",async (s,e)=>await RecycleEmpty());
        else {
            openLarge=Button(commands,"Open file location",(s,e)=>{
                if(largeGrid.SelectedRows.Count==0) return;
                int index = largeGrid.SelectedRows[0].Index;
                if (cleanupResult != null && index >= 0 && index < cleanupResult.LargeFiles.Count)
                    OpenPath(Path.GetDirectoryName(cleanupResult.LargeFiles[index].Path));
            });
            recycleLarge=Button(commands,"Recycle selected files",async (s,e)=>await RecycleLarge());
        }
        body.Controls.Add(commands,0,0);
        grid.Columns.Add(new DataGridViewCheckBoxColumn {Name="choose",HeaderText="Select",FillWeight=12,SortMode=DataGridViewColumnSortMode.NotSortable});
        if(empty) Column(grid,"path","Empty folder path",88,false);
        else { Column(grid,"name","Filename",30,false); Column(grid,"size","Size",17,false); Column(grid,"path","Full path",53,false); }
        grid.VirtualMode = true;
        grid.MultiSelect = false;
        grid.ReadOnly = false;
        foreach (DataGridViewColumn column in grid.Columns) column.ReadOnly = column.Name != "choose";
        grid.CellValueNeeded += (s,e) => {
            if (cleanupResult == null || e.RowIndex < 0) return;
            if (empty) {
                if (e.RowIndex >= cleanupResult.EmptyFolders.Count) return;
                string path = cleanupResult.EmptyFolders[e.RowIndex];
                e.Value = e.ColumnIndex == 0 ? (object)selectedEmptyFolders.Contains(path) : path;
            } else {
                if (e.RowIndex >= cleanupResult.LargeFiles.Count) return;
                ScannedFile file = cleanupResult.LargeFiles[e.RowIndex];
                e.Value = e.ColumnIndex == 0 ? (object)selectedLargeFiles.Contains(file.Path) :
                          e.ColumnIndex == 1 ? (object)Path.GetFileName(file.Path) :
                          e.ColumnIndex == 2 ? (object)FormatSize(file.Length) : file.Path;
            }
        };
        grid.CellValuePushed += (s,e) => {
            if (e.ColumnIndex != 0 || busy || cleanupResult == null || e.RowIndex < 0) return;
            string path;
            if (empty) {
                if (e.RowIndex >= cleanupResult.EmptyFolders.Count) return;
                path = cleanupResult.EmptyFolders[e.RowIndex];
            } else {
                if (e.RowIndex >= cleanupResult.LargeFiles.Count) return;
                path = cleanupResult.LargeFiles[e.RowIndex].Path;
            }
            var chosen = empty ? selectedEmptyFolders : selectedLargeFiles;
            if (Convert.ToBoolean(e.Value)) chosen.Add(path); else chosen.Remove(path);
            UpdateCleanupActions();
        };
        grid.CellToolTipTextNeeded += (s,e) => {
            if (cleanupResult == null || e.RowIndex < 0 || e.ColumnIndex == 0) return;
            if (empty && e.RowIndex < cleanupResult.EmptyFolders.Count) e.ToolTipText = cleanupResult.EmptyFolders[e.RowIndex];
            else if (!empty && e.RowIndex < cleanupResult.LargeFiles.Count) e.ToolTipText = cleanupResult.LargeFiles[e.RowIndex].Path;
        };
        grid.SelectionChanged += (s,e) => {
            if (!empty && openLarge != null)
                openLarge.Enabled = !busy && cleanupResult != null && grid.SelectedRows.Count > 0;
        };
        grid.CurrentCellDirtyStateChanged += (s,e)=>{if(grid.IsCurrentCellDirty)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
        body.Controls.Add(grid,0,1);
        UpdateCleanupActions();
        body.Controls.Add(new Label {Text=empty?"Only physically empty subfolders are listed. Selected folders go to Recycle Bin after two confirmations. Rescan for newly empty parent folders.":"Large files are never deleted automatically. Check files, then confirm twice to send them to Recycle Bin.",Tag="muted",Dock=DockStyle.Fill,AutoEllipsis=true},0,2);
    }
    async Task ScanCleanup() {
        if(busy)return;
        string selectedRoot=source.Text.Trim(); long minBytes=(long)largeMinimum.Value*1024*1024;
        try{CleanupScanner.RequireSafeRoot(selectedRoot);}catch(Exception ex){Error("Cannot scan cleanup",ex);return;}
        cleanupToken=new CancellationTokenSource();
        ClearCleanupResults();SetBusy(true);cleanupCancel.Enabled=true;
        progress.Style=ProgressBarStyle.Marquee; status.Text="Scanning empty folders and large files...";
        var scanStarted=System.Diagnostics.Stopwatch.StartNew();
        long lastProgress=0;
        var report = new Progress<Tuple<int,int>>(numbers => {
            if (!IsDisposed && busy && cleanupToken != null && !cleanupToken.IsCancellationRequested)
                status.Text = "Scanning... " + numbers.Item1 + " folders, " + numbers.Item2 + " files checked";
        });
        try {
            var token=cleanupToken.Token;
            var found=await Task.Run(()=>CleanupScanner.Scan(selectedRoot,minBytes,token,(folders,filesCount)=>{
                long ticks=scanStarted.ElapsedMilliseconds;
                if (ticks - Interlocked.Read(ref lastProgress) >= 200) {
                    Interlocked.Exchange(ref lastProgress,ticks);
                    ((IProgress<Tuple<int,int>>)report).Report(Tuple.Create(folders,filesCount));
                }
            }));
            DisplayCleanupResults(found, selectedRoot);
            status.Text=found.EmptyFolders.Count+" empty folders and "+found.LargeFiles.Count+" large files. "+found.TotalWarnings+" warning(s). Nothing deleted.";
        } catch(OperationCanceledException) {status.Text="Cleanup scan canceled. No files changed.";}
        catch(Exception ex){Error("Cleanup scan failed",ex);}
        finally{progress.Style=ProgressBarStyle.Blocks;progress.Value=0;cleanupToken.Dispose();cleanupToken=null;SetBusy(false);cleanupCancel.Enabled=false;}
    }
    internal void DisplayCleanupResults(CleanupScanResult found, string selectedRoot) {
        ClearCleanupResults();
        cleanupResult = found; cleanupScanRoot = Path.GetFullPath(selectedRoot);
        // Virtual rows resolve their values from cleanupResult; no per-file GUI allocations.
        emptyGrid.RowCount = found.EmptyFolders.Count;
        largeGrid.RowCount = found.LargeFiles.Count;
        emptyGrid.ClearSelection(); largeGrid.ClearSelection();
        ((SmoothGrid)emptyGrid).EmptyMessage = found.EmptyFolders.Count == 0 ? "No empty folders found" : "";
        ((SmoothGrid)largeGrid).EmptyMessage = found.LargeFiles.Count == 0 ? "No files meet the size threshold" : "";
        if (cleanupWarnings != null) cleanupWarnings.Enabled = !busy && found.Warnings.Count > 0;
        UpdateCleanupActions();
    }
    void ClearCleanupResults() {
        selectedEmptyFolders.Clear(); selectedLargeFiles.Clear();
        cleanupResult = null; cleanupScanRoot = null;
        // Bulk Rows.Clear is faster on virtual DataGridView than decrementing RowCount.
        emptyGrid.Rows.Clear(); largeGrid.Rows.Clear();
        ((SmoothGrid)emptyGrid).EmptyMessage="No empty folders scanned\nChoose a source folder, then Scan cleanup.";
        ((SmoothGrid)largeGrid).EmptyMessage="No large files scanned\nUse the minimum-size filter, then Scan cleanup.";
        if (cleanupWarnings != null) cleanupWarnings.Enabled=false;
        UpdateCleanupActions();
    }
    void UpdateCleanupActions() {
        if (recycleEmpty != null) {
            recycleEmpty.Text = "Recycle selected folders (" + selectedEmptyFolders.Count + ")";
            recycleEmpty.Enabled = !busy && selectedEmptyFolders.Count > 0;
        }
        if (recycleLarge != null) {
            recycleLarge.Text = "Recycle selected files (" + selectedLargeFiles.Count + ")";
            recycleLarge.Enabled = !busy && selectedLargeFiles.Count > 0;
        }
        if (openLarge != null) openLarge.Enabled = !busy && cleanupResult != null && largeGrid.SelectedRows.Count > 0;
    }
    bool ConfirmCleanup(int count, string kind, IEnumerable<string> names) {
        if(count==0){MessageBox.Show(this,"Check at least one item first.","Nothing selected",MessageBoxButtons.OK,MessageBoxIcon.Information);return false;}
        if(MessageBox.Show(this,"Recycle "+count+" selected "+kind+"? No permanent deletion fallback is used.","Confirmation 1 of 2",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return false;
        string listing=String.Join(Environment.NewLine,names.Take(15).ToArray())+(count>15?Environment.NewLine+"... and "+(count-15)+" more":"");
        return MessageBox.Show(this,"FINAL CONFIRMATION: Send these "+kind+" to Windows Recycle Bin?\n\n"+listing,"Confirmation 2 of 2",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    async Task RecycleEmpty() {
        if(busy || cleanupResult==null || cleanupScanRoot==null)return;
        emptyGrid.EndEdit();
        var folders=cleanupResult.EmptyFolders.Where(path=>selectedEmptyFolders.Contains(path)).ToList();
        if(!ConfirmCleanup(folders.Count,"empty folders",folders))return;
        SetBusy(true);int count=0;var drives=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            // Check everything first so a path that changed does not cause a partial cleanup unnecessarily.
            await Task.Run(()=>{foreach(var folder in folders){CleanupScanner.ValidateEmptyFolder(cleanupScanRoot,folder);RecycleService.CheckSupported(folder,drives);}});
            foreach(var folder in folders){await RunSta(()=>RecycleService.SendEmptyFolder(cleanupScanRoot,folder,IntPtr.Zero,drives));count++;}
            status.Text=count+" empty folders sent to Recycle Bin. Scan again to find newly empty parents.";
        }catch(Exception ex){Error(count+" recycled; cleanup stopped",ex);}
        finally{ClearCleanupResults();SetBusy(false);}
    }
    async Task RecycleLarge() {
        if(busy || cleanupResult==null || cleanupScanRoot==null)return;
        largeGrid.EndEdit();
        var selected=cleanupResult.LargeFiles.Where(file=>selectedLargeFiles.Contains(file.Path)).ToList();
        if(!ConfirmCleanup(selected.Count,"large files",selected.Select(f=>f.Path)))return;
        SetBusy(true);int count=0;var drives=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            await Task.Run(()=>{
                CleanupScanner.RequireSafeRoot(cleanupScanRoot);
                foreach(var file in selected){
                    if(!Path.GetFullPath(file.Path).StartsWith(cleanupScanRoot.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new IOException("File is outside selected scan folder.");
                    FileSafety.Verify(file.Snapshot());
                    file.Hash=FileSafety.Hash(file.Path,CancellationToken.None);
                    DuplicateEngine.VerifyForDeletion(new ScannedFile[] {file});
                    RecycleService.CheckSupported(file.Path,drives);
                }
            });
            foreach(var file in selected){
                await RunSta(()=>RecycleService.Send(file,IntPtr.Zero,drives));count++;
            }
            status.Text=count+" large files sent to Recycle Bin.";
        }catch(Exception ex){Error(count+" recycled; cleanup stopped",ex);}
        finally{ClearCleanupResults();SetBusy(false);}
    }
}
