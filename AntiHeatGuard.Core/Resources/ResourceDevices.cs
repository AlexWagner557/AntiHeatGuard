using Microsoft.Management.Infrastructure;
using Microsoft.Win32;
using System.Net.NetworkInformation;

namespace SysTempControl;

internal static class ResourceDevices
{
    internal static IEnumerable<GpuAdapter> Graphics()
    {
        using var directX = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX");
        if (directX is null) yield break;
        var seen = new HashSet<long>();
        foreach (var key in directX.GetSubKeyNames())
        {
            using var gpu = directX.OpenSubKey(key);
            if (gpu?.GetValue("AdapterLuid") is not long id || id == 0 ||
                gpu.GetValue("Description") is not string name ||
                name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase) || !seen.Add(id)) continue;
            yield return new GpuAdapter(id, name,
                Convert.ToInt32(gpu.GetValue("AdapterType")),
                Convert.ToInt64(gpu.GetValue("DedicatedVideoMemory")),
                Convert.ToInt64(gpu.GetValue("SharedSystemMemory")));
        }
    }

    internal static IEnumerable<NetworkInterface> PhysicalAdapters()
    {
        using var session = CimSession.Create(null);
        var ids = new HashSet<Guid>();
        foreach (var item in session.QueryInstances(@"root\StandardCimv2", "WQL",
            "SELECT InterfaceGuid FROM MSFT_NetAdapter WHERE HardwareInterface = TRUE AND Virtual = FALSE"))
        {
            using var device = item;
            if (Guid.TryParse(device.CimInstanceProperties["InterfaceGuid"]?.Value?.ToString(), out var guid))
                ids.Add(guid);
        }

        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => Guid.TryParse(adapter.Id, out var id) && ids.Contains(id))
            .OrderBy(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
    }

    internal static IEnumerable<(string Id, string Kind, string Name, string UniqueId)> Disks()
    {
        using var session = CimSession.Create(null);
        foreach (var item in session.QueryInstances(@"root\Microsoft\Windows\Storage", "WQL",
            "SELECT DeviceId, UniqueId, MediaType, BusType, FriendlyName FROM MSFT_PhysicalDisk"))
        {
            using var disk = item;
            var fields = disk.CimInstanceProperties;
            var id = fields["DeviceId"]?.Value?.ToString();
            if (string.IsNullOrEmpty(id)) continue;
            var type = Convert.ToInt32(fields["MediaType"]?.Value) switch { 4 => "SSD", 3 => "HDD", _ => "Disk" };
            var detail = Convert.ToInt32(fields["BusType"]?.Value) == 17 ? "SSD (NVMe)" : fields["FriendlyName"]?.Value?.ToString();
            var uniqueId = fields["UniqueId"]?.Value?.ToString()?.Trim();
            yield return (id, type, detail ?? type, string.IsNullOrEmpty(uniqueId) ? id : uniqueId);
        }
    }
}
