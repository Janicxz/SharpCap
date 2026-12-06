[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][ValidateRange(2, 2147483647)][int]$BuildNumber
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Installer smoke testing requires PowerShell 7 on Windows.' }

$source = (Resolve-Path -LiteralPath $PublishDir).ProviderPath
$id = [Guid]::NewGuid().ToString('N').Substring(0, 12)
$identity = "Janicxz.SharpCap.Smoke.$id"
$name = "SharpCap Installer Test $id"
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $temp "SharpCap-installer-smoke-$id"
$installDirectory = Join-Path $root 'Installed App'
$fixture = Join-Path $root 'Previous Payload'
$setupLog = Join-Path $root 'install.log'
$upgradeLog = Join-Path $root 'upgrade.log'
$uninstallLog = Join-Path $root 'uninstall.log'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "Janicxz\$name.lnk"
$hkcu = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${identity}_is1"
$hklm = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${identity}_is1"
$runSubkey = 'Software\Microsoft\Windows\CurrentVersion\Run'
$verbSubkey = "Software\Classes\SystemFileAssociations\{0}\shell\$identity.OpenImage"
$registrySmoke = ($env:GITHUB_ACTIONS -ceq 'true')
$registry = $null
$runFixture = $false
$registryFixtures = [Collections.Generic.List[string]]::new()

function Add-VerbFixture {
    param([string]$Extension, [string]$Command, [switch]$ExtraValue)
    $subkey = $verbSubkey -f $Extension
    $existing = $registry.OpenSubKey($subkey)
    if ($null -ne $existing) {
        $existing.Dispose()
        throw "The isolated Explorer test identity already exists: $subkey."
    }
    $verb = $registry.CreateSubKey($subkey)
    $registryFixtures.Add($subkey)
    try {
        $verb.SetValue('SharpCapOwner', "$identity.OpenImage.v1", 'String')
        $verb.SetValue('', 'Open in SharpCap', 'String')
        if ($ExtraValue) { $verb.SetValue('ThirdPartyFixture', 'Preserve me', 'String') }
        $commandKey = $verb.CreateSubKey('command')
        try { $commandKey.SetValue('', $Command, 'String') } finally { $commandKey.Dispose() }
    } finally { $verb.Dispose() }
}

function Assert-VerbFixture {
    param([string]$Extension, [bool]$Expected)
    $verb = $registry.OpenSubKey(($verbSubkey -f $Extension))
    try {
        if (($null -ne $verb) -ne $Expected) {
            throw "Unexpected uninstall behavior for Explorer fixture $Extension."
        }
        if ($Extension -eq '.jpeg' -and $Expected -and $verb.GetValue('ThirdPartyFixture') -cne 'Preserve me') {
            throw 'Uninstall changed an unknown Explorer value.'
        }
    } finally { if ($null -ne $verb) { $verb.Dispose() } }
}


function Invoke-SmokeProcess {
    param([string]$File, [string[]]$Arguments, [string]$WorkingDirectory, [int]$TimeoutSeconds = 120)

    $process = Start-Process -FilePath $File -ArgumentList $Arguments -WorkingDirectory $WorkingDirectory -WindowStyle Hidden -PassThru
    try {
        if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -ErrorAction SilentlyContinue
            throw "Timed out: $([IO.Path]::GetFileName($File))."
        }
        if ($process.ExitCode -ne 0) {
            throw "$([IO.Path]::GetFileName($File)) exited with code $($process.ExitCode)."
        }
    } finally {
        $process.Dispose()
    }
}

