[CmdletBinding()]
param(
    [ValidateSet('Companion', 'Desktop', 'Both')]
    [string] $Target = 'Both',
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root 'artifacts/enhanced'
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)

function Invoke-DotNet {
    param([string[]] $Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) failed with exit code $LASTEXITCODE."
    }
}

Push-Location $root
try {
    if ($Target -eq 'Both' -or $Target -eq 'Companion') {
        $companion = Join-Path $OutputDirectory 'companion-win-x64'
        Invoke-DotNet -Arguments @(
            'publish', 'RHI.Enhanced.Tool/RHI.Enhanced.Tool.csproj', '-c', 'Release', '-r', 'win-x64',
            '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true',
            '-p:DebugType=none', '-o', $companion
        )
        Copy-Item 'LICENSE' $companion
        Copy-Item 'docs/enhanced/example-profile.json' $companion
        Write-Host "Companion published to $companion"
    }

    if ($Target -eq 'Both' -or $Target -eq 'Desktop') {
        if ($env:OS -ne 'Windows_NT') {
            throw 'The WinUI desktop publish requires Windows. Use -Target Companion for a cross-publish.'
        }
        $desktop = Join-Path $OutputDirectory 'desktop-win-x64'
        Invoke-DotNet -Arguments @(
            'publish', 'RenoDXCommander/RenoDXCommander.csproj', '-c', 'Release', '-r', 'win-x64',
            '-p:Platform=x64', '--self-contained', 'true', '-o', $desktop
        )

        # Keep each companion's publish output out of the desktop runtime directory.
        foreach ($tool in @('RHI.DropHelper', 'RHI.Cli')) {
            $toolOutput = Join-Path $OutputDirectory "desktop-tools/$tool"
            Invoke-DotNet -Arguments @(
                'publish', "$tool/$tool.csproj", '-c', 'Release', '-r', 'win-x64',
                '-p:Platform=x64', '--self-contained', 'true', '-p:PublishSingleFile=true',
                '-p:IncludeNativeLibrariesForSelfExtract=true', '-o', $toolOutput
            )
            Copy-Item (Join-Path $toolOutput "$tool.exe") $desktop
        }
        Copy-Item 'RenoDXCommander/reshade.rdr2.ini' $desktop
        Copy-Item 'LICENSE' $desktop
        $marker = Join-Path $desktop 'portable.mode'
        if (-not (Test-Path $marker)) {
            New-Item -Path $marker -ItemType File | Out-Null
        }
        Write-Host "Desktop published to $desktop"
    }
}
finally {
    Pop-Location
}
