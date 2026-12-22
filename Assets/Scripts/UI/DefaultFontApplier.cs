using UnityEngine;
using UnityEngine.UI;

namespace MagneticMultiGame.UI
{
    [DisallowMultipleComponent]
    public class DefaultFontApplier : MonoBehaviour
    {
        private void Awake()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var texts = GetComponentsInChildren<Text>(true);
            foreach (var text in texts)
            {
                if (text.font == null)
                {
                    text.font = font;
                }
            }
        }
    }
}
