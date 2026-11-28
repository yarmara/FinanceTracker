using System.Drawing;
using System.Globalization;

namespace FinanceTracker;

/// <summary>A simple four-function decimal calculator. Values are in thousands of rubles.</summary>
internal sealed class CalculatorControl : UserControl
{
    private readonly TextBox _display;
    private readonly Label _expression;
    private decimal _accumulator;
    private char? _pending;
    private bool _newEntry = true;
    private bool _hasError;

    public CalculatorControl()
    {
        Dock = DockStyle.Fill;
        BackColor = UiKit.Surface;
        Padding = new Padding(0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 19));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _expression = new Label { Dock = DockStyle.Fill, Text = "Калькулятор · тыс. ₽", Font = new Font("Segoe UI", 9F), ForeColor = UiKit.Muted };
        _display = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            Text = "0",
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(0, 0, 2, 4)
        };
        _display.KeyPress += DisplayKeyPress;
        var keys = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 4, Margin = Padding.Empty };
        for (var i = 0; i < 5; i++) keys.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        for (var i = 0; i < 4; i++) keys.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        var captions = new[]
        {
            "C", "⌫", "%", "÷",
            "7", "8", "9", "×",
            "4", "5", "6", "−",
            "1", "2", "3", "+",
            "±", "0", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, "="
        };
        for (var i = 0; i < captions.Length; i++)
        {
            var caption = captions[i];
            var b = UiKit.SecondaryButton(caption, (_, _) => Press(caption));
            b.Dock = DockStyle.Fill;
            b.Font = new Font("Segoe UI", 11F, caption == "=" ? FontStyle.Bold : FontStyle.Regular);
            b.Margin = new Padding(1);
            b.Width = 55;
            b.Height = 34;
            if (caption == "=") { b.BackColor = UiKit.Accent; b.ForeColor = Color.White; }
            keys.Controls.Add(b, i % 4, i / 4);
        }
        layout.Controls.Add(_expression, 0, 0);
        layout.Controls.Add(_display, 0, 1);
        layout.Controls.Add(keys, 0, 2);
        Controls.Add(layout);
    }

    public bool TryGetResult(out decimal thousands)
    {
        thousands = 0;
        if (_hasError) return false;
        if (_pending.HasValue && !_newEntry) Evaluate();
        if (_hasError) return false;
        return decimal.TryParse(_display.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out thousands);
    }

    private void DisplayKeyPress(object? sender, KeyPressEventArgs e)
    {
        var ch = e.KeyChar;
        if (char.IsDigit(ch) || ch == '\b' || ch == ',' || ch == '.')
        {
            if (ch == '.' || ch == ',')
            {
                e.Handled = true;
                Press(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
            }
            else if (char.IsDigit(ch))
            {
                e.Handled = true;
                Press(ch.ToString());
            }
            // Backspace is handled normally by the textbox for manual correction.
            return;
        }
        var key = ch switch { '*' => "×", '/' => "÷", '-' => "−", '+' => "+", '=' or '\r' => "=", '%' => "%", (char)27 => "C", _ => "" };
        if (key.Length > 0) { e.Handled = true; Press(key); }
    }

    private void Press(string key)
    {
        if (key == "C")
        {
            _accumulator = 0;
            _pending = null;
            _hasError = false;
            _newEntry = true;
            _display.Text = "0";
            _expression.Text = "Калькулятор · тыс. ₽";
            return;
        }
        if (_hasError) return;
        var separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        if (key.Length == 1 && char.IsDigit(key[0]))
        {
            if (_newEntry) { _display.Text = key; _newEntry = false; }
            else _display.Text = _display.Text == "0" ? key : _display.Text + key;
            return;
        }
        if (key == separator)
        {
            if (_newEntry) { _display.Text = "0" + separator; _newEntry = false; }
            else if (!_display.Text.Contains(separator, StringComparison.Ordinal)) _display.Text += separator;
            return;
        }
        if (key == "⌫")
        {
            if (_newEntry) return;
            _display.Text = _display.Text.Length < 2 ? "0" : _display.Text[..^1];
            return;
        }
        if (!decimal.TryParse(_display.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var current))
        {
            ShowError("Недопустимое число");
            return;
        }
        if (key is "±" or "%")
        {
            try
            {
                var value = key == "±" ? -current : _pending.HasValue && _pending is '+' or '−'
                    ? _accumulator * current / 100m : current / 100m;
                ShowValue(value);
                _newEntry = false;
            }
            catch (OverflowException) { ShowError("Слишком большое число"); }
            return;
        }
        if (key == "=") { Evaluate(); return; }
        if (key is "+" or "−" or "×" or "÷")
        {
            if (_pending.HasValue && !_newEntry)
            {
                if (!Apply(_accumulator, current, _pending.Value, out current)) return;
                ShowValue(current);
            }
            _accumulator = current;
            _pending = key[0];
            _expression.Text = $"{current:G29} {key}";
            _newEntry = true;
        }
    }

    private void Evaluate()
    {
        if (!_pending.HasValue || _newEntry) return;
        if (!decimal.TryParse(_display.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var current))
        {
            ShowError("Недопустимое число");
            return;
        }
        var op = _pending.Value;
        if (!Apply(_accumulator, current, op, out var result)) return;
        ShowValue(result);
        _pending = null;
        _expression.Text = "Калькулятор · тыс. ₽";
        _newEntry = true;
    }

    private bool Apply(decimal first, decimal second, char op, out decimal result)
    {
        result = 0;
        if (op == '÷' && second == 0) { ShowError("Деление на ноль"); return false; }
        try
        {
            result = op switch { '+' => first + second, '−' => first - second, '×' => first * second, '÷' => first / second, _ => second };
            return true;
        }
        catch (OverflowException) { ShowError("Слишком большое число"); return false; }
    }

    private void ShowValue(decimal value) => _display.Text = value.ToString("G29", CultureInfo.CurrentCulture);

    private void ShowError(string message)
    {
        _hasError = true;
        _display.Text = message;
        _expression.Text = "Нажмите C для сброса";
    }
}
