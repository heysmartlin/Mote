using System.Runtime.InteropServices;

partial class Desk
{
    [DllImport("user32")] static extern nint RegisterPowerSettingNotification(nint window, ref Guid setting, uint flags);
    [DllImport("user32")] static extern bool UnregisterPowerSettingNotification(nint registration);
    [DllImport("wtsapi32")] static extern bool WTSRegisterSessionNotification(nint window, int flags);
    [DllImport("wtsapi32")] static extern bool WTSUnRegisterSessionNotification(nint window);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int length);
    static Guid displayState = new("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
    nint powerRegistration;
    bool sleeping, locked, disconnected;
    long previousTick;
    void MonitorScreen()
    {
        powerRegistration = RegisterPowerSettingNotification(Handle, ref displayState, 0);
        WTSRegisterSessionNotification(Handle, 0);
    }
    void StopScreenMonitor()
    {
        if (powerRegistration != 0) UnregisterPowerSettingNotification(powerRegistration);
        WTSUnRegisterSessionNotification(Handle);
    }
    void ScreenChanged(Message m)
    {
        if (m.Msg == 0x218 && m.WParam == 0x8013 && m.LParam != 0 &&
           Marshal.PtrToStructure<Guid>(m.LParam) == displayState && Marshal.ReadInt32(m.LParam, 16) >= 4)
            sleeping = Marshal.ReadInt32(m.LParam, 20) == 0;
        else if (m.Msg == 0x2B1)
        {
            switch ((int)m.WParam)
            {
                case 7: locked = true; break;
                case 8: locked = false; break;
                case 2: case 4: disconnected = true; break;
                case 1: case 3: disconnected = false; break;
            }
        }
        else if (m.Msg != 0x7e && !(m.Msg == 0x218 && m.WParam == 18)) return;
        if (!sleeping && !locked && !disconnected && current != null && IsHandleCreated)
            BeginInvoke(() => Guard(Render));
    }
    bool PauseTimer()
    {
        var now = Environment.TickCount64;
        bool gap = now - previousTick > 2200;
        previousTick = now;
        return sleeping || locked || disconnected || gap ||
            (DwmGetWindowAttribute(card.Handle, 14, out int cloaked, 4) == 0 && cloaked != 0);
    }
}
