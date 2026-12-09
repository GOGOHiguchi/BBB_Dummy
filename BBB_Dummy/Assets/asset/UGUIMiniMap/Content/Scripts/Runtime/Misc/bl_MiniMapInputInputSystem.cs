#if ENABLE_INPUT_SYSTEM
using UnityEngine;
using UnityEngine.InputSystem;

namespace Lovatto.MiniMap
{
    [CreateAssetMenu(menuName = "Lovatto/MiniMap/Input Handler Input System")]
    public class bl_MiniMapInputInputSystem : bl_MiniMapInputBase
    {
        public override void Init() { }

        public override bool IsInputDown(MiniMapInput key)
        {
            switch (key)
            {
                case MiniMapInput.ZoomIn:
                    return KeyConfigManager.WasPressedThisFrame(GameAction.MiniMapZoomIn);
                case MiniMapInput.ZoomOut:
                    return KeyConfigManager.WasPressedThisFrame(GameAction.MiniMapZoomOut);
                case MiniMapInput.ScreenMode:
                    return KeyConfigManager.WasPressedThisFrame(GameAction.MiniMapToggle);
                default:
                    return false;
            }
        }
    }
}
#endif
