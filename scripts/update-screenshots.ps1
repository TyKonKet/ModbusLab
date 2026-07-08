[CmdletBinding()]
param(
    [string]$ExePath,
    [string]$SeedPath,
    [string]$OutputRoot,
    [string]$WindowSize = "1280x760",
    [string]$WindowPosition = "80,30",
    [string[]]$Theme = @("light", "dark"),
    [string[]]$ShotName,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$defaultExe = Join-Path $repoRoot "artifacts\bin\ModbusLab\debug\ModbusLab.exe"
$seed = if ($SeedPath) { $SeedPath } else { Join-Path $repoRoot "docs\assets\screenshot-seed\ModbusLab.screenshots.modbuslab.json" }
$output = if ($OutputRoot) { $OutputRoot } else { Join-Path $repoRoot "docs\assets\screenshots" }

if (-not $ExePath) {
    $ExePath = $defaultExe
}

if (-not (Test-Path $seed)) {
    throw "Screenshot seed not found: $seed"
}

if (-not (Test-Path $ExePath)) {
    if ($SkipBuild) {
        throw "ModbusLab executable not found: $ExePath"
    }

    Write-Host "Building ModbusLab..."
    Push-Location $repoRoot
    try {
        & dotnet build .\ModbusLab.slnx --no-restore
    }
    finally {
        Pop-Location
    }
}

if (-not (Test-Path $ExePath)) {
    throw "ModbusLab executable not found after build: $ExePath"
}

Add-Type -AssemblyName System.Drawing

$captureResults = [System.Collections.Generic.List[object]]::new()

$win32Code = @"
using System;
using System.Text;
using System.Runtime.InteropServices;

public static class ScreenshotWin32
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError=true, CharSet=CharSet.Auto)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    [DllImport("user32.dll")]
    public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
"@

if (-not ([System.Management.Automation.PSTypeName]"ScreenshotWin32").Type) {
    Add-Type $win32Code
}

function Get-ModbusLabWindow {
    param([int]$ProcessId)

    $candidate = [IntPtr]::Zero
    [ScreenshotWin32]::EnumWindows({
        param($handle, $lParam)

        [uint32]$windowProcessId = 0
        [ScreenshotWin32]::GetWindowThreadProcessId($handle, [ref]$windowProcessId) | Out-Null
        if ($windowProcessId -eq $ProcessId -and [ScreenshotWin32]::IsWindowVisible($handle)) {
            $title = [Text.StringBuilder]::new(512)
            [ScreenshotWin32]::GetWindowText($handle, $title, $title.Capacity) | Out-Null
            if ($title.ToString() -eq "ModbusLab") {
                Set-Variable -Name candidate -Value $handle -Scope 1
                return $false
            }
        }

        return $true
    }, [IntPtr]::Zero) | Out-Null

    return $candidate
}

function Get-VisibleProcessWindows {
    param([int]$ProcessId)

    $windows = [System.Collections.Generic.List[object]]::new()
    [ScreenshotWin32]::EnumWindows({
        param($handle, $lParam)

        [uint32]$windowProcessId = 0
        [ScreenshotWin32]::GetWindowThreadProcessId($handle, [ref]$windowProcessId) | Out-Null
        if ($windowProcessId -ne $ProcessId -or -not [ScreenshotWin32]::IsWindowVisible($handle)) {
            return $true
        }

        $rect = Get-CaptureRect $handle
        $width = $rect.Right - $rect.Left
        $height = $rect.Bottom - $rect.Top
        if ($width -lt 20 -or $height -lt 20 -or $width -gt 5000 -or $height -gt 5000) {
            return $true
        }

        $title = [Text.StringBuilder]::new(512)
        [ScreenshotWin32]::GetWindowText($handle, $title, $title.Capacity) | Out-Null
        $windows.Add([pscustomobject]@{
            Handle = $handle
            Title = $title.ToString()
            Rect = $rect
            Area = $width * $height
        })

        return $true
    }, [IntPtr]::Zero) | Out-Null

    return $windows
}

function Get-PreferredCaptureWindow {
    param(
        [int]$ProcessId,
        [string]$Surface
    )

    $windows = @(Get-VisibleProcessWindows -ProcessId $ProcessId)
    if ($Surface -in @("app-settings", "record-editor")) {
        $dialog = $windows |
            Where-Object { $_.Title -and $_.Title -ne "ModbusLab" } |
            Sort-Object Area -Descending |
            Select-Object -First 1
        if ($dialog) {
            $rect = $dialog.Rect
            Write-Host ("Selected dialog for {0}: '{1}' ({2}x{3})" -f $Surface, $dialog.Title, ($rect.Right - $rect.Left), ($rect.Bottom - $rect.Top))
            return $dialog.Handle
        }
    }

    return Get-ModbusLabWindow -ProcessId $ProcessId
}

