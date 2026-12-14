using System;
using System.Drawing;
using System.Drawing.Drawing2D;

/// <summary>A vector controller in an 800 by 500 design space. Input uses XInput's axis directions.</summary>
internal static class ControllerArt
{
    private const int Accent = 0xFF5B25;
    private const int White = 0xFFFFFF;

    private static Color Ink(int rgb, int alpha = 255) =>
        Color.FromArgb(alpha, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    private static RectangleF Disc(float x, float y, float r) => new RectangleF(x - r, y - r, 2 * r, 2 * r);

    private static void Dot(Graphics g, float x, float y, float r, int rgb, int alpha = 255)
    {
        using var fill = new SolidBrush(Ink(rgb, alpha));
        g.FillEllipse(fill, Disc(x, y, r));
    }

    private static void Dome(Graphics g, float x, float y, float r, int first, int last, float angle = 80)
    {
        var rect = Disc(x, y, r);
        using var fill = new LinearGradientBrush(rect, Ink(first), Ink(last), angle);
        g.FillEllipse(fill, rect);
    }

    private static void Line(Graphics g, int rgb, float width, float x1, float y1, float x2, float y2, int alpha = 255)
    {
        using var pen = new Pen(Ink(rgb, alpha), width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, x1, y1, x2, y2);
    }

    private static void Arc(Graphics g, float x, float y, float r, int rgb, float width,
                            float start = 0, float sweep = 360, int alpha = 255)
    {
        using var pen = new Pen(Ink(rgb, alpha), width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, Disc(x, y, r), start, sweep);
    }

    private static void Light(Graphics g, float x, float y, float rx, float ry, int rgb, int intensity)
    {
        using var shape = new GraphicsPath();
        shape.AddEllipse(x - rx, y - ry, rx * 2, ry * 2);
        using var fill = new PathGradientBrush(shape)
        {
            CenterColor = Ink(rgb, intensity),
            SurroundColors = new[] { Ink(rgb, 0) },
            Blend = new Blend(4)
            {
                Positions = new[] { 0f, .25f, .6f, 1f },
                Factors = new[] { 0f, .10f, .55f, 1f }
            }
        };
        g.FillPath(fill, shape);
    }

    private static void Face(Graphics g, GraphicsPath shape, int top, int bottom, float angle,
                             int outline = 0, float weight = 0)
    {
        using var fill = new LinearGradientBrush(shape.GetBounds(), Ink(top), Ink(bottom), angle);
        g.FillPath(fill, shape);
        if (weight <= 0) return;
        using var pen = new Pen(Ink(outline), weight) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, shape);
    }

    private static void Shoulder(Graphics g, float trigger, bool bumper)
    {
        // The trigger moves into the shell. The bumper is a separate, shallow rocker.
        var saved = g.Save();
        g.TranslateTransform(0, 10 * trigger);
        using var key = new GraphicsPath();
        key.AddBezier(121, 80, 136, 30, 155, 15, 194, 12);
        key.AddBezier(194, 12, 237, 8, 253, 11, 260, 25);
        key.AddLine(260, 25, 270, 60);
        key.CloseFigure();
        Face(g, key, trigger > .04f ? Accent : 0x4E5255, 0x101114, 68, 0x151619, 2);
        using var lip = new Pen(Ink(White, 105), 2);
        g.DrawBezier(lip, 146, 37, 163, 16, 202, 11, 235, 14);
        g.Restore(saved);

        using var shoulder = new GraphicsPath();
        shoulder.AddBezier(106, 115, 113, 77, 135, 47, 171, 40);
        shoulder.AddBezier(171, 40, 222, 27, 262, 27, 310, 46);
        shoulder.AddLine(310, 46, 323, 76);
        shoulder.CloseFigure();
        Face(g, shoulder, bumper ? 0xFF9560 : 0x636668, bumper ? Accent : 0x0B0C0F, 89, 0x0D0D10, 2);
        g.DrawBezier(lip, 132, 64, 165, 34, 245, 24, 304, 48);
    }

