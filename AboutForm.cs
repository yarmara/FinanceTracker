using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Text;

namespace FinanceTracker;

internal sealed class AboutForm : Form
{
    private const string GitHubUrl = "https://github.com/yarmara/FinanceTracker";
    private const string GitFlicUrl = "https://gitflic.ru/project/chuprynin/financetracker";

    public AboutForm()
    {
        Text = "О программе — Finance Tracker";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 520);
        Size = new Size(940, 760);
        Font = new Font("Segoe UI", 10F);
        BackColor = UiKit.Background;

        var header = BuildHeader();
        var readmeBox = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            BackColor = Color.White,
            DetectUrls = true,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        readmeBox.LinkClicked += (_, e) => OpenLink(e.LinkText);
        RenderReadme(readmeBox, LoadReadme());

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 12) };
        content.Controls.Add(readmeBox);

        Controls.Add(content);
        Controls.Add(header);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    private Control BuildHeader()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 184, Padding = new Padding(14, 12, 14, 12), BackColor = Color.White };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(UiKit.Border);
            e.Graphics.DrawLine(pen, 0, panel.Height - 1, panel.Width, panel.Height - 1);
        };

        var title = new Label
        {
            Text = "Finance Tracker",
            Dock = DockStyle.Top,
            Height = 30,
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            ForeColor = UiKit.Text,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var subtitle = new Label
        {
            Text = "Локальное приложение для финансового учёта. Ниже приведено описание программы на основе README.md.",
            Dock = DockStyle.Top,
            Height = 28,
            ForeColor = UiKit.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var repoTitle = new Label
        {
            Text = "Официальные репозитории проекта:",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = UiKit.Text,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var gitHub = CreateRepoLink("GitHub — основной публичный репозиторий Finance Tracker: ", GitHubUrl);
        gitHub.Dock = DockStyle.Top;
        gitHub.Height = 32;

        var gitFlic = CreateRepoLink("GitFlic — альтернативная площадка размещения проекта: ", GitFlicUrl);
        gitFlic.Dock = DockStyle.Top;
        gitFlic.Height = 32;

        panel.Controls.Add(gitFlic);
        panel.Controls.Add(gitHub);
        panel.Controls.Add(repoTitle);
        panel.Controls.Add(subtitle);
        panel.Controls.Add(title);
        return panel;
    }

    private static LinkLabel CreateRepoLink(string prefix, string url)
    {
        var text = prefix + url;
        var label = new LinkLabel
        {
            Text = text,
            AutoEllipsis = true,
            LinkColor = UiKit.Accent,
            ActiveLinkColor = UiKit.Accent2,
            VisitedLinkColor = UiKit.Accent,
            TextAlign = ContentAlignment.MiddleLeft
        };
        label.Links.Clear();
        label.Links.Add(prefix.Length, url.Length, url);
        label.LinkClicked += (_, e) => OpenLink(Convert.ToString(e.Link?.LinkData) ?? url);
        return label;
    }

    private static void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Не удалось открыть ссылку", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private static string LoadReadme()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FinanceTracker.README.md");
        if (stream == null) return "README.md не найден в ресурсах приложения.";
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void RenderReadme(RichTextBox box, string markdown)
    {
        box.Clear();
        box.SuspendLayout();
        box.ReadOnly = false;

        var titleFont = new Font("Segoe UI", 14F, FontStyle.Bold);
        var h1Font = new Font("Segoe UI", 13F, FontStyle.Bold);
        var h2Font = new Font("Segoe UI", 11.5F, FontStyle.Bold);
        var h3Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        var normalFont = new Font("Segoe UI", 10F);
        var codeFont = new Font("Consolas", 9.7F);

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inCode = false;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("```"))
            {
                inCode = !inCode;
                if (!inCode) box.AppendText(Environment.NewLine);
                continue;
            }

            if (inCode)
            {
                AppendStyledLine(box, line, codeFont, UiKit.Text, Color.FromArgb(247, 249, 252));
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                box.AppendText(Environment.NewLine);
                continue;
            }

            if (line == "---")
            {
                AppendStyledLine(box, "────────────────────────────────────────", normalFont, UiKit.Border, Color.White);
                continue;
            }

            if (line.StartsWith("# "))
            {
                AppendStyledLine(box, CleanupInlineMarkdown(line[2..]), titleFont, UiKit.Text, Color.White);
                box.AppendText(Environment.NewLine);
                continue;
            }

            if (line.StartsWith("## "))
            {
                AppendStyledLine(box, CleanupInlineMarkdown(line[3..]), h1Font, UiKit.Text, Color.White);
                continue;
            }

            if (line.StartsWith("### "))
            {
                AppendStyledLine(box, CleanupInlineMarkdown(line[4..]), h2Font, UiKit.Text, Color.White);
                continue;
            }

            if (char.IsDigit(line[0]) && line.Length > 2 && line[1] == '.' && line[2] == ' ')
            {
                AppendStyledLine(box, CleanupInlineMarkdown(line), h3Font, UiKit.Text, Color.White);
                continue;
            }

            if (line.StartsWith("- "))
            {
                AppendStyledLine(box, "• " + CleanupInlineMarkdown(line[2..]), normalFont, UiKit.Text, Color.White);
                continue;
            }

            AppendStyledLine(box, CleanupInlineMarkdown(line), normalFont, UiKit.Text, Color.White);
        }

        box.SelectionStart = 0;
        box.SelectionLength = 0;
        box.ReadOnly = true;
        box.ResumeLayout();
    }

    private static void AppendStyledLine(RichTextBox box, string text, Font font, Color foreColor, Color backColor)
    {
        box.SelectionStart = box.TextLength;
        box.SelectionLength = 0;
        box.SelectionFont = font;
        box.SelectionColor = foreColor;
        box.SelectionBackColor = backColor;
        box.AppendText(text + Environment.NewLine);
    }

    private static string CleanupInlineMarkdown(string line)
    {
        return line
            .Replace("**", string.Empty)
            .Replace("__", string.Empty)
            .Replace("`", string.Empty);
    }
}
