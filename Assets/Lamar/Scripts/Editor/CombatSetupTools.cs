#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Expelled.Combat.EditorTools
{
    /// <summary>
    /// Safety net for the combat animator states that were added as text: checks every attack state on the
    /// Combat Layer has a clip and, if one is missing, assigns the clip from its FBX by path.
    /// Menu: Expelled > Combat > Validate Attack Clips.
    /// </summary>
    public static class CombatSetupTools
    {
        const string ControllerPath = "Assets/StarterAssets/ThirdPersonController/Character/Animations/StarterAssetsThirdPerson.controller";

        static readonly Dictionary<string, string> StateClipSources = new Dictionary<string, string>
        {
            { "Slash1", "Assets/Lamar/Models/CharacterAnim/sword and shield slash.fbx" },
            { "Slash2", "Assets/Lamar/Models/CharacterAnim/sword and shield slash (2).fbx" },
            { "Slash3", "Assets/Lamar/Models/CharacterAnim/sword and shield slash (3).fbx" },
            { "SwordHeavy", "Assets/Lamar/Models/Player-Attack.fbx" },
            { "Swing2H", "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/2H/HumanM@Attack2H01.fbx" },
            { "Swing2", "Assets/Lamar/Models/CharacterAnim/sword and shield attack.fbx" },
            { "Slam", "Assets/Lamar/Models/CharacterAnim/sword and shield attack (2).fbx" },
            { "StabL", "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/1H/HumanM@Attack1H01_L.fbx" },
            { "StabR", "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/1H/HumanM@Attack1H01_R.fbx" },
            { "Bash", "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/Shield/HumanM@AttackShield01.fbx" },
            { "Kick", "Assets/Lamar/Models/CharacterAnim/sword and shield kick.fbx" },
        };

        [MenuItem("Expelled/Combat/Validate Attack Clips")]
        public static void ValidateAttackClips()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogError("CombatSetupTools: animator controller not found at " + ControllerPath);
                return;
            }

            var layer = controller.layers.FirstOrDefault(l => l.name == "Combat Layer");
            if (layer == null)
            {
                Debug.LogError("CombatSetupTools: no 'Combat Layer' in the player animator.");
                return;
            }

            int fixedCount = 0, okCount = 0;
            foreach (var child in layer.stateMachine.states)
            {
                var state = child.state;
                if (!StateClipSources.TryGetValue(state.name, out string fbxPath)) continue;

                if (state.motion != null)
                {
                    okCount++;
                    continue;
                }

                var clip = AssetDatabase.LoadAllAssetRepresentationsAtPath(fbxPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip == null)
                {
                    Debug.LogError($"CombatSetupTools: no AnimationClip found in {fbxPath} for state {state.name}");
                    continue;
                }

                state.motion = clip;
                EditorUtility.SetDirty(state);
                fixedCount++;
                Debug.Log($"CombatSetupTools: assigned '{clip.name}' to state {state.name}");
            }

            if (fixedCount > 0)
            {
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"CombatSetupTools: {okCount} attack states already had clips, {fixedCount} repaired.");
        }
    }
}
#endif