    private static GraphicsPath Shell()
    {
        var shape = new GraphicsPath();
        shape.AddBezier(400, 56, 305, 56, 234, 26, 170, 49);
        shape.AddBezier(170, 49, 108, 68, 90, 113, 71, 175);
        shape.AddBezier(71, 175, 41, 271, 7, 427, 39, 461);
        shape.AddBezier(39, 461, 82, 512, 149, 396, 199, 364);
        shape.AddBezier(199, 364, 225, 347, 251, 338, 285, 343);
        shape.AddBezier(285, 343, 365, 355, 435, 355, 515, 343);
        shape.AddBezier(515, 343, 549, 338, 575, 347, 601, 364);
        shape.AddBezier(601, 364, 651, 396, 718, 512, 761, 461);
        shape.AddBezier(761, 461, 793, 427, 759, 271, 729, 175);
        shape.AddBezier(729, 175, 710, 113, 692, 68, 630, 49);
        shape.AddBezier(630, 49, 566, 26, 495, 56, 400, 56);
        shape.CloseFigure();
        return shape;
    }

    private static void Grip(Graphics g)
    {
        using var side = new GraphicsPath();
        side.AddBezier(164, 43, 67, 97, 53, 449, 111, 465);
        side.AddLine(111, 465, 16, 500);
        side.AddLine(16, 500, 10, 30);
        side.CloseFigure();
        Face(g, side, 0x2E3237, 0x0A0B0D, 32);
        Light(g, 62, 287, 32, 218, 0xB4C3CA, 42);
        using var seam = new Pen(Ink(0x0A0B0D, 196), 2.5f);
        g.DrawBezier(seam, 164, 43, 67, 97, 53, 449, 111, 465);
        using var shine = new Pen(Ink(White, 42), 1.8f);
        g.DrawBezier(shine, 165, 46, 70, 100, 56, 449, 112, 464);
        g.DrawBezier(shine, 90, 136, 60, 214, 26, 355, 34, 420);
    }

    private static void Body(Graphics g)
    {
        using var shell = Shell();
        Face(g, shell, 0x41454A, 0x131519, 75);
        var before = g.Save();
        g.SetClip(shell, CombineMode.Intersect);
        Light(g, 206, 52, 356, 260, 0xC1CDDB, 58);
        Light(g, 606, 68, 250, 227, 0xBCC2CC, 39);
        Light(g, 413, 384, 346, 164, 0, 120);
        Light(g, 71, 467, 163, 224, 0, 128);
        Light(g, 729, 467, 163, 224, 0, 149);
        Grip(g);
        var flip = g.Save();
        g.TranslateTransform(800, 0);
        g.ScaleTransform(-1, 1);
        Grip(g);
        g.Restore(flip);
        // Recessed central spine, sweeping down around the link button.
        using var spine = new GraphicsPath();
        spine.AddBezier(296, 46, 348, 58, 352, 133, 400, 133);
        spine.AddBezier(400, 133, 448, 133, 452, 58, 504, 46);
        spine.CloseFigure();
        Face(g, spine, 0x17191B, 0x34383D, 95, 0x17181B, 1.5f);
        using var edge = new LinearGradientBrush(shell.GetBounds(), Ink(White, 90), Ink(0, 214), 86);
        using var contour = new Pen(edge, 8);
        g.DrawPath(contour, shell);
        g.Restore(before);
        using var rim = new Pen(Ink(0x0E1013), 2);
        g.DrawPath(rim, shell);
    }

