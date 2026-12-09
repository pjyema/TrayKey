// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Onboarding;

/// <content>The four pages and the frame round them.</content>
internal sealed partial class WelcomeWindow
{
    private const int IntroPage = 0;
    private const int TrayPage = 1;
    private const int ShortcutsPage = 2;
    private const int ChoicesPage = 3;

    /// <summary>The most rows page 3's table can show: the panel's shortcut, three ways with the mouse, and the copy shortcut.</summary>
    private const int ShortcutRowCount = 5;

    // Wide enough for the longest entry in Spanish ("Predeterminado de Windows (Español)"), as in Settings: the language and notation boxes.
    private const int ChoiceBoxLogicalWidth = 296;

    // Segoe Fluent Icons' globe and lock, in the same places in Segoe MDL2 Assets. Glyphs, not words: static fields, since CA1303 takes a
    // const for one.
    private static readonly string GlobeGlyph = "\uE774";
    private static readonly string LockGlyph = "\uE72E";

    /// <summary>What a stage keeps clear inside its outline, in logical pixels: the same on every page, so the four line up.</summary>
    private const int StageInset = Spacing.L;

    /// <summary>The width a stage gives what it holds, in logical pixels.</summary>
    private const int StageContentWidth = ContentWidth - (2 * StageInset);

    private readonly ChoiceBox languageBox = new();
    private readonly Label languageGlyph = new();
    private readonly TableLayoutPanel languageGroup = new();
    private readonly PictureBox sketch = new();
    private readonly Label taskbarProblem = new();
    private readonly Label tryIt = new();
    private readonly LinkLabel chooseShortcut = new();
    private readonly Label triedIt = new();
    private readonly (Label How, LinkLabel What)[] shortcutRows = new (Label, LinkLabel)[ShortcutRowCount];
    private readonly Card choicesCard = new();
    private readonly ChoiceBox notationBox = new();
    private readonly ToggleSwitch startupToggle = new();
    private readonly FluentButton openTaskbarButton = new();

    /// <summary>The frame: a header row (the back arrow at the left, in a space of its own so the window does not change height as it comes and
    /// goes, and page 1's language box at the right), the pages, and the foot. Tab goes from a page to the language box and then the foot, so
    /// the header's two parts are ordered round the pages by <c>TabIndex</c>.</summary>
    private void BuildFrame()
    {
        // Clear, so the foot's band that the window paints shows through to both edges; the pages and the foot paint their own grounds.
        var frame = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.Transparent };
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        backHost.Size = new Size(IconButton.LogicalSize, IconButton.LogicalSize);
        backHost.Margin = Padding.Empty;
        Bind(() => backButton.AccessibleName = Strings.Welcome_Back);
        backButton.Dock = DockStyle.Fill;
        backHost.Controls.Add(backButton);
        frame.Controls.Add(backHost, 0, 0);
        frame.Controls.Add(BuildLanguageGroup(), 1, 0);

        pageArea.Dock = DockStyle.Fill;
        pageArea.Margin = Padding.Empty;
        pages = [BuildIntroPage(), BuildTrayPage(), BuildShortcutsPage(), BuildChoicesPage()];
        foreach (PageGroup page in pages)
        {
            pageArea.Controls.Add(page);
        }

        frame.Controls.Add(pageArea, 0, 1);
        frame.SetColumnSpan(pageArea, 2);

