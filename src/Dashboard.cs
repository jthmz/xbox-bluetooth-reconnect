using System;
using System.Diagnostics;
using System.Drawing;
using CancellationTokenSource = System.Threading.CancellationTokenSource;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Sample = ControllerTelemetry.Sample;

/// <summary>Live, local view. No input polling while hidden, minimized or repairing.</summary>
internal sealed class Dashboard : Form
{
    const int W = 1056, H = 684;
    const int Ink = 0x202423, Muted = 0x636963, Light = 0xE3E6E0;
    const int Paper = 0xF3F4EF, White = 0xFFFFFF, Orange = 0xFF5B25;
    const int Forest = 0x0A6844, Charcoal = 0x202422;
    static Color C(int rgb, int a = 255) => Color.FromArgb(a, rgb >> 16, (rgb >> 8) & 255, rgb & 255);
    readonly string endpoint;
    // Sample short presses while the tester is visible. The chart uses its own clock.
    readonly Timer clock = new Timer { Interval = 15 };
    readonly ActionButton retry, pair, auto;
    readonly float scale;
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    readonly InputActivity activity = new InputActivity();
    Sample sample => activity.Current;
    long now, nextBattery;
    int version;
    CancellationTokenSource batteryRead;
    string state = "Checking Bluetooth", note = "";
    bool linked, automatic, pairing;
    int? battery;
    Bitmap art, backdrop;
    Sample drawn;
    bool drawnLinked;
    internal bool ReadingBattery => batteryRead != null;

    internal Dashboard(string endpoint, Icon icon, Action onRetry, Action onAuto, Action onPair, float? previewScale = null)
    {
        this.endpoint = endpoint;
        Icon = icon;
        Text = "Xbox Bluetooth Reconnect";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        BackColor = C(Paper);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        scale = previewScale ?? Math.Min(screen.DpiX / 96f, Math.Min((area.Width - 24f) / W, (area.Height - 68f) / H));
        ClientSize = new Size(Px(W), Px(H));
        auto = AddButton("Auto reconnect", 818, 21, 206, 44, 0, onAuto);
        retry = AddButton("Retry connection", 708, 366, 292, 48, 1, onRetry);
        pair = AddButton("Pair again", 708, 424, 292, 44, 2, onPair);
        clock.Tick += (s,e) => Poll();
        VisibleChanged += (s,e) => SetPolling();
        Resize += (s,e) => SetPolling();
        FormClosing += (s,e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };
    }

    int Px(float n) => (int)Math.Round(n * scale);
    ActionButton AddButton(string text, int x, int y, int w, int h, int kind, Action handler)
    {
        var b = new ActionButton(text, kind, scale)
            { Bounds = new Rectangle(Px(x), Px(y), Px(w), Px(h)) };
        b.Click += (s,e) => handler();
        Controls.Add(b);
        return b;
    }

    public void Open()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void SetPolling()
    {
        bool run = Visible && linked && WindowState != FormWindowState.Minimized && !pairing;
        if (run == clock.Enabled) return;
        clock.Enabled = run;
        if (run) Poll();
        else ResetInput();
    }

    public void ResetInput()
    {
        version++;
        batteryRead?.Cancel();
        activity.Reset();
        battery = null;
        nextBattery = 0;
        UpdateDescription();
        Invalidate();
    }

    public void Apply(bool connected, bool enabled, bool repairing, string description, string detail)
    {
        if (linked == connected && automatic == enabled && pairing == repairing &&
            state == description && note == detail) return;
        if (linked != connected || pairing != repairing) ResetInput();
        linked = connected;
        automatic = enabled;
        pairing = repairing;
        state = description;
        note = detail;
        UpdateDescription();
        auto.On = enabled;
        auto.AccessibleName = "Auto reconnect " + (enabled ? "on" : "off");
        auto.Invalidate();
        retry.Enabled = pair.Enabled = auto.Enabled = !pairing;
        SetPolling();
        Invalidate();
    }

    async void RefreshBattery()
    {
        int id = version;
        using var read = new CancellationTokenSource();
        batteryRead = read;
        try
        {
            int? value = await ControllerTelemetry.BatteryAsync(endpoint, read.Token);
            if (id != version || IsDisposed) return;
            battery = value;
            nextBattery = elapsed.ElapsedMilliseconds + (value.HasValue ? 90000 : 20000);
            UpdateDescription();
            Invalidate(new Rectangle(Px(676), Px(88), Px(355), Px(410)));
        }
        finally { batteryRead = null; }
    }