    private static void Stick(Graphics g, float x, float y, float dx, float dy, bool down)
    {
        float length = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
        dx /= length;
        dy /= length;
        Light(g, x, y + 8, 80, 78, 0, 160);
        Dome(g, x, y, 64, 0x17191C, 0x626569);
        Dot(g, x, y, 61.5f, 0x0C0D10);
        Dome(g, x, y + 1, 57, 0x090A0C, 0x303336);
        if (dx * dx + dy * dy > .05f)
            Arc(g, x, y, 60, Accent, 3.4f, (float)Math.Atan2(-dy, dx) * 57.29578f - 26, 52);
        x += 14 * dx;
        y -= 14 * dy;
        Light(g, x + 1, y + 9, 63, 63, 0, 241);
        Dot(g, x, y + 4, 45, 0x090B0C);
        y += down ? 2 : -3;
        Dome(g, x, y, 45.5f, 0x55595D, 0x111215);
        Dome(g, x, y - 1, 43, 0x3F4247, 0x1C1E20);
        // Small teeth catch the light along the rubber edge.
        using var notch = new Pen(Ink(0, 148), 1.4f);
        using var glint = new Pen(Ink(White, 56), 1.15f);
        for (int i = 0; i < 66; ++i)
        {
            double theta = i * Math.PI / 33;
            float a = (float)Math.Cos(theta), b = (float)Math.Sin(theta);
            g.DrawLine(notch, x + 37 * a, y + 37 * b, x + 42 * a, y + 42 * b);
            g.DrawLine(glint, x + 37 * a - b, y + 37 * b + a, x + 42 * a - b, y + 42 * b + a);
        }
        Dome(g, x, y, 34, 0x101214, 0x424548);
        Dome(g, x, y, 31.5f, 0x191B1F, 0x303338);
        Arc(g, x, y, 32, 0x090A0C, 1.8f, 195, 142, 150);
        if (down) Arc(g, x, y, 44, Accent, 3.5f);
    }

    private static void Cross(Graphics g, float x, float y, ushort buttons)
    {
        Light(g, x, y + 6, 74, 73, 0, 147);
        Dome(g, x, y, 59, 0x141619, 0x51555A);
        Dot(g, x, y, 56, 0x08090B);
        var before = g.Save();
        g.TranslateTransform(x, y);
        using var rim = new GraphicsPath();
        rim.AddPolygon(new PointF[] { new PointF(-20, -51), new PointF(20, -51), new PointF(51, -20),
            new PointF(51, 20), new PointF(20, 51), new PointF(-20, 51), new PointF(-51, 20), new PointF(-51, -20) });
        Face(g, rim, 0x6D7075, 0x212326, 72, 0x111316, 2);
        g.TranslateTransform(0, -3);
        int[] masks = { 1, 8, 2, 4 };
        int[] shades = { 0x44474B, 0x4A4D51, 0x5F6265, 0x575A5D };
        using var key = new GraphicsPath();
        key.AddPolygon(new PointF[] { new PointF(-17, -49), new PointF(17, -49), new PointF(15, -15), new PointF(-15, -15) });
        for (int i = 0; i < 4; i++)
        {
            bool down = (buttons & masks[i]) != 0;
            Face(g, key, down ? Accent : shades[i], down ? 0xCC3C12 : 0x2B2E31, 90, 0x222428, .9f);
            Line(g, down ? 0xFFEAE2 : 0x111316, 3.5f, 0, -40, 0, -31);
            Line(g, White, 1.5f, -15, -48, 15, -48, i == 0 ? 90 : 33);
            g.RotateTransform(90);
        }
        using var inset = new SolidBrush(Ink(0x2B2E31));
        g.FillRectangle(inset, -15, -15, 30, 30);
        g.Restore(before);
    }

