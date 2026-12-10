using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace UserService.Services
{
    /// <summary>
    /// Privremeno zaključavanje naloga nakon 5 neuspjelih prijava u 15 minuta.
    ///
    /// Pokušaj se broji PRIJE provjere lozinke (TryBeginAttempt), a ne tek nakon neuspjeha. Inače bi napadač
    /// slanjem mnogo istovremenih zahtjeva prošao provjeru zaključavanja sa svima prije nego što prvi neuspjeh
    /// bude zabilježen. Ovako najviše MaxFailures pokušaja može biti "u letu" u jednom prozoru.
    /// Uspješna prijava briše brojač (Reset).
    /// </summary>
    public class LoginAttemptTracker
    {
        public const int MaxFailures = 5;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
        private const int MaxEntries = 10000;

        private sealed class Entry
        {
            public readonly object Gate = new();
            public readonly List<DateTime> Attempts = new();
            public DateTime? LockedUntil;
        }

        private readonly ConcurrentDictionary<string, Entry> _entries = new();

        private static string Key(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

        /// <summary>
        /// Prijavljuje početak pokušaja prijave. Vraća false ako je nalog zaključan (tada je remaining preostalo
        /// vrijeme). lockedNow je true ako je zaključavanje nastalo upravo sada, jer je kvota već potrošena
        /// istovremenim pokušajima.
        /// </summary>
        public bool TryBeginAttempt(string? email, out TimeSpan remaining, out bool lockedNow)
        {
            remaining = TimeSpan.Zero;
            lockedNow = false;
            if (_entries.Count > MaxEntries) Prune();

            var entry = _entries.GetOrAdd(Key(email), _ => new Entry());
            lock (entry.Gate)
            {
                var now = DateTime.UtcNow;
                if (entry.LockedUntil is DateTime until && until > now)
                {
                    remaining = until - now;
                    return false;
                }

                entry.Attempts.RemoveAll(t => now - t > Window);
                if (entry.Attempts.Count >= MaxFailures)
                {
                    entry.LockedUntil = now + LockDuration;
                    entry.Attempts.Clear();
                    remaining = LockDuration;
                    lockedNow = true;
                    return false;
                }

                entry.Attempts.Add(now);
                return true;
            }
        }

        /// <summary>
        /// Poziva se kada pokušaj završi pogrešnom lozinkom. Pokušaj je već uračunat u TryBeginAttempt;
        /// ovdje se samo provjerava da li je dostignut prag. Vraća true ako je nalog upravo zaključan.
        /// </summary>
        public bool CompleteFailure(string? email)
        {
            var entry = _entries.GetOrAdd(Key(email), _ => new Entry());
            lock (entry.Gate)
            {
                var now = DateTime.UtcNow;
                if (entry.LockedUntil is DateTime until && until > now) return false;

                entry.Attempts.RemoveAll(t => now - t > Window);
                if (entry.Attempts.Count >= MaxFailures)
                {
                    entry.LockedUntil = now + LockDuration;
                    entry.Attempts.Clear();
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
                                  && pair.Value.Attempts.All(t => now - t > Window);
                    if (expired) _entries.TryRemove(pair.Key, out _);
                }
            }
        }
    }
}