function Get-VirtualScreenRect {
    $left = [ScreenshotWin32]::GetSystemMetrics(76)
    $top = [ScreenshotWin32]::GetSystemMetrics(77)
    $width = [ScreenshotWin32]::GetSystemMetrics(78)
    $height = [ScreenshotWin32]::GetSystemMetrics(79)

    return [pscustomobject]@{
        Left = $left
        Top = $top
        Right = $left + $width
        Bottom = $top + $height
        Width = $width
        Height = $height
    }
}

function Ensure-WindowInsideVirtualScreen {
    param(
        [IntPtr]$WindowHandle,
        [string]$Label
    )

    $screen = Get-VirtualScreenRect
    $rect = Get-CaptureRect $WindowHandle
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) {
        throw "Invalid window bounds for $Label`: $width x $height"
    }

    $targetLeft = $rect.Left
    $targetTop = $rect.Top

    if ($width -gt $screen.Width) {
        $targetLeft = $screen.Left
    }
    elseif ($rect.Left -lt $screen.Left) {
        $targetLeft = $screen.Left
    }
    elseif ($rect.Right -gt $screen.Right) {
        $targetLeft = $screen.Right - $width
    }

    if ($height -gt $screen.Height) {
        $targetTop = $screen.Top
    }
    elseif ($rect.Top -lt $screen.Top) {
        $targetTop = $screen.Top
    }
    elseif ($rect.Bottom -gt $screen.Bottom) {
        $targetTop = $screen.Bottom - $height
    }

    if ($targetLeft -ne $rect.Left -or $targetTop -ne $rect.Top) {
        [ScreenshotWin32]::MoveWindow($WindowHandle, [int]$targetLeft, [int]$targetTop, [int]$width, [int]$height, $true) | Out-Null
        Start-Sleep -Milliseconds 200
        Write-Host ("Moved {0} into virtual screen bounds: {1},{2} ({3}x{4})" -f $Label, $targetLeft, $targetTop, $width, $height)
    }
}

function Get-CaptureRect {
    param([IntPtr]$WindowHandle)

    $rect = New-Object ScreenshotWin32+RECT
    $dwmResult = [ScreenshotWin32]::DwmGetWindowAttribute($WindowHandle, 9, [ref]$rect, [Runtime.InteropServices.Marshal]::SizeOf($rect))
    if ($dwmResult -ne 0 -or $rect.Right -le $rect.Left -or $rect.Bottom -le $rect.Top) {
        [ScreenshotWin32]::GetWindowRect($WindowHandle, [ref]$rect) | Out-Null
    }

    return $rect
}

