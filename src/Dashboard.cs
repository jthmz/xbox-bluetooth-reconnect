using System;
using System.Drawing;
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
    const int Forest = 0x13764D, Charcoal = 0x202422;
    static Color C(int rgb, int a = 255) => Color.FromArgb(a, rgb >> 16, (rgb >> 8) & 255, rgb & 255);
    readonly string endpoint;
    readonly Timer clock = new Timer { Interval = 40 };
    readonly ActionButton retry, pair, auto;
    readonly float scale;
    readonly float[] trace = new float[128];
    int ticks, version, activeSamples;
    DateTime lastAction, nextBattery;
    string state = "Checking Bluetooth", note = "";
    bool linked, automatic, pairing;
    int? battery;
    Sample sample;
    Bitmap art;
    Sample drawn;
    bool drawnLinked;
    internal bool ReadingBattery { get; private set; }

    internal Dashboard(string endpoint, Icon icon, Action onRetry, Action onAuto, Action onPair)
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
        scale = Math.Min(screen.DpiX / 96f, Math.Min((area.Width - 24f) / W, (area.Height - 68f) / H));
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
        bool run = Visible && WindowState != FormWindowState.Minimized && !pairing;
        if (run == clock.Enabled) return;
        clock.Enabled = run;
        if (run) { ticks = 0; Poll(); }
        else ResetInput();
    }

    public void ResetInput()
    {
        version++;
        sample = default;
        battery = null;
        nextBattery = lastAction = DateTime.MinValue;
        Array.Clear(trace, 0, trace.Length);
        activeSamples = 0;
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
        AccessibleDescription = description + ". " + detail;
        note = detail;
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
        ReadingBattery = true;
        try
        {
            int? value = await ControllerTelemetry.BatteryAsync(endpoint);
            if (id != version || IsDisposed) return;
            battery = value;
            nextBattery = DateTime.UtcNow.AddSeconds(value.HasValue ? 90 : 20);
            Invalidate();
        }
        finally { ReadingBattery = false; }
    }

    void Poll()
    {
        if (!clock.Enabled) return;
        var now = DateTime.UtcNow;
        // A connected Bluetooth endpoint and a responding XInput slot are separate signals.
        var current = linked ? ControllerTelemetry.Read() : default;
        bool changed = current.Online != sample.Online || current.Multiple != sample.Multiple ||
                       current.Packet != sample.Packet;
        if (changed && current.HasInput) lastAction = now;
        if (changed && !current.Online) lastAction = DateTime.MinValue;
        sample = current;
        if (linked && !ReadingBattery && now >= nextBattery) RefreshBattery();
        if (changed) Invalidate();
        if (++ticks % 2 == 0)
        {
            float amp = Math.Max(Math.Max(Math.Abs(sample.LX), Math.Abs(sample.LY)),
                                 Math.Max(Math.Abs(sample.RX), Math.Abs(sample.RY)));
            amp = Math.Max(amp, Math.Max(sample.LT, sample.RT));
            if (sample.Buttons != 0) amp = 1;
            if (sample.HasInput) activeSamples = trace.Length + 1;
            if (activeSamples > 0)
            {
                activeSamples--;
                Array.Copy(trace, 1, trace, 0, trace.Length - 1);
                trace[trace.Length - 1] = sample.HasInput ? amp : 0;
                Invalidate(new Rectangle(0, Px(500), Width, Px(184)));
            }
        }
        if (ticks % 25 == 0) Invalidate(new Rectangle(Px(675), Px(88), Px(355), Px(410)));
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
        DrawMark(g, 30, 22, 42);
        Label(g, "Xbox Reconnect", 86, 24, 26, Ink, true);
        Line(g, 0xD5D9D2, 1, 308, 32, 308, 56);
        Label(g, "Bluetooth", 327, 33, 15, Muted);
        DrawController(g);
        DrawStatus(g);
        DrawActivity(g);
    }

    void DrawController(Graphics g)
    {
        Box(g,0xE8EBE4,28,88,632,404,22,0xDFE3DC);
        using var speck = new SolidBrush(C(0xC8CFC3));
        for (int i = 48; i < 650; i += 16)
            for (int j = 172; j < 478; j += 16) g.FillEllipse(speck,i,j,1.45f,1.45f);
        Label(g, "Xbox Wireless Controller", 54, 111, 21, Ink, true);
        Box(g, linked ? 0xD5EBDD : 0xF6F7F3, 508, 109, 126, 32, 16);
        Dot(g, 527, 125, 4, linked ? Forest : Muted);
        Label(g, linked ? "Connected" : "Offline", 539, 115, 14, linked ? Forest : Muted, true);
        if (art == null || linked != drawnLinked || drawn.Buttons != sample.Buttons ||
            drawn.LX != sample.LX || drawn.LY != sample.LY || drawn.RX != sample.RX ||
            drawn.RY != sample.RY || drawn.LT != sample.LT || drawn.RT != sample.RT)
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
                bool recent = DateTime.UtcNow.Subtract(lastAction).TotalSeconds < 3;
                value = sample.Multiple ? "Multiple pads" : !sample.Online ? "Unavailable" :
                    recent ? "Responding" : lastAction == DateTime.MinValue ? "Untested" : "Idle";
                col = recent ? Forest : Ink;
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
        string hint = pairing ? state : note.Length > 0 ? note :
            state == "Pairing needed" ? "Use Pair again to reconnect this controller." :
            !linked ? "Press Xbox once to wake the controller." :
            sample.Multiple ? "Disconnect other gamepads to test input." :
            lastAction == DateTime.MinValue ? "Move a stick or tap a button to test." :
            "Input detected on this connection.";
        using var font = new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
        using var brush = new SolidBrush(C(Muted));
        g.DrawString(hint, font, brush, new RectangleF(706,312,299,46));
    }

    void DrawActivity(Graphics g)
    {
        Box(g,Charcoal,28,510,1000,148,22);
        Label(g,"Input activity",54,530,18,White,true);
        Label(g,"10 SEC",630,535,13,0xB6BCB5,false,true,true);
        Line(g,0x434743,1,660,534,660,634);
        for(int i=0; i<=10; i++)
        {
            float x = 56+i*57.4f;
            Line(g,0x353A36,1,x,570,x,632);
        }
        for(int j=0; j<3; j++)
            Line(g,0x3C403D,1,56,570+j*31,630,570+j*31);
        using var stroke = new Pen(C(Orange),2.5f) { LineJoin = LineJoin.Round };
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
        Dot(g,630,points[points.Length-1].Y,3.5f,Orange);
        for(int i=0;i<2;i++)
        {
            float trigger = i==0 ? sample.LT : sample.RT;
            float y = 532 + 56*i;
            Label(g, i==0?"Left trigger":"Right trigger",688,y,15,White,true);
            Label(g, Math.Round(100*trigger)+"%",999,y,15,0xCFD4CE,false,true,true);
            Box(g,0x434844,688,y+29,311,7,3.5f);
            if(trigger>0) Box(g,Orange,688,y+29,Math.Max(7f,311*trigger),7,3.5f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { clock.Dispose(); art?.Dispose(); }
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
