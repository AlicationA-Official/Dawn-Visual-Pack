param([switch]$CleanBuild, [switch]$HostChecks, [switch]$CheckOnly, [int]$Jobs = 8)
$ErrorActionPreference = 'Stop'
$dest = (Resolve-Path "$PSScriptRoot\..\build\native061").Path
$repo = (Resolve-Path "$PSScriptRoot\..\build\neural\OptiScaler-F5-DLSSNR-Multipass-0.1.42").Path
$src = "$repo\OptiScaler"
$obj = "$dest\obj"
$vc = "$dest\Contents\VC\Tools\MSVC\14.44.35207"
$sdk = "$dest\sdk"
$inc = "$sdk\Include\10.0.26100.0"
$tools = "$vc\bin\Hostx64\x64"
$env:PATH = "$tools;$sdk\bin\10.0.26100.0\x64;$env:PATH"
$env:TMP = $env:TEMP = $obj
$env:VSLANG = '1033'
New-Item -ItemType Directory -Force -Path $obj | Out-Null
Set-Location -LiteralPath $src
$xml = [xml](Get-Content OptiScaler.vcxproj -Raw)
$group = $xml.Project.PropertyGroup | Where-Object { $_.Condition -match "=='Release\|x64'" -and $_.IncludePath } | Select-Object -First 1
$link = ($xml.Project.ItemDefinitionGroup | Where-Object { $_.Condition -match "=='Release\|x64'" }).Link
if (!$group -or !$link) { throw 'Release x64 project settings missing' }
$env:INCLUDE = $group.IncludePath.Replace('$(ProjectDir)',"$src\").Replace('$(SolutionDir)',"$repo\").Replace('$(IncludePath)',"$vc\include;$inc\ucrt;$inc\shared;$inc\um;$inc\winrt;$inc\cppwinrt")
$env:LIB = $group.LibraryPath.Replace('$(ProjectDir)',"$src\").Replace('$(SolutionDir)',"$repo\").Replace('$(LibraryPath)',"$vc\lib\x64;$sdk\um\x64;$sdk\ucrt\x64")
$base = @('/nologo','/std:c++latest','/utf-8','/permissive-','/EHsc','/MD','/O2','/bigobj','/DNDEBUG','/D_DISABLE_CONSTEXPR_MUTEX_CONSTRUCTOR')
if ($HostChecks -or $CheckOnly) {
    foreach ($check in @("$repo\tests\f5low_fps_log_smoke.cpp", "$PSScriptRoot\..\tests\Stability061.cpp")) {
        $name = [IO.Path]::GetFileNameWithoutExtension($check)
        & "$tools\cl.exe" @base "/Fo$obj\$name.obj" "/Fe$obj\$name.exe" $check
        if ($LASTEXITCODE) { throw "Host build failed $name" }
        & "$obj\$name.exe"
        if ($LASTEXITCODE) { throw "Host checks failed $name" }
    }
    if ($CheckOnly) { return }
}
$common = $base + @('/c','/fp:fast','/Gy','/Oi','/D_WINDOWS','/D_USRDLL','/D_WINDLL','/D_UNICODE','/DUNICODE',"/Fo$obj\", "/Fp$obj\opti.pch")
$cc = @($xml.Project.ItemGroup.ClCompile | Where-Object Include)
if ($cc.Count -lt 300) { throw 'Incomplete native source list' }
$newestHeader = (Get-ChildItem -File -Recurse -Include '*.h','*.hpp','*.inl' | Where-Object Name -notlike 'resource_build*' | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1).LastWriteTimeUtc
$rebuild = $CleanBuild -or !(Test-Path "$obj\opti.pch") -or !(Test-Path "$obj\pch.obj") -or $newestHeader -gt (Get-Item "$obj\opti.pch").LastWriteTimeUtc
if ($rebuild) {
    ('#define VER_BUILD_DATE "' + (Get-Date -Format yyyyMMdd_HHmmss) + '"') | Set-Content resource_build_date.h -Encoding ascii
    '#define VER_BUILD_COMMIT "6a873cca-bsv061"' | Set-Content resource_build_commit.h -Encoding ascii
    & "$tools\cl.exe" @common /Ycpch.h pch.cpp
    if ($LASTEXITCODE) { throw 'Precompiled header failed' }
}
$objects = @()
$plain = @()
$withPch = @()
foreach ($entry in $cc) {
    $file = $entry.Include
    $output = "$obj\$([IO.Path]::GetFileNameWithoutExtension($file)).obj"
    if ($objects -contains $output) { throw "Duplicate output $file" }
    $objects += $output
    if ($file -eq 'pch.cpp') { continue }
    if (!$rebuild -and (Test-Path $output) -and (Get-Item $output).LastWriteTimeUtc -ge (Get-Item -LiteralPath $file).LastWriteTimeUtc) { continue }
    if ($entry.OuterXml -match 'NotUsing') { $plain += $file } else { $withPch += $file }
}
foreach ($batch in @('plain','withPch')) {
    $files = if ($batch -eq 'plain') { $plain } else { $withPch }
    if (!$files) { continue }
    $flags = @("/MP$Jobs")
    if ($batch -eq 'withPch') { $flags += '/Yupch.h' }
    $files | ForEach-Object { '"' + $_ + '"' } | Set-Content "$obj\compile.rsp" -Encoding ascii
    & "$tools\cl.exe" @common @flags "@$obj\compile.rsp"
    if ($LASTEXITCODE) { throw "Native compile failed $batch" }
}
& "$sdk\bin\10.0.26100.0\x64\rc.exe" /nologo /fo "$obj\OptiScaler.res" OptiScaler.rc
if ($LASTEXITCODE) { throw 'Windows resource compile failed' }
$objects | ForEach-Object { '"' + $_ + '"' } | Set-Content "$obj\link.rsp" -Encoding ascii
$libs = @($link.AdditionalDependencies.Split(';') | Where-Object { $_ -like '*.lib' })
$imports = @($link.DelayLoadDLLs.Split(';') | Where-Object { $_ -like '*.dll' } | ForEach-Object { "/delayload:$_" })
& "$tools\link.exe" /nologo /DLL /MACHINE:X64 /SUBSYSTEM:WINDOWS /INCREMENTAL:NO /OPT:REF /OPT:NOICF /ignore:4099 /NODEFAULTLIB:LIBCMT /DEF:Source.def "/OUT:$dest\OptiScaler.dll" "@$obj\link.rsp" "$obj\OptiScaler.res" @libs @imports delayimp.lib kernel32.lib user32.lib gdi32.lib winspool.lib comdlg32.lib advapi32.lib shell32.lib ole32.lib oleaut32.lib uuid.lib odbc32.lib odbccp32.lib
if ($LASTEXITCODE) { throw 'Native link failed' }
Get-FileHash "$dest\OptiScaler.dll" | Format-List
