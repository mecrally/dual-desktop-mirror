using System.Drawing.Drawing2D;
using System.Text;

namespace DualDesktopMirror;

/// <summary>Disegna lo sfondo di Windows (file + modalità Riempi/Adatta/Estendi/Centra/Affianca) a misura di un monitor.</summary>
internal static class Wallpaper
{
    public static Bitmap? Render(Size size)
    {
        try
        {
            var sb = new StringBuilder(520);
            Native.SystemParametersInfoW(0x0073 /*SPI_GETDESKWALLPAPER*/, (uint)sb.Capacity, sb, 0);
            string path = sb.ToString();

            string style = "10", tile = "0";
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
            {
                style = k?.GetValue("WallpaperStyle") as string ?? style;
                tile = k?.GetValue("TileWallpaper") as string ?? tile;
            }
            Log.Write($"Sfondo: '{path}' stile={style} affianca={tile}");

            var bmp = new Bitmap(size.Width, size.Height);
            using var g = Graphics.FromImage(bmp);
            g.Clear(SystemColors.Desktop);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return bmp;

            using var src = new Bitmap(path);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            double W = size.Width, H = size.Height;
            switch (style)
            {
                case "2": // Estendi
                    g.DrawImage(src, 0, 0, size.Width, size.Height);
                    break;
                case "6": // Adatta
                {
                    double s = Math.Min(W / src.Width, H / src.Height);
                    int w = (int)(src.Width * s), h = (int)(src.Height * s);
                    g.DrawImage(src, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
                    break;
                }
                case "0" when tile == "1": // Affianca
                    for (int y = 0; y < size.Height; y += src.Height)
                        for (int x = 0; x < size.Width; x += src.Width)
                            g.DrawImage(src, x, y, src.Width, src.Height);
                    break;
                case "0": // Al centro
                    g.DrawImage(src, (size.Width - src.Width) / 2, (size.Height - src.Height) / 2, src.Width, src.Height);
                    break;
                default: // Riempi (10) e Span (22, approssimato)
                {
                    double s = Math.Max(W / src.Width, H / src.Height);
                    int w = (int)Math.Ceiling(src.Width * s), h = (int)Math.Ceiling(src.Height * s);
                    g.DrawImage(src, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
                    break;
                }
            }
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Write("Sfondo: errore " + ex.Message);
            return null;
        }
    }
}
