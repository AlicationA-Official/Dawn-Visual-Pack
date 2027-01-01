#requires -Version 7.2
# Rebuild the player version. The game directory is read only.
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$Baseline = (Join-Path $PSScriptRoot 'inputs\DawnVisualPack.dll'),
    [string]$UiPlusZip,
    [string]$SourceRoot = '/_/DawnVisualPack',
    [string]$DotnetRoot = (Split-Path (Get-Command dotnet.exe).Source)
)
$GameRoot = (Resolve-Path -LiteralPath $GameRoot -ErrorAction Stop).Path
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$build = Join-Path $root 'build\dawn-share'
$flavour = @('-define:PLAYER_SHARE')
$coreOut = Join-Path $build 'core\DawnVisualPack.Core.dll'
$hangarOut = Join-Path $build 'core\DawnVisualPack.Hangar.dll'
$pluginOut = Join-Path $build 'plugins\DawnVisualPack.dll'
$stage = Join-Path $build 'stage'
$release = Join-Path $root 'release'
$reports = Join-Path $root 'reports\player-share'
$releaseVersion = '0.3.0'
$env:BSV_GAME = $GameRoot
$env:BSV_PAYLOADS = Join-Path $build 'core'
New-Item -ItemType Directory -Force -Path $build, (Join-Path $build 'core'), (Join-Path $build 'plugins'), $stage, $release, $reports | Out-Null

function Fail($m) { throw "BUILD FAILED: $m" }
function Sha($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToUpperInvariant() }

$displayName = 'Dawn Visual Pack'

# ---- 1. baseline identity must be exactly the audited file -----------------
$Baseline = (Resolve-Path -LiteralPath $Baseline).Path
$baseSha = Sha $Baseline
$seed = $baseSha -eq '9689A5AC4E8E12DC4DC9E667A327324FC83AD6736452FF19AC39A156047ED9E4'
$usePriorCore = $baseSha -eq '349C71983CCB0E926F77365D31B5114C44E6CC0E7A0A68F87EFB6A2643D7F85B'
if (!$seed -and !$usePriorCore -and $baseSha -ne 'CD3B855C5EB427CEB544B55E4A3AB3D68649F51717057D7499A5394B8BE5F650') {
    Fail "Unknown baseline SHA-256: $baseSha"
}
if (!$seed -and !$UiPlusZip) { Fail 'Pass -UiPlusZip for the legacy baseline.' }
Write-Host "Verified baseline $baseSha"

# ---- 2. compile the Cecil subset tool --------------------------------------
$sdk = Get-ChildItem (Join-Path $DotnetRoot 'sdk') -Directory -Filter '11.*' |
    Sort-Object { [version]($_.Name.Split('-')[0]) } -Descending | Select-Object -First 1
if (-not $sdk) { Fail "no .NET 11 SDK under $DotnetRoot\sdk" }
$csc = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
if (-not (Test-Path $csc)) { Fail "csc not found: $csc" }
$refPack = Get-ChildItem (Join-Path $DotnetRoot 'packs\Microsoft.NETCore.App.Ref') -Directory -Filter '11.*' |
    Sort-Object { [version]($_.Name.Split('-')[0]) } -Descending | Select-Object -First 1
if (!$refPack) { Fail 'Missing .NET 11 reference pack' }
$refDir = Join-Path $refPack.FullName 'ref\net11.0'
if (-not (Test-Path $refDir)) { Fail "net11 ref pack not found: $refDir" }

