// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Analysis;

/// <content>What a screen reader gets: the timeline is a list, and each chord is one of its items, read as "A minor, from 0:12 to 0:16" (and
/// ", unsure" when the app is unsure of it). The arrow keys move the selection and Narrator follows
/// it; Enter, or the item's default action, seeks to the chord. The items are made when asked for, so a 30-minute song costs nothing
/// until a reader walks it.</content>
internal sealed partial class ChordTimeline
{
    private TimelineAccessibleObject? accessible;

    protected override AccessibleObject CreateAccessibilityInstance() => accessible ??= new TimelineAccessibleObject(this);

    /// <summary>The chord <paramref name="index"/> as a screen reader says it.</summary>
    internal string SpokenName(int index)
    {
        ChordSegment segment = segments[index];
        string chord = segment.Chord is { } named
            ? DisplayText.ChordSpoken(named, SpellingKey(index), accidentals)
            : Strings.Analysis_NoChord;
        string format = IsUnsure(index) ? Strings.Analysis_ChordRowSpokenUnsure : Strings.Analysis_ChordRowSpoken;
        return Words.Format(
            format, chord,
            AnalysisWindow.TimeText(segment.StartSeconds), AnalysisWindow.TimeText(segment.EndSeconds));
    }

    /// <summary>The block of chord <paramref name="index"/> in the control's own coordinates (it may lie outside the view).</summary>
    private Rectangle BlockBounds(int index)
    {
        int left = geometry.XOf(segments[index].StartSeconds);
        int right = geometry.XOf(segments[index].EndSeconds);
        return new Rectangle(left, RulerHeight, Math.Max(1, right - left - 1), BlockHeight);
    }

    private bool IsOffscreen(int index)
    {
        Rectangle block = BlockBounds(index);
        return block.Right <= 0 || block.Left >= ClientSize.Width;
    }

    /// <summary>The chords changed: the items a reader has are of the old ones.</summary>
    private void ChordsChangedForScreenReader()
    {
        accessible?.Forget();
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        }
    }

    /// <summary>The selection moved: the reader is told which item has the focus and which is selected.</summary>
    private void AnnounceSelection()
    {
        if (selected >= 0 && IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.Focus, selected);
            AccessibilityNotifyClients(AccessibleEvents.Selection, selected);
        }
    }

    private void SeekToChord(int index) => SeekRequested?.Invoke(this, segments[index].StartSeconds);

    private sealed class TimelineAccessibleObject(ChordTimeline timeline) : ControlAccessibleObject(timeline)
    {
        private readonly Dictionary<int, ChordAccessibleObject> items = [];

        public override AccessibleRole Role => AccessibleRole.List;

        public override int GetChildCount() => timeline.segments.Count;

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= timeline.segments.Count)
            {
                return null;
            }

            if (!items.TryGetValue(index, out ChordAccessibleObject? item))
            {
                item = new ChordAccessibleObject(timeline, this, index);
                items[index] = item;
            }

            return item;
        }

        public override AccessibleObject? GetFocused() => GetChild(timeline.selected);

        public override AccessibleObject? GetSelected() => GetChild(timeline.selected);

        public override AccessibleObject? HitTest(int x, int y)
        {
            Point point = timeline.PointToClient(new Point(x, y));
            TimelineGeometry geometry = timeline.geometry;
            int index = TimelineGeometry.SegmentAt(timeline.segments, geometry.TimeAt(point.X));
            bool onBlocks = point.Y >= timeline.RulerHeight && point.Y < timeline.RulerHeight + timeline.BlockHeight;
            return index >= 0 && onBlocks ? GetChild(index) : base.HitTest(x, y);
        }

        /// <summary>The chords are new ones: the items made for the old ones are let go.</summary>
        public void Forget() => items.Clear();
    }

    private sealed class ChordAccessibleObject(ChordTimeline timeline, AccessibleObject parent, int index) : AccessibleObject
    {
        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override string? Name
        {
            get => index < timeline.segments.Count ? timeline.SpokenName(index) : string.Empty;
            set
            {
                // spoken from the chord, in the language the app speaks
            }
        }

        public override AccessibleObject? Parent => parent;

        public override Rectangle Bounds => timeline.RectangleToScreen(timeline.BlockBounds(index));

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (timeline.selected == index)
                {
                    state |= AccessibleStates.Selected | AccessibleStates.Focused;
                }

                return timeline.IsOffscreen(index) ? state | AccessibleStates.Offscreen : state;
            }
        }

        public override string? DefaultAction => Strings.Analysis_Play;

        public override void DoDefaultAction()
        {
            timeline.SelectedIndex = index;
            timeline.SeekToChord(index);
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus | AccessibleSelection.AddSelection)) != 0)
            {
                timeline.SelectedIndex = index;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                timeline.Focus();
            }
        }
    }
}
