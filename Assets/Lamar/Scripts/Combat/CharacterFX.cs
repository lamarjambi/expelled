using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Expelled.Combat
{
    /// <summary>
    /// Adds the GrimDark_CharacterFX Shader Graph (rim light + hit flash) as an extra
    /// material pass on every mesh of a character, without touching the Polytope materials.
    /// Call <see cref="Flash"/> when the character takes a hit.
    /// </summary>
    public class CharacterFX : MonoBehaviour
    {
        const string OverlayResource = "GrimDark_CharacterFX";
        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");

        [SerializeField] float flashDuration = 0.18f;

        Material overlay;
        readonly List<Renderer> renderers = new List<Renderer>();
        Coroutine flashRoutine;

        /// <summary>Make sure the character has the overlay (rim light) applied.</summary>
        public static CharacterFX Ensure(GameObject target)
        {
            if (target == null) return null;
            var fx = target.GetComponent<CharacterFX>();
            if (fx == null) fx = target.AddComponent<CharacterFX>();
            return fx;
        }

        /// <summary>Flash the given character; adds the component if it is missing.</summary>
        public static void Flash(GameObject target)
        {
            var fx = Ensure(target);
            if (fx != null) fx.Flash();
        }

        void Awake()
        {
            // :desc: one material instance per character so the flash drives all its meshes at once
            var source = Resources.Load<Material>(OverlayResource);
            if (source == null)
            {
                Debug.LogWarning($"CharacterFX: Resources/{OverlayResource}.mat not found", this);
                enabled = false;
                return;
            }
            overlay = new Material(source);
            overlay.SetFloat(HitFlashId, 0f);

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                var mats = new List<Material>(r.sharedMaterials);
                if (mats.Contains(overlay)) continue;
                mats.Add(overlay); // extra material = extra pass over the last submesh
                r.sharedMaterials = mats.ToArray();
                renderers.Add(r);
            }
        }

        public void Flash()
        {
            if (overlay == null) return;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(FlashRoutine());
        }

        IEnumerator FlashRoutine()
        {
            float t = 0f;
            overlay.SetFloat(HitFlashId, 1f);
            while (t < flashDuration)
            {
                t += Time.deltaTime;
                overlay.SetFloat(HitFlashId, Mathf.Lerp(1f, 0f, t / flashDuration));
                yield return null;
            }
            overlay.SetFloat(HitFlashId, 0f);
            flashRoutine = null;
        }

        void OnDestroy()
        {
            if (overlay != null) Destroy(overlay);
        }
    }
}
