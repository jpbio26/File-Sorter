using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public static class FullImageLoader {
    public static Bitmap Load(string path) {
        using (var original = Image.FromFile(path, true)) {
            if ((long)original.Width * original.Height > 80000000) throw new IOException("This image is too large for the built-in viewer. Use Open in default app.");
            try {
                if (original.PropertyIdList.Contains(0x112)) {
                    int orientation = original.GetPropertyItem(0x112).Value[0];
                    var transforms = new RotateFlipType[] {RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone};
                    if (orientation >= 2 && orientation <= 8) original.RotateFlip(transforms[orientation]);
                }
            } catch (ArgumentException) { }
            return new Bitmap(original); // Detached pixels: no original-file handle is retained.
        }
    }
}

public class ZoomCanvas : ScrollableControl {
    Bitmap image;
    double zoom = 1;
    bool fit = true, dragging;
    Point dragStart, scrollStart;
    public string Message = "Loading original image...";
    public event EventHandler ZoomChanged;
    public double Zoom {get {return zoom;}}
    public bool IsFit {get {return fit;}}
    public Size OriginalSize {get {return image == null ? Size.Empty : image.Size;}}
    public ZoomCanvas() { DoubleBuffered = true; AutoScroll = true; TabStop = true; Resize += (s,e) => { if (fit) Fit(); else Invalidate(); }; }
    public void SetImage(Bitmap bitmap) { if (image != null) image.Dispose(); image = bitmap; Message = ""; Fit(); }
    public void Fit() {
        fit = true; AutoScrollMinSize = Size.Empty;
        zoom = image == null ? 1 : Math.Min(1, Math.Min(Math.Max(1, ClientSize.Width - 24) / (double)image.Width, Math.Max(1, ClientSize.Height - 24) / (double)image.Height));
        RefreshSize(); AutoScrollPosition = Point.Empty;
    }
    public void SetZoom(double value) {
        if (image == null) return;
        double previous = zoom; Point oldScroll = AutoScrollPosition;
        double cx = Math.Max(0, (-oldScroll.X + ClientSize.Width / 2.0 - Math.Max(12, (ClientSize.Width - image.Width * previous) / 2)) / previous);
        double cy = Math.Max(0, (-oldScroll.Y + ClientSize.Height / 2.0 - Math.Max(12, (ClientSize.Height - image.Height * previous) / 2)) / previous);
        fit = false; zoom = Math.Max(.025, Math.Min(8, value)); RefreshSize();
        AutoScrollPosition = new Point(Math.Max(0, (int)(cx * zoom - ClientSize.Width / 2.0 + 12)), Math.Max(0, (int)(cy * zoom - ClientSize.Height / 2.0 + 12)));
    }
    void RefreshSize() {
        AutoScrollMinSize = image == null || fit ? Size.Empty : new Size((int)Math.Ceiling(image.Width * zoom) + 24, (int)Math.Ceiling(image.Height * zoom) + 24);
        Cursor = image == null ? Cursors.Default : Cursors.Hand; Invalidate(); if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty);
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (image == null) { TextRenderer.DrawText(e.Graphics, Message, Font, ClientRectangle, AppTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix); return; }
        int w = Math.Max(1, (int)Math.Round(image.Width * zoom)), h = Math.Max(1, (int)Math.Round(image.Height * zoom));
        int x = Math.Max(12, (ClientSize.Width - w) / 2) + AutoScrollPosition.X, y = Math.Max(12, (ClientSize.Height - h) / 2) + AutoScrollPosition.Y;
        e.Graphics.InterpolationMode = Math.Abs(zoom - 1) < .001 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(image, new Rectangle(x,y,w,h), 0,0,image.Width,image.Height, GraphicsUnit.Pixel);
    }
    protected override void OnMouseWheel(MouseEventArgs e) { SetZoom(zoom * (e.Delta > 0 ? 1.25 : .8)); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left && image != null) { dragging = true; dragStart = e.Location; scrollStart = new Point(-AutoScrollPosition.X,-AutoScrollPosition.Y); Capture = true; Cursor = Cursors.SizeAll; } }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) { AutoScrollPosition = new Point(Math.Max(0,scrollStart.X - (e.X-dragStart.X)), Math.Max(0,scrollStart.Y - (e.Y-dragStart.Y))); Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; Cursor = image == null ? Cursors.Default : Cursors.Hand; }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing && image != null) { image.Dispose(); image = null; } base.Dispose(disposing); }
}

