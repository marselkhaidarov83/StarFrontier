using System;

// Optional observation boundary. Missing analytics or an SDK exception never changes a game result.
public static class PlayerAnalyticsSafe
{
    public static IPlayerAnalytics Get()
    {
        try
        {
            var bootstrap = Bootstrapper.Instance;
            if (bootstrap != null && bootstrap.ServiceRegistry != null &&
                bootstrap.ServiceRegistry.TryGet<IPlayerAnalytics>(out var analytics)) return analytics;
        }
        catch { }
        return null;
    }

    public static PlayerAnalyticsOperation Observe(PlayerAnalyticsAction action, string contentId = null, int quantity = 0)
    {
        try { return new PlayerAnalyticsOperation(Get(), action, contentId, quantity); }
        catch { return new PlayerAnalyticsOperation(null, action, null, 0); }
    }

    public static PlayerAnalyticsSnapshot Capture()
    {
        try
        {
            var analytics = Get();
            return analytics?.CollectionEnabled == true ? analytics.Capture() : null;
        }
        catch { return null; }
    }

    public static void Track(PlayerAnalyticsAction action, bool success, string reason = "None",
        string contentId = null, int quantity = 0, PlayerAnalyticsSnapshot before = null)
    {
        try { Get()?.Track(action, success, reason, before, contentId, quantity); } catch { }
    }
}

