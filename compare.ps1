param([string]$OutDir)
$ErrorActionPreference='Continue'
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
function Keys($k, $wait = 1) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep $wait }
function Click($e, [switch]$Right) { # A real click, as hover and focus matter
  if (!$e) { Note 'MISSING element to click'; return }
  if (!('Mouse' -as [type])) {
    Add-Type 'using System;using System.Runtime.InteropServices;public class Mouse{[DllImport("user32.dll")]public static extern void mouse_event(int f,int x,int y,int d,int e);}'
  }
  $r = $e.Current.BoundingRectangle
  [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($r.X + $r.Width / 2)), ([int]($r.Y + $r.Height / 2))
  Start-Sleep -Milliseconds 600
  if ($Right) { [Mouse]::mouse_event(8, 0, 0, 0, 0); [Mouse]::mouse_event(16, 0, 0, 0, 0) }
  else { [Mouse]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 120; [Mouse]::mouse_event(4, 0, 0, 0, 0) }
  Start-Sleep 2
}

gh release download --repo 0x7c13/Notepads --pattern '*.msixbundle' --dir up 2>&1 | ForEach-Object { Note "$_" }
$b = Get-ChildItem up -Filter *.msixbundle | Select-Object -First 1
Note "Upstream: $($b.Name)"
$store = New-Object System.Security.Cryptography.X509Certificates.X509Store 'TrustedPeople','LocalMachine'
$store.Open('ReadWrite'); $store.Add((Get-AuthenticodeSignature $b.FullName).SignerCertificate); $store.Close()
$run = gh run list --repo $env:GITHUB_REPOSITORY --branch creed8-notepad --workflow build.yml --status success --limit 1 --json databaseId --jq '.[0].databaseId'
gh run download $run --repo $env:GITHUB_REPOSITORY --name Creed8-Notepad --dir ours
$deps = (Get-ChildItem ours -Recurse -Include *.appx, *.msix | Where-Object FullName -match '\\Dependencies\\x64\\').FullName
Import-Certificate (Get-ChildItem ours -Recurse -Filter *.cer | Select-Object -First 1).FullName -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
$ours = (Get-ChildItem ours -Recurse -Include *.msixbundle, *.appxbundle | Select-Object -First 1).FullName
function Try-Menus($file, $label) {
Add-AppxPackage $file -DependencyPath $deps 2>&1 | ForEach-Object { Note "$_" }
$pkg = Get-AppxPackage | Where-Object Name -match 'Notepad' | Where-Object Name -notmatch 'Microsoft' | Select-Object -First 1
Note "Installed: $($pkg.PackageFullName)"
Start-Process explorer.exe "shell:AppsFolder\$($pkg.PackageFamilyName)!App"; Start-Sleep 10
(Window).SetFocus()
function Tabs { (Window).FindAll('Descendants', (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::ListItem))).Count }
Shot "$label-a"; Note "Tabs $(Tabs)"
Click (Find 'MainMenuButton'); Click (Find 'MenuCreateNewButton'); Shot "$label-b"
Note "$label, plain click: tabs $(Tabs)"
Keys '{ESC}'
Click (Find 'MainMenuButton')
$r = (Find 'MenuCreateNewButton').Current.BoundingRectangle
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($r.X + 40)), ([int]($r.Y + 12)); Start-Sleep 1
foreach ($i in 1..4) { [Mouse]::mouse_event(1, 2, 0, 0, 0); Start-Sleep -Milliseconds 80 }
[Mouse]::mouse_event(2,0,0,0,0); Start-Sleep -Milliseconds 90; [Mouse]::mouse_event(4,0,0,0,0); Start-Sleep 2
Note "$label, click after real movement: tabs $(Tabs)"; Shot "$label-c"

(Window).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 3
Remove-AppxPackage $pkg.PackageFullName; Start-Sleep 2
}
Try-Menus $b.FullName 'original'
Try-Menus $ours 'creed8'