public class ImageViewer : Form {
    readonly string path;
    internal ZoomCanvas Canvas = new ZoomCanvas {Dock = DockStyle.Fill};
    Label zoomText = new Label {AutoSize = true, Padding = UiScale.Px(8,10,0,0)};
    Label information = new Label {Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft};
    TableLayoutPanel layout = new TableLayoutPanel {Dock = DockStyle.Fill, Padding = new Padding(UiScale.Px(14)), ColumnCount = 1, RowCount = 4};
    FlowLayoutPanel toolbar = new FlowLayoutPanel {Dock = DockStyle.Fill, Margin = Padding.Empty};
    TextBox pathBox;
    bool loading, closed, adjustingToolbar, layoutQueued;
    Task imageTask;
    public ImageViewer(string filename) {
        path = filename; Text = "Image viewer - " + Path.GetFileName(path); AutoScaleMode = AutoScaleMode.None; Font = UiScale.Font(10); MinimumSize = UiScale.Px(440,360); Size = UiScale.Px(1050,760); StartPosition = FormStartPosition.CenterParent; KeyPreview = true; ShowInTaskbar = false;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(52))); layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,UiScale.Px(30))); Controls.Add(layout);
        pathBox = new TextBox {Text = path, ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Full image path", TabStop = false, Margin = UiScale.Px(0,0,0,6)};
        layout.Controls.Add(pathBox,0,0); Canvas.AccessibleName = "Image"; Canvas.Margin = Padding.Empty;
        Add("Fit", (s,e) => Canvas.Fit()); Add("100%",(s,e) => Canvas.SetZoom(1)); Add("Zoom -",(s,e) => Canvas.SetZoom(Canvas.Zoom * .8)); Add("Zoom +",(s,e) => Canvas.SetZoom(Canvas.Zoom * 1.25));
        Add("Open in default app", (s,e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) {UseShellExecute = true}); } catch (Exception ex) { MessageBox.Show(this,ex.Message,"Cannot open image"); } });
        Add("Close", (s,e) => Close()); toolbar.Controls.Add(zoomText); layout.Controls.Add(toolbar,0,1); layout.Controls.Add(Canvas,0,2); layout.Controls.Add(information,0,3);
        toolbar.Layout += (s,e) => ResizeToolbar();
        Canvas.ZoomChanged += (s,e) => zoomText.Text = (Canvas.IsFit ? "Fit · " : "") + (Canvas.Zoom * 100).ToString("0") + "%";
        Resize += (s,e) => ResizeToolbar(); toolbar.SizeChanged += (s,e) => ResizeToolbar(); Shown += async (s,e) => { Rectangle area = Screen.FromControl(this).WorkingArea; int gap = UiScale.Px(24); if (Width > area.Width-gap || Height > area.Height-gap) Size = new Size(Math.Min(Width,area.Width-gap),Math.Min(Height,area.Height-gap)); pathBox.SelectionLength = 0; ActiveControl = Canvas; ResizeToolbar(); await LoadOriginal(); };
        KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) Canvas.SetZoom(Canvas.Zoom * 1.25); else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) Canvas.SetZoom(Canvas.Zoom * .8); else if (e.Control && e.KeyCode == Keys.D0) Canvas.Fit(); else return; e.Handled = true; e.SuppressKeyPress = true; };
        AppTheme.Apply(this); information.Text = "Mouse wheel: zoom  |  Drag: pan  |  Esc: close"; ResizeToolbar();
    }
    void Add(string text, EventHandler handler) { var b = new ClearButton {Text = text, AutoSize = true, MinimumSize = UiScale.Px(65,36), Margin = UiScale.Px(0,3,7,3), Padding = UiScale.Px(6,0,6,0), Cursor = Cursors.Hand}; b.Click += handler; toolbar.Controls.Add(b); }
    void ResizeToolbar() {
        if (toolbar.Width < 1 || adjustingToolbar) return; adjustingToolbar=true;
        bool needsLayout=false;
        try {
            int x = 0,y = 0,row = 0;
            foreach (Control c in toolbar.Controls) { Size preferred=c.AutoSize?c.GetPreferredSize(Size.Empty):c.Size; int width=Math.Max(c.Width,preferred.Width)+c.Margin.Horizontal, height=Math.Max(c.Height,preferred.Height)+c.Margin.Vertical; if (x > 0 && x + width > toolbar.ClientSize.Width) {y += row; x = 0; row = 0;} x += width; row = Math.Max(row,height); }
            int wanted=Math.Max(UiScale.Px(46),y+row+UiScale.Px(6)); needsLayout=(int)layout.RowStyles[1].Height!=wanted || toolbar.Height<wanted-toolbar.Margin.Vertical;
            if ((int)layout.RowStyles[1].Height!=wanted) layout.RowStyles[1].Height=wanted;
        } finally {adjustingToolbar=false;}
        if (needsLayout && IsHandleCreated && !closed && !layoutQueued) {
            layoutQueued=true; BeginInvoke((Action)(() => {layoutQueued=false; if (!closed && !IsDisposed) {layout.PerformLayout(); ResizeToolbar();}}));
        }
    }
    internal Task LoadOriginal() {
        if (imageTask!=null && !imageTask.IsCompleted) return imageTask;
        return imageTask=LoadCore();
    }
    async Task LoadCore() {
        if (loading || closed || Canvas.OriginalSize != Size.Empty) return; loading = true;
        try {
            var bitmap = await Task.Run(() => FullImageLoader.Load(path));
            if (closed || IsDisposed) {bitmap.Dispose(); return;}
            Canvas.SetImage(bitmap); information.Text = bitmap.Width + " × " + bitmap.Height + " pixels  |  Original resolution  |  Mouse wheel: zoom · Drag: pan · Esc: close";
        } catch (Exception ex) { if (!closed && !IsDisposed) { Canvas.Message = "Cannot display this image.\n" + ex.Message; Canvas.Invalidate(); information.Text = "Use Open in default app for unsupported or very large images."; } }
        finally { loading = false; }
    }
    protected override void Dispose(bool disposing) { closed = true; base.Dispose(disposing); }
}
