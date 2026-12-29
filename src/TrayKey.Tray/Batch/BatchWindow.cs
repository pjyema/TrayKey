// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Batch;

/// <summary>
/// The window a folder of songs is analysed in: a row for each file with what was found beside what the file is tagged with, a progress line,
/// and at the foot <i>Replace existing tags</i> (off each time a folder is opened), <i>Cancel</i> and <i>Write tags</i>. It only shows and asks:
/// <see cref="BatchHost"/> does the work and tells it, on the UI thread. The rows are virtual (a music library has thousands), so a change is a
/// repaint and nothing is copied into the grid.
/// </summary>
internal sealed partial class BatchWindow : Form
{
    internal const int LogicalWidth = 1140;
    internal const int LogicalHeight = 640;
    internal const int MinimumLogicalWidth = 1080;
    internal const int MinimumLogicalHeight = 420;

    private readonly AnalysisBindings bindings;
    private readonly List<Font> fonts = [];
    private readonly Icon? appIcon = AppIcon.Load();
    private readonly IDisposable themeSubscription;
    private readonly RestingFocus restingFocus = new() { Name = "RestingFocus" };
    private readonly Label folderLabel = new() { Name = "BatchFolder", AutoEllipsis = true, UseMnemonic = false };
    private readonly Label noteLabel = new() { Name = "BatchNote", AutoSize = true, UseMnemonic = false };
    private readonly Label statusLabel = new() { Name = "BatchStatus", AutoEllipsis = true, UseMnemonic = false };
    private readonly ProgressLine progress = new() { Name = "BatchProgress" };
    private readonly CheckBox replaceBox = new() { Name = "BatchReplace", AutoSize = true };
    private readonly FluentButton cancelButton = new() { Name = "BatchCancel", MinimumLogicalWidth = 96 };
    private readonly FluentButton writeButton = new() { Name = "BatchWrite", MinimumLogicalWidth = 120, Kind = FluentButtonKind.Accent };
    private readonly TableLayoutPanel page = new();
    private readonly TableLayoutPanel foot = new();

    private ThemePalette palette = WindowsTheme.Palette;
    private IReadOnlyList<BatchFile> files = [];
    private string folder = string.Empty;
    private bool folderUnreadable;
    private int done;
    private int total;
    private int written;