        BuildFooter();
        frame.Controls.Add(footer, 0, 2);
        frame.SetColumnSpan(footer, 2);
        (backHost.TabIndex, pageArea.TabIndex, languageGroup.TabIndex, footer.TabIndex) = (0, 1, 2, 3);
        Controls.Add(frame);
    }

    /// <summary>The globe and the language box, at the right of page 1's header: the person's way to the language before reading anything else. Shown
    /// on page 1 only; the choice is Settings' own (<see cref="LanguageChoices"/>), applied at once.</summary>
    private TableLayoutPanel BuildLanguageGroup()
    {
        languageGlyph.Name = "LanguageGlyph";
        languageGlyph.AutoSize = true;
        languageGlyph.Font = Own(Typeface.IconOf(12f));      // 16 logical pixels, the size of Windows' own glyphs
        languageGlyph.Text = GlobeGlyph;
        languageGlyph.UseMnemonic = false;
        languageGlyph.Anchor = AnchorStyles.Left;
        languageGlyph.Margin = new Padding(0, 0, Spacing.S, 0);
        languageGlyph.AccessibleRole = AccessibleRole.None;      // the box is named; the picture beside it adds nothing to say
        mutedLabels.Add(languageGlyph);

        languageBox.Name = "LanguageBox";
        languageBox.Margin = Padding.Empty;
        // top to bottom of its cell: it is made its full height after the layout has placed it, so it must not be centred
        languageBox.Dock = DockStyle.Fill;
        languageBox.TabStop = true;
        Bind(() => languageBox.AccessibleName = Strings.Settings_Language);
        FillLanguages();
        languageBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && languageBox.SelectedItem is LanguageChoice choice)
            {
                settings = settings with { Language = choice.Tag };
                Raise(latest => latest with { Language = choice.Tag });
            }
        };

        // Cells of fixed size, not a flow: a combo box's own height is its item height, which the layout would read before the box is made the
        // height it is meant to be, and a group that sized itself to its children would cut the box off.
        languageGroup.ColumnCount = 2;
        languageGroup.RowCount = 1;
        languageGroup.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        languageGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ChoiceBoxLogicalWidth));
        languageGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, ChoiceBox.LogicalHeight));
        languageGroup.AutoSize = true;
        languageGroup.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        languageGroup.Anchor = AnchorStyles.Right;
        languageGroup.Margin = Padding.Empty;
        languageGroup.Controls.Add(languageGlyph, 0, 0);
        languageGroup.Controls.Add(languageBox, 1, 0);
        return languageGroup;
    }

    /// <summary>The language box's entries, in the words of the language the app speaks now, with the person's choice chosen. Refilling is not
    /// the person choosing, so nothing is raised.</summary>
    private void FillLanguages()
    {
        bool wasSyncing = syncing;
        syncing = true;
        try
        {
            languageBox.Items.Clear();
            foreach (LanguageChoice choice in LanguageChoices.All(readsWindowsLanguage()))
            {
                languageBox.Items.Add(choice);
            }

            SelectLanguage(settings.Language);
        }
        finally
        {
            syncing = wasSyncing;
        }
    }

    private void SelectLanguage(string? tag) =>
        languageBox.SelectedItem = languageBox.Items.Cast<LanguageChoice>().FirstOrDefault(choice => choice.Tag == tag);

    private void BuildFooter()
    {
        footer.ColumnCount = 2;
        footer.RowCount = 1;
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.AutoSize = true;
        footer.Dock = DockStyle.Fill;
        // The band starts a gutter's worth above the foot (FooterBand), so the gap over it is what this margin has beyond that.
        footer.Margin = new Padding(0, Spacing.L + Spacing.M, 0, 0);

        dots.Count = WelcomeContent.PageCount;
        dots.AutoSize = true;      // a control of no size of its own is laid out at none: the dots measure themselves
        dots.Anchor = AnchorStyles.Left;
        dots.Margin = Padding.Empty;
        footer.Controls.Add(dots, 0, 0);

        Bind(() =>
        {
            closeButton.Text = Strings.Welcome_Close;
            nextButton.Text = Strings.Welcome_Next;
        });
        nextButton.Kind = FluentButtonKind.Accent;
        foreach (FluentButton button in new[] { closeButton, nextButton })
        {
            button.MinimumLogicalWidth = 96;
            button.Margin = new Padding(Spacing.S, 0, 0, 0);
        }

        // Neither has a DialogResult: that closes only a form shown with ShowDialog, and this window is modeless on purpose.
        CancelButton = closeButton;
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty,
        };
        buttons.Controls.Add(closeButton);
        buttons.Controls.Add(nextButton);
        footer.Controls.Add(buttons, 1, 0);
    }


    private PageGroup BuildIntroPage()
    {
        PageGroup page = NewPage(IntroPage);

        // The tile, the words and the notes are the panel's own, larger, on a stage of their own: what the icon and its tooltip say, live. They
        // come straight after the headline, the explanation under them.
        Stage stage = NewStage(new Padding(StageInset));
        stage.Add(hero.Header, new Padding(0, 0, 0, Spacing.M));
        stage.Add(hero.Notes, Padding.Empty);
        Stack(page, stage, new Padding(0, 0, 0, Spacing.M));

        Stack(page, Body(() => WelcomeContent.Intro), new Padding(0, 0, 0, Spacing.S));
        if (content.ModelMissing is not null)
        {
            // The page's tallest case: the gap under this note is the smallest, so the window stays within 560 logical pixels.
            Stack(page, Body(() => content.ModelMissing ?? string.Empty), new Padding(0, 0, 0, Spacing.Xs));
        }

        Stack(page, PrivacyLine(), Padding.Empty);

        return page;
    }

    /// <summary>The privacy line: small, muted, with a lock before it, so it reads as a promise apart from the explanation above it.</summary>
    private TableLayoutPanel PrivacyLine()
    {
        var glyph = new Label
        {
            AutoSize = true,
            Font = Own(Typeface.IconOf(9f)),
            Text = LockGlyph,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(0, 2, Spacing.Xs, 0),
            AccessibleRole = AccessibleRole.None,       // the words say it all
        };
        mutedLabels.Add(glyph);
        Label words = Body(() => WelcomeContent.Privacy, muted: true, width: ContentWidth - Spacing.L - Spacing.Xs);
        words.Font = caption;
        words.Margin = Padding.Empty;

        var line = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
        };
        line.Controls.Add(glyph, 0, 0);
        line.Controls.Add(words, 1, 0);
        return line;
    }

    private PageGroup BuildTrayPage()
    {
        PageGroup page = NewPage(TrayPage);
        sketch.Size = WelcomeArt.SketchLogicalSize;
        sketch.Name = "TaskbarSketch";
        sketch.AccessibleRole = AccessibleRole.Graphic;
        Bind(() => sketch.AccessibleName = Strings.Welcome_TaskbarSketchName);
        // The sketch alone on its stage, in the middle: the corner of the taskbar, framed as the thing to look at.
        Stage stage = NewStage(new Padding(StageInset, Spacing.Xl, StageInset, Spacing.Xl));
        sketch.Anchor = AnchorStyles.None;
        stage.Add(sketch, Padding.Empty);
        Stack(page, stage, new Padding(0, 0, 0, Spacing.L));
        Stack(page, Body(() => WelcomeContent.TrayBody), new Padding(0, 0, 0, Spacing.M));

        openTaskbarButton.Anchor = AnchorStyles.Left;
        Bind(() => openTaskbarButton.Text = WelcomeContent.OpenTaskbarSettings);
        openTaskbarButton.Click += (_, _) => OpenTaskbarSettings();
        Stack(page, openTaskbarButton, new Padding(0, 0, 0, Spacing.Xs));

        // One line for a refusal, with room for two kept, so the window does not jump when it appears.
        taskbarProblem.Name = "TaskbarProblem";
        Wrapped(taskbarProblem, ContentWidth);
        taskbarProblem.Font = caption;
        taskbarProblem.MinimumSize = new Size(0, 32);
        taskbarProblem.AccessibleRole = AccessibleRole.Alert;
        Stack(page, taskbarProblem, new Padding(0, 0, 0, Spacing.Xs));

        Stack(page, Body(() => WelcomeContent.TrayHint, muted: true), Padding.Empty);
        return page;
    }

    private void OpenTaskbarSettings()
    {
        if (openTaskbarSettings())
        {
            taskbarProblem.Text = string.Empty;
            return;
        }

        taskbarProblem.Text = WelcomeContent.TaskbarSettingsRefused;
        Announce(taskbarProblem, WelcomeContent.TaskbarSettingsRefused);
    }


    private PageGroup BuildShortcutsPage()
    {
        PageGroup page = NewPage(ShortcutsPage);
        Wrapped(tryIt, ContentWidth);
        Stack(page, tryIt, new Padding(0, 0, 0, 4));

        AsLink(chooseShortcut, ContentWidth);
        Stack(page, chooseShortcut, new Padding(0, 0, 0, 4));

        // Said once the panel has shown, and kept. One line is kept for it so the page does not jump.
        triedIt.Name = "TriedIt";
        Wrapped(triedIt, ContentWidth);
        triedIt.MinimumSize = new Size(0, 20);
        triedIt.AccessibleRole = AccessibleRole.Alert;
        Stack(page, triedIt, new Padding(0, 0, 0, Spacing.S));

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < ShortcutRowCount; row++)
        {
            var how = new Label { AutoSize = true, Font = bold, Margin = new Padding(0, Spacing.Xs, HowGapLogical, Spacing.Xs), UseMnemonic = false };
            var what = new LinkLabel();
            AsLink(what, StageContentWidth - HowReservedLogical);
            what.Margin = new Padding(0, Spacing.Xs, 0, Spacing.Xs);
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(how, 0, row);
            table.Controls.Add(what, 1, row);
            shortcutRows[row] = (how, what);
        }

        // The ways to open the panel are what the page is for: they stand on a stage, as page 1's key does.
        Stage stage = NewStage(new Padding(StageInset, Spacing.M, StageInset, Spacing.M));
        stage.Add(table, Padding.Empty);
        Stack(page, stage, Padding.Empty);
        FillShortcuts();
        return page;
    }

    private const int HowMaxLogical = 230;

    /// <summary>What English leaves for the left column and its gap, in logical pixels: the right column's text is allowed the rest of the
    /// page. A wider left column takes more.</summary>
    private const int HowReservedLogical = 160;

    private const int HowGapLogical = 24;

    /// <summary>Page 3's table gives its left column the width of its longest line, up to <see cref="HowMaxLogical"/> (longer lines wrap), and its
    /// right column what is left of the page: a language with a wider left column than English's would otherwise push the right column out
    /// past the page and cut it off.</summary>
    private void FitShortcutColumns()
    {
        int howMax = LogicalToDeviceUnits(HowMaxLogical);
        int widest = 0;
        for (int row = 0; row < ShortcutRowCount; row++)
        {
            Label how = shortcutRows[row].How;
            how.MaximumSize = new Size(howMax, 0);

            // The rows that exist, not the ones that are visible: a page that is not shown has no visible control.
            if (row < content.Shortcuts.Count)
            {
                widest = Math.Max(widest, how.GetPreferredSize(new Size(howMax, 0)).Width);
            }
        }

        int reserved = Math.Max(HowReservedLogical, (int)Math.Ceiling(widest * 96d / DeviceDpi) + HowGapLogical);
        foreach ((_, LinkLabel what) in shortcutRows)
        {
            what.MaximumSize = new Size(LogicalToDeviceUnits(StageContentWidth - reserved), 0);
        }
    }

    private void FillShortcuts()
    {
        tryIt.Text = content.TryIt;
        triedIt.Text = panelShown ? content.TriedIt : string.Empty;
        SetLine(chooseShortcut, content.ChooseAShortcut?.Text, content.ChooseAShortcut?.Link);
        chooseShortcut.Visible = content.ChooseAShortcut is not null;

        for (int row = 0; row < ShortcutRowCount; row++)
        {
            (Label how, LinkLabel what) = shortcutRows[row];
            bool exists = row < content.Shortcuts.Count;
            how.Visible = what.Visible = exists;
            if (exists)
            {
                ShortcutRow shown = content.Shortcuts[row];
                how.Text = shown.How;
                SetLine(what, shown.What, shown.Link);
            }
        }
    }


    private PageGroup BuildChoicesPage()
    {
        PageGroup page = NewPage(ChoicesPage);

        // The two choices in a card of rows, as Settings has them: how keys are written, and whether the app starts with Windows.
        notationBox.Name = "NotationBox";
        notationBox.Width = ChoiceBoxLogicalWidth;
        FillNotations();
        notationBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && notationBox.SelectedItem is NotationChoice choice)
            {
                settings = settings with { Notation = choice.Style };
                RenderHeard();
                Raise(latest => latest with { Notation = choice.Style });
            }
        };
        startupToggle.Name = "StartupToggle";
        startupToggle.CheckedChanged += (_, _) =>
        {
            if (!syncing)
            {
                StartWithWindowsChanged?.Invoke(this, startupToggle.Checked);
            }
        };
        AddRow(notationBox, () => WelcomeContent.WriteKeysAs);
        AddRow(startupToggle, () => WelcomeContent.StartWithWindows);
        choicesCard.Width = ContentWidth;
        // so the page's table asks it for the height its rows need at the width it has, instead of keeping the one it was made with
        choicesCard.AutoSize = true;
        Stack(page, choicesCard, new Padding(0, 0, 0, Spacing.L));

        Stack(page, Body(() => WelcomeContent.ChoicesNote, muted: true), Padding.Empty);
        return page;
    }

    /// <summary>A row of page 4's card, named by its label as in Settings.</summary>
    private void AddRow(Control control, Func<string> label)
    {
        var row = new SettingRow(control);
        Bind(() => row.LabelText = label());
        choicesCard.Controls.Add(row);
    }

    /// <summary>The notations' entries, in the words of the language the app speaks now, with the person's choice chosen. Refilling is not the
    /// person choosing, so nothing is raised.</summary>
    private void FillNotations()
    {
        bool wasSyncing = syncing;
        syncing = true;
        try
        {
            notationBox.Items.Clear();
            foreach (NotationChoice choice in NotationChoices.All)
            {
                notationBox.Items.Add(choice);
            }

            SelectNotation(settings.Notation);
        }
        finally
        {
            syncing = wasSyncing;
        }
    }

    private void SelectNotation(KeyNotationStyle style) =>
        notationBox.SelectedItem = notationBox.Items.Cast<NotationChoice>().First(choice => choice.Style == style);

    private void FillChoices()
    {
        FillLanguages();
        FillNotations();
    }

    private void PopulateChoices(TraySettings shown, bool startWithWindows)
    {
        syncing = true;
        try
        {
            SelectNotation(shown.Notation);
            startupToggle.Checked = startWithWindows;
            SelectLanguage(shown.Language);
        }
        finally
        {
            syncing = false;
        }
    }

    private void Raise(Func<TraySettings, TraySettings> change) => Changed?.Invoke(this, change);


    /// <summary>The notation changed on this page: the hero says the key again in it, and so does the sketch's icon.</summary>
    private void RenderHeard()
    {
        hero.Apply(facts, settings);
        RenderPictures();
    }

    private void RenderPictures()
    {
        // The readings come every few seconds: what is drawn is drawn again only if something it shows has changed.
        var shown = (heardKey?.Key, heardKey?.IsSettled, settings.Notation, settings.Accidentals, palette, DeviceDpi);
        if (drawn == shown)
        {
            return;
        }

        drawn = shown;
        float scale = DeviceDpi / 96f;
        int icon = WelcomeArt.IconBounds(scale).Width;
        using Bitmap trayIcon = WelcomeArt.TrayIcon(heardKey, settings.Notation, palette, icon, settings.Accidentals);
        Replace(sketch, WelcomeArt.TaskbarSketch(palette, trayIcon, scale));
    }

    private static void Replace(PictureBox box, Bitmap image)
    {
        Image? old = box.Image;
        box.Image = image;
        old?.Dispose();
    }


    private PageGroup NewPage(int index) => new(index, content.Headlines[index], headline);

    private static void Stack(PageGroup page, Control control, Padding margin)
    {
        control.Margin = margin;
        AddRow(page.Content, control);
    }

    private static void AddRow(TableLayoutPanel column, Control control)
    {
        column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        column.Controls.Add(control, 0, column.RowCount++);
    }

    private Stage NewStage(Padding inset)
    {
        var stage = new Stage(ContentWidth, inset);
        stages.Add(stage);
        return stage;
    }

    private Label Body(Func<string> text, bool muted = false, int width = ContentWidth)
    {
        var label = new Label();
        Bind(() => label.Text = text());
        Wrapped(label, width);
        if (muted)
        {
            mutedLabels.Add(label);
        }

        return label;
    }

    private static void Wrapped(Label label, int width)
    {
        label.AutoSize = true;
        label.MaximumSize = new Size(width, 0);
        label.UseMnemonic = false;
    }

    /// <summary>Makes a label a link to Settings that wraps at <paramref name="width"/> logical pixels, and follows the theme's link
    /// colour. Which word links is set with the text.</summary>
    private void AsLink(LinkLabel label, int width)
    {
        Wrapped(label, width);
        label.UseCompatibleTextRendering = true;
        label.LinkBehavior = LinkBehavior.HoverUnderline;
        label.LinkClicked += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        links.Add(label);
    }

    private static void SetLine(LinkLabel label, string? text, string? link)
    {
        label.Text = text ?? string.Empty;
        int at = link is null || text is null ? -1 : text.IndexOf(link, StringComparison.Ordinal);
        label.LinkArea = at < 0 ? new LinkArea(0, 0) : new LinkArea(at, link!.Length);
    }
}
