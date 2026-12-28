# Download only the pinned community model for the optional RTX 30/40 build.
param([switch]$Mirror)
$ErrorActionPreference = 'Stop'
$dir = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '..\build\neural\parts')).FullName
$release = 'https://github.com/RankFTW/rhi-repo/releases/download/dlssnr-310.9.16/nvngx_dlssnr_310.9.16.zip'
$target = Join-Path $dir '..\nvngx_dlssnr.compat.dll'
$size = 192378839
$step = 1048576
$count = [int][Math]::Ceiling($size / $step)
$uri = if ($Mirror) { "https://gh-proxy.com/$release" } else { $release }
0..($count-1) | ForEach-Object -ThrottleLimit 12 -Parallel {
    $ErrorActionPreference = 'Stop'
    $first = $_ * $using:step
    $last = [Math]::Min($first + $using:step, $using:size) - 1
    $part = Join-Path $using:dir "$_.part"
    if ([IO.File]::Exists($part) -and (Get-Item -LiteralPath $part).Length -eq ($last-$first+1)) { return }
    for ($try=0; $try -lt 4; $try++) {
        $status = curl.exe -fsSL --proto '=https' --connect-timeout 15 --max-time 120 --max-filesize 1048576 --range "$first-$last" -o "$part.tmp" -w '%{http_code} %header{content-range}' $using:uri 2>$null
        if ($LASTEXITCODE -eq 0 -and $status -eq "206 bytes $first-$last/$using:size" -and (Get-Item -LiteralPath "$part.tmp").Length -eq ($last-$first+1)) {
            [IO.File]::Move("$part.tmp",$part,$true)
            return
        }
        Start-Sleep -Seconds 2
    }
    throw "Cannot download range $first-$last (HTTP $status)"
}
$zip = Join-Path $dir 'complete.zip'
$output = [IO.File]::Create($zip)
try {
    for ($i=0; $i -lt $count; $i++) {
        $inputFile = [IO.File]::OpenRead((Join-Path $dir "$i.part"))
        try { $inputFile.CopyTo($output) } finally { $inputFile.Dispose() }
    }
} finally { $output.Dispose() }
if ((Get-FileHash -LiteralPath $zip).Hash -ne 'DBEB1F2790B5C621887DB99B1A56AC8BD5CB35207E8C074CBB806710F7460CAB') { throw 'Release checksum mismatch' }
$arc = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $items = @($arc.Entries | Where-Object { $_.Name -eq 'nvngx_dlssnr.dll' })
    if ($items.Count -ne 1 -or $items[0].Length -ne 276162560) { throw 'Unexpected model layout' }
    $stream = $items[0].Open()
    try { $hash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
    if ($hash -ne 'CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED') { throw 'Unexpected model checksum' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($items[0],$target,$true)
    Write-Host "Verified $hash"
} finally { $arc.Dispose() }