function Assert-Installation {
    param([int]$ExpectedBuild, [string]$ExpectedCommit)

    $exe = Join-Path $installDirectory 'SharpCap.exe'
    foreach ($path in @($exe, (Join-Path $installDirectory 'coreclr.dll'), $shortcut, $hkcu)) {
        if (!(Test-Path -LiteralPath $path)) { throw "Missing installed item: $path" }
    }
    if (Test-Path -LiteralPath $hklm) { throw 'The installer wrote a machine-wide uninstall registration.' }
    $entry = Get-ItemProperty -LiteralPath $hkcu
    if ($entry.DisplayVersion -cne "build-$ExpectedBuild") { throw 'Incorrect installed version registration.' }
    $wsh = New-Object -ComObject WScript.Shell
    try {
        $shortcutData = $wsh.CreateShortcut($shortcut)
        try {
            if ($shortcutData.TargetPath -ine $exe) { throw 'The Start menu shortcut targets the wrong file.' }
        } finally {
            [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shortcutData)
        }
    } finally {
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($wsh)
    }

    $stamp = (Get-Content -Raw -LiteralPath (Join-Path $installDirectory 'BUILD.txt')).Trim()
    $number = (Get-Content -Raw -LiteralPath (Join-Path $installDirectory 'BUILD-NUMBER.txt')).Trim()
    if ($stamp -cne $ExpectedCommit -or $number -cne $ExpectedBuild.ToString([Globalization.CultureInfo]::InvariantCulture)) {
        throw 'Installed payload does not match the requested build.'
    }
    $expectedHash = (Get-FileHash -LiteralPath (Join-Path $source 'SharpCap.exe') -Algorithm SHA256).Hash
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -cne $expectedHash) {
        throw 'Installed executable differs from the verified publish artifact.'
    }
    Invoke-SmokeProcess -File $exe -Arguments @('--smoke-test') -WorkingDirectory $installDirectory -TimeoutSeconds 45
}

