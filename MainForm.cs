using System.Diagnostics;
using System.Drawing;
using System.Reflection;

namespace FinanceTracker;

internal sealed class MainForm : Form
{
    private readonly FinanceDatabase _db;
    private readonly TabControl _tabs = new();

    private Label _balanceValue = null!;
    private Label _freeValue = null!;
    private Label _returnValue = null!;
    private Label _paymentsValue = null!;
    private Label _monthPaymentsValue = null!;
    private Label _optionalPaymentsValue = null!;
    private Label _expectedValue = null!;
    private Label _forecastValue = null!;
    private Label _forecastNextValue = null!;
    private DashboardChartControl _dashboardChart = null!;
    private Panel _dashboardChartViewport = null!;
    private Label _chartVisibleMonth = null!;
    private bool _chartInitialScrollApplied;
    private DateTime _chartSelectedMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private IReadOnlyList<DashboardChartMonth> _dashboardChartMonths = Array.Empty<DashboardChartMonth>();
    private Control _balanceCard = null!;
    private Control _returnCard = null!;
    private Control _paymentsCard = null!;
    private Control _monthPaymentsCard = null!;
    private Control _optionalPaymentsCard = null!;
    private Control _freeCard = null!;
    private Control _expectedCard = null!;
    private Control _forecastPanel = null!;
    private Panel _metricLegendHost = null!;
    private Panel _metricLegendPanel = null!;
    private RichTextBox _metricLegendText = null!;
    private readonly Control[] _metricCards = new Control[7];
    private readonly string[] _metricLegendTexts = new string[7];
    private int _activeMetricLegendIndex = -1;
    private readonly DataGridView _obligations = UiKit.Grid();
    private readonly DataGridView _expected = UiKit.Grid();
    private readonly DataGridView _transactions = UiKit.Grid();
    private readonly DateTimePicker _transactionsFrom = CreateIntervalDatePicker();
    private readonly DateTimePicker _transactionsTo = CreateIntervalDatePicker();
    private readonly ComboBox _transactionsCategory = CreateFilterCombo();
    private readonly DataGridView _history = UiKit.Grid();
    private readonly DateTimePicker _historyFrom = CreateIntervalDatePicker();
    private readonly DateTimePicker _historyTo = CreateIntervalDatePicker();
    private bool _historyOpenOnly = true;
    private readonly DataGridView _clients = UiKit.Grid();
    private readonly DataGridView _expenses = UiKit.Grid();
    private readonly DataGridView _incomes = UiKit.Grid();
    private readonly DataGridView _accounts = UiKit.Grid();
    private CalculatorControl _accountsCalculator = null!;
    private ComboBox _calculatorAction = null!;
    private readonly DataGridView _categories = UiKit.Grid();
    private readonly DataGridView _holidays = UiKit.Grid();
    private readonly Label _status = new();
    private readonly ToolTip _toolTip = new() { AutoPopDelay = 15000, InitialDelay = 350, ReshowDelay = 100, ShowAlways = true };