function Capture-ProcessWindows {
    param(
        [int]$ProcessId,
        [string]$Path
    )

    $windows = @(Get-VisibleProcessWindows -ProcessId $ProcessId)
    if ($windows.Count -eq 0) {
        throw "No visible process windows found for $ProcessId."
    }

    [int]$left = [Math]::Floor(($windows | ForEach-Object { $_.Rect.Left } | Measure-Object -Minimum).Minimum)
    [int]$top = [Math]::Floor(($windows | ForEach-Object { $_.Rect.Top } | Measure-Object -Minimum).Minimum)
    [int]$right = [Math]::Ceiling(($windows | ForEach-Object { $_.Rect.Right } | Measure-Object -Maximum).Maximum)
    [int]$bottom = [Math]::Ceiling(($windows | ForEach-Object { $_.Rect.Bottom } | Measure-Object -Maximum).Maximum)
    [int]$width = $right - $left
    [int]$height = $bottom - $top

    if ($width -le 0 -or $height -le 0 -or $width -gt 5000 -or $height -gt 5000) {
        throw "Invalid process capture bounds: $width x $height"
    }

    $bitmap = [System.Drawing.Bitmap]::new($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($left, $top, 0, 0, [System.Drawing.Size]::new($width, $height))
        Save-CroppedBitmap -Bitmap $bitmap -Path $Path
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function Capture-Window {
    param(
        [IntPtr]$WindowHandle,
        [string]$Path
    )

    [ScreenshotWin32]::ShowWindow($WindowHandle, 9) | Out-Null
    [ScreenshotWin32]::SetForegroundWindow($WindowHandle) | Out-Null
    Start-Sleep -Milliseconds 350
    Ensure-WindowInsideVirtualScreen -WindowHandle $WindowHandle -Label (Split-Path $Path -Leaf)

    $rect = Get-CaptureRect $WindowHandle
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) {
        throw "Invalid capture bounds: $width x $height"
    }

    $bitmap = [System.Drawing.Bitmap]::new($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $hdc = $graphics.GetHdc()
        try {
            $printed = [ScreenshotWin32]::PrintWindow($WindowHandle, $hdc, 2)
        }
        finally {
            $graphics.ReleaseHdc($hdc)
        }

        if (-not $printed) {
            $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, [System.Drawing.Size]::new($width, $height))
        }

        Save-CroppedBitmap -Bitmap $bitmap -Path $Path
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function Save-CroppedBitmap {
    param(
        [System.Drawing.Bitmap]$Bitmap,
        [string]$Path
    )

    $minX = $Bitmap.Width
    $minY = $Bitmap.Height
    $maxX = 0
    $maxY = 0

    for ($y = 0; $y -lt $Bitmap.Height; $y += 2) {
        for ($x = 0; $x -lt $Bitmap.Width; $x += 2) {
            $color = $Bitmap.GetPixel($x, $y)
            $isOuterPixel = $color.R -lt 3 -and $color.G -lt 3 -and $color.B -lt 3

            if (-not $isOuterPixel) {
                if ($x -lt $minX) { $minX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }

    if ($minX -lt $maxX -and $minY -lt $maxY) {
        $minX = [Math]::Max(0, $minX - 2)
        $minY = [Math]::Max(0, $minY - 2)
        $maxX = [Math]::Min($Bitmap.Width - 1, $maxX + 4)
        $maxY = [Math]::Min($Bitmap.Height - 1, $maxY + 4)
        $rect = [System.Drawing.Rectangle]::new($minX, $minY, $maxX - $minX + 1, $maxY - $minY + 1)

        if ($rect.Width -ge 1200 -and $rect.Height -ge 720 -and ($rect.Width -lt $Bitmap.Width -or $rect.Height -lt $Bitmap.Height)) {
            $cropped = $Bitmap.Clone($rect, $Bitmap.PixelFormat)
            try {
                $cropped.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
                return [pscustomobject]@{
                    Width = $cropped.Width
                    Height = $cropped.Height
                }
            }
            finally {
                $cropped.Dispose()
            }

            return
        }
    }

    $Bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    return [pscustomobject]@{
        Width = $Bitmap.Width
        Height = $Bitmap.Height
    }
}

function Send-ModbusTraffic {
    param([int]$Repeat = 12)

    for ($i = 0; $i -lt $Repeat; $i++) {
        try {
            $client = [System.Net.Sockets.TcpClient]::new()
            $client.Connect("127.0.0.1", 1502)
            $stream = $client.GetStream()
            $stream.ReadTimeout = 600

            $requests = @(
                [byte[]]@(0, [byte]($i + 1), 0, 0, 0, 6, 1, 3, 0, 0, 0, 8),
                [byte[]]@(0, [byte]($i + 21), 0, 0, 0, 6, 1, 1, 0, 0, 0, 8),
                [byte[]]@(0, [byte]($i + 41), 0, 0, 0, 6, 1, 6, 0, 2, 0, [byte](50 + $i))
            )

            foreach ($request in $requests) {
                $stream.Write($request, 0, $request.Length)
                $buffer = New-Object byte[] 260
                try {
                    $null = $stream.Read($buffer, 0, $buffer.Length)
                }
                catch {
                    # A missing response still leaves useful client-side traffic for diagnostics.
                }

                Start-Sleep -Milliseconds 40
            }

            $client.Close()
        }
        catch {
            Start-Sleep -Milliseconds 150
        }
    }
}

function Invoke-Capture {
    param(
        [string]$Theme,
        [string]$Tab,
        [string]$FileName,
        [bool]$GenerateTraffic,
        [string]$Surface = ""
    )

    $tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ModbusLab.screenshots." + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
    $settingsPath = Join-Path $tempDir "ModbusLab.screenshots.modbuslab.json"
    Copy-Item -LiteralPath $seed -Destination $settingsPath -Force

    $targetDir = Join-Path $output $Theme
    New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    $targetPath = Join-Path $targetDir $FileName

    $arguments = @(
        "--settings", $settingsPath,
        "--theme", $Theme,
        "--selected-tab", $Tab,
        "--window-size", $WindowSize,
        "--window-position", $WindowPosition,
        "--topmost",
        "--skip-restore-running",
        "--select-demo-row"
    )

    if ($Surface) {
        $arguments += @("--automation-surface", $Surface)
    }

    if ($GenerateTraffic) {
        $arguments += "--start-selected-server"
    }

    $process = Start-Process -FilePath $ExePath -ArgumentList $arguments -PassThru
    try {
        $windowHandle = [IntPtr]::Zero
        for ($attempt = 0; $attempt -lt 80 -and $windowHandle -eq [IntPtr]::Zero; $attempt++) {
            Start-Sleep -Milliseconds 250
            $windowHandle = Get-ModbusLabWindow $process.Id
        }

        if ($windowHandle -eq [IntPtr]::Zero) {
            throw "ModbusLab main window not found for $Theme/$Tab."
        }

        Start-Sleep -Milliseconds 900

        if ($GenerateTraffic) {
            Send-ModbusTraffic
            Start-Sleep -Milliseconds 1300
        }

        if ($Surface -eq "live-freeze") {
            Start-Sleep -Milliseconds 1800
        }
        elseif ($Surface) {
            Start-Sleep -Milliseconds 700
        }

        if ($Surface -in @("grid-context-menu", "grid-header-menu")) {
            $captureInfo = Capture-ProcessWindows -ProcessId $process.Id -Path $targetPath
        }
        else {
            $captureHandle = Get-PreferredCaptureWindow -ProcessId $process.Id -Surface $Surface
            if ($captureHandle -eq [IntPtr]::Zero) {
                throw "Capture window not found for $Theme/$Tab/$Surface."
            }

            $captureInfo = Capture-Window -WindowHandle $captureHandle -Path $targetPath
        }

        $captureResults.Add([pscustomobject]@{
            Theme = $Theme
            File = $FileName
            Path = $targetPath
            Width = $captureInfo.Width
            Height = $captureInfo.Height
        })
        Write-Host ("Saved {0}/{1} ({2}x{3})" -f $Theme, $FileName, $captureInfo.Width, $captureInfo.Height)
    }
    finally {
        if ($process -and -not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
        }

        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 250
    }
}

$shots = @(
    @{ Tab = "Memory"; File = "memory.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Watch"; File = "watch.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Simulation"; File = "simulation.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Reactions"; File = "reactions.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Rules"; File = "fault-rules.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Settings"; File = "settings.png"; Traffic = $false; Surface = "" },
    @{ Tab = "Memory"; File = "app-settings.png"; Traffic = $false; Surface = "app-settings" },
    @{ Tab = "Simulation"; File = "simulation-editor.png"; Traffic = $false; Surface = "record-editor" },
    @{ Tab = "Rules"; File = "fault-rule-editor.png"; Traffic = $false; Surface = "record-editor" },
    @{ Tab = "Reactions"; File = "reaction-editor.png"; Traffic = $false; Surface = "record-editor" },
    @{ Tab = "Watch"; File = "grid-context-menu.png"; Traffic = $false; Surface = "grid-context-menu" },
    @{ Tab = "Memory"; File = "grid-header-menu.png"; Traffic = $false; Surface = "grid-header-menu" },
    @{ Tab = "Clients"; File = "traffic-clients.png"; Traffic = $true; Surface = "" },
    @{ Tab = "Blocks"; File = "traffic-blocks.png"; Traffic = $true; Surface = "" },
    @{ Tab = "Log"; File = "traffic-log.png"; Traffic = $true; Surface = "" },
    @{ Tab = "Log"; File = "traffic-log-frozen.png"; Traffic = $true; Surface = "live-freeze" },
    @{ Tab = "Diagnostics"; File = "diagnostics.png"; Traffic = $true; Surface = "" }
)

[string[]]$requestedShotNames = @()
if ($null -ne $ShotName) {
    $requestedShotNames = [string[]]$ShotName
}

$selectedShots = [System.Collections.Generic.List[hashtable]]::new()
if ($requestedShotNames.Count -gt 0) {
    $wanted = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $requestedShotNames) {
        if (-not [string]::IsNullOrWhiteSpace($name)) {
            $wanted.Add($name.Trim()) | Out-Null
        }
    }

    foreach ($shot in $shots) {
        if ($wanted.Contains([string]$shot.File)) {
            $selectedShots.Add($shot) | Out-Null
        }
    }
}
else {
    foreach ($shot in $shots) {
        $selectedShots.Add($shot) | Out-Null
    }
}

if ($requestedShotNames.Count -gt 0 -and $selectedShots.Count -ne $requestedShotNames.Count) {
    $known = ($shots | ForEach-Object { $_.File }) -join ", "
    $requested = ($requestedShotNames | ForEach-Object { "'$_'" }) -join ", "
    $matched = ($selectedShots | ForEach-Object { "'$($_.File)'" }) -join ", "
    throw "One or more requested screenshots were not found. Requested: $requested. Matched: $matched. Known screenshots: $known"
}

foreach ($theme in $Theme) {
    foreach ($shot in $selectedShots) {
        Invoke-Capture -Theme $theme -Tab $shot.Tab -FileName $shot.File -GenerateTraffic ([bool]$shot.Traffic) -Surface $shot.Surface
    }
}

Write-Host ""
Write-Host "Screenshot report:"
foreach ($result in $captureResults) {
    Write-Host (" - {0}/{1}: {2}x{3}" -f $result.Theme, $result.File, $result.Width, $result.Height)
}
