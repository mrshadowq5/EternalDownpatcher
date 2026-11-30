using System.Text;
using System.Text.RegularExpressions;

namespace EternalDownpatcher.WinForms;

internal sealed class AppUpdateForm : Form
{
    private readonly Font _body = new("Segoe UI", 9F);
    private readonly Font _heading = new("Segoe UI", 11F, FontStyle.Italic);
    private readonly Font _section = new("Segoe UI", 9F, FontStyle.Bold);
    private readonly Icon _appIcon;

    internal AppUpdateForm(string language, bool dark, AppRelease release, string installed)
    {
        string T(string key) => MainForm.T(language, key);
        var palette = MainForm.GetThemePalette(dark);
        Text = T("AppUpdateTitle");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = _body;
        ForeColor = palette.TextColor;
        BackColor = palette.FormBack;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        using var resource = typeof(AppUpdateForm).Assembly.GetManifestResourceStream("EternalDownpatcher.ico")!;
        using var icon = new Icon(resource);
        Icon = _appIcon = (Icon)icon.Clone();
        string notes = release.Notes.Trim();
        bool compact = notes.Length < 100 && !notes.Contains('\n');
        MinimumSize = SizeFromClientSize(new Size(380, compact ? 162 : 240));
        ClientSize = compact ? new Size(410, 162) : new Size(510, 304);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12, 9, 12, 0), ColumnCount = 1, RowCount = 5
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            AutoSize = true, Dock = DockStyle.Fill, UseMnemonic = false, Margin = Padding.Empty,
            Text = string.Format(T("AppUpdateAvailable"), release.Version), Font = _heading
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 1, 0, 8),
            Text = string.Format(T("AppUpdateInstalled"), installed), ForeColor = palette.MutedTextColor
        }, 0, 1);

        string changes = T("AppUpdateChanges");
        layout.Controls.Add(new Label
        {
            AutoSize = true, Text = changes, Font = _section, Margin = new Padding(0, 0, 0, 3)
        }, 0, 2);
        var paper = palette.InputBack;
        var notesPanel = new Panel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(6, 4, 6, 4),
            BorderStyle = BorderStyle.FixedSingle, BackColor = paper
        };
        var reader = new RichTextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false,
            BackColor = paper, ForeColor = palette.InputFore, ScrollBars = RichTextBoxScrollBars.Vertical,
            AccessibleName = changes, Name = "releaseNotes"
        };
        notesPanel.Controls.Add(reader);
        layout.Controls.Add(notesPanel, 0, 3);
        reader.Rtf = FormatNotes(notes.Length == 0 ? T("AppUpdateNoNotes") : notes,
            notes.Length == 0 ? palette.MutedTextColor : palette.InputFore);

        var footer = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 9),
            ColumnCount = 3, RowCount = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(new Label
        {
            AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, ForeColor = palette.MutedTextColor,
            Text = T("AppUpdateRestart"), Margin = new Padding(0, 0, 8, 0)
        }, 0, 0);
        Button AddButton(string key, DialogResult result, int column)
        {
            var button = new Button
            {
                Text = T(key), DialogResult = result, AutoSize = true, FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Right, BackColor = palette.ButtonBack, ForeColor = palette.ButtonFore,
                MinimumSize = new Size(64, 27), Margin = new Padding(6, 0, 0, 0), Padding = new Padding(6, 0, 6, 0),
                UseVisualStyleBackColor = false, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = palette.InputBorder;
            button.FlatAppearance.MouseOverBackColor = palette.ButtonHover;
            button.FlatAppearance.MouseDownBackColor = palette.ButtonDown;
            if (result == DialogResult.OK)
            {
                button.Font = _section;
                MainForm.ApplyAccentButtonColors(button, palette, primary: true);
            }
            footer.Controls.Add(button, column, 0);
            return button;
        }
        var later = AddButton("AppUpdateLater", DialogResult.Cancel, 1);
        var update = AddButton("AppUpdateNow", DialogResult.OK, 2);
        layout.Controls.Add(footer, 0, 4);
        AcceptButton = update;
        CancelButton = later;
        Shown += (_, _) => later.Focus();
    }

    // Only these Markdown constructs receive formatting. All release text is escaped as RTF text.
    private static readonly Regex InlineStyle = new(@"\*\*(?<bold>[^*\n]+)\*\*|`(?<code>[^`\n]+)`", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static string FormatNotes(string notes, Color color)
    {
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}");
        rtf.Append($@"{{\colortbl;\red{color.R}\green{color.G}\blue{color.B};}}\f0\cf1\fs18 ");
        foreach (string original in notes.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = original;
            string trimmed = line.TrimStart();
            int hashes = trimmed.Length - trimmed.TrimStart('#').Length;
            bool heading = hashes is >= 1 and <= 6 && trimmed.Length > hashes && trimmed[hashes] == ' ';
            bool bullet = trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("+ ");
            rtf.Append(@"\pard\sa45 ");
            if (heading) { rtf.Append(@"{\b "); line = trimmed[(hashes + 1)..]; }
            if (bullet) { rtf.Append(@"\li270\fi-270\tx270 \u8226?\tab "); line = trimmed[2..]; }
            int offset = 0;
            foreach (Match match in InlineStyle.Matches(line))
            {
                EscapeText(rtf, line.AsSpan(offset, match.Index - offset));
                var bold = match.Groups["bold"];
                rtf.Append(bold.Success ? @"{\b " : @"{\f1 ");
                EscapeText(rtf, (bold.Success ? bold : match.Groups["code"]).ValueSpan);
                rtf.Append('}');
                offset = match.Index + match.Length;
            }
            EscapeText(rtf, line.AsSpan(offset));
            if (heading) rtf.Append('}');
            rtf.Append(@"\par ");
        }
        return rtf.Append('}').ToString();
    }

    private static void EscapeText(StringBuilder rtf, ReadOnlySpan<char> value)
    {
        foreach (char c in value)
        {
            if (c == '\t') rtf.Append(@"\tab ");
            else if (c > 126) rtf.Append(@"\u").Append((short)c).Append('?');
            else if (c >= ' ')
            {
                if (c is '\\' or '{' or '}') rtf.Append('\\');
                rtf.Append(c);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _appIcon?.Dispose();
            _body.Dispose();
            _heading.Dispose();
            _section.Dispose();
        }
    }
}
