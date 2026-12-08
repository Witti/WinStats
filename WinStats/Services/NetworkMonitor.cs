using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WinStats.Services;

public sealed record NetworkSnapshot(
    bool IsOnline,
    double UploadRate,
    double DownloadRate,
    long TotalSent,
    long TotalReceived,
    string InterfaceId,
    string NetworkName,
    string InterfaceName,
    string Status,
    string MacAddress,
    string LinkSpeed,
    string LocalIPv4,
    string LocalIPv6)
{
    public static NetworkSnapshot Offline =>
        new(false, 0, 0, 0, 0, "", "–", "–", Loc.T("Network_Disconnected"), "–", "–", "–", "–");
}

/// <summary>Tracks the interface that carries the default route and its throughput.</summary>
public sealed class NetworkMonitor
{
    public const int HistoryLength = 120;

    private readonly object _historyGate = new();
    private readonly double[] _upHistory = new double[HistoryLength];
    private readonly double[] _downHistory = new double[HistoryLength];
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private NetworkInterface? _nic;
    private string _networkName = "–";
    private IPAddress? _localV4;
    private long _lastSent, _lastReceived;
    private TimeSpan _lastSample, _lastSelect;
    private bool _hasBaseline;
    private volatile bool _dirty = true;

    public NetworkMonitor()
    {
        NetworkChange.NetworkAddressChanged += (_, _) => _dirty = true;
        NetworkChange.NetworkAvailabilityChanged += (_, _) => _dirty = true;
    }

    /// <summary>Call about once per second, off the UI thread.</summary>
    public NetworkSnapshot Sample()
    {
        TimeSpan now = _clock.Elapsed;
        if (_dirty || _nic is null || now - _lastSelect > TimeSpan.FromSeconds(10))
        {
            _dirty = false;
            _lastSelect = now;
            SelectInterface();
        }

        NetworkSnapshot snapshot = _nic is null ? NetworkSnapshot.Offline : Measure(_nic, now);
        lock (_historyGate)
        {
            Array.Copy(_upHistory, 1, _upHistory, 0, HistoryLength - 1);
            Array.Copy(_downHistory, 1, _downHistory, 0, HistoryLength - 1);
            _upHistory[^1] = snapshot.UploadRate;
            _downHistory[^1] = snapshot.DownloadRate;
        }
        return snapshot;
    }

    /// <summary>Oldest sample first, newest last.</summary>
    public (double[] Up, double[] Down) GetHistory()
    {
        lock (_historyGate)
        {
            return ((double[])_upHistory.Clone(), (double[])_downHistory.Clone());
        }
    }

    private NetworkSnapshot Measure(NetworkInterface nic, TimeSpan now)
    {
        try
        {
            IPInterfaceStatistics stats = nic.GetIPStatistics();
            long sent = stats.BytesSent, received = stats.BytesReceived;

            double up = 0, down = 0;
            double seconds = (now - _lastSample).TotalSeconds;
            if (_hasBaseline && seconds > 0.05 && sent >= _lastSent && received >= _lastReceived)
            {
                up = (sent - _lastSent) / seconds;
                down = (received - _lastReceived) / seconds;
            }
            _lastSent = sent;
            _lastReceived = received;
            _lastSample = now;
            _hasBaseline = true;

            IPInterfaceProperties props = nic.GetIPProperties();
            string v6 = props.UnicastAddresses
                .Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6LinkLocal)
                ?.ToString() ?? "–";

            return new NetworkSnapshot(
                IsOnline: nic.OperationalStatus == OperationalStatus.Up,
                UploadRate: up,
                DownloadRate: down,
                TotalSent: sent,
                TotalReceived: received,
                InterfaceId: nic.Id,
                NetworkName: _networkName,
                InterfaceName: $"{nic.Name} ({KindOf(nic)})",
                Status: Loc.T(nic.OperationalStatus == OperationalStatus.Up ? "Network_Connected" : "Network_Disconnected"),
                MacAddress: FormatMac(nic.GetPhysicalAddress()),
                LinkSpeed: FormatSpeed(nic.Speed),
                LocalIPv4: _localV4?.ToString() ?? "–",
                LocalIPv6: v6);
        }
        catch (Exception ex) when (ex is NetworkInformationException or InvalidOperationException or IOException)
        {
            // The adapter went away between selection and measurement.
            _dirty = true;
            _hasBaseline = false;
            return NetworkSnapshot.Offline;
        }
    }

    private void SelectInterface()
    {
        IPAddress? outbound = GetOutboundAddress();
        NetworkInterface? pick = null;
        try
        {
            NetworkInterface[] all = NetworkInterface.GetAllNetworkInterfaces();
            if (outbound is not null)
            {
                pick = all.FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(outbound)));
            }
        }
        catch (NetworkInformationException)
        {
            pick = null;
        }

        if (pick?.Id != _nic?.Id)
        {
            _hasBaseline = false;
        }
        _nic = pick;
        _localV4 = pick is null ? null : outbound;
        _networkName = pick is null ? "–" : NetworkList.NameForAdapter(pick.Id) ?? pick.Description;
    }

    /// <summary>
    /// Asks the routing table which local address would be used to reach the internet.
    /// Connecting a UDP socket sends no packets.
    /// </summary>
    private static IPAddress? GetOutboundAddress()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(new IPEndPoint(IPAddress.Parse("1.1.1.1"), 53));
            return (socket.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private static string KindOf(NetworkInterface nic) => nic.NetworkInterfaceType switch
    {
        NetworkInterfaceType.Wireless80211 => Loc.T("Network_KindWifi"),
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => Loc.T("Network_KindEthernet"),
        NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel => Loc.T("Network_KindVpn"),
        var other => other.ToString(),
    };

    private static string FormatMac(PhysicalAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 0 ? "–" : string.Join(":", bytes.Select(b => b.ToString("x2")));
    }

    private static string FormatSpeed(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0) return "–";
        double mbit = bitsPerSecond / 1_000_000d;
        return mbit >= 1000 ? $"{mbit / 1000:0.#} Gbit/s" : $"{mbit:0} Mbit/s";
    }
}
