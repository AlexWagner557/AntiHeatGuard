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

        Assert.Equal(8, model.Sections.Count);
        Assert.Equal(2, model.Sections.Single(section => section.Title == "Видеокарты").Items.Count);
        Assert.Equal(["Не обнаружено"], model.Sections.Single(section => section.Title == "Память").Items);
        Assert.Contains("датчиков температур — 0", model.Summary);
        Assert.Contains("только чтение", model.Summary);
    }

    [Fact]
    public void UsesSelectedLanguageForHardwareSections()
    {
        var model = new HardwareViewModel([], [], [], Strings.Load("en"));

        Assert.Equal("Graphics cards", model.Sections.Single(section => section.Title == "Graphics cards").Title);
        Assert.Equal(["Not detected"], model.Sections.Single(section => section.Title == "Memory").Items);
        Assert.Equal("Operating system", model.Sections[0].Title);
        Assert.False(string.IsNullOrWhiteSpace(model.Sections[0].Items[0]));
        Assert.Contains("0 temperature sensors", model.Summary);
    }
}
