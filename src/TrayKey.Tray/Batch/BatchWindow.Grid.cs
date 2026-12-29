// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Batch;

/// <content>The rows: a read-only virtual grid with the app's own scroll bar, since the grid's would stay light in the dark theme.</content>
internal sealed partial class BatchWindow
{
    private const int LogicalRowHeight = 30;
    private const int LogicalHeaderHeight = 32;
    private const int LogicalCellPadding = 8;
    private const int WheelRows = 3;

    // The file takes what the others leave; these are logical widths.
    private static readonly int[] ColumnWidths = [0, 140, 140, 56, 132, 134, 270];

    private readonly DataGridView grid = new() { Name = "BatchGrid" };
    private readonly ThinScrollBar bar = new() { Name = "BatchScroll" };
    private int wheel;

    private enum Column
    {
        File,
        Key,
        Certainty,
        Bpm,
        TaggedKey,
        TaggedBpm,
        Status,
    }

    /// <summary>A row's text in a column. For the tests, as the grid asks for it.</summary>
    internal string CellText(int row, int column)
    {
        BatchFile file = files[row];
        var settings = bindings.Settings();
        return (Column)column switch
        {
            Column.File => file.Name,
            Column.Key => BatchText.Key(file, settings.Notation, settings.Accidentals),
            Column.Certainty => file.Result?.Found?.Key is { } key
                ? DisplayText.Certainty(key, bindings.KeyMode(), settings.Notation, bindings.CertaintyScale(), settings.Accidentals)
                : string.Empty,
            Column.Bpm => BatchText.Bpm(file),
            Column.TaggedKey => BatchText.Tagged(file.Tags, tags => tags.Key),
            Column.TaggedBpm => BatchText.Tagged(file.Tags, tags => tags.Bpm),
            _ => BatchText.Status(file, settings.Notation, settings.Accidentals, ReplaceExisting),
        };
    }

    private void BuildGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.Margin = Padding.Empty;
        grid.VirtualMode = true;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.MultiSelect = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.EnableHeadersVisualStyles = false;
        grid.ScrollBars = ScrollBars.None;
        grid.StandardTab = true;
        foreach (Column column in Enum.GetValues<Column>())
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = column.ToString(),
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
        }

        grid.Columns[(int)Column.File].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.CellValueNeeded += (_, e) => e.Value = e.RowIndex < files.Count ? CellText(e.RowIndex, e.ColumnIndex) : string.Empty;
        grid.Scroll += (_, _) => SyncBar();
        grid.SizeChanged += (_, _) => SyncBar();
        grid.CurrentCellChanged += (_, _) => SyncBar();
        grid.MouseWheel += OnWheel;

        bar.Width = ThinScrollBar.LogicalGutter;
        bar.Anchor = AnchorStyles.Top | AnchorStyles.Bottom;
        bar.Margin = Padding.Empty;
        bar.ValueChanged += (_, _) => ScrollTo(bar.Value);
    }

    private void ApplyColumnText()
    {
        string[] headers =
        [
            Strings.Batch_ColumnFile, Strings.Batch_ColumnKey, Strings.Batch_ColumnCertainty, Strings.Batch_ColumnBpm,
            Strings.Batch_ColumnTaggedKey, Strings.Batch_ColumnTaggedBpm, Strings.Batch_ColumnStatus,
        ];
        for (int i = 0; i < headers.Length; i++)
        {
            grid.Columns[i].HeaderText = headers[i];
        }

        grid.AccessibleName = Strings.Batch_Files;
    }

    /// <summary>The sizes the grid keeps in device pixels, at the window's DPI.</summary>
    private void ApplySizes()
    {
        MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(MinimumLogicalWidth), LogicalToDeviceUnits(MinimumLogicalHeight)));
        for (int i = 1; i < ColumnWidths.Length; i++)
        {
            grid.Columns[i].Width = LogicalToDeviceUnits(ColumnWidths[i]);
        }

        grid.Columns[(int)Column.File].MinimumWidth = LogicalToDeviceUnits(160);
        var padding = new Padding(LogicalToDeviceUnits(LogicalCellPadding), 0, LogicalToDeviceUnits(LogicalCellPadding), 0);
        grid.DefaultCellStyle.Padding = padding;
        grid.ColumnHeadersDefaultCellStyle.Padding = padding;
        grid.ColumnHeadersHeight = LogicalToDeviceUnits(LogicalHeaderHeight);
        grid.RowTemplate.Height = LogicalToDeviceUnits(LogicalRowHeight);
        ResetRows();
    }

    private void ThemeGrid()
    {
        grid.BackgroundColor = palette.Card;
        grid.GridColor = palette.CardStroke;
        DataGridViewCellStyle cells = grid.DefaultCellStyle;
        cells.BackColor = palette.Card;
        cells.ForeColor = palette.Text;
        cells.SelectionBackColor = palette.HighContrast ? palette.Accent : palette.FillHover;
        cells.SelectionForeColor = palette.HighContrast ? palette.AccentText : palette.HoverText;
        DataGridViewCellStyle headers = grid.ColumnHeadersDefaultCellStyle;
        headers.BackColor = headers.SelectionBackColor = palette.Base;
        headers.ForeColor = headers.SelectionForeColor = palette.MutedText;
        bar.Palette = palette;
        bar.BackColor = palette.Base;
    }

    /// <summary>Rows are made at the height the grid's template has, so a new list or a new DPI makes them again.</summary>
    private void ResetRows()
    {
        grid.RowCount = 0;
        grid.RowCount = files.Count;
        SyncBar();
    }

    private void ShowRows()
    {
        grid.Columns[(int)Column.Certainty].Visible = bindings.Settings().ShowCertainty;
        grid.Invalidate();
    }

    private void ShowRow(int index)
    {
        if (index < grid.RowCount)
        {
            grid.InvalidateRow(index);
        }
    }

    private void SyncBar()
    {
        bar.Maximum = grid.RowCount;
        bar.LargeChange = grid.DisplayedRowCount(includePartialRow: false);
        bar.Value = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
    }

    private void ScrollTo(int row)
    {
        int last = grid.RowCount - grid.DisplayedRowCount(includePartialRow: false);
        if (grid.RowCount > 0)
        {
            grid.FirstDisplayedScrollingRowIndex = Math.Clamp(row, 0, Math.Max(0, last));
        }

        SyncBar();
    }

    private void OnWheel(object? sender, MouseEventArgs e)
    {
        // A touchpad sends many small turns: they are added up until they are worth a row.
        wheel += e.Delta;
        int rows = wheel * WheelRows / SystemInformation.MouseWheelScrollDelta;
        if (rows != 0)
        {
            wheel = 0;
            ScrollTo(grid.FirstDisplayedScrollingRowIndex - rows);
        }

        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }
}
