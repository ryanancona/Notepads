# Installs or updates Creed8 Notepad for the current user. Started by "Install Creed8 Notepad.cmd".
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$name = 'Creed8.Notepad'
$subject = 'CN=Creed8 Notepad'

function Get-File($filter) {
  $file = Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object Name -like $filter | Select-Object -First 1
  if (!$file) { throw "Some files are missing. Right-click the downloaded zip, choose Extract All, then run the installer from the extracted folder." }
  $file.FullName
}

try {
  if (!([Environment]::Is64BitOperatingSystem)) { throw 'This app needs 64-bit Windows.' }
  if ([Environment]::OSVersion.Version.Build -lt 17763) { throw 'This app needs Windows 10 version 1809 or later. Please run Windows Update first.' }

  $bundle = Get-File '*.*xbundle'
  $certificate = Get-File '*.cer'
  $dependencies = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Dependencies') -File | ForEach-Object FullName)
  Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File | Unblock-File

  $thumbprint = (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $certificate).Thumbprint
  $store = 'Cert:\LocalMachine\TrustedPeople'

  if (!(Test-Path "$store\$thumbprint")) {
    Write-Host 'Step 1 of 2: Trusting this build. Choose Yes when Windows asks.'
    # Only this step needs administrator rights. Each build has its own certificate, so older ones are removed.
    $command = "Get-ChildItem $store | Where-Object Subject -eq '$subject' | Remove-Item; " +
      "Import-Certificate -FilePath '$($certificate.Replace("'", "''"))' -CertStoreLocation $store"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    try {
      Start-Process powershell.exe -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded"
    } catch {
      throw 'Windows needs your permission for this step. Run the installer again and choose Yes.'
    }
    if (!(Test-Path "$store\$thumbprint")) { throw 'The certificate of this build could not be trusted.' }
  }

  Write-Host 'Step 2 of 2: Installing. This can take a minute.'
  Add-AppxPackage -Path $bundle -DependencyPath $dependencies -ForceApplicationShutdown

  $package = Get-AppxPackage $name
  if (!$package) { throw 'Windows did not report an error, but the app is not installed.' }

  Write-Host ''
  Write-Host "Done. Creed8 Notepad $($package.Version) is installed and in your Start menu." -ForegroundColor Green
  Start-Process explorer.exe "shell:AppsFolder\$($package.PackageFamilyName)!App"
  Start-Sleep 3
  exit 0
} catch {
  Write-Host ''
  Write-Host 'Creed8 Notepad was not installed.' -ForegroundColor Red
  Write-Host $_.Exception.Message
  Write-Host ''
  Write-Host 'Your notes are not affected. If you need help, take a screenshot of this window.'
  exit 1
}
