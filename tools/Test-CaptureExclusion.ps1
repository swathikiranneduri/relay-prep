param([switch]$LocalCheck)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class RelayCaptureProbe {
    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);

    [DllImport("dwmapi.dll")]
    public static extern int DwmFlush();
}
'@
[void][RelayCaptureProbe]::SetProcessDPIAware()

function New-ProbeWindow($title, $color, $bounds) {
    $window = [System.Windows.Forms.Form]::new()
    $window.Text = $title
    $window.BackColor = $color
    $window.StartPosition = 'Manual'
    $window.Bounds = $bounds
    $window.TopMost = $true
    return $window
}

function Set-ProbeAffinity($window, [uint32]$value) {
    if (-not [RelayCaptureProbe]::SetWindowDisplayAffinity($window.Handle, $value)) {
        throw "SetWindowDisplayAffinity failed with Win32 error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())."
    }
    [uint32]$actual = 0
    if (-not [RelayCaptureProbe]::GetWindowDisplayAffinity($window.Handle, [ref]$actual) -or $actual -ne $value) {
        throw "Affinity readback failed. Requested $value, read $actual."
    }
}

function Read-ProbePixel($point) {
    [System.Windows.Forms.Application]::DoEvents()
    [void][RelayCaptureProbe]::DwmFlush()
    Start-Sleep -Milliseconds 300
    $bitmap = [System.Drawing.Bitmap]::new(1, 1)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($point, [System.Drawing.Point]::Empty, $bitmap.Size)
        return ('#{0:X2}{1:X2}{2:X2}' -f $bitmap.GetPixel(0,0).R, $bitmap.GetPixel(0,0).G, $bitmap.GetPixel(0,0).B)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

$area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$background = New-ProbeWindow 'Relay Prep capture baseline' ([System.Drawing.Color]::FromArgb(21,96,233)) ([System.Drawing.Rectangle]::new(($area.X + 60), ($area.Y + 60), 620, 440))
$probe = New-ProbeWindow 'Relay Prep capture probe' ([System.Drawing.Color]::FromArgb(218,20,143)) ([System.Drawing.Rectangle]::new(($area.X + 130), ($area.Y + 135), 465, 280))
$label = [System.Windows.Forms.Label]::new()
$label.Text = 'RELAY PREP · PROTECTED WINDOW'
$label.ForeColor = [System.Drawing.Color]::White
$label.AutoSize = $true
$label.Location = [System.Drawing.Point]::new(16, 20)
$probe.Controls.Add($label)
$baselineLabel = [System.Windows.Forms.Label]::new()
$baselineLabel.Text = 'RELAY PREP TEST • BLUE BASELINE'
$baselineLabel.ForeColor = [System.Drawing.Color]::White
$baselineLabel.Font = [System.Drawing.Font]::new('Segoe UI', 16, [System.Drawing.FontStyle]::Bold)
$baselineLabel.AutoSize = $true
$baselineLabel.Location = [System.Drawing.Point]::new(16, 20)
$background.Controls.Add($baselineLabel)

try {
    $background.Show()
    if ($LocalCheck) {
        $probe.Show()
        $probe.Refresh()
        Set-ProbeAffinity $probe 0
        $point = $probe.PointToScreen([System.Drawing.Point]::new(140,130))
        $before = Read-ProbePixel $point
        Set-ProbeAffinity $probe 0x11
        $after = Read-ProbePixel $point
        $probe.Hide()
        $baseline = Read-ProbePixel $point
        $windows = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
        [pscustomobject]@{
            WindowsVersion = $windows.DisplayVersion
            Build = "$($windows.CurrentBuild).$($windows.UBR)"
            Mechanism = 'Win32 display affinity 0x11'
            Capture = 'Local GDI CopyFromScreen pixel sample'
            Unprotected = $before
            Protected = $after
            Baseline = $baseline
            Pass = ($before -eq '#DA148F' -and $after -eq '#1560E9' -and $baseline -eq '#1560E9')
        } | ConvertTo-Json
    } else {
        Set-ProbeAffinity $probe 0x11
        $background.TopMost = $false
        $background.WindowState = 'Maximized'
        $probe.Show()
        [System.Windows.Forms.Application]::Run($background)
    }
} finally {
    $probe.Dispose()
    $background.Dispose()
}
