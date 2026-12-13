namespace SysTempControl.Tests;

public sealed class HardwareViewModelTests
{
    [Fact]
    public void GroupsAllHardwareAndKeepsEmptyCategoriesVisible()
    {
        var devices = new[]
        {
            new HardwareDevice(HardwareKind.Cpu, "Intel Core i9-14900HX"),
            new HardwareDevice(HardwareKind.Gpu, "NVIDIA GeForce RTX 5070 Laptop GPU"),
            new HardwareDevice(HardwareKind.Gpu, "Intel UHD Graphics"),
            new HardwareDevice(HardwareKind.Storage, "NVMe Kingston"),
            new HardwareDevice(HardwareKind.Motherboard, "MSI MS-17L7")
        };

        var model = new HardwareViewModel(devices, [], []);

        Assert.Equal(7, model.Sections.Count);
        Assert.Equal(2, model.Sections.Single(section => section.Title == "Видеокарты").Items.Count);
        Assert.Equal(["Не обнаружено"], model.Sections.Single(section => section.Title == "Память").Items);
        Assert.Contains("датчиков температур — 0", model.Summary);
        Assert.Contains("только чтение", model.Summary);
    }
}
