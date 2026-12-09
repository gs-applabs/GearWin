param(
    [Parameter(Mandatory)][string]$Setup,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable CI desktop only.' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class IntroDesktop {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
'@
$root = [System.Windows.Automation.AutomationElement]::RootElement
$children = [System.Windows.Automation.TreeScope]::Children
$descendants = [System.Windows.Automation.TreeScope]::Descendants
$all = [System.Windows.Automation.Condition]::TrueCondition
$report = New-Object 'System.Collections.Generic.List[string]'
$seen = New-Object 'System.Collections.Generic.HashSet[string]'
$introSeen = $false
$finished = $false
$frames = 0
$firstFrame = $null
$lastFrame = $null
$installStarted = $false

function NameOf($element) { ($element.Current.Name -replace '&','').Trim() }
function InvokeButton($element) {
    $pattern = $null
    if ($element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$pattern)) {
        $pattern.Invoke()
        return $true
    }
    return $false
}
function GetIntro {
    Get-CimInstance Win32_Process -Filter "Name='GearWin.exe'" | Where-Object {
        $_.CommandLine -match '(?:^|\s)--installer-intro(?:\s|$)'
    } | Select-Object -First 1
}
function CaptureFrame($processId) {
    $p = Get-Process -Id $processId -ErrorAction SilentlyContinue
    if (-not $p) { return }
    $p.Refresh()
    $h = $p.MainWindowHandle
    if ($h -eq [IntPtr]::Zero -or [IntroDesktop]::GetForegroundWindow() -ne $h) { return }
    $r = New-Object IntroDesktop+Rect
    if (-not [IntroDesktop]::GetWindowRect($h,[ref]$r)) { return }
    $w=$r.Right-$r.Left; $height=$r.Bottom-$r.Top
    if ($w -lt 200 -or $height -lt 150) { return }
    # Exclude the title, skip button and window border. Compare decoded central pixels,
    # not file metadata, focus changes or a visible poster.
    $cw=[int]($w*0.6); $ch=[int]($height*0.55)
    $x=$r.Left+[int]($w*0.2); $y=$r.Top+[int]($height*0.23)
    $bitmap=New-Object System.Drawing.Bitmap($cw,$ch)
    $graphics=[System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($x,$y,0,0,$bitmap.Size)
        $file=Join-Path $Out ("intro-frame-{0:D3}.png" -f $script:frames)
        $bitmap.Save($file,[System.Drawing.Imaging.ImageFormat]::Png)
        $hash=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        [void]$seen.Add($hash)
        $script:frames++
        if ($null -eq $script:firstFrame) { $script:firstFrame=Get-Date }
        $script:lastFrame=Get-Date
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}

$log = Join-Path $Out 'interactive-setup.log'
$setupProc = Start-Process -FilePath (Resolve-Path $Setup).Path -ArgumentList @('/LANG=english','/NORESTART',('/LOG="{0}"' -f $log)) -PassThru
$deadline=(Get-Date).AddMinutes(8)
try {
    while ((Get-Date) -lt $deadline) {
        $intro=GetIntro
        if ($intro) {
            if (-not $installStarted) { throw 'Unexpected intro before Install was invoked.' }
            if (-not $introSeen) {
                $introSeen=$true
                $report.Add('Automatic installer-intro child process observed (never launched directly by this test).')
            }
            CaptureFrame $intro.ProcessId
            Start-Sleep -Milliseconds 700
            continue
        }
        $setupProc.Refresh()
        if ($setupProc.HasExited) { $finished=($setupProc.ExitCode -eq 0); break }
        $wizard=$root.FindAll($children,$all) | Where-Object {
            $_.Current.Name -match '(?i)setup.*gearwin|gearwin.*setup' -and $_.Current.IsEnabled
        } | Select-Object -First 1
        if ($wizard) {
            try {
                $elements=$wizard.FindAll($descendants,$all)
                $introCheck=$elements | Where-Object {
                    $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::CheckBox -and (NameOf $_) -match '(?i)intro'
                }
                if ($introCheck) { throw 'Unexpected optional intro checkbox.' }
                $accept=$elements | Where-Object {
                    $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::RadioButton -and
                    (NameOf $_) -eq 'I accept the agreement' -and $_.Current.IsEnabled
                } | Select-Object -First 1
                if ($accept) {
                    $selection=$null
                    if ($accept.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)) { $selection.Select() }
                }
                $buttons=$elements | Where-Object {
                    $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and $_.Current.IsEnabled -and -not $_.Current.IsOffscreen
                }
                foreach ($button in $buttons) {
                    $name=NameOf $button
                    if ($name -match '^(Next|Next >|Install)$') {
                        if ($name -eq 'Install') { $installStarted=$true }
                        if (InvokeButton $button) { $report.Add("Wizard action: $name"); break }
                    }
                    if ($name -eq 'Finish') {
                        if (-not $introSeen) { throw 'Installer reached Finish without automatically launching the intro.' }
                        foreach ($item in $elements | Where-Object {
                            $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::CheckBox -and
                            (NameOf $_) -match '(?i)^launch.*gearwin'
                        }) {
                            $toggle=$null
                            if ($item.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern,[ref]$toggle) -and $toggle.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) { $toggle.Toggle() }
                        }
                        if (InvokeButton $button) { $report.Add('Wizard action: Finish'); break }
                    }
                }
            } catch [System.Windows.Automation.ElementNotAvailableException] { }
        }
        Start-Sleep -Milliseconds 500
    }
    if (-not $finished) { throw 'Interactive installer did not finish successfully.' }
    if (-not $introSeen) { throw 'Intro process was never observed.' }
    if ($seen.Count -lt 3 -or $null -eq $firstFrame -or ($lastFrame-$firstFrame).TotalSeconds -lt 2) {
        throw "Moving video not confirmed: $frames captured frames, $($seen.Count) distinct."
    }
    $master=Join-Path $env:ProgramFiles 'GearWin - Complete PC Care\Assets\intro\intro.webm'
    if ((Get-FileHash -LiteralPath $master -Algorithm SHA256).Hash -ne 'C667F04368A16F1A338ED26F630419DF3E8C34D0B9A60B99ADDA0A5CCF361BF9') { throw 'Installed intro hash mismatch.' }
    $report.Add("PASS: automatic visible intro, $frames samples / $($seen.Count) distinct central frames, approved installed asset hash, installer exit 0.")
    $report.Add('Audio output not measured. Server desktop evidence is not physical Windows client/hardware certification.')
} catch {
    $report.Add("FAIL: $($_.Exception.Message)")
    throw
} finally {
    $report | Set-Content -Encoding UTF8 (Join-Path $Out 'report.txt')
    if ($env:GITHUB_STEP_SUMMARY) { $report | Add-Content -Encoding UTF8 $env:GITHUB_STEP_SUMMARY }
    Get-Process GearWin -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    if (-not $setupProc.HasExited) { Stop-Process -Id $setupProc.Id -Force -ErrorAction SilentlyContinue }
}
