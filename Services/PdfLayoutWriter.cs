using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Fonts;
using PdfSharpCore.Pdf;

namespace PersonalOpsHub.Services;

/// <summary>
/// Bộ dựng PDF thuần managed C# (PdfSharpCore 1.3.65, 0 MB native SkiaSharp) hỗ trợ đầy đủ Unicode tiếng Việt
/// qua DejaVu Sans trên Linux Docker và Arial/Segoe UI trên Windows — tối ưu cho Render Free 512 MB RAM.
/// </summary>
public sealed class PdfLayoutWriter : IDisposable
{
    private static readonly object FontLock = new();
    private static bool _fontResolverInitialized;
    public const string FontFamilyName = "DejaVu Sans";

    private static readonly XColor Teal = XColor.FromArgb(0x0F, 0x76, 0x6E);
    private static readonly XColor TealSoft = XColor.FromArgb(0xF0, 0xFD, 0xFA);
    private static readonly XColor TealBorder = XColor.FromArgb(0x99, 0xF6, 0xE4);
    private static readonly XColor Slate = XColor.FromArgb(0x47, 0x55, 0x69);
    private static readonly XColor Ink = XColor.FromArgb(0x0F, 0x17, 0x2A);
    private static readonly XColor Zebra = XColor.FromArgb(0xF8, 0xFA, 0xFC);
    private static readonly XColor Border = XColor.FromArgb(0xCB, 0xD5, 0xE1);
    private static readonly XColor SuccessBg = XColor.FromArgb(0xEC, 0xFD, 0xF5);
    private static readonly XColor SuccessInk = XColor.FromArgb(0x06, 0x5F, 0x46);
    private static readonly XColor WarnBg = XColor.FromArgb(0xFF, 0xFB, 0xEB);
    private static readonly XColor WarnInk = XColor.FromArgb(0x92, 0x40, 0x0E);
    private static readonly XColor DangerBg = XColor.FromArgb(0xFE, 0xF2, 0xF2);
    private static readonly XColor DangerInk = XColor.FromArgb(0x99, 0x1B, 0x1B);

    private readonly PdfDocument _doc;
    private readonly PageOrientation _orientation;
    private readonly string _topLabel;
    private readonly string _title;
    private readonly string _subtitle;
    private readonly IReadOnlyList<string> _metaRight;
    private readonly string? _badgeText;
    private readonly string _footerLeft;

    private const double Margin = 24;
    private const double FooterHeight = 20;

    private readonly List<PdfPage> _pages = [];
    private XGraphics? _gfx;
    private double _y;
    private double _pageWidth;
    private double _pageHeight;
    private double _contentWidth;
    private double _bottomLimit;

    private readonly XFont _fTop;
    private readonly XFont _fTitle;
    private readonly XFont _fSub;
    private readonly XFont _fMeta;
    private readonly XFont _fMetaBold;
    private readonly XFont _fSection;
    private readonly XFont _fKpiLabel;
    private readonly XFont _fKpiVal;
    private readonly XFont _fKpiSub;
    private readonly XFont _fTh;
    private readonly XFont _fTd;
    private readonly XFont _fTdBold;
    private readonly XFont _fTdItalic;
    private readonly XFont _fBody;
    private readonly XFont _fBodyBold;
    private readonly XFont _fFooter;

    private readonly XBrush _bTeal = new XSolidBrush(Teal);
    private readonly XBrush _bTealSoft = new XSolidBrush(TealSoft);
    private readonly XBrush _bSlate = new XSolidBrush(Slate);
    private readonly XBrush _bInk = new XSolidBrush(Ink);
    private readonly XBrush _bWhite = XBrushes.White;
    private readonly XBrush _bZebra = new XSolidBrush(Zebra);
    private readonly XBrush _bSuccessBg = new XSolidBrush(SuccessBg);
    private readonly XBrush _bSuccessInk = new XSolidBrush(SuccessInk);
    private readonly XBrush _bWarnBg = new XSolidBrush(WarnBg);
    private readonly XBrush _bWarnInk = new XSolidBrush(WarnInk);
    private readonly XBrush _bDangerBg = new XSolidBrush(DangerBg);
    private readonly XBrush _bDangerInk = new XSolidBrush(DangerInk);

