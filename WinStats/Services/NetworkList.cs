using System.Collections;
using System.Runtime.InteropServices;

namespace WinStats.Services;

/// <summary>Reads network names from the Windows Network List Manager (the names shown in Settings).</summary>
internal static class NetworkList
{
    /// <summary>The name of the network the adapter is connected to; for Wi-Fi usually the SSID.</summary>
    public static string? NameForAdapter(string adapterId)
    {
        if (!Guid.TryParse(adapterId, out Guid wanted)) return null;
        try
        {
            var manager = (INetworkListManager)new NetworkListManagerClass();
            foreach (object item in manager.GetNetworkConnections())
            {
                var connection = (INetworkConnection)item;
                if (connection.GetAdapterId() == wanted) return connection.GetNetwork().GetName();
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            // The name is a nicety; callers fall back to the adapter description.
        }
        return null;
    }

    [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")]
    private class NetworkListManagerClass;

    // Only the members up to the last one used are declared; their order must match the COM vtable.
    [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B")]
    private interface INetworkListManager
    {
        IEnumerable GetNetworks(int flags);
        INetwork GetNetwork(Guid networkId);
        IEnumerable GetNetworkConnections();
    }

    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B")]
    private interface INetworkConnection
    {
        INetwork GetNetwork();
        bool IsConnectedToInternet { get; }
        bool IsConnected { get; }
        int GetConnectivity();
        Guid GetConnectionId();
        Guid GetAdapterId();
    }

    [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B")]
    private interface INetwork
    {
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetName();
    }
}
