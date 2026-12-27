[CmdletBinding()]
param([switch]$Test, [switch]$Package, [switch]$Preview)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    $fxDir = if ([Environment]::Is64BitOperatingSystem) { "Framework64" } else { "Framework" }
    $framework = Join-Path $env:windir "Microsoft.NET\$fxDir\v4.0.30319"
    $compiler = Join-Path $framework 'csc.exe'
    $netstandard = Join-Path $framework 'netstandard.dll'
    if (!(Test-Path -LiteralPath $compiler) -or !(Test-Path -LiteralPath $netstandard)) {
        throw 'Install .NET Framework 4.8 and retry.'
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $output = (New-Item -ItemType Directory -Force -Path 'bin').FullName
    $cache = (New-Item -ItemType Directory -Force -Path '.packages').FullName
    $dependencies = @{
        'NAudio.Core' = '2940C2DBEABE7736424549227DE3D27F10100858BE56920AB120E4621B7F320C'
        'NAudio.Wasapi' = 'B80830DEB834F01838D87EF6DC3D177DBA5CDE658259BB9820BD60194EE595F1'
    }
    foreach ($id in $dependencies.Keys) {
        $lower = $id.ToLowerInvariant()
        $file = "$lower.2.3.0.nupkg"
        $path = Join-Path $cache $file
        if (!(Test-Path -LiteralPath $path)) {
            Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/$lower/2.3.0/$file" -OutFile $path
        }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $dependencies[$id]) {
            throw "SHA-256 mismatch for $file. Check the local package cache."
        }
        $zip = [IO.Compression.ZipFile]::OpenRead($path)
        try {
            $item = $zip.GetEntry("lib/netstandard2.0/$id.dll")
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item, (Join-Path $output "$id.dll"), $true)
        } finally { $zip.Dispose() }
    }

    $flags = @('/nologo', '/optimize+', '/codepage:65001', '/warnaserror+', '/platform:anycpu',
        '/win32manifest:app.manifest', "/reference:$netstandard", '/reference:bin\NAudio.Core.dll',
        '/reference:bin\NAudio.Wasapi.dll')
    if ($Test -or $Preview -or $Package) {
        & $compiler @flags /target:exe /define:TEST /main:SystemAudioRecorder.Tests /out:bin\Tests.exe src\*.cs tests\*.cs
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        if ($Test -or $Package) {
            & "$output\Tests.exe"
            if ($LASTEXITCODE) { throw 'Tests failed. No package created.' }
        }
        if ($Preview) {
            & "$output\Tests.exe" --preview "$output\preview"
            if ($LASTEXITCODE) { throw 'Could not render preview.' }
        }
    }
    & $compiler @flags /target:winexe /win32icon:docs\recorder.ico /out:bin\SystemAudioRecorder.exe src\*.cs
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
    Copy-Item -LiteralPath 'App.config' -Destination "$output\SystemAudioRecorder.exe.config" -Force
    if ($Package) {
        $version = (Get-Item -LiteralPath "$output\SystemAudioRecorder.exe").VersionInfo.FileVersion
        $release = "SystemAudioRecorder-v$(([version]$version).ToString(3))-Windows.zip"
        $dest = Join-Path $output $release
        $files = @('bin\SystemAudioRecorder.exe','bin\SystemAudioRecorder.exe.config',
            'bin\NAudio.Core.dll','bin\NAudio.Wasapi.dll','LICENSE','THIRD-PARTY-NOTICES.md','docs\QuickStart.txt')
        Compress-Archive -LiteralPath $files -DestinationPath $dest -CompressionLevel Optimal -Force
        $digest = (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$dest.sha256", "$digest  $release" + [Environment]::NewLine, [Text.Encoding]::ASCII)
        Write-Output "Ready: $dest"
        Write-Output "SHA256: $digest"
    }
} finally {
    Pop-Location
}
