// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Shell;

/// <summary>Makes the tray's menu and its submenus look like Windows 11's own: rounded corners and the system's shadow, no gutter down the left, a
/// soft rounded highlight, a plain check mark, roomy rows, and the light or dark of the panel. WinForms draws a Windows 10 menu and
/// <c>Application.SetColorMode</c> only makes it dark or light; the rest is this renderer and the window manager's corner treatment, which
/// goes on when the menu opens (at handle creation it does not stick) with WinForms' own rectangular shadow off (it would show beside the
/// rounded corners).</summary>
internal static class TrayMenu
{
    private static readonly Windows11MenuRenderer Renderer = new();

    public static void Style(ToolStripDropDown menu)
    {
        menu.Renderer = Renderer;
        menu.Font = Typeface.Of(Typeface.Body);
        menu.DropShadowEnabled = false;
        menu.Opening += (_, _) => Renderer.Palette = WindowsTheme.Palette;
        menu.Opened += (_, _) => DwmWindow.Apply(menu.Handle, WindowsTheme.Palette, WindowsTheme.IsDark);

        if (menu is ToolStripDropDownMenu dropDown)
        {
            dropDown.ShowImageMargin = false;
            dropDown.ShowCheckMargin = true;     // room for a check mark at the left of every row, whether or not any has one
        }
    }

    public static ToolStripItem Roomy(ToolStripItem item)
    {
        if (item is not ToolStripSeparator)
        {
            item.Padding = new Padding(2, 6, 2, 6);
        }

        return item;
    }

    private sealed class Windows11MenuRenderer : ToolStripProfessionalRenderer
    {
        public Windows11MenuRenderer() => RoundedEdges = false;

        public ThemePalette Palette { get; set; } = WindowsTheme.Of(dark: false);

        private static float ScaleOf(ToolStripItem item) => (item.Owner?.DeviceDpi ?? 96) / 96f;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(Palette.Surface);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        // The window manager draws the border and the corners.
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
        }

        // No gutter: Windows 10's darker strip down the left is the tell of an old menu.
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = ScaleOf(e.Item);
            var bounds = new RectangleF(4 * scale, 2 * scale, e.Item.Width - (8 * scale), e.Item.Height - (4 * scale));
            using GraphicsPath path = Shapes.RoundedRectangle(bounds, Radius.Control * scale);
            using var fill = new SolidBrush(Palette.FillHover);
            e.Graphics.FillPath(fill, path);
            if (Palette.HighContrast)
            {
                using var pen = new Pen(Palette.Text, Math.Max(1f, scale));
                e.Graphics.DrawPath(pen, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool lit = e.Item.Selected && e.Item.Enabled;
            e.TextColor = !e.Item.Enabled ? Palette.MutedText : lit ? Palette.HoverText : Palette.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = ScaleOf(e.Item);
            RectangleF box = e.ImageRectangle;
            float size = Math.Min(box.Width, box.Height) * 0.5f;
            var centre = new PointF(box.Left + (box.Width / 2), box.Top + (box.Height / 2));
            PointF[] tick =
            [
                new(centre.X - (size * 0.5f), centre.Y),
                new(centre.X - (size * 0.12f), centre.Y + (size * 0.38f)),
                new(centre.X + (size * 0.55f), centre.Y - (size * 0.4f)),
            ];

            using var pen = new Pen(e.Item.Selected && e.Item.Enabled ? Palette.HoverText : Palette.Text, Math.Max(1.5f, 1.5f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            e.Graphics.DrawLines(pen, tick);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            float scale = ScaleOf(e.Item);
            int y = e.Item.Height / 2;
            using var pen = new Pen(Palette.Border, Math.Max(1f, scale));
            e.Graphics.DrawLine(pen, 12 * scale, y, e.Item.Width - (12 * scale), y);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item is { Selected: true, Enabled: true } ? Palette.HoverText : Palette.MutedText;
            base.OnRenderArrow(e);
        }
    }
}
