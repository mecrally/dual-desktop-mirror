namespace DualDesktopMirror;

/// <summary>
/// Finestra senza bordi sul secondo monitor che mostra, in diretta, il desktop vero del monitor principale
/// (anteprima DWM della finestra del desktop) e inoltra mouse e tastiera al desktop vero.
/// Resta sopra lo sfondo e sotto tutte le altre finestre.
/// </summary>
internal sealed class MirrorForm : Form
{
    private const int WM_MOUSEACTIVATE = 0x0021, WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202,
        WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, WM_MBUTTONDOWN = 0x0207,
        WM_MBUTTONUP = 0x0208, WM_MOUSEWHEEL = 0x020A, WM_HOTKEY = 0x0312;
    private const int MA_NOACTIVATE = 3;

    private readonly Options _opt;
    private readonly Screen _src;
    private readonly Screen _dst;
    private System.Windows.Forms.Timer? _timer;
    private Bitmap? _wallpaper;
    private bool _hotkey;
    private StartMenuMover? _startMover;
    private EventWaitHandle? _quitEvent;

    private IntPtr _thumb;
    private IntPtr _thumbSource;
    private IntPtr _top, _listView;
    private List<IntPtr> _hosts = new();
    private string _lastThumbState = "";
    private int _retry;
    private int _zFixes;
    private RemoteList? _remote;
    private MenuRedirector? _menu;
    private DropForwarder? _dropForwarder;
    private bool _lDown, _marquee, _internalDrag;
    private int _downItem, _downMsg;
    private IntPtr _downWParam;
    private POINT _downScreen;
    private Point _downLocal;
    private List<int> _dragItems = new();
    private POINT _dragStartList;
    private SelectionOverlay? _overlay;
    private List<(int Index, Rectangle Rect)> _marqRects = new();
    private readonly HashSet<int> _marqBase = new();
    private readonly HashSet<int> _marqSelected = new();

    private long _lastDownTick;
    private Point _lastDownPos;

