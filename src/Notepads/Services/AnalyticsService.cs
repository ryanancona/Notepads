namespace Notepads.Services
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// This fork sends no usage data. The methods are kept, and do nothing,
    /// so that call sites stay the same as in upstream Notepads.
    /// </summary>
    public static class AnalyticsService
    {
        public static void TrackEvent(string eventName, IDictionary<string, string> properties = null)
        {
        }

        public static void TrackError(Exception exception, IDictionary<string, string> properties = null)
        {
        }
    }
}