    void Poll()
    {
        if (!clock.Enabled || !linked) return;
        var previous = sample;
        bool recent = activity.Recent(now);
        long second = now / 1000;
        now = elapsed.ElapsedMilliseconds;
        bool chart = activity.Observe(ControllerTelemetry.Read(), now);
        if (!ReadingBattery && now >= nextBattery) RefreshBattery();

        bool source = previous.Online != sample.Online || previous.Multiple != sample.Multiple ||
                      previous.Slot != sample.Slot;
        bool status = source || recent != activity.Recent(now);
        if (status || (activity.Tested && !activity.Recent(now) && now / 1000 != second))
        {
            UpdateDescription();
            Invalidate(new Rectangle(Px(676), Px(88), Px(355), Px(410)));
        }
        if (status || !SamePose(drawn, sample))
            Invalidate(new Rectangle(Px(26), Px(86), Px(636), Px(410)));
        if (chart || source || previous.LT != sample.LT || previous.RT != sample.RT)
            Invalidate(new Rectangle(0, Px(508), Width, Px(154)));
    }

    // Avoid regenerating the entire illustration for subpixel stick jitter.
    static bool SamePose(Sample a, Sample b) => a.Buttons == b.Buttons &&
        Math.Abs(a.LX-b.LX) < .012f && Math.Abs(a.LY-b.LY) < .012f &&
        Math.Abs(a.RX-b.RX) < .012f && Math.Abs(a.RY-b.RY) < .012f &&
        Math.Abs(a.LT-b.LT) < .01f && Math.Abs(a.RT-b.RT) < .01f;

    string Hint()
    {
        if (pairing) return state;
        if (note.Length > 0) return note;
        if (state == "Pairing needed") return "Use Pair again to reconnect this controller.";
        if (state == "Reconnect unavailable") return "Reconnect unavailable. Check Bluetooth in Windows Settings.";
        if (state == "Waiting for Bluetooth") return "Waiting for Bluetooth. Check that the adapter is on.";
        if (!linked && state != "Waiting for controller") return "Checking the Bluetooth connection…";
        if (!linked) return automatic ? "Press Xbox once to wake the controller." : "Auto reconnect is off. Press Xbox, then try Retry connection.";
        if (sample.Multiple) return "Disconnect other gamepads to test one controller.";
        if (!sample.Online) return "Bluetooth is linked. Waiting for Windows to detect a gamepad.";
        if (!activity.Tested) return "Move a stick or tap A to check for fresh input.";
        if (activity.Recent(now)) return "Windows is receiving new input.";
        long seconds = (now - activity.LastChange) / 1000;
        string age = seconds < 60 ? seconds + "s" : seconds < 3600 ? seconds/60 + "m" : seconds/3600 + "h";
        return "Last input " + age + " ago. Move a stick to retest.";
    }

    void UpdateDescription()
    {
        AccessibleDescription = state + ". Game input " + activity.Status(now) +
            ". Battery " + (battery.HasValue ? battery.Value + "%" : "unavailable") + ". " + Hint();
    }

