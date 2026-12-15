using System;
using System.Collections.Generic;

namespace SuperNewRoles.Modules;

public sealed class RoomDirectoryReadLimit
{
    private sealed class Window
    {
        public readonly Queue<double> Requests = new();
        public double BlockedUntil;
    }

    private readonly Dictionary<string, Window> _windows = new(StringComparer.OrdinalIgnoreCase);

    public bool TryAcquire(string endpoint, double now, out int retryAfter)
    {
        if (!_windows.TryGetValue(endpoint, out var window)) _windows[endpoint] = window = new Window();
        while (window.Requests.Count > 0 && window.Requests.Peek() <= now - 60) window.Requests.Dequeue();
        double until = window.BlockedUntil;
        if (window.Requests.Count >= 30) until = Math.Max(until, window.Requests.Peek() + 60);
        retryAfter = Math.Max(0, (int)Math.Ceiling(until - now));
        if (retryAfter > 0) return false;
        window.Requests.Enqueue(now);
        return true;
    }

    public void BackOff(string endpoint, double now)
    {
        if (!_windows.TryGetValue(endpoint, out var window)) _windows[endpoint] = window = new Window();
        window.BlockedUntil = Math.Max(window.BlockedUntil, now + 60);
    }
}
