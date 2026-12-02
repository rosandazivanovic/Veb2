using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace UserService.Services
{
    public class LoginAttemptTracker
    {
        public const int MaxFailures = 5;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
        private const int MaxEntries = 10000;

        private sealed class Entry
        {
            public readonly object Gate = new();
            public readonly List<DateTime> Failures = new();
            public DateTime? LockedUntil;
        }

        private readonly ConcurrentDictionary<string, Entry> _entries = new();

        private static string Key(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

        public bool IsLocked(string? email, out TimeSpan remaining)
        {
            remaining = TimeSpan.Zero;
            if (!_entries.TryGetValue(Key(email), out var entry)) return false;
            lock (entry.Gate)
            {
                if (entry.LockedUntil is DateTime until && until > DateTime.UtcNow)
                {
                    remaining = until - DateTime.UtcNow;
                    return true;
                }
                return false;
            }
        }

        public bool RegisterFailure(string? email)
        {
            if (_entries.Count > MaxEntries) Prune();

            var entry = _entries.GetOrAdd(Key(email), _ => new Entry());
            lock (entry.Gate)
            {
                var now = DateTime.UtcNow;
                entry.Failures.RemoveAll(t => now - t > Window);
                entry.Failures.Add(now);
                if (entry.Failures.Count >= MaxFailures)
                {
                    entry.LockedUntil = now + LockDuration;
                    entry.Failures.Clear();
                    return true;
                }
                return false;
            }
        }

        public void Reset(string? email) => _entries.TryRemove(Key(email), out _);

        private void Prune()
        {
            var now = DateTime.UtcNow;
            foreach (var pair in _entries.ToArray())
            {
                lock (pair.Value.Gate)
                {
                    var expired = (pair.Value.LockedUntil == null || pair.Value.LockedUntil < now)
                                  && pair.Value.Failures.All(t => now - t > Window);
                    if (expired) _entries.TryRemove(pair.Key, out _);
                }
            }
        }
    }
}
