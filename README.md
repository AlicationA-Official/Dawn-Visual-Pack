# Dawn Visual Pack

**Nuclear Option 0.35 | Windows x64 | Unity 6 | v0.3.0 Early Access**

Dawn Visual Pack is an immersive visual enhancement mod built for Nuclear Option. Through deep optimization of lighting and shadows, atmosphere, clouds, and environmental details, it gives the battlefield more realistic spatial depth and a cinematic visual quality.

From golden rays of dawn piercing through a sea of clouds to low-altitude penetration runs amid torrential rain and thunder, it makes every takeoff, every cloud penetration, and every aerial battle a stunning moment worth capturing.

## Version 0.3.0

- Mission conditions now drive weather and wind. With weather randomness at 0%, the selected weather stays fixed. Wind randomness affects direction.
- Few clouds, partly cloudy and overcast use different cloud thicknesses and coverage targets. Native clouds support regional breaks.
- The hangar browser groups weapons by type and groups different quantities of the same weapon under one entry. The full view includes pylon selection.
- The F1 language dropdown now includes Korean, Japanese and Spanish.

## Choose a release

| Download | Use it for |
| --- | --- |
| `DawnVisualPack-0.3.0-Full.7z` | New installation with optional rendering extensions and models. Use 64-bit 7-Zip to extract it. |
| `DawnVisualPack-0.3.0-Lite.zip` | Visuals, weather, ocean and hangar features without the external rendering runtime. Also updates an existing Lite installation. |
| `DawnVisualPack-0.3.0-Upgrade.zip` | Update an existing **0.2.0 Full** installation. Keeps the existing models and runtime. |

Choose one package. Exit the game before extracting. Upgrading from Lite to Full requires the Full archive. Installing Lite over Full leaves the old extensions in place. See the removal instructions below if you want to switch to Lite.

## Installation and First Launch

1. Install **BepInEx 5 x64** (5.4.23.6 or later) and **BepInEx Configuration Manager** (19.1 or later).
2. Extract your chosen release package into the folder containing `NuclearOption.exe`, keeping the folder structure intact. Verify that the main plugin is at `BepInEx/plugins/DawnVisualPack/DawnVisualPack.dll`.
3. Launch the game and press **F1**. Open **Dawn Visual Pack → General → Language**. The dropdown supports English (default), Français, Русский, 简体中文, 한국어, 日本語 and Español.

Your settings are saved in `BepInEx/config/com.dawnvisualpack.environment.cfg`.

## Rendering Extensions (Full Edition)

Rendering extensions are disabled by default. The current rendering bridge requires **an NVIDIA GPU and DirectX 12**.

RTX 50 Series GPUs use the original signed model. RTX 30 and 40 Series GPUs use an experimental, unsigned compatibility model provided by the community. Only enable neural rendering if you understand where the model comes from and are comfortable using it.

After changing rendering settings, restart the game and enter a mission. Open **Neural rendering and frame generation → Session status** to check which features are active.

## Building from source

The repository contains Dawn source code, the Unity 6 adapter, shader sources, extraction and patch tools, tests and third-party notices. Game assemblies, compiled upstream assets and rendering models are external inputs. See [BUILD.md](BUILD.md) for detailed instructions in Chinese.

For a quick build on Windows x64, install PowerShell 7.2 or newer and the .NET 11 SDK. Copy the original 0.3.0 release plugin from Lite to `inputs/DawnVisualPack.dll`. With the game and both dependencies installed, run the following from the repository root.

```powershell
$game = Read-Host 'Folder containing NuclearOption.exe'
.\build.ps1 -GameRoot $game
```

The script extracts the upstream core and hangar components, compiles the managed assemblies and runs offline checks. Output goes to `build/dawn-share/stage/`. Keep your release input unchanged. To rebuild the upstream components and ocean shader, use the alternate build described in [BUILD.md](BUILD.md).

## Feedback and Uninstallation

When reporting an issue, include your game version, GPU model, graphics API (DX11 or DX12), weather conditions, altitude, and steps to reproduce the issue. You can export a diagnostic report from the **F1** menu. Check `BepInEx/Dawn-*.txt` for personal information such as local file paths before sharing it.

To uninstall, exit the game and remove `BepInEx/plugins/DawnVisualPack/`. If you installed the full edition, also remove the following files and folder.

- `BepInEx/patchers/DawnNeural.Preloader.dll`
- `BepInEx/DawnNeural/`
- `NuclearOption_Data/Plugins/x86_64/DawnCloudMotion.dll`
- `NuclearOption_Data/Plugins/x86_64/NuclearDLSSBridge.dll` (keep this file if another mod uses it, or restore your pre-installation backup)

You can keep your configuration file for future installations.