    private readonly XPen _pTeal = new XPen(Teal, 1.4);
    private readonly XPen _pTealBorder = new XPen(TealBorder, 0.9);
    private readonly XPen _pBorder = new XPen(Border, 0.5);
    private readonly XPen _pBox = new XPen(Border, 0.8);
    private readonly XPen _pDanger = new XPen(XColor.FromArgb(0xFE, 0xCA, 0xCA), 0.9);
    private readonly XPen _pWarn = new XPen(WarnInk, 0.9);
    private readonly XPen _pDark = new XPen(Ink, 1.1);

    public PdfLayoutWriter(
        string topLabel,
        string title,
        string subtitle,
        IReadOnlyList<string> metaRight,
        string footerLeft,
        bool landscape = false,
        string? badgeText = null)
    {
        EnsureFontResolver();
        _doc = new PdfDocument();
        _doc.Info.Title = title;
        _doc.Info.Author = "PersonalOpsHub";
        _orientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
        _topLabel = topLabel;
        _title = title;
        _subtitle = subtitle;
        _metaRight = metaRight;
        _badgeText = badgeText;
        _footerLeft = footerLeft;

        var opts = new XPdfFontOptions(PdfFontEncoding.Unicode);
        _fTop = new XFont(FontFamilyName, 8.0, XFontStyle.Bold, opts);
        _fTitle = new XFont(FontFamilyName, 12.2, XFontStyle.Bold, opts);
        _fSub = new XFont(FontFamilyName, 8.1, XFontStyle.Regular, opts);
        _fMeta = new XFont(FontFamilyName, 7.8, XFontStyle.Regular, opts);
        _fMetaBold = new XFont(FontFamilyName, 8.3, XFontStyle.Bold, opts);
        _fSection = new XFont(FontFamilyName, 9.6, XFontStyle.Bold, opts);
        _fKpiLabel = new XFont(FontFamilyName, 7.3, XFontStyle.Bold, opts);
        _fKpiVal = new XFont(FontFamilyName, 10.2, XFontStyle.Bold, opts);
        _fKpiSub = new XFont(FontFamilyName, 7.1, XFontStyle.Regular, opts);
        _fTh = new XFont(FontFamilyName, 7.6, XFontStyle.Bold, opts);
        _fTd = new XFont(FontFamilyName, 7.6, XFontStyle.Regular, opts);
        _fTdBold = new XFont(FontFamilyName, 7.6, XFontStyle.Bold, opts);
        _fTdItalic = new XFont(FontFamilyName, 7.6, XFontStyle.Italic, opts);
        _fBody = new XFont(FontFamilyName, 8.3, XFontStyle.Regular, opts);
        _fBodyBold = new XFont(FontFamilyName, 8.3, XFontStyle.Bold, opts);
        _fFooter = new XFont(FontFamilyName, 7.4, XFontStyle.Regular, opts);

        StartNewPage();
    }

    public static void EnsureFontResolver()
    {
        if (_fontResolverInitialized) return;
        lock (FontLock)
        {
            if (_fontResolverInitialized) return;
            try
            {
                // In PdfSharpCore 1.3.65+, reading GlobalFontSettings.FontResolver lazy-inits a default resolver
                // and throws InvalidOperationException on subsequent assignment. Assign directly inside try/catch.
                GlobalFontSettings.FontResolver = new PersonalOpsPdfFontResolver();
            }
            catch (InvalidOperationException ex)
            {
                // Keep existing locked font resolver.
                Console.Error.WriteLine($"[PdfLayoutWriter] GlobalFontSettings.FontResolver already set: {ex.Message}");
            }
            _fontResolverInitialized = true;
        }
    }

    private void StartNewPage()
    {
        _gfx?.Dispose();
        var page = _doc.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = _orientation;
        _pages.Add(page);

        _pageWidth = page.Width.Point;
        _pageHeight = page.Height.Point;
        _contentWidth = _pageWidth - 2 * Margin;
        _bottomLimit = _pageHeight - Margin - FooterHeight;

        _gfx = XGraphics.FromPdfPage(page);
        DrawHeader();
    }

