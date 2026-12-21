namespace SysTempControl.Tests;

public sealed class WindowsVersionInfoTests
{
    [Theory]
    [InlineData("Windows 10 Pro", "26100.1", "Windows 11 Pro")]
    [InlineData("Windows 10 Pro", "19045.1", "Windows 10 Pro")]
    [InlineData("Windows 11 Pro", "26100.1", "Windows 11 Pro")]
    public void NormalizesWindows11CompatibilityProductName(
        string productName, string build, string expected)
    {
        Assert.Equal(expected, WindowsVersionInfo.NormalizeProductName(productName, build));
    }

    [Fact]
    public void ReadsNonEmptyCurrentWindowsDescription()
    {
        var current = WindowsVersionInfo.Read();

        Assert.False(string.IsNullOrWhiteSpace(current.ProductName));
        Assert.False(string.IsNullOrWhiteSpace(current.Build));
    }
}
