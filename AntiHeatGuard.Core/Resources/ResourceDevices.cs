using System.Management;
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
        var ids = new HashSet<Guid>();
        using var search = new ManagementObjectSearcher(@"\\.\root\StandardCimv2",
            "SELECT InterfaceGuid FROM MSFT_NetAdapter WHERE HardwareInterface = TRUE AND Virtual = FALSE");
        using var results = search.Get();
        foreach (ManagementObject item in results)
        {
            using var device = item;
            if (Guid.TryParse(device["InterfaceGuid"]?.ToString(), out var guid)) ids.Add(guid);
        }

        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => Guid.TryParse(adapter.Id, out var id) && ids.Contains(id))
            .OrderBy(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
    }

    internal static IEnumerable<(string Id, string Kind, string Name, string UniqueId)> Disks()
    {
        using var search = new ManagementObjectSearcher(@"\\.\root\Microsoft\Windows\Storage",
            "SELECT DeviceId, UniqueId, MediaType, BusType, FriendlyName FROM MSFT_PhysicalDisk");
        using var results = search.Get();
        foreach (ManagementObject item in results)
        {
            using var disk = item;
            var id = disk["DeviceId"]?.ToString();
            if (string.IsNullOrEmpty(id)) continue;
            var type = Convert.ToInt32(disk["MediaType"]) switch { 4 => "SSD", 3 => "HDD", _ => "Disk" };
            var detail = Convert.ToInt32(disk["BusType"]) == 17 ? "SSD (NVMe)" : disk["FriendlyName"]?.ToString();
            var uniqueId = disk["UniqueId"]?.ToString()?.Trim();
            yield return (id, type, detail ?? type, string.IsNullOrEmpty(uniqueId) ? id : uniqueId);
        }
    }
}
