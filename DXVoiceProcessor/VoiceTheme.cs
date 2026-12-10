// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.


using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DXVoiceProcessor
{
    internal static class VoiceTheme
    {
        public static readonly Color WindowBackground = Color.FromArgb(243, 243, 243);
        public static readonly Color Surface = Color.White;
        public static readonly Color SurfaceAlt = Color.FromArgb(249, 249, 249);
        public static readonly Color Border = Color.FromArgb(229, 229, 229);
        public static readonly Color BorderStrong = Color.FromArgb(203, 203, 203);
        public static readonly Color TextPrimary = Color.FromArgb(32, 32, 32);
        public static readonly Color TextSecondary = Color.FromArgb(96, 96, 96);
        public static readonly Color Accent = Color.FromArgb(0, 103, 192);
        public static readonly Color AccentHover = Color.FromArgb(32, 122, 205);
        public static readonly Color AccentPressed = Color.FromArgb(0, 84, 158);
        public static readonly Color AccentSoft = Color.FromArgb(230, 241, 251);
        public static readonly Color DisabledText = Color.FromArgb(160, 160, 160);
        public static readonly Color Ok = Color.FromArgb(22, 122, 58);
        public static readonly Color Warning = Color.FromArgb(157, 93, 0);
        public static readonly Color Danger = Color.FromArgb(196, 43, 28);
        public static readonly Font Ui = new Font("Segoe UI", 9F);
        public static readonly Font UiBold = new Font("Segoe UI Semibold", 9F);
        public static readonly Font Title = new Font("Segoe UI Semibold", 12.5F);
        public static readonly Font Small = new Font("Segoe UI", 8.25F);

        public static void PaintSurface(
            Graphics graphics, Rectangle bounds, int radius, Color fill, Color border)
        {
            SmoothingMode previous = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rectangle = new Rectangle(
                bounds.X, bounds.Y,
                Math.Max(1, bounds.Width - 1),
                Math.Max(1, bounds.Height - 1));
            using (GraphicsPath path = RoundedRect(rectangle, radius))
            {
                using (var brush = new SolidBrush(fill))
                    graphics.FillPath(brush, path);
                if (border != Color.Transparent)
                {
                    using (var pen = new Pen(border))
                        graphics.DrawPath(pen, path);
                }
            }
            graphics.SmoothingMode = previous;
        }

        public static void DrawCenteredText(
            Graphics graphics, string text, Font font, Rectangle bounds, Color color)
        {
            TextRenderer.DrawText(
                graphics, text, font, bounds, color,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0 || bounds.Width < 2 || bounds.Height < 2)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }

            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height) - 1);
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class VoiceCardPanel : Panel
    {
        public VoiceCardPanel()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            BackColor = VoiceTheme.WindowBackground;
            Padding = new Padding(10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            VoiceTheme.PaintSurface(
                e.Graphics, ClientRectangle, 6, VoiceTheme.Surface, VoiceTheme.Border);
        }
    }

    internal sealed class VoiceStripPanel : Panel
    {
        public bool TopBorder { get; set; }
        public bool BottomBorder { get; set; }

        public VoiceStripPanel()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            BackColor = VoiceTheme.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(VoiceTheme.Border))
            {
                if (TopBorder)
                    e.Graphics.DrawLine(pen, 0, 0, Width, 0);
                if (BottomBorder)
                    e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }
        }
    }

    internal sealed class VoiceRoundButton : Button
    {
        private bool hovered;
        private bool pressed;
        private Color accentColor = VoiceTheme.Accent;

        public bool Accent { get; set; }

        public Color AccentColor
        {
            get { return accentColor; }
            set
            {
                accentColor = value;
                Invalidate();
            }
        }

        public VoiceRoundButton()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.StandardClick |
                ControlStyles.Selectable |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            Height = 34;
            Font = VoiceTheme.Ui;
            ForeColor = VoiceTheme.TextPrimary;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color fill;
            Color border;
            Color text;
            if (!Enabled)
            {
                fill = VoiceTheme.SurfaceAlt;
                border = VoiceTheme.Border;
                text = VoiceTheme.DisabledText;
            }
            else if (Accent)
            {
                fill = pressed
                    ? accentColor == VoiceTheme.Accent ? VoiceTheme.AccentPressed : Darken(accentColor)
                    : hovered
                        ? accentColor == VoiceTheme.Accent ? VoiceTheme.AccentHover : Lighten(accentColor)
                        : accentColor;
                border = fill;
                text = Color.White;
            }
            else
            {
                fill = pressed ? Color.FromArgb(235, 235, 235) :
                    hovered ? Color.FromArgb(246, 246, 246) : VoiceTheme.Surface;
                border = VoiceTheme.BorderStrong;
                text = VoiceTheme.TextPrimary;
            }

            VoiceTheme.PaintSurface(e.Graphics, ClientRectangle, 5, fill, border);
            VoiceTheme.DrawCenteredText(
                e.Graphics, Text, Font, new Rectangle(8, 0, Math.Max(0, Width - 16), Height), text);

            if (Focused && ShowFocusCues)
            {
                var focus = new Rectangle(4, 4, Width - 9, Height - 9);
                using (var pen = new Pen(text))
                {
                    pen.DashStyle = DashStyle.Dot;
                    e.Graphics.DrawRectangle(pen, focus);
                }
            }
        }

        private static Color Lighten(Color color)
        {
            return Color.FromArgb(
                (color.R + 255) / 2,
                (color.G + 255) / 2,
                (color.B + 255) / 2);
        }

        private static Color Darken(Color color)
        {
            return Color.FromArgb(color.R * 3 / 4, color.G * 3 / 4, color.B * 3 / 4);
        }
    }

    internal sealed class VoiceTriangleButton : Control
    {
        private bool hovered;
        private bool pressed;
        private bool pointsRight;

        public bool PointsRight
        {
            get { return pointsRight; }
            set
            {
                pointsRight = value;
                Invalidate();
            }
        }

        public VoiceTriangleButton()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.Selectable |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool click = pressed && e.Button == MouseButtons.Left &&
                ClientRectangle.Contains(e.Location);
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
            if (click)
                OnClick(EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = pressed ? VoiceTheme.AccentPressed :
                hovered ? VoiceTheme.AccentHover : VoiceTheme.Accent;
            Point[] points = pointsRight
                ? new[]
                {
                    new Point(Width - 3, Height / 2),
                    new Point(5, 3),
                    new Point(5, Height - 4)
                }
                : new[]
                {
                    new Point(3, Height / 2),
                    new Point(Width - 5, 3),
                    new Point(Width - 5, Height - 4)
                };
            using (var brush = new SolidBrush(fill))
                e.Graphics.FillPolygon(brush, points);
            if (Focused && ShowFocusCues)
            {
                using (var pen = new Pen(VoiceTheme.TextPrimary))
                    e.Graphics.DrawRectangle(pen, 2, 2, Width - 5, Height - 5);
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                OnClick(EventArgs.Empty);
        }
    }
}