    public MirrorForm(Screen source, Screen target, Options opt)
    {
        _src = source;
        _dst = target;
        _opt = opt;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        Bounds = target.Bounds;
        Text = "Dual Desktop Mirror";

    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE; // niente barra, niente Alt+Tab, non ruba il focus
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            Log.Write($"Specchio di {_src.DeviceName} {_src.Bounds} su {_dst.DeviceName} {_dst.Bounds}");
            if (!_opt.NoWallpaper) _wallpaper = Wallpaper.Render(_dst.Bounds.Size);
            _hotkey = Native.RegisterHotKey(Handle, 1, 0x0003 /*Ctrl+Alt*/, 0x51 /*Q*/);
            Log.Write("Hotkey Ctrl+Alt+Q registrata: " + _hotkey);
            StartQuitListener();
            _menu = new MenuRedirector();
            Application.OleRequired();
            _dropForwarder = new DropForwarder(this);
            Log.Write("RegisterDragDrop hr=0x" + Native.RegisterDragDrop(Handle, _dropForwarder).ToString("X8"));
            if (_opt.Start) _startMover = new StartMenuMover(this);
            AttachToDesktop();
            _timer = new System.Windows.Forms.Timer { Interval = 250 };
            _timer.Tick += (_, _) => Maintain();
            _timer.Start();
        }
        catch (Exception ex)
        {
            Log.Write("ERRORE all'avvio: " + ex);
        }
    }

    /// <summary>"DualDesktopMirror.exe --quit" (o Ctrl+Alt+Q) chiude l'istanza in esecuzione: niente icona nell'area di notifica.</summary>
    private void StartQuitListener()
    {
        _quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
        var evt = _quitEvent;
        var t = new Thread(() =>
        {
            try
            {
                evt.WaitOne();
                BeginInvoke(new Action(Close));
            }
            catch { /* chiusura in corso */ }
        }) { IsBackground = true, Name = "AttesaChiusura" };
        t.Start();
    }

    // ── collegamento al desktop vero ──
    private void AttachToDesktop()
    {
        ReleaseThumbnail();
        _lastThumbState = "";

        var d = Native.FindDesktopIcons();
        _top = d.top;
        _listView = d.listView;
        _remote?.Dispose();
        _remote = _listView != IntPtr.Zero ? new RemoteList(_listView) : null;
        _hosts = Native.DesktopHosts();
        Log.Write($"--- Desktop vero ---");
        foreach (IntPtr h in _hosts)
        {
            Log.Write("  " + Native.Describe(h));
            foreach (IntPtr c in Native.DirectChildren(h)) Log.Write("      figlio: " + Native.Describe(c));
        }
        Log.Write($"Finestra con le icone (primo livello)=0x{d.top.ToInt64():X}  DefView=0x{d.defView.ToInt64():X}  ListView=0x{d.listView.ToInt64():X}");

        if (d.top == IntPtr.Zero)
        {
            Log.Write("ERRORE: non trovo la finestra delle icone del desktop");
            return;
        }

        _thumbSource = _opt.Src == "root" ? d.top : Native.FindWindowW("Progman", null);
        if (_thumbSource == IntPtr.Zero) _thumbSource = d.top;
        int hr = Native.DwmRegisterThumbnail(Handle, _thumbSource, out _thumb);
        Log.Write($"DwmRegisterThumbnail(sorgente={_opt.Src} 0x{_thumbSource.ToInt64():X}) hr=0x{hr:X8}");
        if (hr != 0)
        {
            _thumb = IntPtr.Zero;
            return;
        }
        if (Native.DwmQueryThumbnailSourceSize(_thumb, out SIZE sz) == 0)
            Log.Write($"Dimensione della finestra sorgente: {sz.cx}x{sz.cy}");

        UpdateThumbnail();
        EnforceZOrder();
    }

    private void ReleaseThumbnail()
    {
        if (_thumb != IntPtr.Zero)
        {
            Native.DwmUnregisterThumbnail(_thumb);
            _thumb = IntPtr.Zero;
        }
    }

    private void UpdateThumbnail()
    {
        if (_thumb == IntPtr.Zero || _thumbSource == IntPtr.Zero) return;
        if (!Native.GetWindowRect(_thumbSource, out RECT wr)) return;

        // area del monitor di origine, in coordinate della finestra sorgente
        Rectangle b = _src.Bounds;
        var rcSrc = new RECT(b.Left - wr.Left, b.Top - wr.Top, b.Right - wr.Left, b.Bottom - wr.Top);
        var rcDst = new RECT(0, 0, ClientSize.Width, ClientSize.Height);
        string state = $"{rcSrc}->{rcDst}";
        if (state == _lastThumbState) return;

        var props = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_RECTSOURCE | Native.DWM_TNP_OPACITY | Native.DWM_TNP_VISIBLE,
            rcDestination = rcDst,
            rcSource = rcSrc,
            opacity = 255,
            fVisible = 1,
            fSourceClientAreaOnly = 0,
        };
        int hr = Native.DwmUpdateThumbnailProperties(_thumb, ref props);
        Log.Write($"DwmUpdateThumbnailProperties origine={rcSrc} destinazione={rcDst} hr=0x{hr:X8}");
        _lastThumbState = state;
    }

    /// <summary>Questa finestra sopra Progman/WorkerW e sotto tutte le altre.</summary>
    private void EnforceZOrder()
    {
        const uint f = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        Native.SetWindowPos(Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
        foreach (IntPtr h in _hosts)
            if (Native.IsWindow(h)) Native.SetWindowPos(h, Handle, 0, 0, 0, 0, f); // h va sotto di noi
    }

    private bool HostsAreBelow()
    {
        int found = 0;
        IntPtr w = Native.GetWindow(Handle, Native.GW_HWNDNEXT);
        for (int i = 0; i < 300 && w != IntPtr.Zero; i++, w = Native.GetWindow(w, Native.GW_HWNDNEXT))
            if (_hosts.Contains(w)) found++;
        return found >= _hosts.Count(Native.IsWindow);
    }

    private void Maintain()
    {
        if (_thumb == IntPtr.Zero || !Native.IsWindow(_thumbSource))
        {
            // Esplora risorse riavviato (o primo tentativo fallito): riprova ogni 2 secondi
            if (++_retry % 8 == 0) AttachToDesktop();
            return;
        }
        UpdateThumbnail();
        if (!HostsAreBelow())
        {
            EnforceZOrder();
            if (++_zFixes <= 10) Log.Write($"Ordine delle finestre ripristinato (volta {_zFixes})");
        }
    }

    // ── mouse e tastiera: si inoltrano al desktop vero ──
    private POINT ToSourceScreen(IntPtr lParam)
    {
        long l = lParam.ToInt64();
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        double sx = (double)_src.Bounds.Width / Math.Max(1, ClientSize.Width);
        double sy = (double)_src.Bounds.Height / Math.Max(1, ClientSize.Height);
        return new POINT { X = _src.Bounds.X + (int)(x * sx), Y = _src.Bounds.Y + (int)(y * sy) };
    }

    private static IntPtr Pack(int x, int y) => new(((y & 0xFFFF) << 16) | (x & 0xFFFF));

    private static Point LocalPoint(IntPtr lParam)
    {
        long l = lParam.ToInt64();
        return new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
    }

    /// <summary>Spedisce un messaggio del mouse alla lista delle icone vera, con le coordinate del monitor di origine.</summary>
    private void Forward(int msg, IntPtr wParam, POINT screenPt)
    {
        if (_listView == IntPtr.Zero) return;
        var c = screenPt;
        Native.ScreenToClient(_listView, ref c);
        Native.PostMessageW(_listView, msg, wParam, Pack(c.X, c.Y));
    }

    private POINT ToListClient(POINT screenPt)
    {
        var c = screenPt;
        if (_listView != IntPtr.Zero) Native.ScreenToClient(_listView, ref c);
        return c;
    }

    private int HitItem(POINT listClient) => _remote?.HitTest(listClient.X, listClient.Y) ?? -1;

    private void FocusDesktop()
    {
        if (_top != IntPtr.Zero) Native.SetForegroundWindow(_top); // la tastiera (F2, Canc, Ctrl+C...) va al desktop vero
    }

    // ── doppio clic: si apre sul monitor dove hai cliccato ──
    private bool OpenItem(int item)
    {
        if (_remote == null) return false;
        string? name = _remote.ItemText(item);
        if (name == null) return false;
        if (string.Equals(name, DesktopItems.RecycleBinName(), StringComparison.OrdinalIgnoreCase))
        {
            OpenOnMonitor.Run("explorer.exe", "shell:RecycleBinFolder", _dst);
            return true;
        }
        string? path = DesktopItems.ResolvePath(name);
        if (path != null)
        {
            OpenOnMonitor.Run(path, null, _dst);
            return true;
        }
        string? clsid = DesktopItems.VirtualClsidForName(name);
        if (clsid != null)
        {
            OpenOnMonitor.Run("explorer.exe", "::" + clsid, _dst);
            return true;
        }
        return false;
    }

    // ── selezione a blocco ──
    private void BeginMarquee()
    {
        if (_remote == null || !_remote.Ok) return;
        _marquee = true;
        _marqBase.Clear();
        _marqSelected.Clear();
        if ((ModifierKeys & Keys.Control) == 0) _remote.ClearSelection();
        else foreach (int i in _remote.SelectedItems()) _marqBase.Add(i); // con Ctrl si aggiunge a quelle già selezionate
        foreach (int i in _marqBase) _marqSelected.Add(i);
        _marqRects = _remote.AllItemRects();
        _overlay?.Dispose();
        _overlay = new SelectionOverlay();
        _overlay.Show(this);
    }

    private void UpdateMarquee(Point current)
    {
        if (_remote == null || _overlay == null) return;
        Rectangle r = Rectangle.FromLTRB(Math.Min(_downLocal.X, current.X), Math.Min(_downLocal.Y, current.Y),
            Math.Max(_downLocal.X, current.X), Math.Max(_downLocal.Y, current.Y));
        r.Intersect(ClientRectangle);
        _overlay.Bounds = new Rectangle(_dst.Bounds.X + r.X, _dst.Bounds.Y + r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height));

        POINT a = ToListClient(ToSourceScreen(Pack(r.Left, r.Top)));
        POINT b = ToListClient(ToSourceScreen(Pack(r.Right, r.Bottom)));
        var rl = Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y);

        var want = new HashSet<int>(_marqBase);
        foreach ((int idx, Rectangle rect) in _marqRects)
            if (rect.IntersectsWith(rl)) want.Add(idx);
        foreach (int i in want)
            if (_marqSelected.Add(i)) _remote.SetSelected(i, true);
        foreach (int i in _marqSelected.ToList())
            if (!want.Contains(i))
            {
                _marqSelected.Remove(i);
                _remote.SetSelected(i, false);
            }
    }

    private void EndMarquee()
    {
        _marquee = false;
        _overlay?.Close();
        _overlay?.Dispose();
        _overlay = null;
    }

    // ── trascinamento di un'icona dello specchio (vero trascinamento di Windows) ──
    private void StartInternalDrag()
    {
        if (_remote == null || !_remote.Ok)
        {
            _lDown = false;
            Capture = false;
            return;
        }
        Capture = false;
        List<int> selected = _remote.SelectedItems();
        if (!selected.Contains(_downItem))
        {
            // si trascina un'icona non ancora selezionata: la si seleziona con un clic
            Forward(WM_LBUTTONDOWN, _downWParam, _downScreen);
            Forward(WM_LBUTTONUP, IntPtr.Zero, _downScreen);
            selected = new List<int> { _downItem };
        }
        var paths = new List<string>();
        foreach (int i in selected)
        {
            string? n = _remote.ItemText(i);
            string? p = n == null ? null : DesktopItems.ResolvePath(n);
            if (p != null) paths.Add(p);
        }
        _dragItems = selected;
        _dragStartList = ToListClient(_downScreen);

        var data = new DataObject();
        if (paths.Count > 0) data.SetData(DataFormats.FileDrop, paths.ToArray());
        else data.SetData(DataFormats.Text, "icona");

        // l'immagine che segue il puntatore (icona e nome semitrasparenti), come sul desktop di sinistra
        DragGhost? ghost = null;
        try
        {
            RemoteList remote = _remote;
            double scale = (double)ClientSize.Width / Math.Max(1, _src.Bounds.Width);
            ghost = DragGhost.Create(remote, selected, idx =>
            {
                string? n = remote.ItemText(idx);
                return n == null ? null : DesktopItems.ParsingFor(n);
            }, _dragStartList, scale, Cursor.Position);
        }
        catch (Exception ex)
        {
            Log.Write("Immagine di trascinamento: " + ex.Message);
        }
        QueryContinueDragEventHandler follow1 = (_, _) => ghost?.MoveTo(Cursor.Position);
        GiveFeedbackEventHandler follow2 = (_, _) => ghost?.MoveTo(Cursor.Position);
        QueryContinueDrag += follow1;
        GiveFeedback += follow2;

        _internalDrag = true;
        try
        {
            DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            Log.Write("Trascinamento: " + ex.Message);
        }
        finally
        {
            QueryContinueDrag -= follow1;
            GiveFeedback -= follow2;
            if (ghost != null)
            {
                ghost.Close();
                ghost.Dispose();
            }
            _internalDrag = false;
            _lDown = false;
            _dragItems = new List<int>();
        }
    }

    internal bool InternalDrag => _internalDrag;

    /// <summary>Dove cade un trascinamento: su quale voce del desktop vero (o sul vuoto). Chiamato da DropForwarder.</summary>
    internal bool ResolveDrop(POINT screenPt, out string key, out string parsing, out bool background)
    {
        key = "";
        parsing = "";
        background = false;
        Point local = PointToClient(new Point(screenPt.X, screenPt.Y));
        POINT lc = ToListClient(ToSourceScreen(Pack(local.X, local.Y)));
        int item = HitItem(lc);
        if (item >= 0 && _internalDrag && _dragItems.Contains(item)) return false; // sopra se stessa
        if (item < 0)
        {
            background = true;
            key = "vuoto";
            parsing = DesktopItems.UserDesktop;
            return true;
        }
        string? name = _remote?.ItemText(item);
        if (name == null) return false;
        if (string.Equals(name, DesktopItems.RecycleBinName(), StringComparison.OrdinalIgnoreCase))
        {
            key = "cestino";
            parsing = DesktopItems.RecycleBinParsing;
            return true;
        }
        string? path = DesktopItems.ResolvePath(name);
        if (path == null) return false;
        key = path;
        parsing = path;
        return true;
    }

    /// <summary>Un'icona rilasciata sul vuoto si sposta della stessa distanza, a passi di griglia.</summary>
    internal void CompleteReposition(POINT dropScreen)
    {
        if (_remote == null || _dragItems.Count == 0) return;
        Point local = PointToClient(new Point(dropScreen.X, dropScreen.Y));
        POINT dropC = ToListClient(ToSourceScreen(Pack(local.X, local.Y)));
        int dx = dropC.X - _dragStartList.X, dy = dropC.Y - _dragStartList.Y;
        Size sp = _remote.Spacing();
        if (sp.Width > 0) dx = (int)Math.Round(dx / (double)sp.Width) * sp.Width;
        if (sp.Height > 0) dy = (int)Math.Round(dy / (double)sp.Height) * sp.Height;
        foreach (int i in _dragItems)
        {
            Point? pos = _remote.GetPosition(i);
            if (pos != null) _remote.SetPosition(i, pos.Value.X + dx, pos.Value.Y + dy);
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_MOUSEACTIVATE:
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;

            case WM_HOTKEY when m.WParam.ToInt32() == 1:
                Close();
                return;

            case WM_MOUSEMOVE:
            {
                if (_lDown)
                {
                    Point local = LocalPoint(m.LParam);
                    Size ds = SystemInformation.DragSize;
                    bool moved = Math.Abs(local.X - _downLocal.X) > ds.Width / 2 || Math.Abs(local.Y - _downLocal.Y) > ds.Height / 2;
                    if (moved && !_marquee && !_internalDrag)
                    {
                        if (_downItem >= 0) StartInternalDrag(); // resta qui finché non rilasci
                        else BeginMarquee();
                    }
                    if (_marquee) UpdateMarquee(local);
                }
                else
                {
                    Forward(m.Msg, m.WParam, ToSourceScreen(m.LParam));
                }
                return;
            }

            case WM_LBUTTONDOWN:
            case WM_LBUTTONDBLCLK:
            {
                Capture = true;
                Point pos = LocalPoint(m.LParam);
                long now = Environment.TickCount64;
                bool dbl = m.Msg == WM_LBUTTONDBLCLK ||
                    (now - _lastDownTick <= SystemInformation.DoubleClickTime &&
                     Math.Abs(pos.X - _lastDownPos.X) <= SystemInformation.DoubleClickSize.Width &&
                     Math.Abs(pos.Y - _lastDownPos.Y) <= SystemInformation.DoubleClickSize.Height);
                _lastDownTick = dbl ? 0 : now;
                _lastDownPos = pos;
                FocusDesktop();
                // Il clic vero (giù + su) si spedisce al rilascio: così il desktop non avvia trascinamenti suoi.
                _lDown = true;
                _marquee = false;
                _downLocal = pos;
                _downWParam = m.WParam;
                _downMsg = dbl ? WM_LBUTTONDBLCLK : WM_LBUTTONDOWN;
                _downScreen = ToSourceScreen(m.LParam);
                _downItem = HitItem(ToListClient(_downScreen));
                return;
            }

            case WM_LBUTTONUP:
            {
                if (!_lDown) return;
                _lDown = false;
                Capture = false;
                if (_marquee)
                {
                    EndMarquee();
                    return;
                }
                // doppio clic su un'icona: lo apriamo noi, sul monitor giusto
                if (_downMsg == WM_LBUTTONDBLCLK && _downItem >= 0 && OpenItem(_downItem)) return;
                Forward(_downMsg, _downWParam, _downScreen);
                Forward(WM_LBUTTONUP, m.WParam, _downScreen);
                return;
            }

            case WM_RBUTTONDOWN:
                return; // si agisce al rilascio

            case WM_RBUTTONUP:
            {
                // Menu vero di Windows: lo apre il desktop vero sul monitor principale; poi viene spostato qui
                // e il puntatore torna dove l'hai lasciato.
                Point back = Cursor.Position;
                POINT p = ToSourceScreen(m.LParam);
                FocusDesktop();
                _menu?.Begin(_src, _dst, back);
                Native.SetCursorPos(p.X, p.Y);
                Forward(WM_RBUTTONDOWN, new IntPtr(0x0002), p);
                Forward(WM_RBUTTONUP, IntPtr.Zero, p);
                return;
            }

            case WM_MBUTTONDOWN:
            case WM_MBUTTONUP:
                Forward(m.Msg, m.WParam, ToSourceScreen(m.LParam));
                return;

            case WM_MOUSEWHEEL:
            {
                // lParam = posizione sullo schermo; la si riporta sul monitor di origine
                long l = m.LParam.ToInt64();
                var local = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
                POINT p = ToSourceScreen(Pack(local.X, local.Y));
                if (_listView != IntPtr.Zero)
                    Native.PostMessageW(_listView, WM_MOUSEWHEEL, m.WParam, Pack(p.X, p.Y));
                return;
            }
        }
        base.WndProc(ref m);
    }

    // ── finestra ──
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (_wallpaper != null) e.Graphics.DrawImageUnscaled(_wallpaper, 0, 0);
        else base.OnPaintBackground(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateThumbnail();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        try
        {
            _timer?.Stop();
            if (_hotkey) Native.UnregisterHotKey(Handle, 1);
            ReleaseThumbnail();
            _startMover?.Dispose();
            _menu?.Dispose();
            Native.RevokeDragDrop(Handle);
            _overlay?.Dispose();
            _remote?.Dispose();
            _wallpaper?.Dispose();
            Log.Write("Chiusura pulita");
        }
        catch (Exception ex)
        {
            Log.Write("Errore in chiusura: " + ex.Message);
        }
    }
}
