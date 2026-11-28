using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace FinanceTracker;

internal sealed record DashboardChartSeriesDefinition(string Key, string Title, Color Color, float Width = 2.2f);

internal sealed class DashboardChartControl : Control
{
    public static IReadOnlyList<DashboardChartSeriesDefinition> SeriesDefinitions { get; } = new[]
    {
        new DashboardChartSeriesDefinition("actualNetIncome", "Чистый доход, факт", Color.FromArgb(22, 163, 74), 2.8f),
        new DashboardChartSeriesDefinition("actualExpenses", "Расходы, факт", Color.FromArgb(220, 38, 38), 2.8f),
        new DashboardChartSeriesDefinition("mandatoryPlannedExpenses", "Обязательные расходы, план", Color.FromArgb(234, 88, 12), 2.5f),
        new DashboardChartSeriesDefinition("actualLoans", "Займы выданы", Color.FromArgb(147, 197, 253), 2.0f),
        new DashboardChartSeriesDefinition("actualLoanReturns", "Возвраты по займам, факт", Color.FromArgb(167, 139, 250), 2.0f),
        new DashboardChartSeriesDefinition("actualCardRepayments", "Погашение кредитки, факт", Color.FromArgb(14, 165, 233), 2.2f),
        new DashboardChartSeriesDefinition("expectedLoanReturns", "Возвраты по займам, ожидаются", Color.FromArgb(196, 181, 253), 2.0f),
        new DashboardChartSeriesDefinition("expectedLoanNetResult", "Чистый результат займа, ожидается", Color.FromArgb(124, 58, 237), 2.6f),
        new DashboardChartSeriesDefinition("expectedIncome", "Ожидаемые доходы", Color.FromArgb(134, 239, 172), 2.0f),
        new DashboardChartSeriesDefinition("expectedLoans", "Планируемые займы", Color.FromArgb(191, 219, 254), 2.0f),
        new DashboardChartSeriesDefinition("optionalPlannedExpenses", "Необязательные расходы, план", Color.FromArgb(253, 230, 138), 2.0f),
        new DashboardChartSeriesDefinition("creditCardDebt", "Кредитка к погашению", Color.FromArgb(185, 28, 28), 2.5f),
        new DashboardChartSeriesDefinition("projectedBalance", "Прогноз денег на счетах", Color.FromArgb(29, 78, 216), 3.4f)
    };

    private readonly ToolTip _toolTip = new() { AutoPopDelay = 12000, InitialDelay = 250, ReshowDelay = 100, ShowAlways = true };
    private readonly CultureInfo _ru = CultureInfo.GetCultureInfo("ru-RU");
    private List<DashboardChartMonth> _months = new();
    private readonly List<ChartHitPoint> _hitPoints = new();
    private string _lastTip = "";

    private sealed record ChartHitPoint(PointF Point, string SeriesTitle, DateTime Month, long AmountCents, string Details);

    public DashboardChartControl()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        ForeColor = UiKit.Text;
        Font = new Font("Segoe UI", 8.5F);
        MinimumSize = new Size(600, 150);
        Size = new Size(900, 320);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    public void SetData(IReadOnlyList<DashboardChartMonth> months, int viewportWidth, int viewportHeight)
    {
        _months = months.OrderBy(x => x.Month).ToList();
        var requiredWidth = 86 + Math.Max(1, _months.Count) * 108;
        Width = Math.Max(Math.Max(600, viewportWidth), requiredWidth);
        Height = Math.Max(150, viewportHeight);
        Invalidate();
    }

    // Return chart coordinates, not screen coordinates, so the parent can scroll
    // a month into the centre of its visible viewport.
    public int? GetMonthX(DateTime date)
    {
        var index = _months.FindIndex(x => x.Month.Year == date.Year && x.Month.Month == date.Month);
        if (index < 0) return null;
        if (_months.Count == 1) return 66;
        var step = Math.Max(100f, Width - 66f - 20f) / (_months.Count - 1);
        return (int)Math.Round(66f + index * step);
    }

