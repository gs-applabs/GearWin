using System.Net.NetworkInformation;

namespace GearWin.Migration;

public sealed record LinuxNetworkRow(string Name, string? LinkType, string? Status, long? LinkBitsPerSecond,
    long? ReceivedBytes, long? SentBytes);
public sealed record LinuxNetworkObservation(bool SourceReadable, bool Incomplete, IReadOnlyList<LinuxNetworkRow> Interfaces);

// Native read-only interface observation; no addresses, MACs, DNS changes,
// packet capture, speed tests or traffic generation.
internal static class LinuxNetworkInventory
{
    internal const int MaxInterfaces = 128;
    internal static long? Nonnegative(long value) => value >= 0 ? value : null;

    internal static LinuxNetworkObservation Read(CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var interfaces = NetworkInterface.GetAllNetworkInterfaces();
            var rows = new List<LinuxNetworkRow>();
            bool incomplete = interfaces.Length > MaxInterfaces;
            foreach (var nic in interfaces.Take(MaxInterfaces))
            {
                ct.ThrowIfCancellationRequested();
                string? type = null, state = null;
                long? speed = null, received = null, sent = null;
                try { type = nic.NetworkInterfaceType.ToString(); state = nic.OperationalStatus.ToString(); }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { incomplete = true; }
                try { speed = Nonnegative(nic.Speed); }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { incomplete = true; }
                try { var stats = nic.GetIPStatistics(); received = Nonnegative(stats.BytesReceived); sent = Nonnegative(stats.BytesSent); }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { incomplete = true; }
                incomplete |= type is null || state is null || speed is null || received is null || sent is null;
                rows.Add(new(nic.Name, type, state, speed, received, sent));
            }
            return new(true, incomplete, rows.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray());
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or IOException or UnauthorizedAccessException)
        { return new(false, true, []); }
    }
}
