using System.Text.Json;

namespace YoursRemotely.Core;

public sealed class ClockSkewException() : IOException("Service and system clocks disagree");

/// <summary>One ephemeral time bound per HTTPS ticket or handoff. Never calibrated from socket data.</summary>
internal sealed class ServiceClock
{
    private readonly TimeProvider _clock;
    private readonly long _sent;
    private readonly DateTimeOffset _wall;
    private readonly long _serverMs;
    private long _wallLead;
    private bool _invalid;

    private ServiceClock(TimeProvider clock, long sent, DateTimeOffset wall, long serverMs)
    {
        _clock = clock;
        _sent = sent;
        _wall = wall;
        _serverMs = serverMs;
    }

    internal sealed class Probe(TimeProvider clock)
    {
        private readonly long _sent = clock.GetTimestamp();
        private readonly DateTimeOffset _wall = clock.GetUtcNow();

        internal ServiceClock? Complete(JsonElement reply)
        {
            if (!reply.TryGetProperty("serverTimeMs", out var value)) return null;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var ms) || ms is <= 0 or > 253402300799999)
                throw new InvalidDataException("Invalid service timestamp");
            var elapsed = clock.GetElapsedTime(_sent);
            var wall = clock.GetUtcNow() - _wall;
            if (elapsed < TimeSpan.Zero || (wall - elapsed).Duration() > TimeSpan.FromSeconds(1))
                throw new ClockSkewException();
            var offset = ms - _wall.ToUnixTimeMilliseconds() - elapsed.TotalMilliseconds / 2;
            // A slow exchange supplies no correction. A mismatch outside even the full
            // uncertainty interval can still be diagnosed without trusting the offset.
            if (elapsed > TimeSpan.FromSeconds(1))
            {
                if (Math.Abs(offset) > 5000 + elapsed.TotalMilliseconds / 2) throw new ClockSkewException();
                return null;
            }
            if (Math.Abs(offset) > 300_000) throw new ClockSkewException();
            return new ServiceClock(clock, _sent, _wall, ms);
        }
    }

    internal long IssuedAt => _serverMs / 1000;

    // The sample was generated AFTER the request started. Charge the full round trip and
    // round the service millisecond up. This can shorten but cannot extend a deadline.
    // A wall/elapsed divergence (including sleep on a clock that stops ticking) invalidates
    // this sample permanently. Reading time from UI timers must never throw.
    internal long Now
    {
        get
        {
            if (_invalid) return long.MaxValue;
            var elapsed = _clock.GetElapsedTime(_sent);
            var wall = _clock.GetUtcNow() - _wall;
            if (elapsed < TimeSpan.Zero || (wall - elapsed).Duration() > TimeSpan.FromSeconds(1))
            {
                _invalid = true;
                return long.MaxValue;
            }
            // Never give back time already counted when a wall correction is reversed.
            _wallLead = Math.Max(_wallLead, wall.Ticks - elapsed.Ticks);
            return (_serverMs + 1 + (elapsed.Ticks + _wallLead) / TimeSpan.TicksPerMillisecond) / 1000;
        }
    }
}
