using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;

namespace TravelPlanner.Auditing
{
    /// <summary>
    /// Podešavanja audit modula za jedan servis.
    /// Zaglavljima X-Forwarded-For i X-Correlation-Id vjeruje se samo ako zahtjev stiže od poznatog
    /// proxy-ja: sa ovog računara (loopback ili neka od njegovih adresa, npr. IPv6 link-local adresa preko
    /// koje Service Fabric reverse proxy zove servise na lokalnom klasteru) ili sa adrese iz Audit:TrustedProxies.
    /// Inače bi napadač koji pozove servis direktno, mimo gateway-a, mogao sam upisati lažnu IP adresu i
    /// tako izbjeći pravila po IP adresi.
    /// </summary>
    public sealed class AuditOptions
    {
        public string ServiceName { get; init; } = string.Empty;

        /// <summary>false za gateway: on je ulazna tačka, pa X-Forwarded-For od klijenta nikad ne prihvata.</summary>
        public bool TrustForwardedHeaders { get; init; }

        public IReadOnlyList<System.Net.IPNetwork> TrustedProxies { get; init; } = Array.Empty<System.Net.IPNetwork>();

        public bool IsTrustedProxy(System.Net.IPAddress? remote)
        {
            if (!TrustForwardedHeaders || remote == null) return false;
            if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
            if (System.Net.IPAddress.IsLoopback(remote)) return true;
            if (IsLocalMachineAddress(remote)) return true;
            return TrustedProxies.Any(n => n.Contains(remote));
        }

        // Adrese ovog računara, bez IPv6 zone (%16), da se poređenje ne bi razlikovalo samo po zoni.
        private static readonly Lazy<HashSet<string>> LocalAddresses = new(() =>
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        set.Add(WithoutZone(a.Address));
            }
            catch (NetworkInformationException)
            {
                // bez liste adresa vjeruje se samo loopbacku i Audit:TrustedProxies
            }
            return set;
        });

        private static string WithoutZone(System.Net.IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            return new System.Net.IPAddress(address.GetAddressBytes()).ToString();
        }

        private static bool IsLocalMachineAddress(System.Net.IPAddress remote) =>
            LocalAddresses.Value.Contains(WithoutZone(remote));

        /// <summary>Čita listu mreža iz konfiguracije, npr. ["10.0.0.0/16", "192.168.1.10"]. Neispravne unose preskače.</summary>
        public static IReadOnlyList<System.Net.IPNetwork> ParseNetworks(IEnumerable<string>? values)
        {
            var result = new List<System.Net.IPNetwork>();
            foreach (var raw in values ?? Array.Empty<string>())
            {
                var value = raw?.Trim();
                if (string.IsNullOrEmpty(value)) continue;
                if (!value.Contains('/') && System.Net.IPAddress.TryParse(value, out var single))
                    value = $"{single}/{(single.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128)}";
                if (System.Net.IPNetwork.TryParse(value, out var network))
                    result.Add(network);
            }
            return result;
        }
    }
}
