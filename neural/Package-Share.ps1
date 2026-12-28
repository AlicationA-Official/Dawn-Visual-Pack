param(
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.2.0',
    [string]$SevenZip,
    [string]$RuntimeRoot,
    [ValidatePattern('^[\p{L}\p{Nd}_-]{1,40}$')][string]$Label = '测试版'
)
$ErrorActionPreference = 'Stop'
if ($RuntimeRoot) { $RuntimeRoot = (Resolve-Path -LiteralPath $RuntimeRoot).Path }
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$build = Join-Path $root 'build\dawn-share'
$native = Join-Path $root 'build\neural\local-install'
$probe = Get-Item -LiteralPath (Join-Path $root 'reports\player-share\f1-config-probe.txt')
$result = Get-Content -Raw -LiteralPath $probe.FullName
if ($result -notmatch 'Player share: .*Opt-in and master gating passed\.' -or
    $result -notmatch 'Render diagnostics: .*passed\.' -or $result -notmatch 'failures=0\b') {
    throw 'Build with -PlayerShare and pass the F1 defaults probe before packaging.'
}

$main = 'BepInEx/plugins/DawnVisualPack/DawnVisualPack.dll'
$files = [ordered]@{
    $main = Join-Path $build "stage/$main"
    'BepInEx/patchers/DawnNeural.Preloader.dll' = Join-Path $build 'DawnNeural.Preloader.dll'
}
$hashes = @{}
foreach ($path in $files.Keys) {
    $item = Get-Item -LiteralPath $files[$path]
    $assembly = [Reflection.AssemblyName]::GetAssemblyName($item.FullName)
    if ($item.LastWriteTimeUtc -gt $probe.LastWriteTimeUtc -or $assembly.Name -ne $item.BaseName -or
        $assembly.Version.ToString() -ne "$Version.0") { throw "Rebuild and verify $path" }
    $hashes[$path] = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
}

# Pin the tested runtime. The older local-install tree also contains personal settings and stale binaries.
$runtime = [ordered]@{}
foreach ($item in (Import-Csv -LiteralPath (Join-Path $PSScriptRoot 'Runtime.csv') -Header Group,Path,Sha256)) {
    if ($item.Path -notmatch '^(BepInEx/DawnNeural/(OptiScaler/|Models/RTX(3040|50)/)?[a-zA-Z0-9_.]+\.dll|NuclearOption_Data/Plugins/x86_64/NuclearDLSSBridge\.dll)$') { throw 'Invalid runtime path' }
    $runtime.Add($item.Path,$item.Sha256)
}
if ($runtime.Count -ne 10) { throw 'Incomplete runtime manifest' }
foreach ($path in $runtime.Keys) {
    $files[$path] = if ($RuntimeRoot) {
        Join-Path $RuntimeRoot $path
    } elseif ($path -eq 'BepInEx/DawnNeural/OptiScaler.dll') {
        Join-Path $root 'build\native061\OptiScaler.dll'
    } elseif ($path -eq 'BepInEx/DawnNeural/Models/RTX50/nvngx_dlssnr.dll') {
        Join-Path $native 'BepInEx\BoscaliNeural\nvngx_dlssnr.dll'
    } elseif ($path -eq 'BepInEx/DawnNeural/Models/RTX3040/nvngx_dlssnr.dll') {
        Join-Path $root 'build\neural\nvngx_dlssnr.compat.dll'
    } else { Join-Path $native ($path.Replace('BepInEx/DawnNeural/', 'BepInEx/BoscaliNeural/')) }
    $hashes[$path] = $runtime[$path]
    if ((Get-FileHash -LiteralPath $files[$path] -Algorithm SHA256).Hash -ne $hashes[$path]) {
        throw "Unexpected runtime binary: $path"
    }
}

