# Called by build.ps1 -Package after the offline tests pass.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$exe = Join-Path $PSScriptRoot 'out\LocalProxyKit.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$prefix = "LocalProxyKit-v$version"
$dist = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($dist)

# Each ZIP is made from a closed list. No recursive copies, environment dumps or logs.
function Write-ReleaseArchive([string]$name, [string[]]$files, [bool]$source) {
    $output = Join-Path $dist "$name.zip"
    $tmp = Join-Path $dist ([Guid]::NewGuid().ToString('N')+'.tmp')
    try {
        $archive = [IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                $path = Join-Path $PSScriptRoot $file
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Expected a regular file: $file"
                }
                if ($source) { $entry = "$prefix/$file" }
                else { $entry = [IO.Path]::GetFileName($file) }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$path,$entry)
            }
        } finally { $archive.Dispose() }
        if ([IO.File]::Exists($output)) {
            [IO.File]::Replace($tmp,$output,[System.Management.Automation.Language.NullString]::Value)
        }
        else { [IO.File]::Move($tmp,$output) }
    } finally {
        if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
    }
    $hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
    return "$hash  $name.zip"
}

$binFiles = @('out/LocalProxyKit.exe','docs/QuickStart.txt','LICENSE')
$repoFiles = @(
    '.github/workflows/windows.yml','.gitignore','LICENSE','README.md','README.en.md',
    'CHANGELOG.md','SECURITY.md','CONTRIBUTING.md','build.ps1','package.ps1',
    'docs/QuickStart.txt','docs/Compatibility.md','assets/ready-zh.png','assets/ready-en.png',
    'assets/partial-zh.png','assets/done-dark.png',
    'src/App.cs','src/Configuration.cs','src/Discovery.cs','src/IconBuilder.cs','src/Lang.cs',
    'src/PackagePath.cs','src/Panel.cs','src/Presentation.cs','src/ProxyTest.cs','src/Settings.cs','src/WindowsState.cs',
    'src/Window.xaml','tests/DiscoveryTests.cs','tests/NetworkTests.cs','tests/SettingsTests.cs','tests/Tests.cs'
)
$lines = @(
    Write-ReleaseArchive "$prefix-win-x64" $binFiles $false
    Write-ReleaseArchive "$prefix-source" $repoFiles $true
)
[IO.File]::WriteAllLines((Join-Path $dist 'SHA256SUMS.txt'),[string[]]$lines,[Text.Encoding]::ASCII)
[IO.File]::WriteAllLines((Join-Path $dist "SHA256SUMS-v$version.txt"),[string[]]$lines,[Text.Encoding]::ASCII)
$lines
