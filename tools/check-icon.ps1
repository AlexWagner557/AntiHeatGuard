Add-Type -AssemblyName System.Drawing
$ic = [System.Drawing.Icon]::ExtractAssociatedIcon('C:\Projects\C#\TrayTempMonitor\SysTempControl\publish\AntiHeatGuard.exe')
$ic.ToBitmap().Save('C:\Projects\C#\TrayTempMonitor\SysTempControl\tools\exe-icon-check.png')
Write-Output ("{0}x{1}" -f $ic.Width, $ic.Height)
