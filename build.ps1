param([switch]$Tests, [switch]$Package)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 on 64-bit Windows.' }
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'out'
[void][IO.Directory]::CreateDirectory($out)
$gen = Join-Path $out 'IconBuilder.exe'
$ico = Join-Path $out 'app.ico'
$exe = Join-Path $out 'LocalProxyKit.exe'
$opts = @('/nologo','/platform:x64','/codepage:65001','/optimize+','/debug-','/warnaserror+')
& $csc @opts '/target:exe' '/r:System.Drawing.dll' "/out:$gen" (Join-Path $src 'IconBuilder.cs')
if ($LASTEXITCODE) { throw 'Failed to compile icon helper' }
& $gen $ico
if ($LASTEXITCODE) { throw 'Failed to generate icon' }
$compile = @("/win32icon:$ico","/resource:$src\Window.xaml,Window.xaml",'/r:System.Web.Extensions.dll')
foreach ($ref in 'WindowsBase','PresentationCore','PresentationFramework','System.Xaml') {
    $path = Join-Path $fx "WPF\$ref.dll"
    if (-not (Test-Path -LiteralPath $path)) { $path = Join-Path $fx "$ref.dll" }
    $compile += "/r:$path"
}
$sourceFiles = @('App','Panel','Presentation','Lang','Settings','Configuration','PackagePath','WindowsState','Discovery','ProxyTest')
foreach ($file in $sourceFiles) { $compile += Join-Path $src "$file.cs" }
& $csc @opts '/target:winexe' "/out:$exe" @compile
if ($LASTEXITCODE) { throw 'Build failed' }
Write-Host "Built $exe"
if ($Tests -or $Package) {
    $test = Join-Path $out 'Tests.exe'
    $testFiles = @('Tests','DiscoveryTests','SettingsTests','NetworkTests')
    $sources = foreach ($file in $testFiles) { Join-Path $PSScriptRoot "tests\$file.cs" }
    & $csc @opts '/target:exe' '/main:Tests' "/out:$test" @compile @sources
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & $test
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
if ($Package) {
    & (Join-Path $PSScriptRoot 'package.ps1')
}