    public DateTime? GetNearestMonth(int chartX)
    {
        if (_months.Count == 0) return null;
        if (_months.Count == 1) return _months[0].Month;
        var step = Math.Max(100f, Width - 66f - 20f) / (_months.Count - 1);
        var index = Math.Clamp((int)Math.Round((chartX - 66f) / step), 0, _months.Count - 1);
        return _months[index].Month;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        _hitPoints.Clear();

        if (_months.Count == 0)
        {
            TextRenderer.DrawText(g, "Нет данных для построения графика.", Font, ClientRectangle, UiKit.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        const float left = 66f;
        const float top = 18f;
        const float right = 20f;
        const float bottom = 48f;
        var plot = new RectangleF(left, top, Math.Max(100, Width - left - right), Math.Max(100, Height - top - bottom));
        var xStep = _months.Count <= 1 ? 0 : plot.Width / (_months.Count - 1);

        var visibleValues = _months.SelectMany(m => SeriesDefinitions
                .Where(s => m.Values.ContainsKey(s.Key))
                .Select(s => Money.ToThousands(m.Values[s.Key].AmountCents)))
            .ToList();
        var minValue = visibleValues.Count == 0 ? 0m : Math.Min(0m, visibleValues.Min());
        var maxValue = visibleValues.Count == 0 ? 10m : Math.Max(10m, visibleValues.Max());
        var span = Math.Max(10m, maxValue - minValue);
        // Tick marks are always multiples of ten thousand rubles, with the number
        // of labels kept readable even when a large loan is present.
        var step = Math.Max(10m, Math.Ceiling((span / 5m) / 10m) * 10m);
        var minTick = Math.Floor(minValue / step) * step;
        var maxTick = Math.Ceiling(maxValue / step) * step;
        if (maxTick <= minTick) maxTick = minTick + step;

        using var gridPen = new Pen(Color.FromArgb(228, 233, 239), 1f);
        using var axisPen = new Pen(Color.FromArgb(160, 170, 180), 1f);
        using var axisFont = new Font("Segoe UI", 8F);
        TextRenderer.DrawText(g, "тыс. ₽", axisFont, new Point(5, 0), UiKit.Muted);

        for (var value = minTick; value <= maxTick + 0.001m; value += step)
        {
            var y = ValueToY(value, minTick, maxTick, plot);
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            var label = value.ToString("#,##0", _ru);
            var labelSize = TextRenderer.MeasureText(g, label, axisFont);
            TextRenderer.DrawText(g, label, axisFont,
                new Rectangle(2, (int)(y - labelSize.Height / 2), (int)left - 10, labelSize.Height),
                UiKit.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
        g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

        for (var i = 0; i < _months.Count; i++)
        {
            var x = plot.Left + i * xStep;
            g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            var label = _months[i].Month.ToString("MMM yy", _ru);
            var labelRect = new RectangleF(x - 42, plot.Bottom + 7, 84, 28);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
            g.DrawString(label, axisFont, Brushes.DimGray, labelRect, format);
        }

        foreach (var series in SeriesDefinitions)
        {
            var hasValues = _months.Any(m => m.Values.TryGetValue(series.Key, out var v) && v.AmountCents != 0);
            if (!hasValues) continue;
            var points = new List<(PointF Point, DashboardChartMonth Month, DashboardChartValue Value)>();
            for (var i = 0; i < _months.Count; i++)
            {
                var month = _months[i];
                if (!month.Values.TryGetValue(series.Key, out var value))
                {
                    if (series.Key == "projectedBalance") continue;
                    value = new DashboardChartValue { AmountCents = 0, Details = "В этом месяце по данной категории нет сумм." };
                }
                var x = plot.Left + i * xStep;
                var y = ValueToY(Money.ToThousands(value.AmountCents), minTick, maxTick, plot);
                points.Add((new PointF(x, y), month, value));
            }
            if (points.Count == 0) continue;

            using var pen = new Pen(series.Color, series.Width)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            if (points.Count > 1)
                g.DrawLines(pen, points.Select(x => x.Point).ToArray());

            var radius = series.Key == "projectedBalance" ? 4.5f
                : series.Key == "expectedLoanNetResult" ? 5.5f
                : 3.5f;
            using var brush = new SolidBrush(series.Color);
            using var outline = new Pen(Color.White, 1.2f);
            foreach (var point in points)
            {
                var rect = new RectangleF(point.Point.X - radius, point.Point.Y - radius, radius * 2, radius * 2);
                g.FillEllipse(brush, rect);
                g.DrawEllipse(outline, rect);
                _hitPoints.Add(new ChartHitPoint(point.Point, series.Title, point.Month.Month,
                    point.Value.AmountCents, point.Value.Details));
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        ChartHitPoint? nearest = null;
        // Net loan results can be very small compared with the gross repayment line;
        // a slightly larger hit radius makes their points practical to inspect.
        var bestDistance = 17f;
        foreach (var point in _hitPoints)
        {
            var dx = point.Point.X - e.X;
            var dy = point.Point.Y - e.Y;
            var distance = MathF.Sqrt(dx * dx + dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = point;
            }
        }

        if (nearest == null)
        {
            if (_lastTip.Length > 0) _toolTip.Hide(this);
            _lastTip = "";
            return;
        }

        var tip = BuildPointTooltip(nearest);
        if (tip == _lastTip) return;
        _lastTip = tip;

        // Keep the tooltip within the visible screen rather than letting a box
        // opened near the bottom-right corner run off the edge of the monitor.
        var measured = TextRenderer.MeasureText(tip, Font,
            new Size(420, 1200), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var screen = Screen.FromControl(this).WorkingArea;
        var mouseScreen = PointToScreen(e.Location);
        var x = Math.Min(mouseScreen.X + 14, screen.Right - measured.Width - 32);
        var y = mouseScreen.Y + 14;
        if (y + measured.Height + 28 > screen.Bottom)
            y = Math.Max(screen.Top + 6, mouseScreen.Y - measured.Height - 30);
        _toolTip.Show(tip, this, PointToClient(new Point(Math.Max(screen.Left + 6, x), y)), 10000);
    }

    private string BuildPointTooltip(ChartHitPoint point)
    {
        var heading = point.SeriesTitle + "\n" +
            point.Month.ToString("MMMM yyyy", _ru) + ": " + Money.Format(point.AmountCents);
        if (string.IsNullOrWhiteSpace(point.Details)) return heading;

        // Each source detail is already on its own line. Further wrap any long
        // phrase on word boundaries, because WinForms ToolTip.Show does not wrap
        // a long unbroken line automatically.
        var lines = new List<string>();
        foreach (var source in point.Details.Replace("\r\n", "\n").Split('\n'))
        {
            var words = source.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var line = new StringBuilder();
            foreach (var word in words)
            {
                if (line.Length > 0 && line.Length + word.Length + 1 > 54)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }
                if (line.Length > 0) line.Append(' ');
                // A single exceptionally long token (e.g. an identifier) must
                // not reintroduce the horizontal overflow.
                var remainder = word;
                while (remainder.Length > 54)
                {
                    if (line.Length > 0) { lines.Add(line.ToString()); line.Clear(); }
                    lines.Add(remainder[..54]);
                    remainder = remainder[54..];
                }
                line.Append(remainder);
            }
            if (line.Length > 0) lines.Add(line.ToString());
        }

        // Very large portfolios may have dozens of obligations in one month.
        // Show the overall sum above and the first components without producing
        // a tooltip taller than the monitor.
        const int maximumLines = 17;
        if (lines.Count > maximumLines)
        {
            var hidden = lines.Count - maximumLines;
            lines = lines.Take(maximumLines).ToList();
            lines.Add($"… ещё {hidden} строк(и). Полный список — в планах.");
        }
        return heading + "\n\n" + string.Join("\n", lines);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _toolTip.Hide(this);
        _lastTip = "";
    }

    private static float ValueToY(decimal value, decimal min, decimal max, RectangleF plot)
    {
        if (max <= min) return plot.Bottom;
        var ratio = (double)((value - min) / (max - min));
        return plot.Bottom - (float)(ratio * plot.Height);
    }
}