if (Test-Path -LiteralPath $root) { throw 'The unique smoke directory already exists.' }
if ((Test-Path -LiteralPath $hkcu) -or (Test-Path -LiteralPath $hklm) -or (Test-Path -LiteralPath $shortcut)) {
    throw 'The isolated installer test identity is already in use.'
}
[void](New-Item -ItemType Directory -Path $fixture -Force)
$passed = $false
try {
    $previous = $BuildNumber - 1
    Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $fixture -Recurse -Force
    # This fixture differs in build stamp only; it is not an actual historical release.
    [IO.File]::WriteAllText((Join-Path $fixture 'BUILD.txt'), (('0' * 40) + "`n"))
    [IO.File]::WriteAllText((Join-Path $fixture 'BUILD-NUMBER.txt'), "$previous`n")
    $builder = Join-Path $PSScriptRoot 'Build-Installer.ps1'
    $oldSetup = & $builder -PublishDir $fixture -OutputDir (Join-Path $root 'Previous Output') -BuildNumber $previous -ProductIdentity $identity -ProductName $name
    $setup = & $builder -PublishDir $source -OutputDir (Join-Path $root 'Current Output') -BuildNumber $BuildNumber -ProductIdentity $identity -ProductName $name

    $quiet = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-')
    Invoke-SmokeProcess -File $oldSetup -Arguments ($quiet + @("/DIR=`"$installDirectory`"", "/LOG=`"$setupLog`"")) -WorkingDirectory $root
    Assert-Installation -ExpectedBuild $previous -ExpectedCommit ('0' * 40)

    $sentinel = Join-Path $installDirectory 'keep-user-file.txt'
    [IO.File]::WriteAllText($sentinel, 'Not owned by the installer.')
    # Intentionally omit /DIR: upgrades should reuse the existing per-user location.
    Invoke-SmokeProcess -File $setup -Arguments ($quiet + @("/LOG=`"$upgradeLog`"")) -WorkingDirectory $root
    $currentCommit = (Get-Content -Raw -LiteralPath (Join-Path $source 'BUILD.txt')).Trim()
    Assert-Installation -ExpectedBuild $BuildNumber -ExpectedCommit $currentCommit

    if ($registrySmoke) {
        $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey('CurrentUser', 'Registry64')
        $run = $registry.CreateSubKey($runSubkey)
        try {
            if ($run.GetValueNames() -icontains $identity) { throw 'The startup test identity already exists.' }
            $exe = Join-Path $installDirectory 'SharpCap.exe'
            $run.SetValue($identity, ('"{0}" --startup' -f $exe), 'String')
            # Record ownership only after successfully creating the unique test value.
            $runFixture = $true
        } finally { $run.Dispose() }
        Add-VerbFixture -Extension '.png' -Command ('"{0}" --open "%1"' -f $exe)
        Add-VerbFixture -Extension '.jpg' -Command ('"{0}" --open "%1"' -f (Join-Path $root 'Portable\SharpCap.exe'))
        Add-VerbFixture -Extension '.jpeg' -Command ('"{0}" --open "%1"' -f $exe) -ExtraValue
    }

    $uninstallers = @(Get-ChildItem -LiteralPath $installDirectory -Filter 'unins*.exe' -File)
    if ($uninstallers.Count -ne 1) { throw 'Expected one uninstaller after the upgrade.' }
    Invoke-SmokeProcess -File $uninstallers[0].FullName -Arguments (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$uninstallLog`"")) -WorkingDirectory $root

    $deadline = (Get-Date).AddSeconds(30)
    while (((Test-Path -LiteralPath (Join-Path $installDirectory 'SharpCap.exe')) -or
        (Test-Path -LiteralPath $uninstallers[0].FullName)) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
    }
    if (!(Test-Path -LiteralPath $sentinel) -or (Get-Content -Raw -LiteralPath $sentinel) -cne 'Not owned by the installer.') {
        throw 'Setup or uninstall touched a file it did not own.'
    }
    $remaining = @(Get-ChildItem -LiteralPath $installDirectory -Force -Recurse -File)
    if ($remaining.Count -ne 1 -or $remaining[0].FullName -ine $sentinel) {
        throw 'Uninstall left unexpected installed files.'
    }
    foreach ($path in @($shortcut, $hkcu, $hklm)) {
        if (Test-Path -LiteralPath $path) { throw "Uninstall left $path." }
    }
    if ($registrySmoke) {
        $run = $registry.OpenSubKey($runSubkey)
        try {
            if ($run.GetValueNames() -icontains $identity) { throw 'Uninstall left its owned startup registration.' }
        } finally { $run.Dispose() }
        Assert-VerbFixture -Extension '.png' -Expected $false
        Assert-VerbFixture -Extension '.jpg' -Expected $true
        Assert-VerbFixture -Extension '.jpeg' -Expected $true
    }
    $passed = $true
    Write-Output 'SharpCap installer smoke: PASS (per-user install, verified app, fixture upgrade, and clean uninstall)'
} finally {
    if ($null -ne $registry) {
        try {
            if ($runFixture) {
                $run = $registry.OpenSubKey($runSubkey, $true)
                try { $run.DeleteValue($identity, $false) } finally { $run.Dispose() }
            }
            foreach ($subkey in $registryFixtures) { $registry.DeleteSubKeyTree($subkey, $false) }
        } finally { $registry.Dispose() }
    }
    if ($passed) {
        $resolvedRoot = (Resolve-Path -LiteralPath $root).ProviderPath
        if (![IO.Path]::GetDirectoryName($resolvedRoot).TrimEnd('\').Equals($temp.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase) -or
            [IO.Path]::GetFileName($resolvedRoot) -cne "SharpCap-installer-smoke-$id") {
            throw 'Unexpected installer smoke directory; refusing cleanup.'
        }
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    } else {
        Write-Warning "Installer smoke fixtures kept at $root"
        foreach ($log in @($setupLog, $upgradeLog, $uninstallLog)) {
            if (Test-Path -LiteralPath $log) {
                Write-Host "Last lines of $log"
                Get-Content -LiteralPath $log -Tail 35 | Out-Host
            }
        }
        $testUninstaller = Get-ChildItem -LiteralPath $installDirectory -Filter 'unins*.exe' -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($testUninstaller) {
            try {
                Invoke-SmokeProcess -File $testUninstaller.FullName -Arguments @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -WorkingDirectory $root
            } catch {
                Write-Warning 'Could not clean up the isolated test install.'
            }
        }
    }
}