$toolBin = Join-Path $root 'tools\bin'
New-Item -ItemType Directory -Force -Path $toolBin | Out-Null
Copy-Item -LiteralPath (Join-Path $GameRoot 'BepInEx\core\Mono.Cecil.dll') -Destination (Join-Path $toolBin 'Mono.Cecil.dll') -Force
$toolOut = Join-Path $toolBin 'SubsetTool.dll'
$refArgs = @(Get-ChildItem $refDir -Filter *.dll | ForEach-Object { "-r:$($_.FullName)" })
# Put long file lists in Roslyn response files so a deep checkout or game
# directory cannot overflow the Windows command line.
function Write-CompilerInputs([string]$Name, [string[]]$Items) {
    $file = Join-Path $build "$Name.rsp"
    $lines = foreach ($item in $Items) { '"' + $item + '"' }
    [IO.File]::WriteAllLines($file, [string[]]$lines, [Text.UTF8Encoding]::new($true))
    return "@$file"
}
$refArgs = @(Write-CompilerInputs 'framework' $refArgs)
& dotnet @($csc, '-nologo', '-nostdlib+', '-target:exe', '-langversion:latest', '-optimize+', "-out:$toolOut") @refArgs `
    "-r:$(Join-Path $toolBin 'Mono.Cecil.dll')" (Join-Path $root 'tools\SubsetTool.cs') (Join-Path $root 'tools\RainAtmosphereEdits.cs') (Join-Path $root 'tools\HangarEdits.cs') (Join-Path $root 'tools\Unity6Edits.cs') (Join-Path $root 'tools\OceanShader.cs')
if ($LASTEXITCODE -ne 0) { Fail 'SubsetTool compile failed' }
$rc = '{"runtimeOptions":{"tfm":"net11.0","framework":{"name":"Microsoft.NETCore.App","version":"11.0.0-rc.1.26425.128"}}}'
Set-Content -LiteralPath (Join-Path $toolBin 'SubsetTool.runtimeconfig.json') -Value $rc -Encoding Ascii

# Build the adapter first so the two payloads can import its exact signatures.
$adapter = Join-Path $build 'core\DawnVisualPack.Unity6.dll'
$managed = Join-Path $GameRoot 'NuclearOption_Data\Managed'
$unityRefs = @(Get-ChildItem $managed -Filter *.dll | ForEach-Object { "-r:$($_.FullName)" })
$unityRefs = @(Write-CompilerInputs 'unity' $unityRefs)
& dotnet @($csc, '-nologo', '-nostdlib+', '-target:library', '-langversion:latest', '-optimize+', '-deterministic+', "-pathmap:$root=$SourceRoot", "-out:$adapter") @unityRefs (Join-Path $root 'unity6\Adapter.cs') (Join-Path $root 'unity6\Sunlight.cs') (Join-Path $root 'unity6\VisualWork.cs')
if ($LASTEXITCODE -ne 0) { Fail 'Unity 6 adapter compile failed' }
& dotnet $toolOut external $adapter
if ($LASTEXITCODE -ne 0) { Fail 'Unity 6 adapter external API resolution failed' }

# ---- 3. trim the core assembly --------------------------------------------
$env:BSV_GAME = $GameRoot
Write-Host 'trimming core assembly...'
if ($seed) {
    & dotnet $toolOut extract $Baseline 'DawnVisualPack.Core.dll' $coreOut
    if ($LASTEXITCODE) { Fail 'Core extraction failed' }
} elseif ($usePriorCore) {
    $priorCore = Join-Path $build 'verified-073-core.dll'
    & dotnet $toolOut extract $Baseline 'BoscaliSummerVisualPack.Core.dll' $priorCore
    if ($LASTEXITCODE -ne 0 -or (Sha $priorCore) -ne '957DB3A38016FFAD884729EB43BF76358D1C71E58F9D528458B74A9F52FC6DE0') {
        Fail 'unexpected prior core'
    }
    & dotnet $toolOut update-shafts $priorCore $adapter $coreOut
    if ($LASTEXITCODE -ne 0) { Fail 'shaft adaptation failed' }
} else {
& dotnet $toolOut trim $Baseline (Join-Path $root 'rules\roots.txt') $coreOut 'DawnVisualPack.Core' (Join-Path $root 'rules\edits.txt') |
    Tee-Object -FilePath (Join-Path $reports 'trim-log.txt')
if ($LASTEXITCODE -ne 0) { Fail 'trim failed' }
}

# ---- 4. static verification of the trimmed assembly -----------------------
if (!$seed) {
& dotnet $toolOut ocean-shader $coreOut (Join-Path $root 'unity6\OceanFFT.hlsl')
if ($LASTEXITCODE -ne 0) { Fail 'ocean shader compilation failed' }
}
& dotnet $toolOut verify $coreOut | Tee-Object -FilePath (Join-Path $reports 'verify-core.txt')
if ($LASTEXITCODE -ne 0) { Fail 'core verification failed (dangling references or missing resources)' }
& dotnet $toolOut external $coreOut | Tee-Object -FilePath (Join-Path $reports 'verify-external.txt')
if ($LASTEXITCODE -ne 0) { Fail 'external Unity/Nuclear Option/Mirage API resolution failed' }
& dotnet $toolOut sig $coreOut '.*' (Join-Path $reports 'core-types.txt') | Out-Null
& dotnet $toolOut attr $coreOut | Tee-Object -FilePath (Join-Path $reports 'core-attributes.txt') | Out-Null
if ($seed -or $usePriorCore) {
    # The prior payload already contains the trim edits. Check the resulting root closure directly.
    & dotnet $toolOut closure $coreOut (Join-Path $root 'rules\roots.txt') (Join-Path $reports 'closure.txt')
} else {
    & dotnet $toolOut closure $Baseline (Join-Path $root 'rules\roots.txt') (Join-Path $reports 'closure.txt') (Join-Path $root 'rules\edits.txt') | Out-Null
}
if ($LASTEXITCODE -ne 0) { Fail 'core closure check failed' }
& dotnet $toolOut resources $coreOut | Out-File -FilePath (Join-Path $reports 'resources-core.txt') -Encoding utf8

# ---- 4b. hard assertions: removed game patches must not come back ----------
$forbidden = & dotnet $toolOut sig $coreOut 'CloudSeekerPatch|RainRadarPatch|WeatherSyncMessage'
if ($forbidden -match 'CloudSeekerPatch|RainRadarPatch') { Fail 'IR-seeker / radar patch types are still in Core' }
if ($forbidden -match 'WeatherSyncMessage') { Fail 'old weather message type is still in Core' }
$renamed = & dotnet $toolOut sig $coreOut 'VisualPackWeatherSync'
if (-not ($renamed -match '^TYPE ')) { Fail 'renamed weather message type missing' }
$mfd = & dotnet $toolOut sig $coreOut 'WeatherMfdPanel|MfdPage$|MfdPages$'
if ($mfd -match '^TYPE ') { Fail 'dead MFD page chain is still in Core' }
$legacyUi = & dotnet $toolOut sig $coreOut 'MetOfficeWindow$|MetOfficeInput$'
if ($legacyUi -match '^TYPE ') { Fail 'old weather console is still in Core' }
Write-Host 'assert ok: no CloudSeekerPatch / RainRadarPatch, message renamed, MFD chain removed'

# ---- 4c. assemble the optional hangar UI payload from the supplied UI Plus DLL ----
if ($seed -and !$UiPlusZip) {
    $uiLicense = Join-Path $root 'notices\UIPlus-LICENSE.txt'
    $uiNotices = Join-Path $root 'notices\UIPlus-THIRD-PARTY-NOTICES.md'
    & dotnet $toolOut extract $Baseline 'DawnVisualPack.Hangar.dll' $hangarOut
    if ($LASTEXITCODE) { Fail 'Hangar extraction failed' }
} else {
if (-not (Test-Path -LiteralPath $UiPlusZip)) { Fail "UI Plus package missing: $UiPlusZip" }
$hangarInputs = Join-Path $build 'hangar'
New-Item -ItemType Directory -Force -Path $hangarInputs | Out-Null
$uiPlus = Join-Path $hangarInputs 'UIPlus.dll'
$uiLicense = Join-Path $hangarInputs 'UIPlus-LICENSE.txt'
$uiNotices = Join-Path $hangarInputs 'UIPlus-THIRD-PARTY-NOTICES.md'
$uiZip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $UiPlusZip).Path)
try {
    foreach ($inputFile in @(
        @{entry='UIPlus.dll'; output=$uiPlus},
        @{entry='LICENSE'; output=$uiLicense},
        @{entry='THIRD-PARTY-NOTICES.md'; output=$uiNotices}
    )) {
        $entry = $uiZip.GetEntry("BepInEx/plugins/UIPlus/$($inputFile.entry)")
        if ($null -eq $entry) { Fail "UI Plus entry missing: $($inputFile.entry)" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $inputFile.output, $true)
    }
} finally { $uiZip.Dispose() }
if ((Sha $uiPlus) -ne 'B592C8002DFB9A67057B89A9E4464EC22F92480D0AF2BA3B3ECC248C385D79FB') {
    Fail 'UI Plus DLL differs from the audited 0.3.1 binary'
}
& dotnet $toolOut trim $uiPlus (Join-Path $root 'rules\hangar-roots.txt') $hangarOut 'DawnVisualPack.Hangar' (Join-Path $root 'rules\hangar-edits.txt') |
    Tee-Object -FilePath (Join-Path $reports 'hangar-trim.txt') | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { Fail 'hangar trim failed' }
}
& dotnet $toolOut verify $hangarOut
if ($LASTEXITCODE -ne 0) { Fail 'hangar verification failed' }
& dotnet $toolOut external $hangarOut
if ($LASTEXITCODE -ne 0) { Fail 'hangar external API resolution failed' }
$hangarAttrs = & dotnet $toolOut attr $hangarOut
$hangarHooks = @($hangarAttrs | ForEach-Object { if ($_ -match '^(\S+) : HarmonyLib\.HarmonyPatch\(') { $Matches[1] } })
$expectedHangarHooks = @(
    'UIPlus.Hangar.HangarInitializePatch', 'UIPlus.Hangar.HangarRefreshPatch',
    'UIPlus.Hangar.HangarOwnedPatch', 'UIPlus.Hangar.HangarHoverPatch',
    'UIPlus.Hangar.HangarTextInputPatch', 'UIPlus.Hangar.HangarWheel/SuppressDuplicateWheel',
    'UIPlus.Hangar.WeaponDropdownScroll', 'UIPlus.Hangar.PylonMarkers/OnAssign'
)
if ($LASTEXITCODE -ne 0 -or ($hangarAttrs -match 'BepInPlugin\(') -or
    (Compare-Object $expectedHangarHooks $hangarHooks)) { Fail 'unexpected hangar hooks or plugin entry' }
$excludedHangar = & dotnet $toolOut sig $hangarOut 'LoadoutPresetPanel|LiveryPicker|TitleBackground|ArcadeCamBridge'
if ($LASTEXITCODE -ne 0 -or $excludedHangar -match '^TYPE ') { Fail 'unexpected non-hangar feature in payload' }

# ---- 5. compile the new plugin -------------------------------------------
$managed = Join-Path $GameRoot 'NuclearOption_Data\Managed'
$coreDir = Join-Path $GameRoot 'BepInEx\core'
if (-not (Test-Path $managed)) { Fail "game Managed folder missing: $managed" }
$skip = '0Harmony20|BepInEx.Harmony|Mono.Cecil|MonoMod|HarmonyXInterop|XUnity.Common|BepInEx.Preloader'
$refs = @()
Get-ChildItem $managed -Filter *.dll | Where-Object { $_.Name -notmatch $skip } | ForEach-Object { $refs += "-r:$($_.FullName)" }
Get-ChildItem $coreDir -Filter *.dll | Where-Object { $_.Name -notmatch $skip } | ForEach-Object { $refs += "-r:$($_.FullName)" }
$refs += "-r:$coreOut", "-r:$hangarOut", "-r:$adapter"
# Optional early graphics loader. Keep native runtimes outside the single-DLL distribution.
$preloader = Join-Path $build 'DawnNeural.Preloader.dll'
$loaderRefs = @("-r:$managed\mscorlib.dll", "-r:$managed\System.dll", "-r:$managed\System.Core.dll",
    "-r:$managed\netstandard.dll", "-r:$coreDir\BepInEx.dll", "-r:$coreDir\Mono.Cecil.dll")
& dotnet @($csc, '-nologo', '-nostdlib+', '-target:library', '-langversion:latest', '-optimize+',
    '-deterministic+', '-define:NEURAL_PRELOADER', "-resource:$root\neural\Runtime.csv,DawnNeural.Runtime,private", '-codepage:65001', "-out:$preloader") @flavour @loaderRefs `
    (Join-Path $root 'src\NeuralCheck.cs') (Join-Path $root 'neural\Preloader.cs') (Join-Path $root 'src\NeuralHardware.cs') (Join-Path $root 'src\NeuralSettings.cs') (Join-Path $root 'src\NeuralEvidence.cs')
