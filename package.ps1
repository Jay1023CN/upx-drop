# SPDX-License-Identifier: GPL-2.0-or-later
param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (!$SkipBuild) { & "$root\build.ps1" }
$sourceVersion = Get-Content -LiteralPath "$root\src\Updater.cs" -Raw
$version = [regex]::Match($sourceVersion, 'CurrentVersion = "([^"]+)"').Groups[1].Value
if ($version -notmatch '^\d{4}\.\d{4}\.[1-9]\d*$') { throw 'Release version must use yyyy.MMdd.N.' }
$parts = $version.Split('.')
$null = [DateTime]::ParseExact($parts[0] + $parts[1], 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
$expected = [Version]("$version.0")
if ($expected.Major -lt 2026 -or $expected.Build -gt 65534) { throw 'Release version outside supported range.' }
foreach ($name in @('UpxDrop.exe','UpxDrop-cli.exe')) {
 $exe = "$root\dist\UpxDrop\$name"
 $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
 $actual = [Version]::new($info.FileMajorPart,$info.FileMinorPart,$info.FileBuildPart,$info.FilePrivatePart)
 $assembly = [Reflection.AssemblyName]::GetAssemblyName($exe).Version
 if ($actual -ne $expected -or $assembly -ne $expected) { throw "Version mismatch in $name." }
}
$releaseNotes = Join-Path $root ("docs\RELEASE-$version.md")
if (!(Test-Path -LiteralPath $releaseNotes)) { throw "Missing release notes: $releaseNotes" }
$officialSource = "$root\tools\upx-5.2.1-src.tar.xz"
if (!(Test-Path -LiteralPath $officialSource)) { & "$root\download-upx.ps1" }
if ((Get-FileHash -LiteralPath $officialSource -Algorithm SHA256).Hash.ToLowerInvariant() -ne 'a7d457be4ef942e46844ee8f301206b111394cbcbde3599747a6904c54ff116b') { throw 'UPX source archive SHA-256 mismatch.' }
New-Item -ItemType Directory -Force "$root\outputs" | Out-Null
Copy-Item -LiteralPath "$root\dist\UpxDrop\UpxDrop.exe" -Destination "$root\outputs\UpxDrop.exe" -Force
Copy-Item -LiteralPath "$root\dist\UpxDrop\UpxDrop-cli.exe" -Destination "$root\outputs\UpxDrop-cli.exe" -Force
Copy-Item -LiteralPath $releaseNotes -Destination "$root\outputs\RELEASE_NOTES.md" -Force
$hash = (Get-FileHash -LiteralPath "$root\outputs\UpxDrop.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$root\outputs\UpxDrop.exe.sha256", "$hash  UpxDrop.exe`n", [Text.Encoding]::ASCII)
$cliHash = (Get-FileHash -LiteralPath "$root\outputs\UpxDrop-cli.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$root\outputs\UpxDrop-cli.exe.sha256", "$cliHash  UpxDrop-cli.exe`n", [Text.Encoding]::ASCII)
$source = Join-Path $root ('work\source-' + [guid]::NewGuid().ToString('N'))
try {
 New-Item -ItemType Directory -Force $source, "$source\tools" | Out-Null
 foreach ($name in @('src','tests','docs','.github','app.manifest','build.ps1','package.ps1','download-upx.ps1','test-native.ps1','LICENSE','README.md','THIRD_PARTY_NOTICES.md','.gitignore')) {
  Copy-Item -LiteralPath (Join-Path $root $name) -Destination $source -Recurse -Force
 }
 Copy-Item -LiteralPath "$root\tools\UPX-LICENSE", $officialSource -Destination "$source\tools" -Force
 Compress-Archive -Path "$source\*" -DestinationPath "$root\outputs\UpxDrop-$version-source.zip" -Force
} finally {
 $resolvedSource = [IO.Path]::GetFullPath($source)
 $workRoot = [IO.Path]::GetFullPath((Join-Path $root 'work')) + [IO.Path]::DirectorySeparatorChar
 if (!$resolvedSource.StartsWith($workRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Source staging path is outside work directory.' }
 if (Test-Path -LiteralPath $resolvedSource) { Remove-Item -LiteralPath $resolvedSource -Recurse -Force }
}
Write-Host "Single-file GUI and optional CLI: outputs/UpxDrop.exe and outputs/UpxDrop-cli.exe; publish each checksum and the corresponding source archive."
