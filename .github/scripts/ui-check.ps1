# Installs the built app on the runner, uses it like a person would and takes screenshots
param([string]$PackageDir, [string]$OutDir)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
$log = Join-Path $OutDir 'result.txt'
function Note($text) { Write-Host $text; Add-Content -Path $log -Value $text -Encoding UTF8 }
function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save((Join-Path $OutDir "$name.png")); $bmp.Dispose()
}
function Window {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ClassNameProperty), 'ApplicationFrameWindow'
  [System.Windows.Automation.AutomationElement]::RootElement.FindFirst('Children', $c)
}
function Find($id) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::AutomationIdProperty), $id
  $w = Window; if ($w) { $w.FindFirst('Descendants', $c) }
}
function Invoke-Element($id) {
  $e = Find $id
  if (!$e) { Note "MISSING element $id"; return }
  $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2
}
function Keys($k, $wait = 1) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep $wait }
function Check($name, $ok) { Note ("{0} {1}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $name) }
function Start-App {
  Start-Process explorer.exe "shell:AppsFolder\$($script:pkg.PackageFamilyName)!App"
  for ($i = 0; $i -lt 30 -and !(Window); $i++) { Start-Sleep 1 }
  Start-Sleep 5
  $w = Window
  if ($w) { try { $w.SetFocus() } catch {} }
}
function Stop-App { # Close the window like a person would, so closing is tested too
  $w = Window; if ($w) { $w.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
  Start-Sleep 5
}

try {
  # On a normal PC Documents access is on. This server image may have it off, so report and allow it.
  $consent = 'SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\documentsLibrary'
  foreach ($key in "HKLM:\$consent", "HKCU:\$consent") {
    Note "$key = $((Get-ItemProperty $key -ErrorAction SilentlyContinue).Value)"
    New-Item $key -Force -ErrorAction SilentlyContinue | Out-Null
    Set-ItemProperty $key Value Allow
  }

  $notes = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Notes'
  function Install { # The way a person does it. CI is set here, so a failure does not wait for a key.
    & cmd.exe /c "`"$PackageDir\Install Creed8 Notepad.cmd`"" 2>&1 | ForEach-Object { Note "  installer: $_" }
    $script:pkg = Get-AppxPackage Creed8.Notepad
    for ($i = 0; $i -lt 30 -and !(Window); $i++) { Start-Sleep 1 }
    Start-Sleep 5
  }

  # Update: install an earlier build, write a note with it, then run the new installer over it
  foreach ($run in (gh run list --repo $env:GITHUB_REPOSITORY --workflow build.yml --branch creed8-notepad --limit 6 --json databaseId --jq '.[].databaseId')) {
    if ($run -eq $env:GITHUB_RUN_ID) { continue }
    $ErrorActionPreference = 'Continue'
    gh run download $run --repo $env:GITHUB_REPOSITORY --name Creed8-Notepad --dir earlier 2>&1 | Out-Null
    $ErrorActionPreference = 'Stop'
    if (Test-Path earlier) { break }
  }
  if (Test-Path earlier) {
    Import-Certificate (Get-ChildItem earlier -Recurse -Filter *.cer | Select-Object -First 1).FullName -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
    $deps = (Get-ChildItem earlier -Recurse -Include *.appx, *.msix | Where-Object FullName -match '\\Dependencies\\(x64\\)?[^\\]+$').FullName
    Add-AppxPackage (Get-ChildItem earlier -Recurse -Include *.msixbundle, *.appxbundle | Select-Object -First 1).FullName -DependencyPath $deps
    $script:pkg = Get-AppxPackage Creed8.Notepad
    $oldVersion = $pkg.Version
    Start-App
    Keys 'Written before the update' 4
    Install # While the app is open, as people will do
    Note "Updated $oldVersion to $($pkg.Version)"
    Check 'installer updates' ([version]$pkg.Version -gt [version]$oldVersion)
    Check 'old certificates are removed' (@(Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=Creed8 Notepad').Count -eq 1)
    Check 'note survives the update' ((Get-Content -Raw "$notes\Untitled.txt") -match 'Written before the update')
    Check 'tab survives the update' ((Find 'NoteDateText') -and (Find 'PathIndicator').Current.Name -match 'Untitled.txt$')
    Shot '00-updated'
    Stop-App
    Remove-AppxPackage $pkg.PackageFullName
    Remove-Item $notes -Recurse -Force
  } else { Note 'SKIPPED update check, no earlier build found' }

  # A note where the first version saved it
  $old = Join-Path (Split-Path $notes) "Creed8.Notepad_wefpabq7yqsjw!App\Notes"
  New-Item -ItemType Directory -Force $old | Out-Null
  Set-Content "$old\Old note.txt" 'Saved by the first version'
  Install
  Check 'installs' ($null -ne $pkg)
  # Windows asks once whether the app may use Documents
  $yes = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst('Descendants',
    (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Yes'))
  Shot '0-permission'
  Note "Permission question shown: $($null -ne $yes)"
  if ($yes) { $yes.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 5 }
  Check 'moves notes of the first version' (Test-Path "$notes\Old note.txt")
  Check 'window opens' ($null -ne (Window))
  Shot '1-first-launch'
  Keys 'Reply to the hosting question{ENTER}Finish the homepage review' 4
  Shot '2-typed'
  Check 'auto saves new note' (Test-Path "$notes\Untitled.txt")
  if (Test-Path "$notes\Untitled.txt") { Note (Get-Content -Raw "$notes\Untitled.txt") }
  if (!(Test-Path "$notes\Untitled.txt")) {
    $found = Get-ChildItem (Split-Path $notes) -Recurse -Filter 'Untitled.txt' | Select-Object -First 1
    if ($found) { Note "Saved in $($found.DirectoryName) instead"; $notes = $found.DirectoryName } else { New-Item -ItemType Directory -Force $notes | Out-Null }
  }
  Keys '^n' 2
  Keys 'Second note' 1
  Stop-App
  Check 'saves on close' ((Get-ChildItem $notes -Filter *.txt | Get-Content -Raw) -match 'Second note')
  Start-App
  Shot '3-reopened'
  if (Test-Path "$PSScriptRoot\ui-check-notes.ps1") { . "$PSScriptRoot\ui-check-notes.ps1" }
} catch {
  Note "ERROR $_ $($_.ScriptStackTrace)"
  Shot 'error'
}
Get-ChildItem "$env:LOCALAPPDATA\Packages\Creed8.Notepad*" -Recurse -Filter *.log -ErrorAction SilentlyContinue |
  ForEach-Object { Select-String $_.FullName -Pattern 'Error|Exception' | Select-Object -Last 8 | ForEach-Object { Note $_.Line } }
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2; StartTime = (Get-Date).AddMinutes(-10) } -ErrorAction SilentlyContinue |
  Where-Object Message -match 'Notepad' | Select-Object -First 3 | ForEach-Object { Note $_.Message }
Get-Content $log
if (Select-String $log -Pattern 'FAIL|ERROR|MISSING' -CaseSensitive) { exit 1 }
