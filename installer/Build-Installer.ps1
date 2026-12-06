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

$compilerCommand = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue
$compiler = if ($null -ne $compilerCommand) {
    $compilerCommand.Source
} else {
    Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
}
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Inno Setup 6 compiler not found. Use the windows-2025 CI runner or install Inno Setup 6 from https://jrsoftware.org/.'
}
$compilerVersion = [version](Get-Item -LiteralPath $compiler).VersionInfo.FileVersionRaw
if ($compilerVersion -lt [version]'6.5' -or $compilerVersion.Major -ne 6) {
    throw "Unsupported Inno Setup $compilerVersion. Install current Inno Setup 6."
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