    private void DrawHeader()
    {
        var g = _gfx!;
        double y = Margin;
        double rightW = string.IsNullOrWhiteSpace(_badgeText) ? 185 : 132;
        double leftW = _contentWidth - rightW - 10;

        if (!string.IsNullOrWhiteSpace(_topLabel))
        {
            g.DrawString(_topLabel, _fTop, _bTeal, new XRect(Margin, y, leftW, 11), XStringFormats.TopLeft);
            y += 11.5;
        }

        foreach (var line in WrapText(g, _title, _fTitle, leftW, 2))
        {
            g.DrawString(line, _fTitle, _bInk, new XRect(Margin, y, leftW, 15), XStringFormats.TopLeft);
            y += 14.5;
        }

        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            foreach (var line in WrapText(g, _subtitle, _fSub, leftW, 2))
            {
                g.DrawString(line, _fSub, _bSlate, new XRect(Margin, y, leftW, 11), XStringFormats.TopLeft);
                y += 11;
            }
        }

        double ry = Margin;
        if (!string.IsNullOrWhiteSpace(_badgeText))
        {
            var badgeRect = new XRect(Margin + _contentWidth - rightW, ry + 2, rightW, 24);
            g.DrawRectangle(_pTealBorder, _bTealSoft, badgeRect);
            g.DrawString(Truncate(g, _badgeText, _fMetaBold, rightW - 10), _fMetaBold, _bTeal, badgeRect, XStringFormats.Center);
            ry += 30;
        }

        for (int i = 0; i < _metaRight.Count; i++)
        {
            g.DrawString(Truncate(g, _metaRight[i], _fMeta, rightW), i == 0 ? _fMetaBold : _fMeta, i == 0 ? _bInk : _bSlate,
                new XRect(Margin + _contentWidth - rightW, ry, rightW, 11), XStringFormats.TopRight);
            ry += 11;
        }

