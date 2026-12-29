namespace DualDesktopMirror;

/// <summary>Il rettangolo azzurro della selezione a blocco, disegnato sopra lo specchio.</summary>
internal sealed class SelectionOverlay : Form
{
    public SelectionOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(70, 140, 220);
        Opacity = 0.35;
        Bounds = new Rectangle(0, 0, 1, 1);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20; // 0x20 = trasparente al mouse
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.DrawRectangle(Pens.White, 0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
    }
}
