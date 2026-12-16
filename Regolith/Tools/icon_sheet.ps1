param([string]$Tsv, [string]$Out, [string]$FontFile, [switch]$Mock)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Drawing.Text; using System.IO; using System.Linq;
public static class Sheet {
  public static string FontPath;
  // The badge geometry, liquid marker, ink choice and lettering box are GasCore's own (RuntimeGasIconFactory, GasIconSymbolLayout); only the font differs.
  static bool Diamond(double x, double y, double half, double r) { double a = x - 64, b = y - 64, p = Math.Abs((a + b) * 0.7071067811865476), q = Math.Abs((b - a) * 0.7071067811865476), n = half - r; double u = p - n, v = q - n; double o = Math.Sqrt(Math.Pow(Math.Max(u,0),2) + Math.Pow(Math.Max(v,0),2)); return o + Math.Min(Math.Max(u, v), 0) <= r; }
  static bool Marker(double x, double y) { double w = 96.5 + 3 * Math.Sin((x - 11) * Math.PI * 2 / 43); if (y >= w) return true; if (y < 17 || y > 43) return false; double h; if (y <= 34) h = 9 * (y - 17) / 17; else { double d = y - 34; h = Math.Sqrt(Math.Max(0, 81 - d * d)); } return Math.Abs(x - 64) <= h; }
  static double Lin(double c) { return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
  static float[,] Mask(string symbol) {
    var fonts = new PrivateFontCollection(); fonts.AddFontFile(FontPath); var fam = fonts.Families[0]; var style = FontStyle.Bold;
    using (var path = new GraphicsPath()) {
      float x = 0; var fmt = StringFormat.GenericTypographic;
      int i = 0;
      while (i < symbol.Length) {
        bool dig = char.IsDigit(symbol[i]); int j = i; while (j < symbol.Length && char.IsDigit(symbol[j]) == dig) j++;
        string part = symbol.Substring(i, j - i); float size = dig ? 62f : 100f; float y = dig ? 50f : 0f;
        using (var seg = new GraphicsPath()) { seg.AddString(part, fam, (int)style, size, new PointF(0, y), fmt); var b = seg.GetBounds(); using (var m = new Matrix()) { m.Translate(x - b.Left, 0); seg.Transform(m); } path.AddPath(seg, false); x += b.Width + 6; }
        i = j;
      }
      var r = path.GetBounds(); int w = (int)Math.Ceiling(r.Width) + 2, h = (int)Math.Ceiling(r.Height) + 2;
      using (var bmp = new Bitmap(w, h)) { using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(1 - r.Left, 1 - r.Top); g.FillPath(Brushes.White, path); }
        var a = new float[w - 2, h - 2]; for (int px = 0; px < w - 2; px++) for (int py = 0; py < h - 2; py++) a[px, py] = bmp.GetPixel(px + 1, py + 1).A / 255f; return a; }
    }
  }
  static float Sample(float[,] m, double u, double v) { if (u < 0 || u > 1 || v < 0 || v > 1) return 0; int x = Math.Min(m.GetLength(0) - 1, (int)(u * m.GetLength(0))), y = Math.Min(m.GetLength(1) - 1, (int)(v * m.GetLength(1))); return m[x, y]; }
  public static Bitmap Badge(string symbol, string hex, bool liquid, bool reg) {
    var body = ColorTranslator.FromHtml(hex); bool light = 0.2126 * Lin(body.R / 255.0) + 0.7152 * Lin(body.G / 255.0) + 0.0722 * Lin(body.B / 255.0) >= 0.36; var inkNow = light ? Color.FromArgb(18, 18, 18) : Color.White; var rim = reg ? inkNow : Color.White;
    var c = ColorTranslator.FromHtml(hex); var bmp = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
    for (int row = 0; row < 128; row++) for (int col = 0; col < 128; col++) { double sr = 0, sg = 0, sb = 0; int n = 0;
      for (int k = 0; k < 4; k++) for (int l = 0; l < 4; l++) { double x = col + (l + 0.5) / 4, y = row + (k + 0.5) / 4; if (Diamond(x, y, 43.5, 7.5)) { var p = rim; if (Diamond(x, y, 39.5, 5.5) && (!liquid || !Marker(x, y))) p = c; sr += p.R; sg += p.G; sb += p.B; n++; } }
      if (n > 0) bmp.SetPixel(col, row, Color.FromArgb((int)Math.Round(255.0 * n / 16), (int)Math.Round(sr / n), (int)Math.Round(sg / n), (int)Math.Round(sb / n))); }
    var m = Mask(symbol); double aspect = (double)m.GetLength(0) / m.GetLength(1); int count = symbol.Trim().Length; double maxw = 49; if (count >= 4) { maxw = 69; aspect = Math.Min(aspect, 2.65); }
    double w = aspect >= maxw / 33 ? maxw : 33 * aspect, h = aspect >= maxw / 33 ? maxw / aspect : 33; if (reg) { bool lng = count >= 4; double wCap = lng ? 72 : 56, hCap = liquid ? 34 : 38; w *= 1.05; h *= 1.05; if (w > wCap) { h *= wCap / w; w = wCap; } if (h > hCap) { w *= hCap / h; h = hCap; } }
    double left = 64 - w / 2, top = 64 - h / 2 + (reg && liquid ? 3 : 0); double grow = reg ? 0.5 : 1.25;
    var ink = 0.2126 * Lin(c.R / 255.0) + 0.7152 * Lin(c.G / 255.0) + 0.0722 * Lin(c.B / 255.0) >= 0.36 ? Color.FromArgb(18, 18, 18) : Color.White;
    for (int row = Math.Max(0, (int)top); row <= Math.Min(127, (int)Math.Ceiling(top + h)); row++) for (int col = Math.Max(0, (int)left); col <= Math.Min(127, (int)Math.Ceiling(left + w)); col++) {
      double u = (col + 0.5 - left) / w, v = (row + 0.5 - top) / h; if (u < 0 || u > 1 || v < 0 || v > 1) continue; float cov = 0;
      for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) cov = Math.Max(cov, Sample(m, u + i * grow / w, v + j * grow / h));
      if (cov <= 0) continue; var b = bmp.GetPixel(col, row); bmp.SetPixel(col, row, Color.FromArgb(b.A, (int)Math.Round(b.R + (ink.R - b.R) * cov), (int)Math.Round(b.G + (ink.G - b.G) * cov), (int)Math.Round(b.B + (ink.B - b.B) * cov))); }
    return bmp;
  }

  static bool Light(Color c) { return 0.2126 * Lin(c.R / 255.0) + 0.7152 * Lin(c.G / 255.0) + 0.0722 * Lin(c.B / 255.0) >= 0.36; }
  static void Line(Bitmap bmp, string text, double cy, double maxW, double maxH, Color inkA, Color inkB) {
    var m = Mask(text); double aspect = (double)m.GetLength(0) / m.GetLength(1); double w = maxH * aspect, h = maxH; if (w > maxW) { w = maxW; h = w / aspect; }
    double left = 64 - w / 2, top = cy - h / 2;
    for (int row = Math.Max(0, (int)top); row <= Math.Min(127, (int)Math.Ceiling(top + h)); row++) for (int col = Math.Max(0, (int)left); col <= Math.Min(127, (int)Math.Ceiling(left + w)); col++) {
      double u = (col + 0.5 - left) / w, v = (row + 0.5 - top) / h; if (u < 0 || u > 1 || v < 0 || v > 1) continue; float cov = 0;
      for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) cov = Math.Max(cov, Sample(m, u + i * 0.5 / w, v + j * 0.5 / h));
      if (cov <= 0) continue; var ink = col < 64 ? inkA : inkB; var b = bmp.GetPixel(col, row); bmp.SetPixel(col, row, Color.FromArgb(b.A, (int)Math.Round(b.R + (ink.R - b.R) * cov), (int)Math.Round(b.G + (ink.G - b.G) * cov), (int)Math.Round(b.B + (ink.B - b.B) * cov))); }
  }
  // hydrate: a melt in its own water carries a water-blue stripe along the upper right edge, the same geometry as HydrateStripe in Content/GasIconArt.cs.
  // Render sets it from the row's name ("Molten ... hydrate"), so make_icon_sheet.py needs no change.
  public static Bitmap Split(string l1, string l2, string hexA, string hexB, bool liquid, bool allDark = false, bool hydrate = false) {
    var a = ColorTranslator.FromHtml(hexA); var c = ColorTranslator.FromHtml(hexB); var dark = Color.FromArgb(18, 18, 18); var edge = allDark || (Light(a) && Light(c)) ? dark : Color.White; var ia = allDark || Light(a) ? dark : Color.White; var ib = allDark || Light(c) ? dark : Color.White; var bmp = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
    for (int row = 0; row < 128; row++) for (int col = 0; col < 128; col++) { double sr = 0, sg = 0, sb = 0; int n = 0;
      for (int k = 0; k < 4; k++) for (int l = 0; l < 4; l++) { double x = col + (l + 0.5) / 4, y = row + (k + 0.5) / 4; if (Diamond(x, y, 43.5, 7.5)) { var p = edge; if (Diamond(x, y, 39.5, 5.5) && (!liquid || !Marker(x, y))) p = hydrate && ((x - 64) + (64 - y)) * 0.7071067811865476 >= 26.5 ? ColorTranslator.FromHtml("#00509C") : x < 64 ? a : c; sr += p.R; sg += p.G; sb += p.B; n++; } }
      if (n > 0) bmp.SetPixel(col, row, Color.FromArgb((int)Math.Round(255.0 * n / 16), (int)Math.Round(sr / n), (int)Math.Round(sg / n), (int)Math.Round(sb / n))); }
    if (l2.Length == 0) Line(bmp, l1, liquid ? 67 : 64, l1.Length >= 4 ? 72 : 56, liquid ? 29 : 33, ia, ib);
    else { Line(bmp, l1, liquid ? 55 : 49, 60, 21, ia, ib); Line(bmp, l2, liquid ? 80 : 77, 66, 21, ia, ib); }
    return bmp;
  }
  public static void Propose(string tsv, string outPath) {
    var rows = File.ReadAllLines(tsv).Where(x => x.Length > 0).Select(x => x.Split('\t')).ToList(); int cols = 4, cw = 310, rh = 196, width = cols * cw + 40, height = 110 + ((rows.Count + cols - 1) / cols) * rh + 20;
    using (var img = new Bitmap(width, height)) using (var g = Graphics.FromImage(img)) using (var title = new Font("Segoe UI", 20, FontStyle.Bold)) using (var label = new Font("Segoe UI", 10.5f)) using (var small = new Font("Segoe UI", 10)) {
      g.Clear(Color.FromArgb(40, 44, 52)); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; var centre = new StringFormat { Alignment = StringAlignment.Center };
      g.DrawString("Suggested restyle (mock-up only, not in the mod)", title, Brushes.White, 20, 14);
      g.DrawString("In each pair: now on the left, an option on the right.", small, Brushes.LightGray, 22, 62);
      for (int i = 0; i < rows.Count; i++) { var r = rows[i]; int cx = 20 + (i % cols) * cw, cy = 100 + (i / cols) * rh; bool liq = r[3] == "1";
        using (var back = new SolidBrush(Color.FromArgb(54, 59, 69))) g.FillRectangle(back, cx + 4, cy + 2, cw - 8, rh - 8);
        using (var o = Badge(r[1], r[2], liq, true)) g.DrawImage(o, cx + cw / 2 - 138, cy + 6, 128, 128);
        using (var nb = Split(r[4], r[5], r[6], r[7], liq, r.Length > 8 && r[8] == "dark")) g.DrawImage(nb, cx + cw / 2 + 10, cy + 6, 128, 128);
        g.DrawString("\u2192", title, Brushes.Gold, cx + cw / 2 - 14, cy + 48);
        g.DrawString(r[0], label, Brushes.White, new RectangleF(cx + 8, cy + 140, cw - 16, 44), centre); }
      img.Save(outPath, ImageFormat.Png); } }
  // A 'split' pair row may give a picture file in its liquid column (column 6, ending .png) in place of colours: our drawn vapour beside the game's own liquid picture.
  public static void Render(string tsv, string outPath) {
    var rows = File.ReadAllLines(tsv).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
    var sections = rows.Select(r => r[0]).Distinct().ToList(); const int width = 1240, margin = 20, head = 46;
    int height = 100; foreach (var s in sections) { int n = rows.Count(r => r[0] == s); int cols = s[0] == 'P' ? 4 : 6; height += head + ((n + cols - 1) / cols) * (s[0] == 'P' ? 190 : 196); } height += 50;
    using (var img = new Bitmap(width, height)) using (var g = Graphics.FromImage(img))
    using (var title = new Font("Segoe UI", 22, FontStyle.Bold)) using (var sec = new Font("Segoe UI", 15, FontStyle.Bold)) using (var label = new Font("Segoe UI", 11, FontStyle.Regular)) using (var small = new Font("Segoe UI", 9))
    {
      g.Clear(Color.FromArgb(40, 44, 52)); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      var centre = new StringFormat { Alignment = StringAlignment.Center };
      g.DrawString(tsv.Contains("restyle") ? "Suggested restyle (mock-up only, not in the mod)" : "Chemical icons: base game, GasCore packs and Regolith", title, Brushes.White, margin, 16);
      g.DrawString("GC = from a GasCore pack. A droplet and wave mark a liquid. Left of each pair is the gas, right the liquid.", small, Brushes.LightGray, margin, 66);
      int y = 100;
      foreach (var s in sections) {
        bool pairs = s[0] == 'P'; var list = rows.Where(r => r[0] == s).ToList(); int cols = pairs ? 4 : 6, cw = (width - 2 * margin) / cols, rh = pairs ? 190 : 196;
        g.DrawString(s.Substring(2), sec, Brushes.Gold, margin, y + 8); y += head;
        for (int i = 0; i < list.Count; i++) { var r = list[i]; int cx = margin + (i % cols) * cw, cy = y + (i / cols) * rh;
          using (var back = new SolidBrush(Color.FromArgb(54, 59, 69))) g.FillRectangle(back, cx + 4, cy + 2, cw - 8, rh - 8);
          bool reg = r[2] == "reg";
          if (r[2] == "split") { var t = r[3].Split(';'); if (r[4].Length > 0 && r[5].Length == 0) { var cg = r[4].Split(';'); using (var a = Split(t[0], t[1], cg[0], cg[1], false)) g.DrawImage(a, cx + cw / 2 - 64, cy + 4, 128, 128); } else if (r[4].Length > 0) { var cg = r[4].Split(';'); var cl = r[5].Split(';'); using (var a = Split(t[0], t[1], cg[0], cg[1], false)) g.DrawImage(a, cx + cw / 2 - 132, cy + 4, 128, 128); using (var b = r[5].EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? new Bitmap(r[5]) : Split(t[0], t[1], cl[0], cl[1], true)) g.DrawImage(b, cx + cw / 2 + 4, cy + 4, 128, 128); } else { var cl = r[5].Split(';'); using (var b = Split(t[0], t[1], cl[0], cl[1], true, t.Length > 2, r[1].StartsWith("Molten ") && r[1].EndsWith("hydrate", StringComparison.OrdinalIgnoreCase))) g.DrawImage(b, cx + cw / 2 - 64, cy + 4, 128, 128); } }
          else if (r[2] == "file") { bool both = r[4].Length > 0 && r[5].Length > 0; if (r[4].Length > 0) using (var a = new Bitmap(r[4])) g.DrawImage(a, both ? cx + cw / 2 - 132 : cx + cw / 2 - 64, cy + 4, 128, 128); if (r[5].Length > 0) using (var b = new Bitmap(r[5])) g.DrawImage(b, both ? cx + cw / 2 + 4 : cx + cw / 2 - 64, cy + 4, 128, 128); }
          else if (pairs) { using (var a = Badge(r[3], r[4], false, reg)) g.DrawImage(a, cx + cw / 2 - 132, cy + 4, 128, 128); using (var b = Badge(r[3], r[5], true, reg)) g.DrawImage(b, cx + cw / 2 + 4, cy + 4, 128, 128); }
          else using (var b = Badge(r[3], r[5], true, reg)) g.DrawImage(b, cx + cw / 2 - 64, cy + 4, 128, 128);
          g.DrawString(r[1], label, Brushes.White, new RectangleF(cx + 8, cy + 132, cw - 16, 46), centre);
        }
        y += ((list.Count + cols - 1) / cols) * rh;
      }
      img.Save(outPath, ImageFormat.Png);
    }
  }
}
'@
[Sheet]::FontPath = $FontFile
if ($Mock) { [Sheet]::Propose($Tsv, $Out) } else { [Sheet]::Render($Tsv, $Out) }
"saved $Out"