    private static void Button(Graphics g, float x, float y, string text, int tint, bool down, Font font)
    {
        Light(g, x + 1, y + 7, 36, 36, 0, 163);
        Dome(g, x, y, 26, 0x111315, 0x63676B);
        Dot(g, x, y, 24.5f, 0x08090A);
        y -= down ? 0 : 2;
        Dome(g, x, y, 21.7f, down ? 0xFF995C : 0x414347, down ? Accent : 0x090B0D, 80);
        Arc(g, x, y, 19.8f, White, 1.5f, 207, 89, 135);
        Arc(g, x, y, 19.8f, White, 1.3f, 60, 60, 42);
        using var label = new SolidBrush(Ink(down ? White : tint));
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, font, label, new PointF(x, y - .25f), format);
    }

    private static void Controls(Graphics g, bool connected, ushort buttons)
    {
        Dome(g, 400, 94, 32, 0x101113, 0x494D53);
        Dot(g, 400, 94, 30, 0x0D0E10);
        Dome(g, 400, 92, 26, 0x494D52, 0x131417);
        if (connected) Light(g, 400, 92, 28, 28, White, 67);
        int color = connected ? White : 0x888D93;
        Arc(g, 400, 92, 13.8f, color, 3.8f, -55, 290);
        Line(g, color, 3.8f, 400, 76, 400, 91);
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 345 : 455;
            bool down = (buttons & (i == 0 ? 0x20 : 0x10)) != 0;
            Dome(g, x, 166, 19, 0x131416, 0x65676B);
            Dot(g, x, 166, 17.8f, 0x0C0D0F);
            Dome(g, x, 164.5f, 15.7f, down ? 0xFF955F : 0x4B4E52, down ? Accent : 0x15171A);
        }
        using var pen = new Pen(Ink(0xD2D5D8), 2);
        g.DrawRectangle(pen, 342, 163, 9, 7);
        g.DrawLines(pen, new[] { new PointF(340, 166), new PointF(338, 166), new PointF(338, 159),
            new PointF(347, 159), new PointF(347, 161) });
        for (int k = -1; k <= 1; k++) Line(g, 0xD2D5D8, 1.9f, 448, 164 + k * 4, 462, 164 + k * 4);
        using var share = new GraphicsPath();
        share.AddArc(378, 204, 26, 26, 90, 180);
        share.AddArc(396, 204, 26, 26, -90, 180);
        share.CloseFigure();
        Face(g, share, 0x484B50, 0x17181A, 90, 0x101215, 2);
        g.DrawLines(pen, new[] { new PointF(393, 217), new PointF(393, 222), new PointF(407, 222), new PointF(407, 217) });
        Line(g, 0xD2D5D8, 2, 400, 210, 400, 218);
        g.DrawLines(pen, new[] { new PointF(396, 214), new PointF(400, 210), new PointF(404, 214) });
    }

    public static void Draw(Graphics g, RectangleF bounds, bool connected, ushort buttons,
                            float lx, float ly, float rx, float ry, float lt, float rt)
    {
        float scale = Math.Min(bounds.Width / 800f, bounds.Height / 500f);
        if (scale <= 0) return;
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X + (bounds.Width - 800 * scale) / 2, bounds.Y + (bounds.Height - 500 * scale) / 2);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Light(g, 400, 399, 397, 93, 0x202225, 45);
            Light(g, 103, 459, 101, 37, 0x171A1C, 105);
            Light(g, 697, 459, 101, 37, 0x171A1C, 105);
            Shoulder(g, lt, (buttons & 0x100) != 0);
            var flip = g.Save();
            g.TranslateTransform(800, 0);
            g.ScaleTransform(-1, 1);
            Shoulder(g, rt, (buttons & 0x200) != 0);
            g.Restore(flip);
            Body(g);
            Controls(g, connected, buttons);
            Cross(g, 297, 271, buttons);
            Stick(g, 191, 162, lx, ly, (buttons & 0x40) != 0);
            Stick(g, 503, 271, rx, ry, (buttons & 0x80) != 0);
            using var letters = new Font("Segoe UI", 30, FontStyle.Bold, GraphicsUnit.Pixel);
            Button(g, 609, 106, "Y", 0xFFCC40, (buttons & 0x8000) != 0, letters);
            Button(g, 553, 162, "X", 0x49AEFF, (buttons & 0x4000) != 0, letters);
            Button(g, 665, 162, "B", 0xFF5B53, (buttons & 0x2000) != 0, letters);
            Button(g, 609, 218, "A", 0x89DF4B, (buttons & 0x1000) != 0, letters);
        }
        finally { g.Restore(state); }
    }
}
