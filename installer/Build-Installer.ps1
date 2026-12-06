[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$BuildNumber,
    [ValidatePattern('^Janicxz\.SharpCap(?:\.Smoke\.[0-9a-f]{12})?$')]
    [string]$ProductIdentity = 'Janicxz.SharpCap',
    [ValidatePattern('^SharpCap(?: Installer Test [0-9a-f]{12})?$')]
    [string]$ProductName = 'SharpCap'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Inno Setup compilation requires PowerShell 7 on Windows.' }

$source = (Resolve-Path -LiteralPath $PublishDir).ProviderPath
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
foreach ($path in @($source, $destination)) {
    if ($path -match '["{}*?\r\n]') { throw 'Installer paths must not contain quotes, braces, wildcards, or newlines.' }
}
$sourcePrefix = $source.TrimEnd('\') + '\'
if ($destination.TrimEnd('\').Equals($source.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase) -or
    $destination.StartsWith($sourcePrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The installer output directory must be outside the publish directory.'
}

foreach ($file in @('SharpCap.exe', 'SharpCap.dll', 'coreclr.dll', 'BUILD.txt', 'BUILD-NUMBER.txt')) {
    if (!(Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) {
        throw "The verified publish payload is missing $file."
    }
}
$buildStamp = (Get-Content -Raw -LiteralPath (Join-Path $source 'BUILD.txt')).Trim()
if ($buildStamp -notmatch '^[0-9a-f]{40}$') { throw 'BUILD.txt does not contain a commit SHA.' }
$numberStamp = (Get-Content -Raw -LiteralPath (Join-Path $source 'BUILD-NUMBER.txt')).Trim()
if ($numberStamp -cne $BuildNumber.ToString([Globalization.CultureInfo]::InvariantCulture)) {
    throw 'BUILD-NUMBER.txt does not match the requested installer build number.'
}

# Prefer the installed compiler over Chocolatey's PATH shim, which has no Inno file version.
$installed = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
$compilerCommand = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue
$compiler = if ($env:SHARPCAP_ISCC) {
    (Resolve-Path -LiteralPath $env:SHARPCAP_ISCC).ProviderPath
} elseif (Test-Path -LiteralPath $installed -PathType Leaf) {
    $installed
} elseif ($null -ne $compilerCommand) {
    $compilerCommand.Source
} else {
    throw 'Inno Setup 6 compiler not found. Use the windows-2025 CI runner or install Inno Setup 6 from https://jrsoftware.org/.'
}
$compilerVersion = (Get-Item -LiteralPath $compiler).VersionInfo
if ($env:SHARPCAP_ISCC -or ($compilerVersion.FileMajorPart -eq 6 -and $compilerVersion.FileMinorPart -ge 5)) {
    Write-Host "Using Inno Setup $($compilerVersion.FileVersion)"
} else {
    # Some supported Inno command shims have an empty version resource. Query the compiler.
    $banner = (& $compiler '/?' 2>&1 | Out-String)
    if ($banner -notmatch 'Inno Setup\s+6\.(?:[5-9]|[1-9][0-9]+)(?:\.|\s)') {
        throw 'Unsupported compiler. Install Inno Setup 6.5 or later in the Inno Setup 6 series.'
    }
}

[void](New-Item -ItemType Directory -Force -Path $destination)
$installer = Join-Path $destination 'SharpCap-Windows-x64-Setup.exe'
if (Test-Path -LiteralPath $installer) { throw "Refusing to overwrite an existing installer: $installer" }
$defines = @(
    "--define=PublishDir=$source",
    "--define=OutputDir=$destination",
    "--define=BuildNumber=$BuildNumber",
    "--define=ProductIdentity=$ProductIdentity",
    "--define=ProductName=$ProductName"
)
& $compiler @defines (Join-Path $PSScriptRoot 'SharpCap.iss') | Out-Host
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $installer -PathType Leaf)) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}
$installer
