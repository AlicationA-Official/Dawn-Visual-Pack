param([switch]$Check, [string]$ToolsRoot, [switch]$DeveloperShell)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..").Path
$work=Join-Path $root 'build\cloudmotion'
$unity=Join-Path $work 'Unity'
New-Item -ItemType Directory -Force -Path $unity | Out-Null
$headers=@{
    'IUnityGraphics.h'='E95A8AC359897B5746494DB84AE594D6F59F3709C2EC20BD869D592ED4BBF4F7'
    'IUnityGraphicsD3D12.h'='7E6322A1F280E4D7DEA9AA567E5085875F05AC373C1DC134D4DADC7985C21617'
    'IUnityInterface.h'='E23E267B57C049B438307542D62C30FBCD3FA77B6DAC3B08842EAE0DF10B8239'
}
foreach($header in $headers.Keys) {
    $source=Join-Path $unity $header
    if(!(Test-Path -LiteralPath $source)){
        $url="https://raw.githubusercontent.com/Unity-Technologies/NativeRenderingPlugin/master/PluginSource/source/Unity/$header"
        Invoke-WebRequest -Uri $url -OutFile $source -TimeoutSec 25
    }
    if((Get-FileHash -LiteralPath $source).Hash -ne $headers[$header]){throw "Review changed Unity header $header"}
}
if ($DeveloperShell) {
    $fxc = (Get-Command fxc.exe -ErrorAction Stop).Source
    $bin = Split-Path (Get-Command cl.exe -ErrorAction Stop).Source
} else {
$tools=if ($ToolsRoot) { (Resolve-Path -LiteralPath $ToolsRoot).Path } else { "$root\build\native061" }
$vc="$tools\Contents\VC\Tools\MSVC\14.44.35207"
$sdk="$tools\sdk"
$bin="$vc\bin\Hostx64\x64"
$inc="$sdk\Include\10.0.26100.0"
$env:INCLUDE="$vc\include;$inc\ucrt;$inc\um;$inc\shared;$inc\winrt"
$env:LIB="$vc\lib\x64;$sdk\um\x64;$sdk\ucrt\x64"
$fxc="$sdk\bin\10.0.26100.0\x64\fxc.exe"
}
$env:VSLANG='1033'
$env:TMP=$env:TEMP=$work
$env:PATH="$bin;$env:PATH"
& $fxc /nologo /T cs_5_0 /E CloudMotion /Ges /O3 /WX /Fh "$work\MotionBytecode.h" /Vn DawnMotionCode "$PSScriptRoot\CloudMotion.hlsl"
if($LASTEXITCODE){throw 'Cloud motion shader compile failed'}
& "$bin\cl.exe" /nologo /std:c++17 /MT /O2 /EHsc /W3 /WX /LD /utf-8 "/I$unity" "/I$work" "/Fo$work\DawnCloudMotion.obj" "$PSScriptRoot\CloudMotion.cpp" /link /INCREMENTAL:NO "/OUT:$work\DawnCloudMotion.dll" "/IMPLIB:$work\DawnCloudMotion.lib" d3d12.lib kernel32.lib
if($LASTEXITCODE){throw 'Cloud motion plugin compile failed'}
& "$bin\dumpbin.exe" /nologo /exports "$work\DawnCloudMotion.dll" | Select-String 'DawnMotion|UnityPlugin'
Get-FileHash -LiteralPath "$work\DawnCloudMotion.dll" | Select-Object -ExpandProperty Hash
if($Check){
    & "$bin\cl.exe" /nologo /std:c++17 /MT /O2 /EHsc /W3 /WX /utf-8 "/I$unity" "/I$work" "/Fo$work\CloudMotionWarp.obj" "$root\tests\CloudMotionWarp.cpp" /link /INCREMENTAL:NO "/OUT:$work\CloudMotionWarp.exe" d3d12.lib dxgi.lib kernel32.lib
    if($LASTEXITCODE){throw 'WARP test compile failed'}
    & "$work\CloudMotionWarp.exe"
    if($LASTEXITCODE){throw 'WARP checks failed'}
}