# Locally compiled and optional at run time. Keep it outside the pinned
# third-party manifest so an older installation still loads the renderer.
$motionPath = 'NuclearOption_Data/Plugins/x86_64/DawnCloudMotion.dll'
$motion = Get-Item -LiteralPath (Join-Path $root 'build\cloudmotion\DawnCloudMotion.dll')
foreach ($name in 'CloudMotion.cpp','CloudMotion.hlsl','Build-CloudMotion.ps1') {
    if ((Get-Item -LiteralPath (Join-Path $PSScriptRoot $name)).LastWriteTimeUtc -gt $motion.LastWriteTimeUtc) {
        throw 'Run neural\Build-CloudMotion.ps1 -Check before packaging.'
    }
}
if ($result -notmatch 'Cloud motion: .*verified\.') { throw 'Rebuild and verify the cloud motion bridge.' }
$files[$motionPath] = $motion.FullName
$hashes[$motionPath] = (Get-FileHash -LiteralPath $motion.FullName -Algorithm SHA256).Hash

$release = [IO.Directory]::CreateDirectory((Join-Path $root 'release')).FullName
if ($SevenZip) {
    $SevenZip = (Get-Item -LiteralPath $SevenZip).FullName
    $destination = Join-Path $release "拂晓美化包-$Version-$Label.7z"
    $work = [IO.Directory]::CreateDirectory((Join-Path $build ([Guid]::NewGuid().ToString('N')))).FullName
    $archivePath = Join-Path $work 'test.7z'
    $check = Join-Path $work 'extracted'
    $paths = @($files.Keys | Sort-Object @{Expression={if ($_.Contains('/Models/')) {0} else {1}}}, {$_})
    try {
        foreach ($path in $paths) {
            $target = Join-Path $work $path
            [void][IO.Directory]::CreateDirectory((Split-Path $target -Parent))
            Copy-Item -LiteralPath $files[$path] -Destination $target
        }
        Push-Location -LiteralPath $work
        try {
            # A single solid block allows both model variants to share the same dictionary.
            & $SevenZip a -t7z -mx=3 -m0=LZMA2:d=384m:fb=32:mf=hc4:mc=16:a=0 -mmt=1 -ms=on -mqs=off -mf=off -sse -bsp0 $archivePath @paths
            if ($LASTEXITCODE -ne 0) { throw "7z packaging failed ($LASTEXITCODE)" }
        } finally { Pop-Location }
        & $SevenZip x -bsp0 -bso0 "-o$check" $archivePath
        if ($LASTEXITCODE -ne 0) { throw "7z extraction failed ($LASTEXITCODE)" }
        if (@(Get-ChildItem -LiteralPath $check -Recurse -Force -File).Count -ne $paths.Count) {
            throw 'Unexpected 7z contents'
        }
        foreach ($path in $paths) {
            if ((Get-FileHash -LiteralPath (Join-Path $check $path) -Algorithm SHA256).Hash -ne $hashes[$path]) {
                throw "7z verification failed for $path"
            }
        }
        [IO.File]::Move($archivePath, $destination, $true)
        Write-Host "Verified $($paths.Count) DLLs in $destination"
    } finally {
        foreach ($folder in @($work,$check)) {
            foreach ($path in $paths) {
                $file = Join-Path $folder $path
                if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
            }
        }
        [IO.File]::Delete($archivePath)
        Get-ChildItem -LiteralPath $work -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending |
            ForEach-Object { [IO.Directory]::Delete($_.FullName, $false) }
        [IO.Directory]::Delete($work, $false)
    }
    return
}
$zip = Join-Path $release "拂晓美化包-$Version-$Label.zip"
$temp = Join-Path $build ([IO.Path]::GetRandomFileName())
try {
    $archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($path in $files.Keys) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $files[$path], $path, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($temp)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP file count' }
        foreach ($path in $files.Keys) {
            $entry = $archive.GetEntry($path)
            if (!$entry -or $entry.Name -notlike '*.dll') { throw "Missing DLL: $path" }
            $stream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne $hashes[$path]) { throw "ZIP verification failed for $path" }
        }
    } finally { $archive.Dispose() }
    [IO.File]::Move($temp, $zip, $true)
    Write-Host "Verified $($files.Count) DLLs in $zip"
} finally {
    if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
}
