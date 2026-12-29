[CmdletBinding()]
param([switch]$Test,[string]$OutputDirectory=(Join-Path $PSScriptRoot 'artifacts'))
$ErrorActionPreference='Stop'
$dir=[IO.Path]::GetFullPath($OutputDirectory)
$src=Join-Path $PSScriptRoot 'src'
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dotnet=(Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$version=(& $dotnet --version).Trim()
$csc=Join-Path (Split-Path $dotnet -Parent) "sdk\$version\Roslyn\bincore\csc.dll"
if(!(Test-Path -LiteralPath $csc)){throw 'Install the Windows .NET SDK (8 or later) to compile.'}
$null=[IO.Directory]::CreateDirectory($dir)
$common=@('/nologo','/langversion:latest','/target:winexe','/debug-','/optimize+','/deterministic','/platform:x64','/nostdlib+','/nullable:enable','/utf8output','/codepage:65001',"/win32manifest:$src\app.manifest","/win32icon:$src\CodexLink.ico","/resource:$src\CodexLink.ico,CodexLink.ico")
foreach($asm in 'mscorlib','System','System.Core','System.Xml','System.Web.Extensions','System.Net.Http','System.Security','System.Runtime.Serialization','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationTypes','WPF\UIAutomationProvider','System.Xaml'){
    $common+="/reference:$fw\$asm.dll"
}
$files=(Get-ChildItem -LiteralPath $src -Filter '*.cs').FullName
& $dotnet $csc @common "/out:$dir\CodexLink.exe" $files
if($LASTEXITCODE){throw 'Build failed'}
if($Test){
    & $dotnet $csc @common '/target:exe' '/main:Checks' "/out:$dir\CodexLink.Tests.exe" $files "$PSScriptRoot\tests\Program.cs"
    if($LASTEXITCODE){throw 'Test build failed'}
    & "$dir\CodexLink.Tests.exe"
    if($LASTEXITCODE){throw 'Tests failed'}
}
Get-FileHash -LiteralPath "$dir\CodexLink.exe" -Algorithm SHA256
