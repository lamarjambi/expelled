using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Expelled.Narrative
{
    /// <summary>Lets the player skip the intro story with Space / Enter / Escape or a click.</summary>
    public class StorySkip : MonoBehaviour
    {
        [SerializeField] string nextScene = "Door1Scene";
        [Tooltip("Ignore input for this long after the scene starts, so a held key from the menu does not skip instantly")]
        [SerializeField] float armDelay = 0.5f;

        float elapsed;
        bool skipped;

        void Update()
        {
            if (skipped) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < armDelay) return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool pressed =
                (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) ||
                (mouse != null && mouse.leftButton.wasPressedThisFrame);

            if (!pressed) return;
            skipped = true;
            SceneManager.LoadScene(nextScene, LoadSceneMode.Single);
        }
    }
}