if ($LASTEXITCODE -ne 0) { Fail 'neural preloader compile failed' }
$manifest = Join-Path $build 'render-components.csv'
$nativeRows = Get-Content -LiteralPath (Join-Path $root 'neural\Runtime.csv')
Set-Content -LiteralPath $manifest -Encoding ascii -Value (@("Loader,BepInEx/patchers/DawnNeural.Preloader.dll,$(Sha $preloader)") + $nativeRows)
$sources = @(Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName })
$resources = @(
    "-resource:$manifest,DawnNeural.Runtime,private",
    "-resource:$adapter,DawnVisualPack.Unity6.dll,private",
    "-resource:$coreOut,DawnVisualPack.Core.dll,private",
    "-resource:$hangarOut,DawnVisualPack.Hangar.dll,private",
    "-resource:$uiLicense,UIPlus.LICENSE.txt,public",
    "-resource:$uiNotices,UIPlus.THIRD-PARTY-NOTICES.md,public",
    "-resource:$(Join-Path $root 'LICENSE'),DawnVisualPack.LICENSE.txt,public",
    "-resource:$(Join-Path $root 'THIRD-PARTY-NOTICES.txt'),DawnVisualPack.THIRD-PARTY-NOTICES.txt,public"
)
$notices = Join-Path $root 'notices\neural'
foreach ($item in (Get-ChildItem -LiteralPath $notices -Recurse -File | Sort-Object FullName)) {
    $resourceName = [IO.Path]::GetRelativePath($notices,$item.FullName).Replace('\','.')
    $resources += "-resource:$($item.FullName),DawnNeural.Notices.$resourceName,public"
}
$resources += "-resource:$root\neural\OptiScaler-F5-061.patch,DawnNeural.Notices.OptiScaler-F5-061.patch,public"
$pluginInputs = Write-CompilerInputs 'plugin' ($refs + $resources + $sources)
& dotnet @($csc, '-nologo', '-nostdlib+', '-target:library', '-langversion:latest', '-optimize+', '-deterministic+', '-codepage:65001', "-pathmap:$root=$SourceRoot", "-out:$pluginOut") @flavour $pluginInputs
if ($LASTEXITCODE -ne 0) { Fail 'plugin compile failed' }
& dotnet $toolOut external $pluginOut | Tee-Object -FilePath (Join-Path $reports 'verify-unity6-plugin.txt')
if ($LASTEXITCODE -ne 0) { Fail 'plugin external API resolution failed' }

$embeddedCheck = Join-Path $build 'embedded-verification.tmp'
try {
    foreach ($payload in @($coreOut, $hangarOut, $adapter)) {
        & dotnet $toolOut extract $pluginOut (Split-Path $payload -Leaf) $embeddedCheck | Out-Null
        if ($LASTEXITCODE -ne 0 -or (Sha $embeddedCheck) -ne (Sha $payload)) { Fail "embedded payload differs: $payload" }
    }
} finally {
    if (Test-Path -LiteralPath $embeddedCheck) { Remove-Item -LiteralPath $embeddedCheck }
}
& dotnet $toolOut attr $pluginOut | Tee-Object -FilePath (Join-Path $reports 'plugin-attributes.txt') | Out-Null
& dotnet $toolOut sig $pluginOut '.*' (Join-Path $reports 'plugin-types.txt') | Out-Null

# ---- 5b. plugin identity / incompatibility / patch allowlist --------------
$pluginAttrs = & dotnet $toolOut attr $pluginOut
$versionPattern = [regex]::Escape($releaseVersion)
if (-not ($pluginAttrs -match "BepInPlugin\(com\.dawnvisualpack\.environment, $displayName, $versionPattern\)")) { Fail 'Unexpected BepInPlugin GUID, display name or version' }
if (-not ($pluginAttrs -match 'BepInIncompatibility\(com\.marci\.boscalisummer\)')) { Fail 'BepInIncompatibility with the original mod missing' }
$pluginInfo = & dotnet $toolOut info $pluginOut
if ($LASTEXITCODE) { Fail 'Plugin reference check failed' }
$coreHooks = @(Get-Content -LiteralPath (Join-Path $reports 'core-attributes.txt') | Where-Object { $_ -match ' : HarmonyLib\.HarmonyPatch\(' })
$allowedHooks = @(
    'BoscaliSummer.Features.CockpitControls.Patches.CinematicViewPatch : HarmonyLib.HarmonyPatch(typeof(CameraStateManager), SwitchState)',
    'BoscaliSummer.Features.Effects.NightVision.NightVisionGainPatch : HarmonyLib.HarmonyPatch(typeof(NightVision), UpdateGain)'
)
if (Compare-Object $allowedHooks $coreHooks) { Fail 'unexpected Harmony patches' }
if ($pluginAttrs -match ' : HarmonyLib\.HarmonyPatch\(') { Fail 'unexpected patch class in wrapper plugin' }
if (-not (Select-String -LiteralPath (Join-Path $reports 'resources-core.txt') -SimpleMatch 'BoscaliSummer.QoL.nightvision.bundle' -Quiet)) {
    Fail 'night-vision shader bundle missing'
}
if ($pluginInfo -match 'ref\s+ConfigurationManager') { Fail 'plugin has a hard reference to Configuration Manager' }
$shortcutPattern = 'UnityEngine\.Input::GetKey(?:Down|Up)?|::(?:ConsoleKeyPressed|OpenConsole|CloseConsole|ToggleConsole|KeyDown)\b'
foreach ($assembly in @($coreOut, $pluginOut)) {
    $shortcutCalls = & dotnet $toolOut xref $assembly $shortcutPattern
    if ($LASTEXITCODE -ne 0 -or $shortcutCalls) { Fail "shortcut audit failed: $assembly $shortcutCalls" }
}
$gridKeyCalls = @(& dotnet $toolOut xref $pluginOut 'IInputSystem::GetKeyDown')
if ($LASTEXITCODE -ne 0 -or $gridKeyCalls.Count -ne 3 -or
    @($gridKeyCalls | Where-Object { $_ -notmatch 'TerrainGridShortcut::(Pressed|UpdateCapture) -> BepInEx\.IInputSystem::GetKeyDown$' }).Count) {
    Fail 'only the user-bound terrain-grid shortcut may listen for a key'
}
Write-Host 'assert ok: own GUID, English display name, incompatibility, camera and night-vision gain patches'

# ---- 6. stage install layout ---------------------------------------------
$pkg = Join-Path $stage 'BepInEx\plugins\DawnVisualPack'
if (Test-Path -LiteralPath $stage) {
    $stageTarget = (Resolve-Path -LiteralPath $stage).Path
    $buildTarget = (Resolve-Path -LiteralPath $build).Path
    if ($stageTarget -ne (Join-Path $buildTarget 'stage') -or
        (Get-Item -LiteralPath $stageTarget).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        Fail "unexpected staging path: $stageTarget"
    }
    Remove-Item -LiteralPath $stageTarget -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $pkg | Out-Null
Copy-Item -LiteralPath $pluginOut -Destination $pkg

# Exercise Configuration Manager when it is available in the reference installation.
$configManager = Join-Path $GameRoot 'BepInEx\plugins\ConfigurationManager\ConfigurationManager.dll'
$probeReport = Join-Path $reports 'f1-config-probe.txt'
if (Test-Path -LiteralPath $configManager) {
    $configProbe = Join-Path $build 'ConfigProbe.dll'
    & dotnet @($csc, '-nologo', '-nostdlib+', '-target:exe', "-out:$configProbe") @flavour @refArgs `
        "-r:$(Join-Path $coreDir 'BepInEx.dll')" "-r:$(Join-Path $managed 'UnityEngine.CoreModule.dll')" `
        "-r:$(Join-Path $managed 'UnityEngine.dll')" `
        "-r:$(Join-Path $coreDir '0Harmony.dll')" (Join-Path $root 'tests\Unity6Probe.cs') `
        (Join-Path $root 'tests\ConfigProbe.cs') (Join-Path $root 'tests\TerrainGridProbe.cs')
    if ($LASTEXITCODE -ne 0) { Fail 'F1 configuration probe compile failed' }
    & dotnet exec --runtimeconfig (Join-Path $toolBin 'SubsetTool.runtimeconfig.json') $configProbe $GameRoot $pkg $preloader |
        Tee-Object -FilePath $probeReport | Select-Object -Last 1
    if ($LASTEXITCODE -ne 0) { Fail 'F1 configuration probe failed' }
} else {
    Set-Content -LiteralPath $probeReport -Value 'Skipped: Configuration Manager not available in reference installation.'
}
if (!(Test-Path -LiteralPath $configManager)) { Fail 'Install Configuration Manager for share verification.' }
if ((Sha $Baseline) -ne $baseSha) { Fail 'Baseline changed during build.' }
$patchers = Join-Path $stage 'BepInEx\patchers'
New-Item -ItemType Directory -Force -Path $patchers | Out-Null
Copy-Item -LiteralPath $preloader -Destination $patchers
Write-Host "Verified player files in $stage"
