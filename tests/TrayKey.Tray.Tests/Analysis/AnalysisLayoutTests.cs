// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Where the analysis window puts everything: a pure function, asked at three scales and two window sizes with no window.</summary>
public sealed class AnalysisLayoutTests
{
    public static TheoryData<int, int, int> Cases() => new()
    {
        { 96, 1100, 720 },
        { 144, 1100, 720 },
        { 192, 1100, 720 },
        { 96, 760, 560 },
        { 144, 760, 560 },
        { 192, 760, 560 },
    };

    private static int Px(int logical, int dpi) => LogicalUnits.ToDevice(logical, dpi);

    /// <summary>The sizes text decides, as a Spanish window at that scale might measure them.</summary>
    private static AnalysisLayoutInput Input(int dpi, int logicalWidth, int logicalHeight, bool showHeader = true, bool showFoot = true) => new(
        new Size(Px(logicalWidth, dpi), Px(logicalHeight, dpi)), dpi, TitleLineHeight: Px(32, dpi), showHeader, showFoot,
        KeyName: new Size(Px(180, dpi), Px(36, dpi)),
        Bpm: new Size(Px(64, dpi), Px(20, dpi)),
        Certainty: new Size(Px(96, dpi), Px(20, dpi)),
        Length: new Size(Px(36, dpi), Px(20, dpi)),
        MixLabel: new Size(Px(76, dpi), Px(20, dpi)),
        Chips: new Size(Px(4 * 28, dpi) + Px(3 * 6, dpi), Px(28, dpi)),
        Transport: new Size(Px(260, dpi), Px(32, dpi)),
        Open: new Size(Px(170, dpi), Px(32, dpi)));

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnalysisLayout_ModulesAndFoot_NeverOverlap(int dpi, int width, int height)
    {
        AnalysisLayoutInput input = Input(dpi, width, height);
        AnalysisLayout layout = AnalysisLayout.For(input);
        var client = new Rectangle(Point.Empty, input.Client);

        foreach (Rectangle part in new[] { layout.Title, layout.Header, layout.Body, layout.Foot })
        {
            Assert.True(client.Contains(part), $"{part} is not inside {client}");
        }

        Assert.False(layout.Title.IntersectsWith(layout.Header));
        Assert.False(layout.Header.IntersectsWith(layout.Body));
        Assert.False(layout.Body.IntersectsWith(layout.Foot));
        Assert.True(layout.Title.Bottom <= layout.Header.Top && layout.Header.Bottom <= layout.Body.Top && layout.Body.Bottom <= layout.Foot.Top);
        Assert.Equal(client.Bottom, layout.Foot.Bottom);

        // Inside the header, whose parts have its own origin: the tile, the words and the notes sit side by side.
        var inHeader = new Rectangle(Point.Empty, layout.Header.Size);
        foreach (Rectangle part in new[] { layout.Tile, layout.Words, layout.KeyName, layout.Bpm, layout.Certainty, layout.Length, layout.MixLabel,
            layout.Chips, layout.Notes })
        {
            Assert.True(inHeader.Contains(part), $"{part} is not inside the header {inHeader}");
        }

        Assert.False(layout.Tile.IntersectsWith(layout.Words));
        Assert.False(layout.Words.IntersectsWith(layout.Notes));
        Assert.True(layout.Words.Width >= Px(AnalysisLayout.WordsMinimumWidth, dpi), $"the words are {layout.Words.Width} px wide");
        foreach (Rectangle part in new[] { layout.KeyName, layout.Bpm, layout.Certainty, layout.Length, layout.MixLabel, layout.Chips })
        {
            Assert.True(layout.Words.Contains(part), $"{part} is not inside the words {layout.Words}");
        }

        Assert.False(layout.KeyName.IntersectsWith(layout.Bpm));
        Assert.False(layout.Bpm.IntersectsWith(layout.Certainty));
        Assert.False(layout.Certainty.IntersectsWith(layout.Length));
        Assert.False(layout.Bpm.IntersectsWith(layout.MixLabel));
        Assert.False(layout.MixLabel.IntersectsWith(layout.Chips));

        // And in the foot: the player, then the button.
        var inFoot = new Rectangle(Point.Empty, layout.Foot.Size);
        Assert.True(inFoot.Contains(layout.Transport) && inFoot.Contains(layout.Open));
        Assert.False(layout.Transport.IntersectsWith(layout.Open));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheNotes_AreThePanelsWidth_WhereThereIsRoom_AndNeverNarrowerThanTheWordsNeed(int dpi, int width, int height)
    {
        AnalysisLayout layout = AnalysisLayout.For(Input(dpi, width, height));

        if (width == 1100)
        {
            Assert.Equal(Px(AnalysisLayout.NotesWidth, dpi), layout.Notes.Width);
        }
        else
        {
            Assert.InRange(layout.Notes.Width, Px(AnalysisLayout.WordsMinimumWidth, dpi), Px(AnalysisLayout.NotesWidth, dpi));
        }

        Assert.Equal(Px(AnalysisLayout.HeroHeight, dpi), layout.Notes.Height);
        Assert.Equal(layout.Tile.Height, layout.Notes.Height);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheTitle_TheTile_AndTheFootsFirstControl_StandOnTheSideMargin(int dpi, int width, int height)
    {
        AnalysisLayout layout = AnalysisLayout.For(Input(dpi, width, height));

        Assert.Equal(Px(24, dpi), layout.Title.Left);
        Assert.Equal(Px(24, dpi), layout.Tile.Left);
        Assert.Equal(Px(24, dpi), layout.Transport.Left);
        Assert.Equal(layout.Title.Right, layout.Notes.Right);      // the right edge is as far in as the left
        Assert.Equal(layout.Header.Width - Px(24, dpi), layout.Notes.Right);
        Assert.Equal(layout.Header.Width - Px(24, dpi), layout.Foot.Width - Px(24, dpi));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(192)]
    public void WhileAnalysing_ThereIsNoHeaderAndNoFoot_AndTheBodyIsEverythingUnderTheTitle(int dpi)
    {
        AnalysisLayoutInput input = Input(dpi, 1100, 720, showHeader: false, showFoot: false);
        AnalysisLayout layout = AnalysisLayout.For(input);

        Assert.Equal(Rectangle.Empty, layout.Header);
        Assert.Equal(0, layout.Foot.Height);
        Assert.Equal(layout.Title.Bottom + Px(Styling.Spacing.M, dpi), layout.Body.Top);
        Assert.Equal(input.Client.Height, layout.Body.Bottom);
    }

    [Fact]
    public void TheHeaderAndTheFoot_TakeTheLogicalHeightsOfTheDesign()
    {
        AnalysisLayout layout = AnalysisLayout.For(Input(96, 1100, 720));

        Assert.Equal(64, layout.Foot.Height);
        Assert.Equal(104, layout.Header.Height);
        Assert.Equal(104, layout.Tile.Width);

        // 16 above the title, 12 under it, the hero row, then 24: the fixed top of the window (184 with a title line of 28).
        Assert.Equal(16 + 32 + 12 + 104 + 24, layout.Body.Top);
    }

    private static AnalysisLayout Loading(int dpi, int logicalWidth, int logicalHeight, bool problem)
    {
        var client = new Size(Px(logicalWidth, dpi), Px(logicalHeight, dpi));
        int column = AnalysisLayout.ColumnWidth(client.Width, dpi);
        var loading = new AnalysisLoadingInput(
            problem, new Size(column, Px(60, dpi)), new Size(column, Px(20, dpi)), new Size(Math.Min(column, Px(520, dpi)), Px(28, dpi)),
            new Size(AnalysisLayout.MessageWidth(client.Width, dpi), Px(44, dpi)), new Size(Px(150, dpi), Px(32, dpi)));
        return AnalysisLayout.For(new AnalysisLayoutInput(
            client, dpi, Px(32, dpi), ShowHeader: false, ShowFoot: false, Size.Empty, Size.Empty, Size.Empty, Size.Empty, Size.Empty, Size.Empty,
            Size.Empty, Size.Empty, loading));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheLoadingColumn_IsCentred_NoWiderThanItsMaximum_AndInsideTheWindow(int dpi, int width, int height)
    {
        foreach (bool problem in new[] { false, true })
        {
            AnalysisLayout layout = Loading(dpi, width, height, problem);
            var client = new Rectangle(0, 0, Px(width, dpi), Px(height, dpi));

            Assert.True(layout.Title.Width <= Px(AnalysisLayout.ColumnMaximumWidth, dpi));
            foreach (Rectangle part in new[] { layout.LoadingTile, layout.Title, layout.LoadingButton, layout.LoadingView })
            {
                Assert.True(client.Contains(part), $"problem={problem}: {part} is not inside {client}");
            }

            // Centred across, and in order down: the tile, the name, then the rest, then the button.
            Assert.InRange(layout.LoadingTile.Left + (layout.LoadingTile.Width / 2), (client.Width / 2) - 1, (client.Width / 2) + 1);
            Assert.InRange(layout.LoadingButton.Left + (layout.LoadingButton.Width / 2), (client.Width / 2) - 1, (client.Width / 2) + 1);
            Assert.True(layout.LoadingTile.Bottom <= layout.Title.Top && layout.Title.Bottom <= layout.LoadingView.Top);
            Assert.Equal(Px(AnalysisLayout.HeroHeight, dpi), layout.LoadingTile.Width);
            Assert.True(layout.LoadingView.Contains(layout.LoadingButton));
            Assert.Equal(problem, !layout.Message.IsEmpty);
            Assert.Equal(!problem, !layout.Stages.IsEmpty && !layout.Working.IsEmpty);
        }
    }

    [Fact]
    public void AProblemsMessage_WrapsAt480_AndTheColumnAt560_AtFullSize()
    {
        AnalysisLayout layout = Loading(96, 1100, 720, problem: true);

        Assert.Equal(480, layout.Message.Width);
        Assert.Equal(560, layout.Title.Width);
        Assert.Equal(560, AnalysisLayout.ColumnWidth(Px(1100, 96), 96));
    }

    /// <summary>The three modules at their design heights (138, 152 and 128 logical pixels), as the window measures them.</summary>
    private static int[] DesignModuleHeights(int dpi) => [Px(138, dpi), Px(152, dpi), Px(128, dpi)];

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void TheThreeModules_FitAt1100By720_WithoutScrolling(int dpi)
    {
        AnalysisLayout layout = AnalysisLayout.For(Input(dpi, 1100, 720) with { ModuleHeights = DesignModuleHeights(dpi) });

        Assert.Equal(3, layout.Modules.Count);
        Assert.True(layout.ContentHeight <= layout.Body.Height, $"the modules are {layout.ContentHeight} px tall in a body of {layout.Body.Height}");
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Px(24, dpi), layout.Modules[i].Left);
            Assert.Equal(AnalysisLayout.ModuleWidth(Px(1100, dpi), dpi), layout.Modules[i].Width);
            Assert.False(layout.Modules[i].IntersectsWith(i > 0 ? layout.Modules[i - 1] : Rectangle.Empty));
        }

        Assert.Equal(Px(12, dpi), layout.Modules[1].Top - layout.Modules[0].Bottom);
        Assert.Equal(Px(12, dpi), layout.Modules[2].Top - layout.Modules[1].Bottom);
        Assert.Equal(layout.Modules[2].Bottom + Px(16, dpi), layout.ContentHeight);
    }

    [Fact]
    public void AModuleThatIsNotShown_TakesNoRoom_AndTheOthersCloseUp()
    {
        AnalysisLayout layout = AnalysisLayout.For(Input(96, 1100, 720) with { ModuleHeights = [0, 152, 128] });

        Assert.Equal(Rectangle.Empty, layout.Modules[0]);
        Assert.Equal(0, layout.Modules[1].Top);
        Assert.Equal(152 + 12 + 128 + 16, layout.ContentHeight);
    }
}
