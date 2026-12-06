using System;
using System.Diagnostics;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Captures the real duration of a background cache warm-up independently from
    /// another parallel lookup. Exceptions are returned as data so optional warm-up
    /// failure never faults or delays the main search operation.
    /// </summary>
    internal sealed class TimedOperationResult<T>
    {
        public T Result { get; set; }
        public long DurationMilliseconds { get; set; }
        public Exception Error { get; set; }

        public static TimedOperationResult<T> Execute(Func<T> operation)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                var result = operation();
                timer.Stop();
                return new TimedOperationResult<T>
                {
                    Result = result,
                    DurationMilliseconds = timer.ElapsedMilliseconds
                };
            }
            catch (Exception ex)
            {
                timer.Stop();
                return new TimedOperationResult<T>
                {
                    DurationMilliseconds = timer.ElapsedMilliseconds,
                    Error = ex
                };
            }
        }
    }
}