    private static DateTimePicker CreateIntervalDatePicker() => new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = "dd.MM.yyyy",
        Width = 165,
        Height = 38,
        MinimumSize = new Size(165, 38),
        Font = new Font("Segoe UI", 11F),
        CalendarFont = new Font("Segoe UI", 11F)
    };

    private static ComboBox CreateFilterCombo()
    {
        var combo = new ComboBox
        {
            Width = 250,
            Height = 42,
            MinimumSize = new Size(250, 42),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 12F),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 34,
            IntegralHeight = true
        };
        combo.DrawItem += (_, e) =>
        {
            e.DrawBackground();
            if (e.Index >= 0)
            {
                var text = combo.GetItemText(combo.Items[e.Index]);
                TextRenderer.DrawText(
                    e.Graphics,
                    text,
                    combo.Font,
                    e.Bounds,
                    e.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            e.DrawFocusRectangle();
        };
        return combo;
    }

    public MainForm(FinanceDatabase db)
    {
        _db = db;
        Text = "Финансовый учёт";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1250, 760);
        Size = new Size(1420, 900);
        BackColor = UiKit.Background;
        Font = new Font("Segoe UI", 9.5F);

        var prevMonth = DateTime.Today.AddMonths(-1);
        _historyFrom.Value = new DateTime(prevMonth.Year, prevMonth.Month, 1);
        _historyTo.Value = new DateTime(prevMonth.Year, prevMonth.Month, DateTime.DaysInMonth(prevMonth.Year, prevMonth.Month));
        var currentMonth = DateTime.Today;
        _transactionsFrom.Value = new DateTime(currentMonth.Year, currentMonth.Month, 1);
        _transactionsTo.Value = new DateTime(currentMonth.Year, currentMonth.Month, DateTime.DaysInMonth(currentMonth.Year, currentMonth.Month));

        var top = BuildTopBar();
        _tabs.Dock = DockStyle.Fill;
        _tabs.Font = new Font("Segoe UI", 10F);
        _tabs.Padding = new Point(18, 8);
        _tabs.Controls.Add(BuildDashboardTab());
        _tabs.Controls.Add(BuildTransactionsTab());
        _tabs.Controls.Add(BuildHistoryTab());
        _tabs.Controls.Add(BuildClientsTab());
        _tabs.Controls.Add(BuildExpensesTab());
        _tabs.Controls.Add(BuildIncomesTab());
        _tabs.Controls.Add(BuildAccountsTab());
        _tabs.Controls.Add(BuildSettingsTab());
        _tabs.SelectedIndexChanged += (_, _) => RefreshAll();

        _status.Dock = DockStyle.Bottom;
        _status.Height = 26;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.ForeColor = UiKit.Muted;
        _status.Padding = new Padding(10, 0, 0, 0);

        Controls.Add(_tabs);
        Controls.Add(_status);
        Controls.Add(top);

        Shown += (_, _) =>
        {
            RefreshAll();
            // Wait for all three dashboard panels to finish their layout so
            // the available chart width and its horizontal scrollbar are known.
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && !_chartInitialScrollApplied)
                {
                    _chartInitialScrollApplied = true;
                    ScrollChartToMonth(DateTime.Today);
                }
            }));
        };
    }

    private Control BuildTopBar()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Color.White, Padding = new Padding(16, 10, 16, 8) };
        panel.Paint += (_, e) => { using var pen = new Pen(UiKit.Border); e.Graphics.DrawLine(pen, 0, panel.Height - 1, panel.Width, panel.Height - 1); };
        var title = new Label { Text = "Finance Tracker", Dock = DockStyle.Left, Width = 340, Font = new Font("Segoe UI", 19F, FontStyle.Bold), ForeColor = UiKit.Muted, TextAlign = ContentAlignment.MiddleLeft };

        // Use the assembly's actual informational version, not a second hard-coded
        // version string that could become stale after a future release.
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0] ?? Application.ProductVersion;
        var smallFont = new Font("Segoe UI", 8.4F);
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 265,
            Height = 46,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.White
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        right.Controls.Add(new Label
        {
            Text = $"v{version} ©",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = smallFont,
            ForeColor = Color.FromArgb(151, 160, 169)
        }, 0, 0);

        var site = new LinkLabel
        {
            Text = "chuprynin.com",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = smallFont,
            LinkColor = Color.FromArgb(144, 154, 164),
            VisitedLinkColor = Color.FromArgb(144, 154, 164),
            ActiveLinkColor = UiKit.Accent,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Cursor = Cursors.Hand
        };
        site.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://chuprynin.com") { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось открыть сайт", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        _toolTip.SetToolTip(site, "Открыть https://chuprynin.com");
        right.Controls.Add(site, 1, 0);
        right.Controls.Add(new Label
        {
            Text = $", {DateTime.Today.Year}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = smallFont,
            ForeColor = Color.FromArgb(151, 160, 169)
        }, 2, 0);

        var about = new Button
        {
            Text = "ⓘ",
            AccessibleName = "О программе",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 21F, FontStyle.Regular),
            BackColor = Color.White,
            ForeColor = UiKit.Accent,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            TabStop = true,
            Margin = Padding.Empty
        };
        about.FlatAppearance.BorderSize = 0;
        _toolTip.SetToolTip(about, "О программе");
        about.Click += (_, _) => { using var dialog = new AboutForm(); dialog.ShowDialog(this); };
        right.Controls.Add(about, 3, 0);

        panel.Controls.Add(right);
        panel.Controls.Add(title);
        return panel;
    }

    private TabPage BuildDashboardTab()
    {
        var tab = NewTab("Главная");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12), BackColor = UiKit.Background };
        // Restore the previous height of the selected-metric details frame.
        // The additional 64 px are taken from the lower dashboard panels.
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 278));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var metricArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = UiKit.Background };
        metricArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        metricArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, BackColor = UiKit.Background };
        for (var i = 0; i < 7; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 7F));

        _balanceCard = UiKit.MetricCard("Общий баланс", out _balanceValue);
        _monthPaymentsCard = UiKit.MetricCard("Остаток обязательных платежей на текущий месяц", out _monthPaymentsValue);
        _expectedCard = UiKit.MetricCard("Ожидаемое поступление в текущем месяце", out _expectedValue);
        _returnCard = UiKit.MetricCard("К возврату клиентам", out _returnValue);
        _paymentsCard = UiKit.MetricCard("Остаток обязательных платежей на текущий год", out _paymentsValue);
        _optionalPaymentsCard = UiKit.MetricCard("Необязательные расходы на текущий год", out _optionalPaymentsValue);
        _freeCard = UiKit.MetricCard("Свободно по итогам года", out _freeValue);
        _metricCards[0] = _balanceCard;
        _metricCards[1] = _monthPaymentsCard;
        _metricCards[2] = _expectedCard;
        _metricCards[3] = _returnCard;
        _metricCards[4] = _paymentsCard;
        _metricCards[5] = _optionalPaymentsCard;
        _metricCards[6] = _freeCard;
        for (var i = 0; i < _metricCards.Length; i++)
        {
            cards.Controls.Add(_metricCards[i], i, 0);
            var captured = i;
            WireMetricCardClick(_metricCards[i], () => ShowMetricLegend(captured));
        }
        metricArea.Controls.Add(cards, 0, 0);

        _metricLegendHost = new Panel { Dock = DockStyle.Fill, BackColor = UiKit.Background, Padding = new Padding(6, 4, 6, 4) };
        _metricLegendPanel = new Panel
        {
            BackColor = Color.FromArgb(238, 242, 246),
            Visible = false,
            Height = 104,
            Width = 430,
            Padding = new Padding(12, 9, 12, 8)
        };
        _metricLegendPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(UiKit.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, _metricLegendPanel.Width - 1, _metricLegendPanel.Height - 1);
        };
        _metricLegendText = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ForeColor = UiKit.Muted,
            BackColor = Color.FromArgb(238, 242, 246),
            Font = new Font("Segoe UI", 8.7F),
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        _metricLegendPanel.Controls.Add(_metricLegendText);
        _metricLegendHost.Controls.Add(_metricLegendPanel);
        _metricLegendHost.SizeChanged += (_, _) => PositionMetricLegend();
        metricArea.Controls.Add(_metricLegendHost, 0, 1);
        root.Controls.Add(metricArea, 0, 0);

        var quick = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(4, 5, 4, 3),
            WrapContents = false,
            BackColor = UiKit.Background
        };
        var income = UiKit.PrimaryButton("+ Поступление", (_, _) => OpenTransaction(QuickAction.Income)); income.Height = 50;
        var expense = UiKit.PrimaryButton("− Расход", (_, _) => OpenTransaction(QuickAction.Expense)); expense.Height = 50;
        var ret = UiKit.PrimaryButton("↩ Возврат", (_, _) => OpenTransaction(QuickAction.ClientReturn)); ret.Height = 50;
        var transfer = UiKit.PrimaryButton("⇄ Перевод", (_, _) => OpenTransaction(QuickAction.Transfer)); transfer.Height = 50;
        var quickButtons = new[] { income, expense, ret, transfer };
        foreach (var button in quickButtons)
        {
            button.Margin = new Padding(6, 2, 6, 2);
            quick.Controls.Add(button);
        }
        quick.SizeChanged += (_, _) =>
        {
            var available = quick.ClientSize.Width - quick.Padding.Horizontal - quickButtons.Sum(b => b.Margin.Horizontal);
            var width = Math.Clamp(available / quickButtons.Length, 135, 190);
            foreach (var button in quickButtons) button.Width = width;
        };
        root.Controls.Add(quick, 0, 1);

        SetupObligationGrid();
        SetupExpectedGrid();
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = UiKit.Background };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));

        var obligationsSection = UiKit.Section("Ближайшие обязательства", _obligations);
        obligationsSection.Margin = new Padding(4);
        var expectedSection = UiKit.Section("Ожидаемый доход", _expected);
        expectedSection.Margin = new Padding(4);

        _forecastPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiKit.Surface,
            Margin = new Padding(4),
            Padding = new Padding(9, 7, 9, 7)
        };
        _forecastPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(UiKit.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, _forecastPanel.Width - 1, _forecastPanel.Height - 1);
        };

        var forecastLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = UiKit.Surface
        };
        forecastLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        forecastLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        forecastLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var forecastHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = Padding.Empty };
        forecastHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        forecastHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        var currentForecastRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        var forecastTitle = new Label
        {
            Text = "Прогноз на конец текущего месяца:",
            AutoSize = true,
            ForeColor = UiKit.Text,
            Font = new Font("Segoe UI", 9.2F, FontStyle.Bold),
            Margin = new Padding(0, 2, 4, 0)
        };
        _forecastValue = new Label
        {
            Text = "0 тыс. ₽",
            AutoSize = true,
            ForeColor = UiKit.Text,
            Font = new Font("Segoe UI", 9.2F, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 0)
        };
        currentForecastRow.Controls.Add(forecastTitle);
        currentForecastRow.Controls.Add(_forecastValue);
        forecastHeader.Controls.Add(currentForecastRow, 0, 0);
        _forecastNextValue = new Label
        {
            Text = "Прогноз на конец следующего месяца: 0 тыс. ₽",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.2F),
            ForeColor = Color.FromArgb(125, 135, 146),
            AutoEllipsis = true
        };
        forecastHeader.Controls.Add(_forecastNextValue, 0, 1);
        forecastLayout.Controls.Add(forecastHeader, 0, 0);

        var chartLegend = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = false,
            Padding = new Padding(0, 1, 0, 0),
            Margin = Padding.Empty,
            BackColor = Color.White
        };
        foreach (var series in DashboardChartControl.SeriesDefinitions)
        {
            var item = new Panel { Width = 112, Height = 18, Margin = new Padding(0, 0, 1, 0), BackColor = Color.White };
            var swatch = new Panel { Width = 14, Height = 3, Left = 1, Top = 7, BackColor = series.Color };
            var label = new Label
            {
                Text = series.Title,
                Left = 17,
                Top = 0,
                Width = 94,
                Height = 17,
                Font = new Font("Segoe UI", 6.8F),
                ForeColor = UiKit.Muted,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _toolTip.SetToolTip(item, series.Title);
            _toolTip.SetToolTip(label, series.Title);
            item.Controls.Add(swatch);
            item.Controls.Add(label);
            chartLegend.Controls.Add(item);
        }
        forecastLayout.Controls.Add(chartLegend, 0, 1);

        // Navigation is deliberately outside the scrolling chart surface.
        // Each arrow moves exactly one calendar month; the native scrollbar
        // remains available for dragging through a long period.
        var chartRegion = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.White
        };
        chartRegion.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        chartRegion.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        var chartViewport = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _dashboardChartViewport = chartViewport;
        _dashboardChart = new DashboardChartControl { Location = Point.Empty };
        chartViewport.Controls.Add(_dashboardChart);
        chartViewport.Resize += (_, _) =>
        {
            if (_dashboardChart != null)
                _dashboardChart.SetData(_dashboardChartMonths, chartViewport.ClientSize.Width, chartViewport.ClientSize.Height);
        };
        chartViewport.Scroll += (_, e) =>
        {
            if (e.ScrollOrientation == ScrollOrientation.HorizontalScroll)
                UpdateChartMonthFromScroll(Math.Max(0, e.NewValue));
        };
        chartRegion.Controls.Add(chartViewport, 0, 0);

        var chartNav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = new Padding(0, 2, 0, 0),
            BackColor = Color.White
        };
        Button NavButton(string text, string tooltip, EventHandler click, int width)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 23,
                Margin = new Padding(0, 0, 4, 0),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F),
                BackColor = Color.FromArgb(246, 248, 250),
                ForeColor = UiKit.Accent,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = UiKit.Border;
            b.Click += click;
            _toolTip.SetToolTip(b, tooltip);
            return b;
        }
        chartNav.Controls.Add(NavButton("◀", "На один месяц назад", (_, _) => MoveChartByMonths(-1), 29));
        _chartVisibleMonth = new Label
        {
            Text = "Текущий месяц",
            Width = 110,
            Height = 23,
            Margin = Padding.Empty,
            Font = new Font("Segoe UI", 8.2F),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = UiKit.Muted
        };
        chartNav.Controls.Add(_chartVisibleMonth);
        chartNav.Controls.Add(NavButton("▶", "На один месяц вперёд", (_, _) => MoveChartByMonths(1), 29));
        chartNav.Controls.Add(NavButton("Сегодня", "Показать текущий месяц по центру", (_, _) => ScrollChartToMonth(DateTime.Today), 70));
        chartRegion.Controls.Add(chartNav, 0, 1);
        forecastLayout.Controls.Add(chartRegion, 0, 2);
        _forecastPanel.Controls.Add(forecastLayout);

        bottom.Controls.Add(obligationsSection, 0, 0);
        bottom.Controls.Add(expectedSection, 1, 0);
        bottom.Controls.Add(_forecastPanel, 2, 0);
        root.Controls.Add(bottom, 0, 2);

        tab.Controls.Add(root);
        return tab;
    }

    private void ScrollChartToMonth(DateTime month)
    {
        if (_dashboardChartViewport == null || _dashboardChart == null) return;
        var requestedMonth = new DateTime(month.Year, month.Month, 1);
        var targetX = _dashboardChart.GetMonthX(requestedMonth);
        if (!targetX.HasValue) return;

        var viewportWidth = Math.Max(1, _dashboardChartViewport.ClientSize.Width);
        var maximumOffset = Math.Max(0, _dashboardChart.Width - viewportWidth);
        var position = Math.Clamp(targetX.Value - viewportWidth / 2, 0, maximumOffset);
        _dashboardChartViewport.AutoScrollPosition = new Point(position, 0);
        _chartSelectedMonth = requestedMonth;
        _chartVisibleMonth.Text = requestedMonth.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
    }

    private void MoveChartByMonths(int delta)
    {
        if (_dashboardChartMonths.Count == 0) return;
        var target = _chartSelectedMonth.AddMonths(delta);
        if (_dashboardChart.GetMonthX(target).HasValue)
            ScrollChartToMonth(target);
    }

    private void UpdateChartMonthFromScroll(int? horizontalPosition = null)
    {
        if (_dashboardChartViewport == null || _dashboardChart == null || _dashboardChartMonths.Count == 0) return;
        var offset = horizontalPosition ?? -_dashboardChartViewport.AutoScrollPosition.X;
        var centre = offset + _dashboardChartViewport.ClientSize.Width / 2;
        var month = _dashboardChart.GetNearestMonth(centre);
        if (!month.HasValue) return;
        _chartSelectedMonth = month.Value;
        _chartVisibleMonth.Text = month.Value.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
    }

    private TabPage BuildTransactionsTab()
    {
        SetupTransactionsGrid();
        var tab = NewTab("Операции");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12), BackColor = UiKit.Background };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // All toolbars start at the same X as the actual data grid, inside its section padding.
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
            Padding = new Padding(12, 7, 0, 0), BackColor = UiKit.Background, AutoScroll = false
        };
        Button ActionButton(string caption, EventHandler handler, bool primary = false)
        {
            var button = primary ? UiKit.PrimaryButton(caption, handler) : UiKit.SecondaryButton(caption, handler);
            button.Size = new Size(150, 42);
            button.Margin = new Padding(0, 0, 7, 0);
            return button;
        }
        toolbar.Controls.Add(ActionButton("+ Поступление", (_, _) => OpenTransaction(QuickAction.Income), true));
        toolbar.Controls.Add(ActionButton("− Расход", (_, _) => OpenTransaction(QuickAction.Expense), true));
        toolbar.Controls.Add(ActionButton("↩ Возврат", (_, _) => OpenTransaction(QuickAction.ClientReturn), true));
        toolbar.Controls.Add(ActionButton("⇄ Перевод", (_, _) => OpenTransaction(QuickAction.Transfer), true));
        toolbar.Controls.Add(ActionButton("Корректировка", (_, _) => OpenTransaction(QuickAction.Adjustment)));
        toolbar.Controls.Add(ActionButton("Изменить", EditTransaction));
        var beforeDelete = new Panel { Width = 0, Height = 1, Margin = Padding.Empty };
        toolbar.Controls.Add(beforeDelete);
        var delete = ActionButton("Удалить запись", DeleteTransaction);
        delete.Margin = Padding.Empty;
        toolbar.Controls.Add(delete);
        root.Controls.Add(toolbar, 0, 0);

        var filter = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
            Padding = new Padding(12, 7, 0, 0), BackColor = UiKit.Background, AutoScroll = false
        };
        var prev = ActionButton("Прошлый месяц", (_, _) => SetPreviousMonthTransactions());
        var current = ActionButton("Текущий месяц", (_, _) => SetCurrentMonthTransactions());
        filter.Controls.Add(prev);
        filter.Controls.Add(current);
        var periodFrame = CreatePeriodFilterFrame(_transactionsFrom, _transactionsTo);
        var categoryFrame = CreateCategoryFilterFrame(_transactionsCategory);
        filter.Controls.Add(periodFrame);
        filter.Controls.Add(categoryFrame);
        void SynchronizeFilterInputHeights()
        {
            if (_transactionsFrom.Height <= 0 || _transactionsCategory.Height <= 0) return;
            // DateTimePicker is a native control: Windows chooses its height from the font.
            // Owner-drawn ComboBox can match that exact native height through ItemHeight.
            var borderDifference = _transactionsCategory.Height - _transactionsCategory.ItemHeight;
            var desiredItemHeight = Math.Max(18, _transactionsFrom.Height - borderDifference);
            if (_transactionsCategory.ItemHeight != desiredItemHeight)
                _transactionsCategory.ItemHeight = desiredItemHeight;
            CenterFilterInput(_transactionsFrom, periodFrame);
            CenterFilterInput(_transactionsTo, periodFrame);
            CenterFilterInput(_transactionsCategory, categoryFrame);
        }
        filter.HandleCreated += (_, _) => SynchronizeFilterInputHeights();
        filter.SizeChanged += (_, _) => SynchronizeFilterInputHeights();
        var show = ActionButton("Показать", (_, _) => RefreshTransactions(), true);
        show.Margin = Padding.Empty;
        filter.Controls.Add(show);
        root.Controls.Add(filter, 0, 1);

        // Make the right edge of Delete line up precisely with the right edge of Show.
        // Recalculate after layout in case DPI scaling changes label/button sizes.
        var adjusting = false;
        void AlignDeleteWithShow()
        {
            if (adjusting || !show.IsHandleCreated || !delete.IsHandleCreated) return;
            var target = Math.Clamp(beforeDelete.Width + show.Right + filter.Left - delete.Right - toolbar.Left, 0, 260);
            if (target == beforeDelete.Width) return;
            adjusting = true;
            try { beforeDelete.Width = target; }
            finally { adjusting = false; }
        }
        root.Layout += (_, _) => AlignDeleteWithShow();
        filter.Layout += (_, _) => AlignDeleteWithShow();
        toolbar.Layout += (_, _) => AlignDeleteWithShow();

        var gridSection = UiKit.Section("Операции", _transactions);
        root.Controls.Add(gridSection, 0, 2);
        _transactions.CellDoubleClick += (_, e) => { var id = IdAtRow(_transactions, e.RowIndex); if (id.HasValue) EditTransactionById(id.Value); };
        tab.Controls.Add(root);
        return tab;
    }

    private void SetPreviousMonthTransactions()
    {
        var d = DateTime.Today.AddMonths(-1);
        _transactionsFrom.Value = new DateTime(d.Year, d.Month, 1);
        _transactionsTo.Value = new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
        RefreshTransactions();
    }

    private void SetCurrentMonthTransactions()
    {
        var d = DateTime.Today;
        _transactionsFrom.Value = new DateTime(d.Year, d.Month, 1);
        _transactionsTo.Value = new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
        RefreshTransactions();
    }

    private static Label CreateFilterFrameLabel(string text, int width, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        return new Label
        {
            Text = text,
            Width = width,
            Height = 30,
            TextAlign = align,
            ForeColor = UiKit.Text,
            Font = new Font("Segoe UI", 10F),
            Margin = Padding.Empty
        };
    }

    private static void ConfigureCompactDatePicker(DateTimePicker picker, int width)
    {
        picker.MinimumSize = Size.Empty;
        picker.Font = new Font("Segoe UI", 11F);
        picker.Size = new Size(width, 30);
        picker.Height = 30;
        picker.Margin = Padding.Empty;
    }

    private static void ConfigureCompactFilterCombo(ComboBox combo, int width)
    {
        combo.MinimumSize = Size.Empty;
        combo.Font = new Font("Segoe UI", 10F);
        combo.ItemHeight = 24;
        combo.Size = new Size(width, 30);
        combo.Margin = Padding.Empty;
        combo.IntegralHeight = false;
    }

    private static Panel CreateFilterFrame(int width, params Control[] controls)
    {
        var panel = new Panel
        {
            Width = width,
            Height = 42,
            Margin = new Padding(0, 0, 7, 0),
            Padding = new Padding(8, 5, 8, 5),
            BackColor = Color.White
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(UiKit.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.White
        };
        foreach (var control in controls) flow.Controls.Add(control);
        panel.Controls.Add(flow);
        return panel;
    }

    private static void CenterFilterInput(Control input, Panel frame)
    {
        // Both types of input remain centered inside equally high 42-pixel frames.
        input.Margin = new Padding(input.Margin.Left, Math.Max(0, (frame.ClientSize.Height - frame.Padding.Vertical - input.Height) / 2), 0, 0);
    }

    private Panel CreatePeriodFilterFrame(DateTimePicker from, DateTimePicker to, int width = 410)
    {
        ConfigureCompactDatePicker(from, 126);
        ConfigureCompactDatePicker(to, 126);
        var title = CreateFilterFrameLabel("Период", 58);
        title.Margin = new Padding(0, 0, 6, 0);
        // Reserve sufficient width for the whole word at common Windows DPI scales.
        var between = CreateFilterFrameLabel("по", 42, ContentAlignment.MiddleCenter);
        between.Margin = new Padding(4, 0, 4, 0);
        return CreateFilterFrame(width, title, from, between, to);
    }

    private Panel CreateCategoryFilterFrame(ComboBox combo, int width = 278)
    {
        ConfigureCompactFilterCombo(combo, 170);
        var title = CreateFilterFrameLabel("Категория", 82);
        title.Margin = new Padding(0, 0, 6, 0);
        return CreateFilterFrame(width, title, combo);
    }

    private TabPage BuildHistoryTab()
    {
        SetupHistoryGrid();
        _history.CellDoubleClick += EditLoanFromHistory;
        var tab = NewTab("История займов");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12), BackColor = UiKit.Background };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filter = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(12, 8, 0, 8),
            BackColor = UiKit.Background
        };
        var prev = UiKit.SecondaryButton("Прошлый месяц", (_, _) => SetPreviousMonthHistory()); prev.Width = 150; prev.Height = 42; prev.Margin = new Padding(0, 0, 7, 0);
        var current = UiKit.SecondaryButton("Текущий месяц", (_, _) => SetCurrentMonthHistory()); current.Width = 150; current.Height = 42; current.Margin = new Padding(0, 0, 7, 0);
        filter.Controls.Add(prev);
        filter.Controls.Add(current);
        filter.Controls.Add(CreatePeriodFilterFrame(_historyFrom, _historyTo));
        var show = UiKit.PrimaryButton("Показать", (_, _) => ShowHistoryPeriod()); show.Width = 120; show.Height = 42; show.Margin = new Padding(0, 0, 7, 0);
        var openOnly = UiKit.SecondaryButton("Не закрытые", (_, _) => ShowOpenLoansHistory()); openOnly.Width = 130; openOnly.Height = 42; openOnly.Margin = Padding.Empty;
        filter.Controls.Add(show);
        filter.Controls.Add(openOnly);
        root.Controls.Add(filter, 0, 0);
        root.Controls.Add(BuildHistorySection(), 0, 1);
        tab.Controls.Add(root);
        return tab;
    }


    private Control BuildHistorySection()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiKit.Surface, Padding = new Padding(12) };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(UiKit.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };

        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 40,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiKit.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        var title = new Label
        {
            Text = "История займов",
            AutoSize = false,
            Width = 155,
            Height = 34,
            Margin = new Padding(0, 0, 4, 0),
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = UiKit.Text,
            TextAlign = ContentAlignment.MiddleLeft
        };

        header.Controls.Add(title);
        header.Controls.Add(LoanStatusLegend("Закрыт", Color.FromArgb(226, 244, 231), compact: true));
        header.Controls.Add(LoanStatusLegend("Частично", Color.FromArgb(255, 247, 218), compact: true));
        header.Controls.Add(LoanStatusLegend("Не закрыт", Color.FromArgb(252, 231, 231), compact: true));

        // Separate rows guarantee that the legend cannot cover the grid's column headers.
        // The previous Dock=Top overlay hid most of the header captions.
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiKit.Surface,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(header, 0, 0);
        body.Controls.Add(_history, 0, 1);
        panel.Controls.Add(body);
        return panel;
    }

    private void SetPreviousMonthHistory()
    {
        _historyOpenOnly = false;
        var d = DateTime.Today.AddMonths(-1);
        _historyFrom.Value = new DateTime(d.Year, d.Month, 1);
        _historyTo.Value = new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
        RefreshHistory();
    }

    private void SetCurrentMonthHistory()
    {
        _historyOpenOnly = false;
        var d = DateTime.Today;
        _historyFrom.Value = new DateTime(d.Year, d.Month, 1);
        _historyTo.Value = new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
        RefreshHistory();
    }

    private void ShowHistoryPeriod()
    {
        _historyOpenOnly = false;
        RefreshHistory();
    }

    private void ShowOpenLoansHistory()
    {
        _historyOpenOnly = true;
        RefreshHistory();
    }

    private TabPage BuildClientsTab()
    {
        SetupClientsGrid();
        var toolbar = NewToolbar();
        toolbar.Controls.Add(UiKit.PrimaryButton("+ Клиент", AddClient));
        toolbar.Controls.Add(UiKit.SecondaryButton("Изменить", EditClient));
        toolbar.Controls.Add(UiKit.SecondaryButton("Архив / вернуть", ToggleClient));
        _clients.CellDoubleClick += (_, _) => EditClient(null, EventArgs.Empty);
        return BuildGridTab("Клиенты", toolbar, _clients);
    }

    private TabPage BuildExpensesTab()
    {
        SetupExpensesGrid();
        var toolbar = NewToolbar();
        toolbar.Controls.Add(UiKit.PrimaryButton("+ Расход", AddExpensePlan));
        toolbar.Controls.Add(UiKit.SecondaryButton("Изменить", EditExpensePlan));
        toolbar.Controls.Add(UiKit.SecondaryButton("Архив / вернуть", ToggleExpensePlan));
        _expenses.CellDoubleClick += (_, _) => EditExpensePlan(null, EventArgs.Empty);
        return BuildGridTab("План расходов", toolbar, _expenses);
    }

    private TabPage BuildIncomesTab()
    {
        SetupIncomesGrid();
        var toolbar = NewToolbar();
        toolbar.Controls.Add(UiKit.PrimaryButton("+ Поступление", AddIncomePlan));
        toolbar.Controls.Add(UiKit.SecondaryButton("Изменить", EditIncomePlan));
        toolbar.Controls.Add(UiKit.SecondaryButton("Архив / вернуть", ToggleIncomePlan));
        _incomes.CellDoubleClick += (_, e) => { var id = IdAtRow(_incomes, e.RowIndex); if (id.HasValue) EditIncomePlanById(id.Value); };
        return BuildGridTab("План поступлений", toolbar, _incomes);
    }

    private TabPage BuildAccountsTab()
    {
        SetupAccountsGrid();
        var toolbar = NewToolbar();
        toolbar.Controls.Add(UiKit.PrimaryButton("+ Счёт", AddAccount));
        toolbar.Controls.Add(UiKit.SecondaryButton("Изменить", EditAccount));
        toolbar.Controls.Add(UiKit.SecondaryButton("Архив / вернуть", ToggleAccount));
        _accounts.CellDoubleClick += (_, _) => EditAccount(null, EventArgs.Empty);
        var tab = NewTab("Счета");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12), BackColor = UiKit.Background };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 304));
        toolbar.Dock = DockStyle.Fill;
        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(UiKit.Section("Счета", _accounts), 0, 1);
        root.Controls.Add(BuildAccountsCalculatorPanel(), 0, 2);
        tab.Controls.Add(root);
        return tab;
    }

    private Control BuildAccountsCalculatorPanel()
    {
        var outer = new Panel { Dock = DockStyle.Fill, BackColor = UiKit.Surface, Padding = new Padding(12, 9, 12, 10), Margin = new Padding(0, 9, 0, 0) };
        outer.Paint += (_, e) => { using var p = new Pen(UiKit.Border); e.Graphics.DrawRectangle(p, 0, 0, outer.Width - 1, outer.Height - 1); };
        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = UiKit.Surface };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 306));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _accountsCalculator = new CalculatorControl { Margin = new Padding(0, 0, 16, 0) };
        columns.Controls.Add(_accountsCalculator, 0, 0);

        var actions = new Panel { Dock = DockStyle.Fill, BackColor = UiKit.Surface };
        var title = new Label
        {
            Text = "Результат калькулятора перенести на выбранный счет",
            AutoSize = false,
            Size = new Size(630, 29),
            Location = new Point(18, 6),
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = UiKit.Text
        };
        actions.Controls.Add(title);
        // Anchor the last button to the calculator's bottom row ("=").
        var actionStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiKit.Surface
        };
        var initial = UiKit.SecondaryButton("Установить начальный остаток", (_, _) => ApplyCalculatorToAccount(false));
        initial.Width = 286;
        var current = UiKit.SecondaryButton("Установить текущий остаток", (_, _) => ApplyCalculatorToAccount(true));
        current.Width = 286;
        actionStack.Controls.Add(initial);
        actionStack.Controls.Add(current);
        actionStack.Controls.Add(new Label
        {
            Text = "Создать операцию из результата:",
            Size = new Size(400, 27), ForeColor = UiKit.Text,
            Margin = new Padding(6, 10, 0, 0)
        });
        _calculatorAction = UiKit.Combo(286);
        _calculatorAction.DropDownStyle = ComboBoxStyle.DropDownList;
        _calculatorAction.Items.AddRange(new object[] { "Поступление", "Расход", "Возврат клиенту", "Перевод", "Корректировка" });
        _calculatorAction.SelectedIndex = 0;
        _calculatorAction.Width = 286;
        _calculatorAction.Margin = new Padding(6, 0, 6, 0);
        actionStack.Controls.Add(_calculatorAction);
        var create = UiKit.PrimaryButton("Создать операцию", (_, _) => CreateCalculatorTransaction());
        create.Width = 286;
        create.Height = 42;
        create.Margin = new Padding(6, 5, 6, 0);
        actionStack.Controls.Add(create);
        actions.Controls.Add(actionStack);
        void AlignActionsToCalculator()
        {
            if (actions.ClientSize.Height <= 0) return;
            // The action stack is bottom-aligned and leaves the title at the top.
            actionStack.Location = new Point(18, Math.Max(title.Bottom + 4, actions.ClientSize.Height - actionStack.Height - 1));
        }
        actions.SizeChanged += (_, _) => AlignActionsToCalculator();
        actionStack.SizeChanged += (_, _) => AlignActionsToCalculator();
        AlignActionsToCalculator();
        columns.Controls.Add(actions, 1, 0);
        outer.Controls.Add(columns);
        return outer;
    }

    private Account? GetSelectedCalculatorAccount()
    {
        var id = SelectedId(_accounts);
        if (!id.HasValue)
        {
            MessageBox.Show(this, "Сначала выделите строку счёта в таблице.", "Калькулятор", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }
        var account = _db.GetAccounts(false).FirstOrDefault(a => a.Id == id.Value);
        if (account == null) MessageBox.Show(this, "Выбранный счёт не найден.", "Калькулятор", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return account;
    }

    private bool TryGetCalculatorCents(out long cents)
    {
        cents = 0;
        if (!_accountsCalculator.TryGetResult(out var thousands))
        {
            MessageBox.Show(this, "Сначала завершите вычисление или исправьте число в калькуляторе.", "Калькулятор", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        try { cents = Money.FromThousands(thousands); return true; }
        catch (OverflowException)
        {
            MessageBox.Show(this, "Результат выходит за допустимый диапазон сумм.", "Калькулятор", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private static string FormatCalculatorAmount(long cents) => $"{Money.ToThousands(cents):#,##0.#####} тыс. ₽";

    private void ApplyCalculatorToAccount(bool currentBalance)
    {
        var account = GetSelectedCalculatorAccount();
        if (account == null || !TryGetCalculatorCents(out var target)) return;
        if (currentBalance && !account.IsActive)
        {
            MessageBox.Show(this, "Для корректировки текущего остатка выберите активный счёт.");
            return;
        }
        try
        {
            var difference = currentBalance ? checked(target - account.CurrentBalanceCents) : 0;
            if (currentBalance && difference == 0) { MessageBox.Show(this, "Текущий остаток уже равен результату."); return; }
            var change = currentBalance ? $"Будет создана корректировка на {FormatCalculatorAmount(difference)}." : "Будет изменён начальный остаток счёта.";
            var question = $"Счёт: {account.Name}\nРезультат: {FormatCalculatorAmount(target)}\n{change}\n\nПродолжить?";
            if (MessageBox.Show(this, question, "Подтверждение изменения остатка", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (currentBalance) _db.AddAdjustment(DateTime.Today, account.Id, difference, "Установка текущего остатка из калькулятора");
            else { account.InitialBalanceCents = target; _db.SaveAccount(account); }
            RefreshAll();
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void CreateCalculatorTransaction()
    {
        var account = GetSelectedCalculatorAccount();
        if (account == null || !TryGetCalculatorCents(out var cents)) return;
        if (!account.IsActive) { MessageBox.Show(this, "Для новой операции нужен активный счёт."); return; }
        if (cents <= 0) { MessageBox.Show(this, "Для новой операции укажите положительную сумму. Направление корректировки выбирается в форме операции."); return; }
        var amount = Money.ToThousands(cents);
        if (amount > 1_000_000_000m) { MessageBox.Show(this, "Сумма превышает предел поля ввода операции."); return; }
        var action = _calculatorAction.SelectedIndex switch
        {
            0 => QuickAction.Income,
            1 => QuickAction.Expense,
            2 => QuickAction.ClientReturn,
            3 => QuickAction.Transfer,
            _ => QuickAction.Adjustment
        };
        OpenTransaction(action, account.Id, amount);
    }

    private TabPage BuildSettingsTab()
    {
        SetupCategoriesGrid();
        SetupHolidaysGrid();
        var tab = NewTab("Настройки");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(18), BackColor = UiKit.Background };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 226));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var info = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(14) };
        info.Paint += (_, e) => { using var p = new Pen(UiKit.Border); e.Graphics.DrawRectangle(p, 0, 0, info.Width - 1, info.Height - 1); };

        var infoLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Color.White };
        infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        var dbLabel = new Label
        {
            Text = $"База данных:\n{_db.DatabasePath}\n\nРезервная копия хранится рядом с FinanceTracker.exe. При новом архивировании предыдущий ZIP удаляется.",
            Dock = DockStyle.Fill,
            ForeColor = UiKit.Text,
            Font = new Font("Segoe UI", 9.5F),
            AutoEllipsis = true
        };
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            Padding = new Padding(6, 0, 0, 0)
        };
        var openFolder = UiKit.SecondaryButton("Открыть папку данных", (_, _) => OpenDataFolder()); openFolder.Width = 200; openFolder.Height = 38;
        var backupNow = UiKit.PrimaryButton("Сделать бекап сейчас", (_, _) => BackupNow()); backupNow.Width = 200; backupNow.Height = 38;
        var exportExcel = UiKit.SecondaryButton("Экспорт в Excel", (_, _) => ExportExcel()); exportExcel.Width = 200; exportExcel.Height = 38;
        right.Controls.Add(openFolder); right.Controls.Add(backupNow); right.Controls.Add(exportExcel);
        var backupCheck = new CheckBox
        {
            Text = "Создавать ZIP-бекап базы при каждом запуске программы",
            AutoSize = true,
            Checked = _db.BackupOnStart,
            Anchor = AnchorStyles.Left,
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = UiKit.Text,
            Padding = new Padding(0, 4, 0, 0)
        };
        backupCheck.CheckedChanged += (_, _) =>
        {
            try { _db.SetBackupOnStart(backupCheck.Checked); }
            catch (Exception ex) { UiKit.Error(this, ex); }
        };

        var passwordPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0),
            BackColor = Color.White
        };
        passwordPanel.Controls.Add(new Label
        {
            Text = "Пароль на архив",
            AutoSize = true,
            Margin = new Padding(0, 8, 10, 0),
            ForeColor = UiKit.Text,
            Font = new Font("Segoe UI", 9.5F)
        });
        var backupPassword = new TextBox
        {
            Width = 280,
            Font = new Font("Segoe UI", 10.5F),
            UseSystemPasswordChar = true,
            Text = _db.GetBackupPasswordForSettings(),
            Margin = new Padding(0, 3, 10, 0)
        };
        var passwordHint = new Label
        {
            Text = "Пусто — обычный ZIP; задан — ZIP с AES-256.",
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 0),
            ForeColor = UiKit.Muted,
            Font = new Font("Segoe UI", 8.8F)
        };
        void SaveBackupPassword()
        {
            try { _db.SetBackupPassword(backupPassword.Text); }
            catch (Exception ex) { UiKit.Error(this, ex); }
        }
        backupPassword.Leave += (_, _) => SaveBackupPassword();
        backupPassword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                SaveBackupPassword();
                e.SuppressKeyPress = true;
            }
        };
        passwordPanel.Controls.Add(backupPassword);
        passwordPanel.Controls.Add(passwordHint);

        infoLayout.Controls.Add(dbLabel, 0, 0);
        infoLayout.Controls.Add(backupCheck, 0, 1);
        infoLayout.Controls.Add(passwordPanel, 0, 2);
        infoLayout.Controls.Add(right, 1, 0);
        infoLayout.SetRowSpan(right, 3);
        info.Controls.Add(infoLayout);
        root.Controls.Add(info, 0, 0);

        var lists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 10, 0, 0), BackColor = UiKit.Background };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var categoriesPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 6, 0), BackColor = UiKit.Background };
        var categoriesToolbar = NewToolbar();
        categoriesToolbar.Controls.Add(UiKit.PrimaryButton("+ Категория", AddCategory));
        categoriesToolbar.Controls.Add(UiKit.SecondaryButton("Изменить", EditCategory));
        categoriesToolbar.Controls.Add(UiKit.SecondaryButton("Архив / вернуть", ToggleCategory));
        _categories.CellDoubleClick += (_, _) => EditCategory(null, EventArgs.Empty);
        var categoriesSection = UiKit.Section("Категории", _categories); categoriesSection.Dock = DockStyle.Fill;
        categoriesPanel.Controls.Add(categoriesSection);
        categoriesPanel.Controls.Add(categoriesToolbar);

        var holidaysPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 0, 0, 0), BackColor = UiKit.Background };
        var holidaysToolbar = NewToolbar();
        holidaysToolbar.Controls.Add(UiKit.PrimaryButton("+ Нерабочий день", AddHoliday));
        holidaysToolbar.Controls.Add(UiKit.SecondaryButton("Удалить", DeleteHoliday));
        var holidaysSection = UiKit.Section("Дополнительные нерабочие дни для расчёта сроков возврата", _holidays); holidaysSection.Dock = DockStyle.Fill;
        holidaysPanel.Controls.Add(holidaysSection);
        holidaysPanel.Controls.Add(holidaysToolbar);

        lists.Controls.Add(categoriesPanel, 0, 0);
        lists.Controls.Add(holidaysPanel, 1, 0);
        root.Controls.Add(lists, 0, 1);
        tab.Controls.Add(root);
        return tab;
    }

    private static TabPage NewTab(string title) => new(title) { BackColor = UiKit.Background, Padding = new Padding(0) };

    private static FlowLayoutPanel NewToolbar() => new()
    {
        Dock = DockStyle.Top,
        Height = 68,
        BackColor = UiKit.Background,
        FlowDirection = FlowDirection.LeftToRight,
        Padding = new Padding(4, 4, 4, 8),
        WrapContents = false,
        AutoScroll = false
    };

    private static TabPage BuildGridTab(string title, Control toolbar, Control grid)
    {
        var tab = NewTab(title);
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), BackColor = UiKit.Background };
        var gridSection = UiKit.Section(title, grid); gridSection.Dock = DockStyle.Fill;
        panel.Controls.Add(gridSection); panel.Controls.Add(toolbar);
        tab.Controls.Add(panel);
        return tab;
    }

    private void SetupObligationGrid()
    {
        _obligations.Columns.Add("Kind", "Раздел");
        _obligations.Columns.Add("Name", "Кому / что");
        _obligations.Columns.Add("Due", "Срок");
        _obligations.Columns.Add("Amount", "Осталось");
        _obligations.Columns[0].FillWeight = 32; _obligations.Columns[1].FillWeight = 55; _obligations.Columns[2].FillWeight = 28; _obligations.Columns[3].FillWeight = 35;
    }

    private void SetupExpectedGrid()
    {
        _expected.Columns.Add("Name", "Источник");
        _expected.Columns.Add("Client", "Клиент");
        _expected.Columns.Add("Due", "Дата");
        _expected.Columns.Add("Gross", "Поступит");
        _expected.Columns.Add("Amount", "Доход");
        _expected.Columns[0].FillWeight = 46; _expected.Columns[1].FillWeight = 30; _expected.Columns[2].FillWeight = 24; _expected.Columns[3].FillWeight = 28; _expected.Columns[4].FillWeight = 28;
    }

    private void SetupTransactionsGrid()
    {
        AddHiddenId(_transactions);
        _transactions.Columns.Add("Date", "Дата"); _transactions.Columns.Add("Type", "Тип"); _transactions.Columns.Add("Account", "Счёт"); _transactions.Columns.Add("ToAccount", "Куда");
        _transactions.Columns.Add("Client", "Клиент"); _transactions.Columns.Add("Amount", "Сумма"); _transactions.Columns.Add("Category", "Категория"); _transactions.Columns.Add("Plan", "План"); _transactions.Columns.Add("Comment", "Комментарий");
        _transactions.Columns[1].FillWeight = 25; _transactions.Columns[2].FillWeight = 36; _transactions.Columns[3].FillWeight = 35; _transactions.Columns[4].FillWeight = 30; _transactions.Columns[5].FillWeight = 30; _transactions.Columns[6].FillWeight = 30; _transactions.Columns[7].FillWeight = 30; _transactions.Columns[8].FillWeight = 35; _transactions.Columns[9].FillWeight = 50;
    }

    private void SetupHistoryGrid()
    {
        AddHiddenId(_history);
        _history.Columns.Add("Date", "Дата");
        _history.Columns.Add("Client", "Клиент");
        _history.Columns.Add("ReturnDueDate", "Срок отдачи");
        _history.Columns.Add("Profit", "Прибыль");
        _history.Columns.Add("Income", "Поступило");
        _history.Columns.Add("Outflow", "Отдано / расход");
        _history.Columns.Add("Account", "Счёт");
        _history.Columns.Add("ReturnInfo", "Поступление / расчёт с клиентом");
        _history.Columns.Add("ReturnOperations", "Операции возврата");
        _history.Columns.Add("Comment", "Комментарий");
        _history.Columns["ReturnDueDate"].ValueType = typeof(DateTime);
        _history.Columns["ReturnDueDate"].DefaultCellStyle.Format = "dd.MM.yyyy";
        _history.Columns["ReturnDueDate"].DefaultCellStyle.NullValue = "—";
        _history.Columns["ReturnDueDate"].ToolTipText =
            "Срок полного возврата займа. При возврате частями — дата последнего платежа по сохранённому графику.";
        // Keep the readable, wrapped headings and horizontal scrolling from the layout fix.
        _history.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _history.ScrollBars = ScrollBars.Both;
        _history.AllowUserToResizeColumns = true;
        _history.Columns["Date"].Width = 105;
        _history.Columns["Client"].Width = 145;
        _history.Columns["ReturnDueDate"].Width = 125;
        _history.Columns["Profit"].Width = 108;
        _history.Columns["Income"].Width = 120;
        _history.Columns["Outflow"].Width = 145;
        _history.Columns["Account"].Width = 130;
        _history.Columns["ReturnInfo"].Width = 265;
        _history.Columns["ReturnOperations"].Width = 230;
        _history.Columns["Comment"].Width = 200;
        _history.ColumnHeadersVisible = true;
        _history.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _history.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        _history.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        _history.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
        _history.ColumnHeadersHeight = 72;
        _history.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _history.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
    }

    private void SetupClientsGrid()
    {
        AddHiddenId(_clients); _clients.Columns.Add("Name", "Клиент"); _clients.Columns.Add("Loan", "Займы"); _clients.Columns.Add("Percent", "% к возврату"); _clients.Columns.Add("Schedule", "График"); _clients.Columns.Add("Active", "Статус"); _clients.Columns.Add("Notes", "Примечание");
        _clients.Columns[1].FillWeight = 35; _clients.Columns[2].FillWeight = 18; _clients.Columns[3].FillWeight = 25; _clients.Columns[4].FillWeight = 75; _clients.Columns[5].FillWeight = 25; _clients.Columns[6].FillWeight = 50;
    }

    private void SetupExpensesGrid()
    {
        AddHiddenId(_expenses); _expenses.Columns.Add("Title", "Расход"); _expenses.Columns.Add("Amount", "Сумма"); _expenses.Columns.Add("Recurrence", "Периодичность"); _expenses.Columns.Add("Due", "Срок"); _expenses.Columns.Add("Category", "Категория"); _expenses.Columns.Add("Mandatory", "Обязательный"); _expenses.Columns.Add("Expire", "Не переносить остаток"); _expenses.Columns.Add("Active", "Статус");
    }

    private void SetupIncomesGrid()
    {
        AddHiddenId(_incomes); _incomes.Columns.Add("Title", "Поступление"); _incomes.Columns.Add("Amount", "План"); _incomes.Columns.Add("Profit", "Прибыль"); _incomes.Columns.Add("Paid", "Получено"); _incomes.Columns.Add("Remain", "Осталось"); _incomes.Columns.Add("Recurrence", "Периодичность"); _incomes.Columns.Add("Due", "Срок"); _incomes.Columns.Add("Client", "Клиент"); _incomes.Columns.Add("Return", "Возврат"); _incomes.Columns.Add("Category", "Категория"); _incomes.Columns.Add("Active", "Статус"); _incomes.Columns.Add("Comment", "Комментарий");
    }

    private void SetupAccountsGrid()
    {
        AddHiddenId(_accounts); _accounts.Columns.Add("Name", "Счёт"); _accounts.Columns.Add("Initial", "Начальный остаток"); _accounts.Columns.Add("Current", "Текущий остаток"); _accounts.Columns.Add("Type", "Тип"); _accounts.Columns.Add("CreditDue", "Крайний срок погашения"); _accounts.Columns.Add("DefaultIncome", "Основной для поступлений"); _accounts.Columns.Add("DefaultExpense", "Основной для расходов"); _accounts.Columns.Add("Active", "Статус");
    }

    private void SetupCategoriesGrid()
    {
        AddHiddenId(_categories);
        _categories.Columns.Add("Name", "Категория");
        _categories.Columns.Add("Scope", "Использование");
        _categories.Columns.Add("Active", "Статус");
    }

    private void SetupHolidaysGrid()
    {
        _holidays.Columns.Add("Date", "Дата"); _holidays.Columns.Add("Title", "Название");
    }

    private static void AddHiddenId(DataGridView grid)
    {
        var id = new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", Visible = false };
        grid.Columns.Add(id);
    }

    private void RefreshAll()
    {
        try
        {
            RefreshDashboard(); RefreshTransactions(); RefreshHistory(); RefreshClients(); RefreshExpenses(); RefreshIncomes(); RefreshAccounts(); RefreshCategories(); RefreshHolidays();
            _status.Text = $"Обновлено: {DateTime.Now:dd.MM.yyyy HH:mm:ss}";
        }
        catch (Exception ex)
        {
            _status.Text = "Ошибка обновления";
            UiKit.Error(this, ex);
        }
    }

    private void RefreshDashboard()
    {
        var d = _db.GetDashboard();
        SetMetric(_balanceValue, d.TotalBalanceCents, UiKit.Text);
        SetMetric(_monthPaymentsValue, d.MonthMandatoryPaymentsCents, UiKit.Text);
        SetMetric(_expectedValue, d.ExpectedIncomeCents, UiKit.Text);
        SetMetric(_returnValue, d.ClientReturnCents, UiKit.Text);
        SetMetric(_paymentsValue, d.PaymentsCents, UiKit.Text);
        SetMetric(_optionalPaymentsValue, d.OptionalPaymentsCents, UiKit.Muted);
        SetMetric(_freeValue, d.FreeCents, d.FreeCents < 0 ? UiKit.Bad : UiKit.Good);
        SetMetric(_forecastValue, d.ForecastEndOfMonthCents, d.ForecastEndOfMonthCents < 0 ? UiKit.Bad : UiKit.Text);
        _forecastNextValue.Text = $"Прогноз на конец следующего месяца: {Money.Format(d.ForecastEndOfNextMonthCents)}";
        _toolTip.SetToolTip(_forecastValue, BuildForecastToolTip(d, nextMonth: false));
        _toolTip.SetToolTip(_forecastNextValue, BuildForecastToolTip(d, nextMonth: true));

        // The right-hand panel is now a scrollable month-by-month chart. Point tooltips
        // are provided by the chart itself and contain the monthly source breakdown.
        _dashboardChartMonths = _db.GetDashboardChartData(d);
        if (_dashboardChart?.Parent is Control viewport)
            _dashboardChart.SetData(_dashboardChartMonths, viewport.ClientSize.Width, viewport.ClientSize.Height);

        // Hover = calculation rule. Click = actual rows contributing to the metric.
        SetToolTipRecursive(_balanceCard, BuildBalanceExplanation());
        SetToolTipRecursive(_monthPaymentsCard, BuildMonthMandatoryExplanation());
        SetToolTipRecursive(_expectedCard, BuildExpectedIncomeExplanation());
        SetToolTipRecursive(_returnCard, BuildLoanReturnExplanation());
        SetToolTipRecursive(_paymentsCard, BuildYearMandatoryExplanation());
        SetToolTipRecursive(_optionalPaymentsCard, BuildOptionalPaymentsExplanation());
        SetToolTipRecursive(_freeCard, BuildFreeExplanation());

        _metricLegendTexts[0] = BuildAccountLegend(d.AccountDetails);
        _metricLegendTexts[1] = BuildPaymentToolTip(d.MonthMandatoryPaymentDetails);
        _metricLegendTexts[2] = BuildExpectedIncomeToolTip(d.CurrentMonthExpectedIncomeDetails);
        _metricLegendTexts[3] = BuildLoanReturnToolTip(d.OpenLoanDetails);
        _metricLegendTexts[4] = BuildPaymentToolTip(d.MandatoryPaymentDetails);
        _metricLegendTexts[5] = BuildPaymentToolTip(d.OptionalPaymentDetails);
        _metricLegendTexts[6] = BuildFreeBreakdown(d);
        if (_activeMetricLegendIndex >= 0) UpdateMetricLegendText();

        _obligations.Rows.Clear();
        foreach (var o in d.Obligations)
        {
            var idx = _obligations.Rows.Add(o.Kind, o.Name, o.DueDate.ToString("dd.MM.yyyy"), Money.Format(o.RemainingCents));
            if (o.IsCurrentMonth)
            {
                _obligations.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(231, 246, 235);
                _obligations.Rows[idx].DefaultCellStyle.SelectionBackColor = Color.FromArgb(205, 232, 212);
            }
            if (o.IsOverdue) { _obligations.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Bad; _obligations.Rows[idx].Cells[2].Value = $"{o.DueDate:dd.MM.yyyy} · просрочено"; }
            else if (!o.Mandatory) _obligations.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
        }

        _expected.Rows.Clear();
        foreach (var x in d.ExpectedIncomes)
        {
            var idx = _expected.Rows.Add(x.Name, x.Client, x.DueDate.ToString("dd.MM.yyyy"), Money.Format(x.GrossRemainingCents), Money.Format(x.NetRemainingCents));
            if (x.IsOverdue) { _expected.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Warn; _expected.Rows[idx].Cells[2].Value = $"{x.DueDate:dd.MM.yyyy} · срок прошёл"; }
        }
    }

    private void SetToolTipRecursive(Control control, string text)
    {
        _toolTip.SetToolTip(control, text);
        foreach (Control child in control.Controls) SetToolTipRecursive(child, text);
    }

    private static string BuildBalanceExplanation() =>
        "Сумма доступных денежных средств на счетах. Отрицательный остаток кредитной карты не уменьшает эту карточку: задолженность по кредитке отдельно учитывается в обязательных платежах на дату её погашения.";

    private static string BuildLoanReturnExplanation() =>
        "Сумма непогашенных обязательств по всем открытым займам клиентов.";

    private static string BuildYearMandatoryExplanation() =>
        "Ежемесячные расходы — только текущий месяц." + Environment.NewLine +
        "Раз в квартал и раз в несколько месяцев — очередные платежи текущего года." + Environment.NewLine +
        "Ежегодные расходы — обязательство текущего года." + Environment.NewLine +
        "Разовые расходы — если срок в текущем году." + Environment.NewLine +
        "Сюда также входит задолженность по кредитной карте, срок погашения которой наступает в текущем году." + Environment.NewLine +
        "Просроченные расходы учитываются, пока не оплачены, кроме планов с включённым аннулированием остатка в конце месяца.";

    private static string BuildMonthMandatoryExplanation() =>
        "Непогашенные обязательные плановые расходы со сроком в текущем месяце, а также задолженность по кредитной карте, которую нужно погасить в этом месяце.";

    private static string BuildOptionalPaymentsExplanation() =>
        "Непогашенные необязательные плановые расходы со сроком в текущем году. Они показаны для контроля и не уменьшают «Свободно по итогам года».";

    private static string BuildFreeExplanation() =>
        "Общий баланс минус остаток возвратов клиентам минус обязательные платежи, зарезервированные на текущий год по правилам программы.";

    private static string BuildExpectedIncomeExplanation() =>
        "Чистая ожидаемая сумма по планам поступлений текущего месяца. Для займа учитывается сумма, которая останется после рассчитанного возврата клиенту.";

    private static string BuildPaymentToolTip(IReadOnlyList<DashboardPaymentDetail> items)
    {
        if (items.Count == 0) return "Нет непогашенных платежей.";
        return string.Join(Environment.NewLine, items.Select(x =>
            $"{(x.MissingDueDate ? "СРОК НЕ ЗАДАН · " : "")}{x.DueDate:dd.MM.yyyy} · {x.Name} · {Money.Format(x.RemainingCents)}"));
    }

    private static string BuildLoanReturnToolTip(IReadOnlyList<DashboardLoanDetail> items)
    {
        if (items.Count == 0) return "Нет сумм к возврату.";
        return string.Join(Environment.NewLine, items.Select(x =>
            $"{x.Client} · {x.InflowDate:dd.MM.yyyy} · поступило {Money.Format(x.PrincipalCents)} · осталось {Money.Format(x.RemainingCents)}"));
    }

    private static string BuildExpectedIncomeToolTip(IReadOnlyList<ExpectedIncomeRow> items)
    {
        if (items.Count == 0) return "Нет ожидаемых поступлений.";
        return string.Join(Environment.NewLine, items.Select(x =>
        {
            var who = string.IsNullOrWhiteSpace(x.Client) ? x.Name : $"{x.Name} · {x.Client}";
            return $"{x.DueDate:dd.MM.yyyy} · {who} · {Money.Format(x.NetRemainingCents)}";
        }));
    }

    private static string BuildAccountLegend(IReadOnlyList<DashboardAccountDetail> items)
    {
        if (items.Count == 0) return "Нет счетов.";
        return string.Join(Environment.NewLine, items.Select(x =>
            x.IsCreditCard && x.BalanceCents < 0
                ? $"{x.Name} · задолженность {Money.Format(-x.BalanceCents)} · {(x.CreditCardDueDate.HasValue ? $"погасить до {x.CreditCardDueDate:dd.MM.yyyy}" : "срок погашения не задан")}" 
                : $"{x.Name} · {Money.Format(x.BalanceCents)}"));
    }

    private static string BuildFreeBreakdown(DashboardData d)
    {
        var lines = new List<string>();
        lines.AddRange(d.AccountDetails.Where(x => !x.IsCreditCard || x.BalanceCents > 0)
            .Select(x => $"+ Счёт {x.Name} · {Money.Format(x.BalanceCents)}"));
        lines.AddRange(d.OpenLoanDetails.Where(x => x.RemainingCents > 0).Select(x =>
            $"− Займ {x.Client} · {x.InflowDate:dd.MM.yyyy} · {Money.Format(x.RemainingCents)}"));
        lines.AddRange(d.MandatoryPaymentDetails.Where(x => x.RemainingCents > 0).Select(x =>
            $"− {x.DueDate:dd.MM.yyyy} · {x.Name} · {Money.Format(x.RemainingCents)}"));
        return lines.Count == 0 ? "Нет составляющих." : string.Join(Environment.NewLine, lines);
    }

    private void WireMetricCardClick(Control control, Action click)
    {
        control.Cursor = Cursors.Hand;
        control.Click += (_, _) => click();
        foreach (Control child in control.Controls) WireMetricCardClick(child, click);
    }

    private void ShowMetricLegend(int index)
    {
        if (index < 0 || index >= _metricCards.Length) return;
        if (_activeMetricLegendIndex == index && _metricLegendPanel.Visible)
        {
            _metricLegendPanel.Visible = false;
            _activeMetricLegendIndex = -1;
            return;
        }
        _activeMetricLegendIndex = index;
        UpdateMetricLegendText();
        _metricLegendPanel.Visible = true;
        PositionMetricLegend();
        _metricLegendPanel.BringToFront();
    }

    private void UpdateMetricLegendText()
    {
        if (_activeMetricLegendIndex < 0 || _activeMetricLegendIndex >= _metricLegendTexts.Length) return;
        var body = _metricLegendTexts[_activeMetricLegendIndex];
        _metricLegendText.Text = "Состоит из:" + Environment.NewLine + body;
    }

    private void PositionMetricLegend()
    {
        if (_activeMetricLegendIndex < 0 || _metricLegendHost == null || _metricLegendPanel == null) return;
        var card = _metricCards[_activeMetricLegendIndex];
        if (card == null || _metricLegendHost.ClientSize.Width <= 0) return;

        var width = Math.Min(500, Math.Max(320, _metricLegendHost.ClientSize.Width / 3));
        var centerScreen = card.PointToScreen(new Point(card.Width / 2, card.Height));
        var center = _metricLegendHost.PointToClient(centerScreen).X;
        var x = Math.Clamp(center - width / 2, 6, Math.Max(6, _metricLegendHost.ClientSize.Width - width - 6));
        _metricLegendPanel.Width = width;
        _metricLegendPanel.Height = Math.Max(70, _metricLegendHost.ClientSize.Height - 8);
        _metricLegendPanel.Location = new Point(x, 4);
    }

    private static string BuildForecastToolTip(DashboardData d, bool nextMonth)
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var until = monthStart.AddMonths(nextMonth ? 2 : 1).AddDays(-1);
        var income = nextMonth ? d.ForecastNextExpectedIncomeCents : d.ForecastExpectedIncomeCents;
        var returns = nextMonth ? d.ForecastNextClientReturnsCents : d.ForecastClientReturnsCents;
        var allExpenses = nextMonth ? d.ForecastNextExpensesCents
            : d.ForecastMandatoryExpensesCents + d.ForecastOptionalExpensesCents;
        var cardDebt = d.AccountDetails
            .Where(x => x.IsCreditCard && x.BalanceCents < 0 && (x.CreditCardDueDate ?? today).Date <= until.Date)
            .Sum(x => -x.BalanceCents);
        var plannedExpenses = Math.Max(0, allExpenses - cardDebt);
        return $"Сколько денег ожидается на счетах к {until:dd.MM.yyyy}:" + Environment.NewLine +
               $"Берём текущий денежный остаток: {Money.Format(d.TotalBalanceCents)}." + Environment.NewLine +
               $"Прибавляем ожидаемые чистые поступления: {Money.Format(income)}." + Environment.NewLine +
               $"Вычитаем возвраты по уже выданным займам: {Money.Format(returns)}." + Environment.NewLine +
               $"Вычитаем плановые расходы (обязательные и необязательные): {Money.Format(plannedExpenses)}." + Environment.NewLine +
               $"Вычитаем задолженность по кредитке, срок оплаты которой наступает до этой даты: {Money.Format(cardDebt)}." + Environment.NewLine + Environment.NewLine +
               "Проведённые операции уже учтены в текущих остатках и повторно не прибавляются." + Environment.NewLine +
               "Для планируемого займа учитывается сумма после полного расчётного возврата клиенту.";
    }

    private static Label LoanStatusLegend(string text, Color backColor, bool compact = false) => new()
    {
        Text = text,
        AutoSize = true,
        BackColor = backColor,
        ForeColor = UiKit.Text,
        Padding = compact ? new Padding(8, 4, 8, 4) : new Padding(8, 6, 8, 6),
        Margin = compact ? new Padding(8, 3, 0, 0) : new Padding(10, 5, 0, 0),
        Font = new Font("Segoe UI", 9F)
    };

    private static void ApplyLoanStatusColor(DataGridViewRow row, LoanSettlementStatus status)
    {
        switch (status)
        {
            case LoanSettlementStatus.Closed:
                row.DefaultCellStyle.BackColor = Color.FromArgb(226, 244, 231);
                row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(199, 229, 207);
                break;
            case LoanSettlementStatus.Partial:
                row.DefaultCellStyle.BackColor = Color.FromArgb(255, 247, 218);
                row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 231, 180);
                break;
            case LoanSettlementStatus.Open:
                row.DefaultCellStyle.BackColor = Color.FromArgb(252, 231, 231);
                row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(240, 207, 207);
                break;
        }
    }

    private void RefreshAfterTransaction(QuickAction action)
    {
        // A client return changes several aggregates at once (remaining client debt,
        // nearest obligations, balances and loan history). Refresh them immediately
        // after the modal save returns, then refresh the remaining reference views.
        if (action == QuickAction.ClientReturn)
        {
            RefreshDashboard();
            RefreshTransactions();
            RefreshHistory();
            RefreshClients();
            RefreshIncomes();
            RefreshAccounts();
            _status.Text = $"Обновлено после возврата: {DateTime.Now:dd.MM.yyyy HH:mm:ss}";
            return;
        }
        RefreshAll();
    }

    private static void SetMetric(Label label, long cents, Color normal)
    {
        label.Text = Money.FormatNoKopecks(cents);
        label.ForeColor = cents < 0 ? UiKit.Bad : normal;
    }

    private void RefreshTransactions()
    {
        var selectedCategory = _transactionsCategory.SelectedIndex > 0 ? _transactionsCategory.SelectedItem?.ToString() : null;
        var categories = _db.GetCategories(false).Select(c => c.Name)
            .Concat(_db.GetTransactionCategories())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(x => x)
            .ToList();
        var keep = selectedCategory;
        _transactionsCategory.BeginUpdate();
        try
        {
            _transactionsCategory.Items.Clear();
            _transactionsCategory.Items.Add("Все категории");
            foreach (var category in categories) _transactionsCategory.Items.Add(category);
            if (!string.IsNullOrWhiteSpace(keep) && _transactionsCategory.Items.Contains(keep))
                _transactionsCategory.SelectedItem = keep;
            else
                _transactionsCategory.SelectedIndex = 0;
        }
        finally { _transactionsCategory.EndUpdate(); }

        selectedCategory = _transactionsCategory.SelectedIndex > 0 ? _transactionsCategory.SelectedItem?.ToString() : null;
        _transactions.Rows.Clear();
        foreach (var t in _db.GetTransactionsFiltered(_transactionsFrom.Value.Date, _transactionsTo.Value.Date, selectedCategory))
        {
            var idx = _transactions.Rows.Add(t.Id, t.Date.ToString("dd.MM.yyyy"), t.Type, t.Account, t.ToAccount, t.Client, Money.Format(t.AmountCents), t.Category, t.Plan, t.Comment);
            if (t.Type is "Расход" or "Возврат клиенту") _transactions.Rows[idx].Cells[6].Style.ForeColor = UiKit.Bad;
            else if (t.Type is "Поступление" or "Поступление клиента с возвратом") _transactions.Rows[idx].Cells[6].Style.ForeColor = UiKit.Good;
        }
    }

    private void RefreshHistory()
    {
        if (_history.Columns.Count == 0) return;
        _history.Rows.Clear();
        var historyRows = _db.GetOperationHistory(_historyFrom.Value.Date, _historyTo.Value.Date, _historyOpenOnly);
        foreach (var h in historyRows)
        {
            var row = _history.Rows[_history.Rows.Add()];
            row.Tag = h;
            row.Cells["Id"].Value = h.Id;
            row.Cells["Date"].Value = h.Date.ToString("dd.MM.yyyy");
            row.Cells["Client"].Value = h.Client;
            row.Cells["ReturnDueDate"].Value = h.ReturnDueDate;
            row.Cells["ReturnDueDate"].ToolTipText = h.ReturnDueDate.HasValue
                ? _history.Columns["ReturnDueDate"].ToolTipText
                : "Срок возврата не задан в сохранённом графике займа.";
            row.Cells["Profit"].Value = h.ProfitCents.HasValue ? Money.Format(h.ProfitCents.Value) : "";
            row.Cells["Income"].Value = h.IncomeCents == 0 ? "" : Money.Format(h.IncomeCents);
            row.Cells["Outflow"].Value = h.OutflowCents == 0 ? "" : Money.Format(h.OutflowCents);
            row.Cells["Account"].Value = h.Account;
            row.Cells["ReturnInfo"].Value = h.ClientReturnInfo;
            row.Cells["ReturnOperations"].Value = h.ReturnOperations;
            row.Cells["Comment"].Value = h.Comment;
            if (h.ProfitCents < 0) row.Cells["Profit"].Style.ForeColor = UiKit.Bad;
            else if (h.ProfitCents > 0) row.Cells["Profit"].Style.ForeColor = UiKit.Good;
            if (h.IncomeCents > 0) row.Cells["Income"].Style.ForeColor = UiKit.Good;
            if (h.OutflowCents > 0) row.Cells["Outflow"].Style.ForeColor = UiKit.Bad;
            ApplyLoanStatusColor(row, h.LoanStatus);
        }
    }

    private void EditLoanFromHistory(object? sender, DataGridViewCellEventArgs e)
    {
        // Headers/empty space are not loan rows. Row.Tag stays with the record when sorted.
        if (e.RowIndex < 0 || e.RowIndex >= _history.Rows.Count) return;
        if (_history.Rows[e.RowIndex].Tag is not HistoryOperationRow h) return;
        if (!h.LoanTransactionId.HasValue)
        {
            MessageBox.Show(this, "Исходная операция займа не найдена. Обновите историю займов.",
                "История займов", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        EditTransactionById(h.LoanTransactionId.Value);
    }

    private void RefreshClients()
    {
        _clients.Rows.Clear();
        foreach (var c in _db.GetClients(false))
        {
            var schedule = c.IsLoan ? string.Join("; ", c.Rules.OrderBy(r => r.PartOrder).Select(r => $"{r.Percentage:N2}% / {r.Workdays} раб.дн.")) : "";
            var pct = c.IsLoan ? $"{c.ReturnPercent:+0.##;-0.##;0}%" : "";
            var idx = _clients.Rows.Add(c.Id, c.Name, c.IsLoan ? "Да" : "Нет", pct, schedule, c.IsActive ? "Активен" : "Архив", c.Notes);
            if (!c.IsActive) _clients.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
        }
    }

    private void RefreshExpenses()
    {
        _expenses.Rows.Clear();
        foreach (var p in _db.GetPlannedExpenses(false))
        {
            var due = p.Recurrence switch
            {
                ExpenseRecurrence.Monthly => $"{p.DueDay}-е число",
                ExpenseRecurrence.Quarterly => $"с {p.DueDate:dd.MM.yyyy}, каждые 3 мес.",
                ExpenseRecurrence.EveryNMonths => $"с {p.DueDate:dd.MM.yyyy}, каждые {p.IntervalMonths} мес.",
                ExpenseRecurrence.Annual => PlanDates.AnnualScheduleText(p.DueDate, p.DueMonth, p.DueDay),
                _ => p.DueDate?.ToString("dd.MM.yyyy") ?? ""
            };
            var idx = _expenses.Rows.Add(p.Id, p.Title, Money.Format(p.AmountCents), UiText.Recurrence(p.Recurrence), due, p.Category, p.Mandatory ? "Да" : "Нет", p.ExpireUnspentAtMonthEnd ? "Да" : "Нет", p.Active ? "Активен" : "Архив");
            if (!p.Active) _expenses.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
        }
    }

    private void RefreshIncomes()
    {
        _incomes.Rows.Clear();
        foreach (var p in _db.GetPlannedIncomes(false))
        {
            var due = p.Recurrence switch
            {
                ExpenseRecurrence.Monthly => $"{p.DueDay}-е число каждого месяца",
                ExpenseRecurrence.Quarterly => $"с {p.DueDate:dd.MM.yyyy}, каждые 3 мес.",
                ExpenseRecurrence.EveryNMonths => $"с {p.DueDate:dd.MM.yyyy}, каждые {p.IntervalMonths} мес.",
                ExpenseRecurrence.Annual => PlanDates.AnnualScheduleText(p.DueDate == default ? null : p.DueDate, p.DueMonth, p.DueDay),
                _ => p.DueDate.ToString("dd.MM.yyyy")
            };
            var idx = _incomes.Rows.Add(p.Id, p.Title, Money.Format(p.AmountCents), Money.Format(p.ProfitCents), Money.Format(p.PaidCents), Money.Format(p.RemainingCents), UiText.Recurrence(p.Recurrence), due, p.ClientName, p.CreatesReturnObligation ? "Да" : "Нет", p.Category, p.Active ? "Активен" : "Архив", p.Comment);
            if (!p.Active || p.RemainingCents == 0) _incomes.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
        }
    }

    private void RefreshAccounts()
    {
        var selectedAccountId = SelectedId(_accounts);
        _accounts.Rows.Clear();
        foreach (var a in _db.GetAccounts(false))
        {
            var type = a.IsCreditCard ? "Кредитная карта" : "Обычный счёт";
            var due = a.IsCreditCard && a.CurrentBalanceCents < 0
                ? (a.CreditCardDueDate.HasValue ? a.CreditCardDueDate.Value.ToString("dd.MM.yyyy") : "НЕ ЗАДАН")
                : "—";
            var idx = _accounts.Rows.Add(a.Id, a.Name, Money.Format(a.InitialBalanceCents), Money.Format(a.CurrentBalanceCents), type, due,
                a.IsDefaultIncome ? "Да" : "", a.IsDefaultExpense ? "Да" : "", a.IsActive ? "Активен" : "Архив");
            if (!a.IsActive) _accounts.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
            if (a.CurrentBalanceCents < 0) _accounts.Rows[idx].Cells[3].Style.ForeColor = UiKit.Bad;
            if (a.IsCreditCard)
            {
                _accounts.Rows[idx].Cells[4].Style.ForeColor = UiKit.Accent;
                _accounts.Rows[idx].Cells[4].Style.Font = new Font(_accounts.Font, FontStyle.Bold);
                if (a.CurrentBalanceCents < 0)
                {
                    _accounts.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(255, 246, 238);
                    _accounts.Rows[idx].Cells[3].Style.ForeColor = UiKit.Bad;
                    _accounts.Rows[idx].Cells[3].Style.Font = new Font(_accounts.Font, FontStyle.Bold);
                    _accounts.Rows[idx].Cells[5].Style.ForeColor = a.CreditCardDueDate.HasValue ? UiKit.Warn : UiKit.Bad;
                    _accounts.Rows[idx].Cells[5].Style.Font = new Font(_accounts.Font, FontStyle.Bold);
                }
            }
        }
        if (selectedAccountId.HasValue)
        {
            foreach (DataGridViewRow row in _accounts.Rows)
            {
                if (Convert.ToInt64(row.Cells["Id"].Value) != selectedAccountId.Value) continue;
                _accounts.ClearSelection();
                row.Selected = true;
                break;
            }
        }
    }

    private void RefreshCategories()
    {
        _categories.Rows.Clear();
        foreach (var c in _db.GetCategories(false))
        {
            var idx = _categories.Rows.Add(c.Id, c.Name, UiText.CategoryScopeText(c.Scope), c.IsActive ? "Активна" : "Архив");
            if (!c.IsActive) _categories.Rows[idx].DefaultCellStyle.ForeColor = UiKit.Muted;
        }
    }

    private void RefreshHolidays()
    {
        _holidays.Rows.Clear();
        foreach (var h in _db.GetHolidays()) _holidays.Rows.Add(h.Date.ToString("dd.MM.yyyy"), h.Title);
    }

    private void OpenTransaction(QuickAction action, long? preferredAccountId = null, decimal? initialAmountThousands = null)
    {
        try
        {
            using var f = new TransactionForm(_db, action, preferredAccountId: preferredAccountId, initialAmountThousands: initialAmountThousands);
            if (f.ShowDialog(this) == DialogResult.OK) RefreshAfterTransaction(action);
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditTransaction(object? sender, EventArgs e)
    {
        var id = SelectedId(_transactions); if (!id.HasValue) return;
        EditTransactionById(id.Value);
    }

    private void EditTransactionById(long id)
    {
        try
        {
            var tx = _db.GetTransactionForEdit(id); if (tx == null) return;
            var action = tx.Kind switch
            {
                TransactionKind.Income or TransactionKind.ClientIncome => QuickAction.Income,
                TransactionKind.Expense => QuickAction.Expense,
                TransactionKind.ClientReturn => QuickAction.ClientReturn,
                TransactionKind.Transfer => QuickAction.Transfer,
                _ => QuickAction.Adjustment
            };
            using var f = new TransactionForm(_db, action, tx);
            if (f.ShowDialog(this) == DialogResult.OK) RefreshAfterTransaction(action);
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private long? SelectedId(DataGridView grid)
    {
        if (grid.SelectedRows.Count == 0) return null;
        return Convert.ToInt64(grid.SelectedRows[0].Cells["Id"].Value);
    }

    private static long? IdAtRow(DataGridView grid, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return null;
        var value = grid.Rows[rowIndex].Cells["Id"].Value;
        return value == null ? null : Convert.ToInt64(value);
    }

    private void AddClient(object? sender, EventArgs e)
    {
        using var f = new ClientEditForm(); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveClient(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditClient(object? sender, EventArgs e)
    {
        var id = SelectedId(_clients); if (!id.HasValue) return;
        var c = _db.GetClient(id.Value); if (c == null) return;
        using var f = new ClientEditForm(c); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveClient(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ToggleClient(object? sender, EventArgs e)
    {
        var id = SelectedId(_clients); if (!id.HasValue) return;
        var c = _db.GetClient(id.Value); if (c == null) return;
        try { _db.SetClientActive(id.Value, !c.IsActive); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void AddExpensePlan(object? sender, EventArgs e)
    {
        using var f = new PlannedExpenseEditForm(_db); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SavePlannedExpense(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditExpensePlan(object? sender, EventArgs e)
    {
        var id = SelectedId(_expenses); if (!id.HasValue) return;
        var p = _db.GetPlannedExpenses(false).FirstOrDefault(x => x.Id == id.Value); if (p == null) return;
        using var f = new PlannedExpenseEditForm(_db, p); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SavePlannedExpense(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ToggleExpensePlan(object? sender, EventArgs e)
    {
        var id = SelectedId(_expenses); if (!id.HasValue) return;
        var p = _db.GetPlannedExpenses(false).FirstOrDefault(x => x.Id == id.Value); if (p == null) return;
        try { _db.SetPlannedExpenseActive(id.Value, !p.Active); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void AddIncomePlan(object? sender, EventArgs e)
    {
        using var f = new PlannedIncomeEditForm(_db); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SavePlannedIncome(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditIncomePlan(object? sender, EventArgs e)
    {
        var id = SelectedId(_incomes); if (!id.HasValue) return;
        EditIncomePlanById(id.Value);
    }

    private void EditIncomePlanById(long id)
    {
        var p = _db.GetPlannedIncomes(false).FirstOrDefault(x => x.Id == id); if (p == null) return;
        using var f = new PlannedIncomeEditForm(_db, p); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SavePlannedIncome(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ToggleIncomePlan(object? sender, EventArgs e)
    {
        var id = SelectedId(_incomes); if (!id.HasValue) return;
        var p = _db.GetPlannedIncomes(false).FirstOrDefault(x => x.Id == id.Value); if (p == null) return;
        try { _db.SetPlannedIncomeActive(id.Value, !p.Active); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void AddAccount(object? sender, EventArgs e)
    {
        using var f = new AccountEditForm(); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveAccount(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditAccount(object? sender, EventArgs e)
    {
        var id = SelectedId(_accounts); if (!id.HasValue) return;
        var a = _db.GetAccounts(false).FirstOrDefault(x => x.Id == id.Value); if (a == null) return;
        using var f = new AccountEditForm(a); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveAccount(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ToggleAccount(object? sender, EventArgs e)
    {
        var id = SelectedId(_accounts); if (!id.HasValue) return;
        var a = _db.GetAccounts(false).FirstOrDefault(x => x.Id == id.Value); if (a == null) return;
        if (a.IsActive && _db.GetAccounts(true).Count <= 1) { MessageBox.Show(this, "Должен остаться хотя бы один активный счёт."); return; }
        try { _db.SetAccountActive(id.Value, !a.IsActive); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void DeleteTransaction(object? sender, EventArgs e)
    {
        var id = SelectedId(_transactions); if (!id.HasValue) return;
        if (MessageBox.Show(this, "Удалить выбранную операцию? Балансы и связанные планы будут пересчитаны автоматически.", "Удаление операции", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try { _db.DeleteTransaction(id.Value); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void AddCategory(object? sender, EventArgs e)
    {
        using var f = new CategoryEditForm(); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveCategory(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void EditCategory(object? sender, EventArgs e)
    {
        var id = SelectedId(_categories); if (!id.HasValue) return;
        var c = _db.GetCategory(id.Value); if (c == null) return;
        using var f = new CategoryEditForm(c); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.SaveCategory(f.Result); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ToggleCategory(object? sender, EventArgs e)
    {
        var id = SelectedId(_categories); if (!id.HasValue) return;
        var c = _db.GetCategory(id.Value); if (c == null) return;
        try { _db.SetCategoryActive(id.Value, !c.IsActive); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void AddHoliday(object? sender, EventArgs e)
    {
        using var f = new HolidayEditForm(); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { _db.AddHoliday(f.Date, f.HolidayTitle); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void DeleteHoliday(object? sender, EventArgs e)
    {
        if (_holidays.SelectedRows.Count == 0) return;
        if (!DateTime.TryParse(Convert.ToString(_holidays.SelectedRows[0].Cells[0].Value), out var date)) return;
        try { _db.DeleteHoliday(date); RefreshAll(); } catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void ExportExcel()
    {
        try
        {
            using var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"Финансовый_учёт_{DateTime.Now:yyyy-MM-dd_HH-mm}.xlsx", AddExtension = true, DefaultExt = "xlsx" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            new ExcelExporter(_db).Export(dialog.FileName);
            MessageBox.Show(this, $"Экспорт завершён:\n{dialog.FileName}", "Экспорт", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void BackupNow()
    {
        try
        {
            var path = _db.CreateZipBackupBesideExecutable();
            var protection = _db.HasBackupPassword ? "Архив защищён паролем AES-256." : "Архив создан без пароля.";
            MessageBox.Show(this, $"Резервная копия создана:\n{path}\n\n{protection}\nПредыдущий архив FinanceTracker удалён.", "Резервная копия", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }

    private void OpenDataFolder()
    {
        try
        {
            var dir = Path.GetDirectoryName(_db.DatabasePath)!;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch (Exception ex) { UiKit.Error(this, ex); }
    }
}
