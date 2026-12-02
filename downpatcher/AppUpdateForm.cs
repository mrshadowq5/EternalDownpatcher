using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace EternalDownpatcher.WinForms;

internal sealed class AppUpdateForm : Form
{
    private readonly Font _body = new("Segoe UI", 10F);
    private readonly Font _heading = new("Segoe UI", 15F, FontStyle.Italic);
    private readonly Font _section = new("Segoe UI", 10F, FontStyle.Bold);
    private readonly Icon _appIcon;
    private readonly CancellationTokenSource _previewLifetime = new();

    internal AppUpdateForm(string language, bool dark, AppRelease release, string installed,
        Func<HttpClient>? createPreviewClient = null)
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
        ShowInTaskbar = MinimizeBox = false;
        MaximizeBox = true;
        using var resource = typeof(AppUpdateForm).Assembly.GetManifestResourceStream("EternalDownpatcher.ico")!;
        using var icon = new Icon(resource);
        Icon = _appIcon = (Icon)icon.Clone();
        string notes = release.Notes.Trim();
        string[] images = notes.ReplaceLineEndings("\n").Split('\n').Select(line => ImageLine.Match(line))
            .Where(match => match.Success).Select(match => match.Groups["url"].Value).Distinct().ToArray();
        MinimumSize = SizeFromClientSize(new Size(480, 300));
        ClientSize = new Size(880, 620);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 0), ColumnCount = 1, RowCount = 5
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
            AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 2, 0, 14),
            Text = string.Format(T("AppUpdateInstalled"), installed), ForeColor = palette.MutedTextColor
        }, 0, 1);

        string changes = T("AppUpdateChanges");
        layout.Controls.Add(new Label
        {
            AutoSize = true, Text = changes, Font = _section, Margin = new Padding(0, 0, 0, 6)
        }, 0, 2);
        var paper = palette.InputBack;
        var notesPanel = new Panel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(14, 10, 10, 10),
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
        if (images.Length > 0)
        {
            // Load pictures after the native RichEdit window has been created.
            Shown += async (_, _) => await ShowPreviewsAsync(reader, notes, palette.InputFore, images, release,
                createPreviewClient ?? DepotDownloaderSetup.CreateClient);
        }

        var footer = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 14),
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
            var button = new ActionButton
            {
                Text = T(key), DialogResult = result, AutoSize = true,
                Anchor = AnchorStyles.Right,
                MinimumSize = new Size(88, 34), Margin = new Padding(8, 0, 0, 0), Padding = new Padding(10, 0, 10, 0)
            };
            button.SetTheme(palette, result == DialogResult.OK ? ButtonTone.Primary : ButtonTone.Secondary);
            if (result == DialogResult.OK) button.Font = _section;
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

    protected override void OnLoad(EventArgs e)
    {
        var screen = Screen.FromControl(Owner ?? this);
        var area = screen.WorkingArea;
        int gap = LogicalToDeviceUnits(8);
        area.Inflate(-gap, -gap);
        MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
        var anchor = Owner?.Bounds ?? area;
        Bounds = FitToWorkArea(Size, anchor, area);
        base.OnLoad(e);
    }

    private static Rectangle FitToWorkArea(Size desired, Rectangle anchor, Rectangle area)
    {
        int width = Math.Min(desired.Width, area.Width);
        int height = Math.Min(desired.Height, area.Height);
        int x = Math.Clamp(anchor.Left + (anchor.Width - width) / 2, area.Left, area.Right - width);
        int y = Math.Clamp(anchor.Top + (anchor.Height - height) / 2, area.Top, area.Bottom - height);
        return new Rectangle(x, y, width, height);
    }

    // Only these Markdown constructs receive formatting. All release text is escaped as RTF text.
    private static readonly Regex InlineStyle = new(@"\*\*(?<bold>[^*\n]+)\*\*|`(?<code>[^`\n]+)`", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static readonly Regex ImageLine = new(@"^\s*!\[(?<alt>[^\]\r\n]*)\]\((?<url>\S+)\)\s*$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private sealed record PreviewPicture(int Width, int Height, string Png);

    private static string FormatNotes(string notes, Color color, Dictionary<string, PreviewPicture>? pictures = null, int pictureWidth = 0)
    {
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}");
        rtf.Append($@"{{\colortbl;\red{color.R}\green{color.G}\blue{color.B};}}\f0\cf1\fs20 ");
        foreach (string original in notes.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = original;
            string trimmed = line.TrimStart();
            Match image = ImageLine.Match(line);
            if (image.Success)
            {
                rtf.Append(@"\pard\qc\sa75 ");
                if (pictures is not null && pictures.TryGetValue(image.Groups["url"].Value, out var picture))
                {
                    int width = Math.Min(picture.Width, pictureWidth);
                    int height = Math.Max(1, (int)Math.Round((double)width * picture.Height / picture.Width));
                    rtf.Append($@"{{\pict\pngblip\picw{picture.Width}\pich{picture.Height}\picwgoal{width * 15}\pichgoal{height * 15} ");
                    rtf.Append(picture.Png).Append('}');
                }
                else
                    EscapeText(rtf, image.Groups["alt"].Value);
                rtf.Append(@"\par ");
                continue;
            }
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

    private const string RawRepo = "https://raw.githubusercontent.com/mrshadowq5/EternalDownpatcher/";
    private const int MaxPreviewBytes = 4 * 1024 * 1024;

    private async Task ShowPreviewsAsync(RichTextBox reader, string notes, Color color, string[] images,
        AppRelease release, Func<HttpClient> createClient)
    {
        var pictures = new Dictionary<string, PreviewPicture>();
        var panel = reader.Parent!;
        int lastPictureWidth = 0;
        void RefreshPictures(bool contentChanged)
        {
            if (pictures.Count == 0 || reader.IsDisposed || !reader.IsHandleCreated) return;
            // RTF uses twips; reserve space for the scrollbar before converting to logical pixels.
            int available = Math.Max(1, (int)(panel.DisplayRectangle.Width * 96d / reader.DeviceDpi) - 24);
            int width = Math.Min(available, pictures.Values.Max(picture => picture.Width));
            if (!contentChanged && width == lastPictureWidth) return;
            lastPictureWidth = width;
            DisplayPictures(reader, notes, color, pictures, width);
        }
        bool dragging = false;
        ResizeBegin += (_, _) => dragging = true;
        ResizeEnd += (_, _) => { dragging = false; RefreshPictures(false); };
        panel.SizeChanged += (_, _) => { if (!dragging) RefreshPictures(false); };
        var pending = new List<(string Source, Uri Url)>();
        CancellationToken token = _previewLifetime.Token;
        foreach (string source in images)
        {
            Uri? url = PreviewUrl(source, release);
            if (url is null) continue;
            // The release ZIP already includes the project's screenshots, also available offline.
            if (url.AbsoluteUri.StartsWith(RawRepo, StringComparison.OrdinalIgnoreCase) &&
                url.AbsolutePath.Split('/') is ["", _, _, var revision, "assets", var file] &&
                (revision == "main" || revision == release.Version || revision == "v" + release.Version) &&
                Regex.IsMatch(file, @"\A[\w-][\w.-]*\.(png|jpe?g)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string path = Path.Combine(AppContext.BaseDirectory, "assets", file);
                try
                {
                    using var local = File.OpenRead(path);
                    if (local.Length <= MaxPreviewBytes) pictures[source] = ReadPicture(local);
                }
                catch (Exception ex) when (PreviewUnavailable(ex)) { }
            }
            pending.Add((source, url));
        }
        RefreshPictures(true);
        if (pending.Count == 0) return;
        using var client = createClient();
        foreach (var (source, url) in pending)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                using var buffer = new MemoryStream();
                await DepotDownloaderSetup.CopyResponseAsync(response, buffer, MaxPreviewBytes, null, timeout.Token);
                if (token.IsCancellationRequested) return;
                buffer.Position = 0;
                PreviewPicture picture = ReadPicture(buffer);
                if (pictures.TryGetValue(source, out var previous) && previous == picture) continue;
                pictures[source] = picture;
                RefreshPictures(true);
            }
            catch (Exception ex) when (PreviewUnavailable(ex)) { }
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendScrollMessage(nint handle, int message, nint wParam, ref Point point);

    private static void DisplayPictures(RichTextBox reader, string notes, Color color, Dictionary<string, PreviewPicture> pictures, int width)
    {
        const int GetScrollPosition = 0x0400 + 221, SetScrollPosition = 0x0400 + 222;
        var scroll = Point.Empty;
        SendScrollMessage(reader.Handle, GetScrollPosition, 0, ref scroll);
        int start = reader.SelectionStart, length = reader.SelectionLength;
        // Native RichEdit drops picture objects when streaming RTF into a read-only control.
        reader.ReadOnly = false;
        try { reader.Rtf = FormatNotes(notes, color, pictures, width); }
        finally { reader.ReadOnly = true; }
        start = Math.Min(start, reader.TextLength);
        reader.Select(start, Math.Min(length, reader.TextLength - start));
        SendScrollMessage(reader.Handle, SetScrollPosition, 0, ref scroll);
    }

    private static Uri? PreviewUrl(string source, AppRelease release)
    {
        if (source.StartsWith("assets/", StringComparison.Ordinal))
        {
            string tag = release.Download.AbsolutePath.Split('/') is [.., "download", var releaseTag, _]
                ? releaseTag : Uri.EscapeDataString(release.Version);
            source = RawRepo + tag + "/" + source;
        }
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        if (uri.Host == "github.com" && uri.AbsolutePath.TrimStart('/').Split('/', 4) is [var owner, var repo, "blob", var path])
            return new Uri($"https://raw.githubusercontent.com/{owner}/{repo}/{path}");
        return uri;
    }

    private static bool PreviewUnavailable(Exception ex) => ex is IOException or InvalidDataException or HttpRequestException or
        OperationCanceledException or UnauthorizedAccessException or ArgumentException or ExternalException or OutOfMemoryException;

    private static PreviewPicture ReadPicture(Stream data)
    {
        using var image = Image.FromStream(data);
        if ((long)image.Width * image.Height > 24_000_000) throw new InvalidDataException("Preview is too large.");
        double scale = Math.Min(1, Math.Min(1024d / image.Width, 580d / image.Height));
        int width = Math.Max(1, (int)Math.Round(image.Width * scale));
        int height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var thumbnail = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, new Rectangle(0, 0, width, height));
        }
        using var png = new MemoryStream();
        thumbnail.Save(png, ImageFormat.Png);
        return new PreviewPicture(width, height, Convert.ToHexString(png.ToArray()));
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
        if (disposing && !IsDisposed)
        {
            _previewLifetime.Cancel();
            _previewLifetime.Dispose();
        }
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