        var lineY = Math.Max(y, ry) + 5;
        g.DrawLine(_pTeal, Margin, lineY, Margin + _contentWidth, lineY);
        _y = lineY + 9;
    }

    private void EnsureSpace(double needed)
    {
        if (_y + needed > _bottomLimit) StartNewPage();
    }

    public void AddSectionHeading(string text)
    {
        EnsureSpace(22);
        var g = _gfx!;
        g.DrawString(Truncate(g, text, _fSection, _contentWidth), _fSection, _bTeal, new XRect(Margin, _y, _contentWidth, 13.5), XStringFormats.TopLeft);
        g.DrawLine(_pTealBorder, Margin, _y + 14.5, Margin + _contentWidth, _y + 14.5);
        _y += 18.5;
    }

    public void AddParagraph(string text, bool italic = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var g = _gfx!;
        var font = italic ? _fTdItalic : _fBody;
        var lines = WrapText(g, text, font, _contentWidth, 4);
        EnsureSpace(lines.Count * 11 + 6);
        g = _gfx!;
        foreach (var line in lines)
        {
            g.DrawString(line, font, _bSlate, new XRect(Margin, _y, _contentWidth, 11), XStringFormats.TopLeft);
            _y += 11;
        }
        _y += 4;
    }

    public void AddSpacer(double pts = 6) => _y += pts;

    public void AddKpiRow(IReadOnlyList<(string Label, string Value, string Sub, string Tone)> cards)
    {
        if (cards.Count == 0) return;
        const double cardH = 46;
        EnsureSpace(cardH + 8);
        var g = _gfx!;
        double gap = 7;
        double w = (_contentWidth - gap * (cards.Count - 1)) / cards.Count;

        for (int i = 0; i < cards.Count; i++)
        {
            double x = Margin + i * (w + gap);
            g.DrawRectangle(_pBox, _bZebra, new XRect(x, _y, w, cardH));
            g.DrawString(Truncate(g, cards[i].Label, _fKpiLabel, w - 10), _fKpiLabel, _bSlate,
                new XRect(x + 6, _y + 5, w - 12, 10), XStringFormats.TopLeft);

            var valBrush = cards[i].Tone switch
            {
                "ok" => _bSuccessInk,
                "danger" => _bDangerInk,
                "warn" => _bWarnInk,
                "teal" => _bTeal,
                _ => _bInk
            };
            g.DrawString(Truncate(g, cards[i].Value, _fKpiVal, w - 10), _fKpiVal, valBrush,
                new XRect(x + 6, _y + 16, w - 12, 14), XStringFormats.TopLeft);
            g.DrawString(Truncate(g, cards[i].Sub, _fKpiSub, w - 10), _fKpiSub, _bSlate,
                new XRect(x + 6, _y + 32, w - 12, 10), XStringFormats.TopLeft);
        }
        _y += cardH + 9;
    }

    public void AddTwoColumnInfoBoxes(
        string leftTitle, IReadOnlyList<string> leftLines,
        string rightTitle, IReadOnlyList<string> rightLines,
        string leftTone = "slate", string rightTone = "slate")
    {
        double gap = 9;
        double boxW = (_contentWidth - gap) / 2;
        var g = _gfx!;
        var lWrap = leftLines.SelectMany(l => WrapText(g, l, _fBody, boxW - 14, 4)).ToList();
        var rWrap = rightLines.SelectMany(l => WrapText(g, l, _fBody, boxW - 14, 4)).ToList();
        int maxLines = Math.Max(lWrap.Count, rWrap.Count);
        double boxH = 22 + maxLines * 11.4 + 8;
        EnsureSpace(boxH + 8);
        g = _gfx!;

        void DrawBox(double x, string title, List<string> lines, string tone)
        {
            var (bg, pen, headBrush) = tone switch
            {
                "ok" => (_bSuccessBg, _pTealBorder, _bSuccessInk),
                "danger" => (_bDangerBg, _pDanger, _bDangerInk),
                "warn" => (_bWarnBg, _pWarn, _bWarnInk),
                "teal" => (_bTealSoft, _pTealBorder, _bTeal),
                _ => (_bZebra, _pBox, _bTeal)
            };
            g.DrawRectangle(pen, bg, new XRect(x, _y, boxW, boxH));
            g.DrawString(Truncate(g, title, _fBodyBold, boxW - 12), _fBodyBold, headBrush, new XRect(x + 7, _y + 6, boxW - 14, 12), XStringFormats.TopLeft);
            double ty = _y + 20;
            foreach (var line in lines)
            {
                g.DrawString(line, _fBody, _bInk, new XRect(x + 7, ty, boxW - 14, 11.5), XStringFormats.TopLeft);
                ty += 11.4;
            }
        }

        DrawBox(Margin, leftTitle, lWrap, leftTone);
        DrawBox(Margin + boxW + gap, rightTitle, rWrap, rightTone);
        _y += boxH + 9;
    }

    public void AddBulletBox(string title, IReadOnlyList<string> lines, string tone = "teal", bool thickBorder = false)
    {
        var g = _gfx!;
        var wrapped = lines.Where(x => !string.IsNullOrWhiteSpace(x))
            .SelectMany(l => WrapText(g, l, _fBody, _contentWidth - 16, 4))
            .ToList();
        if (wrapped.Count == 0 && string.IsNullOrWhiteSpace(title)) return;

        double h = (string.IsNullOrWhiteSpace(title) ? 6 : 22) + wrapped.Count * 11.6 + 8;
        EnsureSpace(h + 8);
        g = _gfx!;

        var (bg, defaultPen, titleBrush) = tone switch
        {
            "ok" => (_bSuccessBg, _pTealBorder, _bSuccessInk),
            "danger" => (_bDangerBg, _pDanger, _bDangerInk),
            "warn" => (_bWarnBg, _pWarn, _bWarnInk),
            "slate" => (_bZebra, _pBox, _bTeal),
            "white" => (_bWhite, _pDark, _bTeal),
            _ => (_bTealSoft, _pTealBorder, _bTeal)
        };
        var pen = thickBorder ? _pDark : defaultPen;

        g.DrawRectangle(pen, bg, new XRect(Margin, _y, _contentWidth, h));
        double ty = _y + 6;
        if (!string.IsNullOrWhiteSpace(title))
        {
            g.DrawString(Truncate(g, title, _fBodyBold, _contentWidth - 16), _fBodyBold, titleBrush,
                new XRect(Margin + 8, ty, _contentWidth - 16, 12), XStringFormats.TopLeft);
            ty += 15;
        }
        foreach (var l in wrapped)
        {
            g.DrawString(l, _fBody, _bInk, new XRect(Margin + 8, ty, _contentWidth - 16, 11.5), XStringFormats.TopLeft);
            ty += 11.6;
        }
        _y += h + 9;
    }

    public void AddTable(
        IReadOnlyList<string> headers,
        float[] weights,
        IReadOnlyList<IReadOnlyList<string>> rows,
        bool[]? rightAlign = null,
        string emptyText = "Chưa có dữ liệu.")
    {
        if (headers.Count == 0) return;
        double totalW = weights.Take(headers.Count).Sum(w => Math.Max(0.2f, w));
        var colW = new double[headers.Count];
        for (int i = 0; i < headers.Count; i++)
            colW[i] = _contentWidth * Math.Max(0.2f, weights[i]) / totalW;

        void DrawHead()
        {
            var g = _gfx!;
            var wrapped = new List<List<string>>(headers.Count);
            int maxLines = 1;
            for (int c = 0; c < headers.Count; c++)
            {
                var lines = WrapText(g, headers[c], _fTh, Math.Max(14, colW[c] - 8), 2);
                wrapped.Add(lines);
                if (lines.Count > maxLines) maxLines = lines.Count;
            }
            double hRow = maxLines * 10.2 + 8;
            if (_y + hRow > _bottomLimit) StartNewPage();
            g = _gfx!;

            double x = Margin;
            for (int c = 0; c < headers.Count; c++)
            {
                var rect = new XRect(x, _y, colW[c], hRow);
                g.DrawRectangle(_bTeal, rect);
                g.DrawRectangle(_pBorder, rect);
                double ty = _y + 4;
                bool isR = rightAlign != null && c < rightAlign.Length && rightAlign[c];
                var fmt = isR ? XStringFormats.TopRight : XStringFormats.TopLeft;
                foreach (var l in wrapped[c])
                {
                    g.DrawString(l, _fTh, _bWhite, new XRect(x + 4, ty, Math.Max(10, colW[c] - 8), 11), fmt);
                    ty += 10.2;
                }
                x += colW[c];
            }
            _y += hRow;
        }

        DrawHead();

        if (rows.Count == 0)
        {
            EnsureSpace(22);
            var rect = new XRect(Margin, _y, _contentWidth, 21);
            _gfx!.DrawRectangle(_pBorder, _bZebra, rect);
            _gfx!.DrawString(emptyText, _fTdItalic, _bSlate, rect, XStringFormats.Center);
            _y += 25;
            return;
        }

        for (int r = 0; r < rows.Count; r++)
        {
            var g = _gfx!;
            var vals = rows[r];
            var cellLines = new List<List<string>>(headers.Count);
            int maxLines = 1;
            for (int c = 0; c < headers.Count; c++)
            {
                var text = c < vals.Count ? (vals[c] ?? "") : "";
                var lines = WrapText(g, text, _fTd, Math.Max(14, colW[c] - 8), 4);
                cellLines.Add(lines);
                if (lines.Count > maxLines) maxLines = lines.Count;
            }

            double rowH = maxLines * 10.0 + 7;
            if (_y + rowH > _bottomLimit)
            {
                StartNewPage();
                DrawHead();
                g = _gfx!;
            }

            double x = Margin;
            var bg = (r % 2 == 1) ? _bZebra : _bWhite;
            for (int c = 0; c < headers.Count; c++)
            {
                var rect = new XRect(x, _y, colW[c], rowH);
                g.DrawRectangle(bg, rect);
                g.DrawRectangle(_pBorder, rect);
                double ty = _y + 3.5;
                bool isR = rightAlign != null && c < rightAlign.Length && rightAlign[c];
                var fmt = isR ? XStringFormats.TopRight : XStringFormats.TopLeft;
                foreach (var l in cellLines[c])
                {
                    g.DrawString(l, _fTd, _bInk, new XRect(x + 4, ty, Math.Max(10, colW[c] - 8), 10.2), fmt);
                    ty += 10.0;
                }
                x += colW[c];
            }
            _y += rowH;
        }
        _y += 9;
    }

    public void AddSignatureRow(IReadOnlyList<string> roles)
    {
        if (roles.Count == 0) return;
        EnsureSpace(74);
        var g = _gfx!;
        double gap = 10;
        double w = (_contentWidth - gap * (roles.Count - 1)) / roles.Count;

        for (int i = 0; i < roles.Count; i++)
        {
            double x = Margin + i * (w + gap);
            g.DrawRectangle(_pBorder, new XRect(x, _y, w, 68));
            g.DrawString(Truncate(g, roles[i], _fBodyBold, w - 10), _fBodyBold, _bInk, new XRect(x + 5, _y + 7, w - 10, 12), XStringFormats.TopCenter);
            g.DrawString("(Ký & ghi rõ họ tên)", _fMeta, _bSlate, new XRect(x + 5, _y + 19, w - 10, 11), XStringFormats.TopCenter);
        }
        _y += 74;
    }

    public byte[] Build()
    {
        _gfx?.Dispose();
        _gfx = null;

        int total = _pages.Count;
        for (int i = 0; i < total; i++)
        {
            using var g = XGraphics.FromPdfPage(_pages[i]);
            double pw = _pages[i].Width.Point;
            double ph = _pages[i].Height.Point;
            double fy = ph - Margin - 11;
            g.DrawLine(_pBorder, Margin, fy - 4, pw - Margin, fy - 4);
            g.DrawString(_footerLeft, _fFooter, _bSlate, new XRect(Margin, fy, (pw - 2 * Margin) * 0.72, 12), XStringFormats.TopLeft);
            g.DrawString($"Trang {i + 1} / {total}", _fFooter, _bSlate, new XRect(Margin + (pw - 2 * Margin) * 0.72, fy, (pw - 2 * Margin) * 0.28, 12), XStringFormats.TopRight);
        }

        using var ms = new MemoryStream();
        _doc.Save(ms, false);
        return ms.ToArray();
    }

    public void Dispose()
    {
        _gfx?.Dispose();
        _doc.Dispose();
    }

    private static string Truncate(XGraphics g, string text, XFont font, double maxW)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (g.MeasureString(text, font).Width <= maxW) return text;
        int len = text.Length;
        while (len > 1 && g.MeasureString(text[..len] + "…", font).Width > maxW) len--;
        return len <= 1 ? text[..1] : text[..len] + "…";
    }

    private static List<string> WrapText(XGraphics g, string text, XFont font, double maxW, int maxLines)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) { result.Add(""); return result; }
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        var paragraphs = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (var para in paragraphs)
        {
            var clean = para.Trim();
            if (g.MeasureString(clean, font).Width <= maxW)
            {
                result.Add(clean);
                if (result.Count >= maxLines) return result;
                continue;
            }

            var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cur = "";
            foreach (var w in words)
            {
                var cand = cur.Length == 0 ? w : $"{cur} {w}";
                if (g.MeasureString(cand, font).Width <= maxW)
                {
                    cur = cand;
                }
                else
                {
                    if (cur.Length > 0)
                    {
                        result.Add(cur);
                        if (result.Count >= maxLines)
                        {
                            result[^1] = Truncate(g, result[^1] + " " + w, font, maxW);
                            return result;
                        }
                        cur = g.MeasureString(w, font).Width <= maxW ? w : Truncate(g, w, font, maxW);
                    }
                    else
                    {
                        result.Add(Truncate(g, w, font, maxW));
                        if (result.Count >= maxLines) return result;
                        cur = "";
                    }
                }
            }
            if (cur.Length > 0 && result.Count < maxLines)
            {
                result.Add(cur);
                if (result.Count >= maxLines) return result;
            }
        }
        return result.Count == 0 ? [""] : result;
    }

    private sealed class PersonalOpsPdfFontResolver : IFontResolver
    {
        private readonly byte[] _regular;
        private readonly byte[] _bold;
        private readonly byte[] _italic;

        public string DefaultFontName => FontFamilyName;

        public PersonalOpsPdfFontResolver()
        {
            _regular = LoadFirst(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                @"C:\Windows\Fonts\arial.ttf",
                @"C:\Windows\Fonts\segoeui.ttf",
                @"C:\Windows\Fonts\tahoma.ttf")
                ?? throw new FileNotFoundException("Không tìm thấy font Unicode (DejaVu Sans / Arial) cho PdfSharpCore.");

            _bold = LoadFirst(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
                @"C:\Windows\Fonts\arialbd.ttf",
                @"C:\Windows\Fonts\segoeuib.ttf",
                @"C:\Windows\Fonts\tahomabd.ttf") ?? _regular;

            _italic = LoadFirst(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Oblique.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans-Oblique.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Italic.ttf",
                @"C:\Windows\Fonts\ariali.ttf",
                @"C:\Windows\Fonts\segoeuii.ttf") ?? _regular;
        }

        public byte[] GetFont(string faceName) => faceName switch
        {
            "po#b" => _bold,
            "po#i" => _italic,
            _ => _regular
        };

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
            => isBold ? new FontResolverInfo("po#b") : isItalic ? new FontResolverInfo("po#i") : new FontResolverInfo("po#r");

        private static byte[]? LoadFirst(params string[] paths)
        {
            foreach (var p in paths)
                if (File.Exists(p)) return File.ReadAllBytes(p);
            return null;
        }
    }
}
