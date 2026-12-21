using System;
using Sample = ControllerTelemetry.Sample;

/// <summary>
/// XInput can keep reporting the last packet even when the radio has gone away.
/// The diagram shows that snapshot. Only fresh, deliberate changes count as activity.
/// All times come from a monotonic clock, never from the number of timer callbacks.
/// </summary>
internal sealed class InputActivity
{
    internal const int WindowMs = 10000;
    internal const int BinMs = 100;
    internal readonly float[] Trace = new float[WindowMs / BinMs];
    internal Sample Current { get; private set; }
    internal long LastChange { get; private set; } = -1;
    internal bool Tested => LastChange >= 0;
    internal bool Recent(long ms) => Tested && ms - LastChange < 3000;
    internal string Status(long ms) => Current.Multiple ? "Multiple pads" :
        !Current.Online ? "Unavailable" : !Tested ? "Untested" : Recent(ms) ? "Responding" : "Idle";

    Sample anchor;
    long bin;
    int remaining;

    internal void Reset()
    {
        anchor = Current = default;
        LastChange = -1;
        remaining = 0;
        Array.Clear(Trace, 0, Trace.Length);
    }

    // Compare with the last meaningful movement so gradual stick travel accumulates.
    static bool Moved(float x, float y, float prevX, float prevY, float dead)
    {
        if (x*x + y*y <= dead*dead && prevX*prevX + prevY*prevY <= dead*dead) return false;
        float dx = x - prevX, dy = y - prevY;
        return dx*dx + dy*dy >= .04f * .04f;
    }

    static bool Trigger(float value, float previous) =>
        Math.Max(value, previous) > 30f/255 && Math.Abs(value - previous) >= .025f;

    static bool Deliberate(Sample a, Sample b) =>
        a.Buttons != b.Buttons || Trigger(a.LT, b.LT) || Trigger(a.RT, b.RT) ||
        Moved(a.LX, a.LY, b.LX, b.LY, 7849f/32767) ||
        Moved(a.RX, a.RY, b.RX, b.RY, 8689f/32767);

    static float Peak(Sample s) => s.Buttons != 0 ? 1 :
        Math.Max(Math.Max(s.LT, s.RT), Math.Max(
            Math.Max(Math.Abs(s.LX), Math.Abs(s.LY)),
            Math.Max(Math.Abs(s.RX), Math.Abs(s.RY))));

    // Returns whether the chart needs painting. Absence of changes leaves the UI idle.
    internal bool Observe(Sample next, long ms)
    {
        long now = ms / BinMs;
        if (!next.Online || next.Multiple || !Current.Online || Current.Slot != next.Slot)
        {
            bool clear = remaining > 0;
            if (Current.Online || Tested) Reset();
            anchor = Current = next;
            bin = now;
            return clear;
        }

        int shift = (int)Math.Min(Trace.Length, now - bin);
        bool dirty = remaining > 0 && shift > 0;
        if (dirty)
        {
            Array.Copy(Trace, shift, Trace, 0, Trace.Length - shift);
            Array.Clear(Trace, Trace.Length - shift, shift);
            remaining = Math.Max(0, remaining - shift);
        }
        bin = now;
        if (Current.Packet != next.Packet && Deliberate(next, anchor))
        {
            // Keep a quick press even if release lands in the same bucket.
            int last = Trace.Length - 1;
            float level = next.HasInput ? Peak(next) : Peak(anchor);
            Trace[last] = Math.Max(Trace[last], level);
            remaining = Trace.Length;
            anchor = next;
            LastChange = ms;
            dirty = true;
        }
        Current = next;
        return dirty;
    }
}
