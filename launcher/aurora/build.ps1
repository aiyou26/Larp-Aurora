# SPDX-License-Identifier: GPL-3.0-or-later
param([string]$Destination=(Join-Path $PSScriptRoot '..\..\target\aurora\desktop'), [switch]$Test)
$ErrorActionPreference='Stop'
if($Test -and !$PSBoundParameters.ContainsKey('Destination')){
    $Destination=Join-Path $PSScriptRoot '..\..\..\AuroraTests'
}
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dest=(New-Item -ItemType Directory -Force -Path $Destination).FullName
$flags=@('/nologo','/optimize+','/platform:x64','/codepage:65001',"/resource:$PSScriptRoot\Main.xaml,Main.xaml",
    "/reference:$net\WPF\PresentationFramework.dll","/reference:$net\WPF\PresentationCore.dll","/reference:$net\WPF\WindowsBase.dll",
    '/reference:System.Windows.Forms.dll','/reference:System.IO.Compression.dll','/reference:System.Xaml.dll','/reference:System.Xml.Linq.dll','/reference:System.Web.Extensions.dll')
$assets=Join-Path $dest 'build'
New-Item -ItemType Directory -Force -Path $assets | Out-Null
& "$net\csc.exe" @flags '/target:exe' "/out:$assets\Bake.exe" "$PSScriptRoot\Sky.cs" "$PSScriptRoot\Bake.cs"
if($LASTEXITCODE -ne 0){throw 'Artwork build failed'}
& "$assets\Bake.exe" "$assets\sky.png" "$assets\icon.ico"
if($LASTEXITCODE -ne 0){throw 'Artwork render failed'}
$flags+="/resource:$assets\sky.png,sky.png","/win32icon:$assets\icon.ico"
$flags+="/resource:$PSScriptRoot\runtime.txt,runtime.txt"
$manifest=Join-Path $PSScriptRoot '..\..\Cargo.toml'
& cargo run --locked --offline --quiet --manifest-path $manifest -p larp-settings-core --example aurora_profiles -- "$assets\profiles.txt"
if($LASTEXITCODE -ne 0){throw 'Profile generation failed'}
# Keep the Windows file version and launcher caption in sync with Cargo.
$versionLine = Select-String -LiteralPath $manifest -Pattern '^version\s*=\s*"(\d+\.\d+\.\d+)"' | Select-Object -First 1
$version = [version]$versionLine.Matches[0].Groups[1].Value
$release = 'V' + $version.ToString(2)
@"
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$release")]
"@ | Set-Content -LiteralPath "$assets\Version.cs" -Encoding UTF8
$flags+="/resource:$assets\profiles.txt,profiles.txt"
$flags+="/resource:$PSScriptRoot\optional.txt,optional.txt"
$flags+="/resource:$PSScriptRoot\openrr.txt,openrr.txt"
$src=@("$assets\Version.cs","$PSScriptRoot\Graphics.cs","$PSScriptRoot\Options.cs","$PSScriptRoot\Preferences.cs","$PSScriptRoot\I18n.cs","$PSScriptRoot\Session.cs","$PSScriptRoot\Aurora.cs","$PSScriptRoot\Runtime.cs","$PSScriptRoot\Setup.cs")
if($Test){
    $flags+='/target:exe','/main:Test',"/out:$dest\Check.exe","$PSScriptRoot\Test.cs"
}else{
    $flags+='/target:winexe',"/out:$dest\Larp-Aurora.exe","/win32manifest:$PSScriptRoot\app.manifest"
}
& "$net\csc.exe" @flags @src
if($LASTEXITCODE -ne 0){throw 'Desktop launcher build failed'}
if($Test){
    & "$dest\Check.exe"
    if($LASTEXITCODE -ne 0){throw 'Launcher checks failed'}
}