    static GraphicsPath Rounded(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = 2 * r;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Box(Graphics g, int color, float x, float y, float w, float h, float r, int edge = -1)
    {
        using var path = Rounded(x,y,w,h,r);
        using var brush = new SolidBrush(C(color));
        g.FillPath(brush, path);
        if (edge < 0) return;
        using var outline = new Pen(C(edge));
        g.DrawPath(outline, path);
    }

    static void Dot(Graphics g, float x, float y, float radius, int color)
    {
        using var brush = new SolidBrush(C(color));
        g.FillEllipse(brush, x-radius, y-radius, 2*radius, 2*radius);
    }

    static void Line(Graphics g, int color, float width, params float[] xy)
    {
        using var pen = new Pen(C(color), width)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var points = new PointF[xy.Length/2];
        for (int i = 0; i < points.Length; i++) points[i] = new PointF(xy[2*i], xy[2*i+1]);
        g.DrawLines(pen, points);
    }

    static void Label(Graphics g, string title, float x, float y, float size, int color,
                      bool bold = false, bool mono = false, bool right = false)
    {
        using var f = new Font(mono ? "Consolas" : "Segoe UI", size,
            bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(C(color));
        using var fmt = new StringFormat(StringFormat.GenericTypographic)
            { Alignment = right ? StringAlignment.Far : StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(title, f, ink, new PointF(x, y), fmt);
    }

    internal static void DrawMark(Graphics g, float x, float y, float size)
    {
        var context = g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(size/40, size/40);
        Box(g, Orange, 0,0,40,40,12);
        Line(g, Ink, 3.4f, 7,21,12,21,16,11,22,29,26,18,33,18);
        g.Restore(context);
    }

    static void Bluetooth(Graphics g, float x, float y, int color)
    {
        Line(g, color, 1.85f, x-6,y-6, x+6,y+5, x,y+10, x,y-10, x+6,y-5, x-6,y+6);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(scale,scale);
        var clip = e.ClipRectangle;
        if (clip.Top < Px(82))
        {
            DrawMark(g, 30, 22, 42);
            Label(g, "Xbox Reconnect", 86, 24, 26, Ink, true);
            Line(g, 0xD5D9D2, 1, 308, 32, 308, 56);
            Bluetooth(g, 334, 44, Muted);
            Label(g, "Bluetooth", 352, 33, 15, Muted);
        }
        if (clip.Top < Px(496) && clip.Bottom > Px(85))
        {
            if (clip.Left < Px(665)) DrawController(g);
            if (clip.Right > Px(675)) DrawStatus(g);
        }
        if (clip.Bottom > Px(507)) DrawActivity(g);
    }

    // Generate the light field and alignment rings once per window, not per input.
    Bitmap CreateBackdrop()
    {
        var surface = new Bitmap(Px(632), Px(404));
        using var g = Graphics.FromImage(surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(scale, scale);
        using var path = Rounded(0,0,632,404,22);
        using var shade = new LinearGradientBrush(new RectangleF(0,0,632,404),
            C(0xF0F2EB), C(0xDCE2D9), 76f);
        g.FillPath(shade, path);
        g.SetClip(path);
        using var orbit = new Pen(C(0xFFFFFF, 142), 1);
        using var speck = new SolidBrush(C(0x9BAA9D, 122));
        for (int i = 20; i < 625; i += 16)
            for (int j = 84; j < 395; j += 16) g.FillEllipse(speck,i,j,1.5f,1.5f);
        for (int i=0; i<3; i++)
            g.DrawEllipse(orbit, 54-40*i, 84-20*i, 524+80*i, 291+40*i);
        return surface;
    }

    static readonly string[] KeyNames = {
        "↑", "↓", "←", "→", "MENU", "VIEW", "LS", "RS",
        "LB", "RB", "", "", "A", "B", "X", "Y" };

    static void DrawKeys(Graphics g, ushort buttons)
    {
        if (buttons == 0) return;
        var keys = new System.Collections.Generic.List<string>();
        int extra = 0;
        for (int i=15; i>=0; i--)
        {
            if ((buttons & (1<<i)) == 0 || KeyNames[i].Length == 0) continue;
            if (keys.Count == 3) { extra++; continue; }
            keys.Add(KeyNames[i]);
        }
        if (extra > 0) keys.Add("+" + extra);
        int WidthOf(string key) => key.Length > 2 ? 50 : 31;
        float x = 347;
        foreach (var key in keys) x -= (WidthOf(key) + 6) / 2f;
        foreach (var key in keys)
        {
            int width = WidthOf(key);
            Box(g, Charcoal, x, 413, width, 25, 8);
            Label(g, key, x + width/2f - 3.85f * key.Length, 417, 14, White, true, true);
            x += width + 6;
        }
    }

    void DrawController(Graphics g)
    {
        backdrop ??= CreateBackdrop();
        g.DrawImage(backdrop,28,88,632,404);
        Label(g, "Xbox Wireless Controller", 54, 111, 21, Ink, true);
        bool live = activity.Recent(now);
        int tone = live ? Forest : linked ? Ink : Muted;
        Box(g, live ? 0xD0EBDA : 0xF8F9F6, 508, 109, 126, 32, 16);
        Dot(g, 527, 125, 8, live ? 0xB1DEC6 : 0xE6E9E4);
        Dot(g, 527, 125, 4, tone);
        Label(g, live ? "Input live" : pairing ? "Pairing" : linked ? "Linked" : "Offline", 542, 115, 14, tone, true);
        if (art == null || linked != drawnLinked || !SamePose(drawn, sample))
        {
            if (art == null) art = new Bitmap(Px(528), Px(330));
            using var ag = Graphics.FromImage(art);
            ag.Clear(Color.Transparent);
            ControllerArt.Draw(ag, new RectangleF(0,0,art.Width,art.Height), linked, sample.Buttons,
                sample.LX, sample.LY, sample.RX, sample.RY, sample.LT, sample.RT);
            drawn = sample;
            drawnLinked = linked;
        }
        g.DrawImage(art,80,145,528,330);
        DrawKeys(g, sample.Buttons);
    }

    void DrawStatus(Graphics g)
    {
        Box(g, White, 678,88,350,404,22,Light);
        Label(g, "Connection", 706, 110, 22, Ink, true);
        int y = 168;
        for (int i=0; i<3; i++,y+=55)
        {
            int col = Ink;
            string caption, value;
            if (i==0)
            {
                caption = "Bluetooth";
                value = linked ? "Linked" : (pairing ? "Pairing" : "Offline");
                col = linked ? Forest : Muted;
                Bluetooth(g,718,y+10,Muted);
            }
            else if (i==1)
            {
                caption = "Game input";
                value = activity.Status(now);
                col = activity.Recent(now) ? Forest : Ink;
                Line(g, Muted, 1.9f, 708,234,712,234,716,225,721,241,724,232,728,232);
            }
            else
            {
                caption = "Battery";
                value = battery.HasValue ? battery.Value + "%" : "—";
                Box(g,White,708,282,18,11,2,Muted);
                Line(g,Muted,1.6f,728,286,728,289);
                if (battery > 5) Box(g, battery < 20 ? Orange : Muted,710,284,14*battery.Value/100f,7,0.6f);
            }
            Label(g, caption, 740,y-1,16,Ink);
            Label(g, value, 1000,y-1,16,col,true,false,true);
            if (i<2) Line(g, Light, 1, 708,y+37,1000,y+37);
        }
        string hint = Hint();
        using var font = new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
        using var brush = new SolidBrush(C(Muted));
        g.DrawString(hint, font, brush, new RectangleF(706,312,299,46));
    }

    void DrawActivity(Graphics g)
    {
        Box(g,Charcoal,28,510,1000,148,22);
        Label(g,"Input activity",54,530,18,White,true);
        Label(g,"LAST 10 S",630,534,13,0xC8CFC8,false,true,true);
        Line(g,0x434743,1,660,534,660,634);
        for(int i=0; i<=10; i++)
        {
            float x = 56+i*57.4f;
            Line(g,0x353A36,1,x,570,x,632);
        }
        for(int j=0; j<3; j++)
            Line(g,0x3C403D,1,56,570+j*31,630,570+j*31);
        using var stroke = new Pen(C(Orange),2.5f) { LineJoin = LineJoin.Round };
        var trace = activity.Trace;
        var points = new PointF[trace.Length];
        for(int i=0;i<points.Length;i++)
            points[i]=new PointF(56+574f*i/(points.Length-1),632-61*trace[i]);
        using var path = new GraphicsPath();
        path.AddLines(points);
        path.AddLine(630,633,56,633);
        path.CloseFigure();
        using var fade = new LinearGradientBrush(new RectangleF(56,569,574,66),C(Orange,105),C(Orange,5),90);
        g.FillPath(fade,path);
        g.DrawLines(stroke,points);
        float endY = points[points.Length-1].Y;
        if (activity.Recent(now)) Dot(g,630,endY,7,0x6E3B28);
        Dot(g,630,endY,3.5f,Orange);
        for(int i=0;i<2;i++)
        {
            float trigger = i==0 ? sample.LT : sample.RT;
            float y = 532 + 56*i;
            Label(g, i==0?"Left trigger":"Right trigger",688,y,15,White,true);
            Label(g, sample.Online ? Math.Round(100*trigger)+"%" : "—",999,y,15,0xF4F5F2,false,true,true);
            Box(g,0x434844,688,y+29,311,7,3.5f);
            if(trigger>0) Box(g,Orange,688,y+29,Math.Max(7f,311*trigger),7,3.5f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { clock.Dispose(); batteryRead?.Cancel(); art?.Dispose(); backdrop?.Dispose(); }
        base.Dispose(disposing);
    }

    sealed class ActionButton : Button
    {
        readonly int kind;
        readonly float scale;
        bool over;
        public bool On;
        public ActionButton(string text, int kind, float scale)
        {
            this.kind = kind;
            this.scale = scale;
            Text = text;
            AccessibleName = text;
            BackColor = C(kind==0?Paper:White);
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale,scale);
            float w=Width/scale, h=Height/scale;
            var color = Enabled ? Ink : Muted;
            if (kind==0)
            {
                Label(g, Text, w-64,11,16,color,true,false,true);
                Box(g, On ? Orange : 0xB8BEB7, w-50,9,48,26,13);
                Dot(g, On ? w-15 : w-37,22,10,White);
            }
            else if(kind==1)
            {
                Box(g,!Enabled ? Light : over ? 0xFF784D : Orange,0,0,w-1,h-1,12);
                using var p = new Pen(C(color),2);
                g.DrawArc(p,67,15,16,16,0,300);
                Line(g,color,1.8f,79,11,80,17,74,17);
                Label(g,Text,94,12,16,color,true);
            }
            else
            {
                Box(g,over && Enabled ? Paper : White,0.7f,0.7f,w-1.5f,h-1.5f,11,0xD9DDD6);
                Bluetooth(g,98,22,color);
                Label(g,Text,118,11,16,color,true);
            }
            if(Focused && ShowFocusCues)
            {
                using var focus = new Pen(C(Ink)) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(focus,4,4,w-9,h-9);
            }
        }
    }
}
