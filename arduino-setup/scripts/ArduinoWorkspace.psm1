Set-StrictMode -Version Latest

function Resolve-NessBikeOutputDirectory {
    param([Parameter(Mandatory = $true)][string] $Path)
    $resolvedPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    $sourceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    $repositoryRoot = [IO.Path]::GetFullPath((Join-Path $sourceRoot '..'))
    $protectedRoots = @($sourceRoot)
    if (Test-Path -LiteralPath (Join-Path $repositoryRoot '.git')) { $protectedRoots += $repositoryRoot }
    foreach ($root in $protectedRoots) {
        $prefix = $root.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        if ($resolvedPath.Equals($root, [StringComparison]::OrdinalIgnoreCase) -or
            $resolvedPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Choose an output directory outside the source repository.'
        }
    }
    $resolvedPath
}

function Get-NessBikeArduinoWorkspace {
    param([string] $CacheDirectory)
    if ([string]::IsNullOrWhiteSpace($CacheDirectory)) {
        $localData = [Environment]::GetFolderPath('LocalApplicationData')
        if ([string]::IsNullOrWhiteSpace($localData)) { throw 'Local application data directory is unavailable. Specify -CacheDirectory.' }
        $CacheDirectory = Join-Path $localData 'NessBike/arduino-setup'
    }
    $cacheRoot = Resolve-NessBikeOutputDirectory -Path $CacheDirectory
    [pscustomobject]@{
        CacheDirectory = $cacheRoot
        CliPath = Join-Path $cacheRoot 'cli/arduino-cli.exe'
        ConfigurationPath = Join-Path $cacheRoot 'arduino-cli.yaml'
        BuildDirectory = Join-Path $cacheRoot 'build/NessBikeSensor'
        SketchDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../NessBikeSensor'))
    }
}

function Get-NessBikeArduinoToolchain {
    param([string] $CacheDirectory)
    $workspace = Get-NessBikeArduinoWorkspace -CacheDirectory $CacheDirectory
    foreach ($path in @($workspace.CliPath, $workspace.ConfigurationPath)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw 'Arduino CLI is not set up in this cache. Run scripts/Setup-Arduino.ps1 first, using the same -CacheDirectory.'
        }
    }
    $workspace
}

Export-ModuleMember -Function Resolve-NessBikeOutputDirectory, Get-NessBikeArduinoWorkspace, Get-NessBikeArduinoToolchain
