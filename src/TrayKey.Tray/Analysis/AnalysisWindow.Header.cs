// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <content>The header: the panel's own tile, notes and key chips, with the key's name and the facts beside the tile. It is one group for a screen
/// reader, and <see cref="AnalysisLayout"/> places every part of it.</content>
internal sealed partial class AnalysisWindow
{
    private readonly Panel header = new() { Name = "AnalysisHeader", AccessibleRole = AccessibleRole.Grouping };
    private readonly KeyTile tile;
    private readonly NotesView notes;
    private readonly KeyNameLabel keyLabel = new() { Name = "KeyName" };
    private readonly Label tempoLabel = new() { Name = "AnalysisTempo" };
    private readonly Label certaintyLabel = new() { Name = "AnalysisCertainty", AutoEllipsis = true };
    private readonly Label lengthLabel = new() { Name = "AnalysisLength" };
    private readonly Label mixLabel = new() { Name = "AnalysisMixes" };
    private readonly ChipStrip chips = new() { Name = "AnalysisChips" };

    private void BuildHeader()
    {
        keyLabel.Font = keyFont;
        keyLabel.BackColor = Color.Transparent;
        tempoLabel.Font = Own(Typeface.BodyStrong());
        foreach (Label label in new[] { keyLabel, tempoLabel, certaintyLabel, lengthLabel, mixLabel })
        {
            label.AutoSize = false;     // the layout pass gives each the size its text needs, or what is left of the row
            label.UseMnemonic = false;
        }

        header.Controls.AddRange([keyLabel, tempoLabel, certaintyLabel, lengthLabel, mixLabel, chips, notes]);

        // The tile is the window's own: it stands in the loading column and then over the header, and is never made again. The control added
        // first is in front, so it goes in before the header, which would cover it.
        Controls.Add(tile);
        Controls.Add(header);
    }

    private void ApplyHeaderText()
    {
        header.AccessibleName = Strings.Analysis_HeaderName;
        mixLabel.Text = Strings.Panel_MixesWith;
        notes.ApplyText();
    }

    private void ApplyHeaderTheme(ThemePalette onBase)
    {
        tile.Palette = onBase;
        notes.Palette = onBase;
        chips.Palette = onBase;
        keyLabel.ForeColor = palette.Text;
        foreach (Label plain in new[] { tempoLabel, mixLabel })
        {
            plain.ForeColor = palette.Text;
        }

        foreach (Label muted in new[] { certaintyLabel, lengthLabel })
        {
            muted.ForeColor = palette.MutedText;
        }
    }

    /// <summary>Gives the header what the report found: the key on the tile and in words, the BPM, how sure, the length, the keys that mix with it
    /// and the notes.</summary>
    private void FillHeader(SongReport found, TraySettings settings)
    {
        KeyNotationStyle notation = settings.Notation;
        Accidentals accidentals = settings.Accidentals;
        KeyEstimate? key = found.Key;

        string length = TimeText(found.DurationSeconds);
        lengthLabel.Text = length;
        lengthLabel.AccessibleName = Words.Format(Strings.Analysis_Length, length);
        if (key is null)
        {
            tile.Set(KeyGlyphs.Idle, CamelotBadge.IdleColour, notation, faded: false, Strings.Panel_NoKeyYet);
            keyLabel.Font = messageFont;
            keyLabel.ShowMessage(Strings.Analysis_NoKeyFound);
        }
        else
        {
            string code = DisplayText.Code(key.Key, notation, accidentals);
            tile.Set(code, CamelotBadge.ColourOf(key.Key), notation, faded: !key.IsSettled, Words.Format(Strings.Panel_KeyCode, code));
            keyLabel.Font = keyFont;
            keyLabel.ShowKey(DisplayText.Name(key.Key, accidentals));
        }

        tempoLabel.Text = found.Tempo is { } tempo ? DisplayText.Bpm(tempo) : string.Empty;
        tempoLabel.Visible = tempoLabel.Text.Length > 0;
        certaintyLabel.Text = key is not null && settings.ShowCertainty
            ? DisplayText.Certainty(key, bindings.KeyMode(), notation, bindings.CertaintyScale(), accidentals)
            : string.Empty;
        certaintyLabel.Visible = certaintyLabel.Text.Length > 0;

        mixLabel.Visible = chips.Visible = key is not null;
        if (key is not null)
        {
            (string, Color)[] tiles = [.. KeyComparison.MixableWith(key.Key).Select(k => (DisplayText.Code(k, notation, accidentals),
                CamelotBadge.ColourOf(k)))];
            chips.SetChips(tiles, notation, fade: false);
            chips.AccessibleName = DisplayText.MixesWith(key.Key, notation, accidentals);
        }

        PitchProfile? profile = FirstNotes(found.Notes);
        Color highlight = key is null ? palette.Accent : CamelotBadge.ColourOf(key.Key);
        string described = NotesModel.Describe(profile, key?.Key, accidentals);
        notes.Set(NotesModel.Bars(profile, key?.Key, accidentals), highlight, dim: profile is null, described);
    }
}