    public BatchWindow(AnalysisBindings bindings)
    {
        this.bindings = bindings;
        Font body = Typeface.Of(Typeface.Body);
        fonts.Add(body);
        Font = body;

        SuspendLayout();
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = true;
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        ClientSize = new Size(LogicalWidth, LogicalHeight);

        BuildGrid();
        BuildPage();
        Controls.Add(page);
        Controls.Add(restingFocus);
        ResumeLayout(performLayout: false);
        PerformAutoScale();
        ApplySizes();
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));

        replaceBox.CheckedChanged += (_, _) => Render();
        writeButton.Click += (_, _) => WriteRequested?.Invoke(this, EventArgs.Empty);
        cancelButton.Click += (_, _) => CancelRequested?.Invoke(this, EventArgs.Empty);

        ApplyTheme();
        themeSubscription = WindowsTheme.Follow(this, ApplyTheme);
        ApplyText();
    }

    /// <summary>The person pressed <i>Write tags</i>.</summary>
    public event EventHandler? WriteRequested;

    /// <summary>The person pressed <i>Cancel</i>.</summary>
    public event EventHandler? CancelRequested;

    internal BatchPhase Phase { get; private set; }

    internal IReadOnlyList<BatchFile> Files => files;

    internal bool ReplaceExisting => replaceBox.Checked;

    internal CheckBox ReplaceBox => replaceBox;

    internal Button WriteButton => writeButton;

    internal Button CancelWorkButton => cancelButton;

    internal string StatusLine => statusLabel.Text;

    /// <summary>A folder was chosen: its songs are being looked for.</summary>
    internal void ShowScanning(string chosen)
    {
        folder = chosen;
        folderUnreadable = false;
        files = [];
        done = total = written = 0;
        replaceBox.Checked = false;
        Phase = BatchPhase.Scanning;
        ResetRows();
        ApplyText();
    }

    internal void ShowFiles(IReadOnlyList<BatchFile> found)
    {
        files = found;
        total = found.Count;
        Phase = BatchPhase.Analysing;
        ResetRows();
        Render();
    }

    internal void ShowFolderUnreadable()
    {
        folderUnreadable = true;
        Phase = BatchPhase.Idle;
        Render();
    }

    internal void FileStarted(int index)
    {
        files[index].State = BatchState.Analysing;
        ShowRow(index);
    }

    internal void FileAnalysed(int index, BatchResult result)
    {
        BatchFile file = files[index];
        file.State = BatchState.Analysed;
        file.Result = result;
        file.Tags = result.Tags;
        done++;
        ShowRow(index);
        Render(rows: false);
    }

    /// <summary>The analysis is over; a file it did not get to says so.</summary>
    internal void AnalysisEnded()
    {
        foreach (BatchFile file in files.Where(file => file.State != BatchState.Analysed))
        {
            file.State = BatchState.Stopped;
        }

        Phase = BatchPhase.Idle;
        Render();
    }

    internal void ShowWriting(int count)
    {
        foreach (BatchFile file in files)
        {
            file.Outcome = null;
        }

        done = written = 0;
        total = count;
        Phase = BatchPhase.Writing;
        Render();
    }

    internal void FileWritten(int index, TagWriteResult result)
    {
        BatchFile file = files[index];
        file.Outcome = result.Outcome;
        file.Tags = result.Tags ?? file.Tags;
        done++;
        written += result.Outcome == TagWriteOutcome.Written ? 1 : 0;
        ShowRow(index);
        Render(rows: false);
    }

    internal void WritingEnded()
    {
        Phase = BatchPhase.Idle;
        Render();
    }

    /// <summary>What <i>Write tags</i> would do: the files it would change, each with the key and BPM for it.</summary>
    internal IReadOnlyList<(int Index, string Path, TagValues Wanted)> WriteJobs()
    {
        var settings = bindings.Settings();
        return
        [
            .. files.Select((file, index) => (File: file, Index: index))
                .Where(row => BatchTags.Changes(row.File, settings.Notation, settings.Accidentals, ReplaceExisting) != TagValues.None)
                .Select(row => (row.Index, row.File.Path, BatchTags.Wanted(row.File.Result!.Found, settings.Notation, settings.Accidentals))),
        ];
    }

    /// <summary>Every word, again: at the start and when the language changes.</summary>
    public void ApplyText()
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        Text = folder.Length == 0 ? Strings.Batch_TitleBare : Words.Format(Strings.Analysis_Title, name.Length > 0 ? name : folder);
        folderLabel.Text = folder;
        replaceBox.Text = Strings.Batch_Replace;
        cancelButton.Text = Strings.Batch_Cancel;
        writeButton.Text = Strings.Batch_Write;
        cancelButton.AccessibleName = Strings.Batch_Cancel;
        writeButton.AccessibleName = Strings.Batch_Write;
        progress.AccessibleName = Strings.Batch_Progress;
        ApplyColumnText();
        Render();
    }

    /// <summary>A setting the rows are worded by changed.</summary>
    public void SyncSettings() => Render();

    private void Render(bool rows = true)
    {
        cancelButton.Enabled = Phase != BatchPhase.Idle;
        replaceBox.Enabled = Phase != BatchPhase.Writing;
        writeButton.Enabled = Phase == BatchPhase.Idle && WriteJobs().Count > 0;
        progress.Visible = Phase is BatchPhase.Analysing or BatchPhase.Writing;
        progress.Percent = ProgressLine.PercentOf(done, total);
        statusLabel.Text = Summary();
        noteLabel.Text = Strings.Batch_BasicKeys;
        noteLabel.Visible = bindings.KeyMode() != KeyDetectionMode.Full;
        if (rows)
        {
            ShowRows();
        }
    }

    private string Summary() => Phase switch
    {
        BatchPhase.Scanning => Strings.Batch_Scanning,
        BatchPhase.Analysing => Words.Format(Strings.Batch_Analysing, done, total),
        BatchPhase.Writing => Words.Format(Strings.Batch_Writing, done, total),
        _ when folderUnreadable => Strings.Batch_FolderUnreadable,
        _ when folder.Length > 0 && files.Count == 0 => Strings.Batch_Empty,
        _ when files.Any(file => file.Outcome is not null) => Words.Format(Strings.Batch_Wrote, written, total),
        _ => Words.Format(Strings.Batch_Analysed, files.Count(file => file.State == BatchState.Analysed), files.Count),
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
    }

    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, base.SetVisibleCore);

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);

        // The controls are told of the new DPI after the window, so what is measured from them waits until the message is done with.
        UiThread.Post(this, ApplySizes);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            themeSubscription.Dispose();
        }

        base.Dispose(disposing);
        if (disposing)
        {
            appIcon?.Dispose();
            foreach (Font font in fonts)
            {
                font.Dispose();
            }
        }
    }

    private void BuildPage()
    {
        page.Dock = DockStyle.Fill;
        page.Padding = new Padding(16, 12, 16, 16);
        page.ColumnCount = 2;
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        page.RowCount = 5;
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        folderLabel.Dock = DockStyle.Fill;
        folderLabel.Height = 20;
        folderLabel.Margin = new Padding(0, 0, 0, 8);
        noteLabel.Margin = new Padding(0, 8, 0, 0);
        progress.Dock = DockStyle.Fill;
        progress.Height = ProgressLine.LogicalHeight;
        progress.Margin = new Padding(0, 8, 0, 0);

        foot.Dock = DockStyle.Fill;
        foot.AutoSize = true;
        foot.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        foot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        foot.Margin = new Padding(0, 12, 0, 0);
        foot.ColumnCount = 4;
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusLabel.Dock = DockStyle.Fill;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        replaceBox.Margin = new Padding(12, 0, 12, 0);
        cancelButton.Margin = new Padding(0, 0, 8, 0);
        writeButton.Margin = Padding.Empty;
        replaceBox.Anchor = cancelButton.Anchor = writeButton.Anchor = AnchorStyles.Left;      // centred on the row
        foot.Controls.Add(statusLabel, 0, 0);
        foot.Controls.Add(replaceBox, 1, 0);
        foot.Controls.Add(cancelButton, 2, 0);
        foot.Controls.Add(writeButton, 3, 0);

        page.Controls.Add(folderLabel, 0, 0);
        page.SetColumnSpan(folderLabel, 2);
        page.Controls.Add(grid, 0, 1);
        page.Controls.Add(bar, 1, 1);
        page.Controls.Add(noteLabel, 0, 2);
        page.SetColumnSpan(noteLabel, 2);
        page.Controls.Add(progress, 0, 3);
        page.SetColumnSpan(progress, 2);
        page.Controls.Add(foot, 0, 4);
        page.SetColumnSpan(foot, 2);
    }

    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        BackColor = palette.Base;
        ForeColor = palette.Text;
        folderLabel.ForeColor = palette.MutedText;
        noteLabel.ForeColor = palette.Problem;
        statusLabel.ForeColor = palette.Text;
        replaceBox.ForeColor = palette.Text;
        progress.Palette = palette;
        cancelButton.Palette = palette;
        writeButton.Palette = palette;
        ThemeGrid();
        if (IsHandleCreated)
        {
            DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
        }

        Invalidate(invalidateChildren: true);
    }
}
