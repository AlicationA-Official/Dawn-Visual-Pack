using UnityEngine;

namespace DawnVisualPack
{
    internal static class MainCameraView
    {
        internal static bool Matches(Camera camera)
        {
            if (!camera || camera.cameraType != CameraType.Game || camera.targetTexture || camera.orthographic ||
                camera.stereoEnabled || camera.rect != new Rect(0, 0, 1, 1)) return false;
            var manager = CameraStateManager.i;
            return manager && manager.mainCamera == camera;
        }
    }
}
