# Dawn Visual Pack

**Nuclear Option 0.35 | Windows x64 | Unity 6 | Early Access**

Dawn Visual Pack is an immersive visual enhancement mod built for Nuclear Option. Through deep optimization of lighting and shadows, atmosphere, clouds, and environmental details, it gives the battlefield more realistic spatial depth and a cinematic visual quality.

From golden rays of dawn piercing through a sea of clouds to low-altitude penetration runs amid torrential rain and thunder, it makes every takeoff, every cloud penetration, and every aerial battle a stunning moment worth capturing.

## Installation and First Launch

1. Install **BepInEx 5 x64** (5.4.23.6 or later) and **BepInEx Configuration Manager** (19.1 or later).
2. Extract your chosen release package into the folder containing `NuclearOption.exe`, keeping the folder structure intact. Verify that the main plugin is at `BepInEx/plugins/DawnVisualPack/DawnVisualPack.dll`.
3. Launch the game and press **F1**. Dawn Visual Pack appears in the mod list as **拂晓美化包**. Open **General → Language** to choose your preferred language. English is the default. For Simplified Chinese, select **简体中文**.

Your settings are saved in `BepInEx/config/com.dawnvisualpack.environment.cfg`.

## Rendering Extensions (Full Edition)

Rendering extensions are disabled by default. The current rendering bridge requires **an NVIDIA GPU and DirectX 12**.

RTX 50 Series GPUs use the original signed model. RTX 30 and 40 Series GPUs use an experimental, unsigned compatibility model provided by the community. Only enable neural rendering if you understand where the model comes from and are comfortable using it.

After changing rendering settings, restart the game and enter a mission. Open **Neural rendering and frame generation → Session status** to check which features are active.

## Feedback and Uninstallation

When reporting an issue, include your game version, GPU model, graphics API (DX11 or DX12), weather conditions, altitude, and steps to reproduce the issue. You can export a diagnostic report from the **F1** menu. Check `BepInEx/Dawn-*.txt` for personal information such as local file paths before sharing it.

To uninstall, exit the game and remove `BepInEx/plugins/DawnVisualPack/`. If you installed the full edition, also remove the following files and folder.

- `BepInEx/patchers/DawnNeural.Preloader.dll`
- `BepInEx/DawnNeural/`
- `NuclearOption_Data/Plugins/x86_64/DawnCloudMotion.dll`
- `NuclearOption_Data/Plugins/x86_64/NuclearDLSSBridge.dll` (keep this file if another mod uses it, or restore your pre-installation backup)

You can keep your configuration file for future installations.
