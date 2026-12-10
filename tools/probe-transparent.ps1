Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$types = 'CheckBox','RadioButton','Label','GroupBox','Panel','FlowLayoutPanel','TableLayoutPanel','ComboBox','NumericUpDown','DateTimePicker','Button','TabControl'
foreach ($t in $types) {
    $c = New-Object "System.Windows.Forms.$t"
    try {
        $c.BackColor = [System.Drawing.Color]::Transparent
        Write-Output "$t OK"
    } catch {
        Write-Output "$t FAIL: $($_.Exception.Message)"
    }
    $c.Dispose()
}
