using System;
using UnityEngine;

namespace Expelled.Combat
{
    /// <summary>
    /// One step of a combo (or a heavy attack). Timings are normalised clip times (0..1)
    /// of the animator state named in <see cref="stateName"/>, so no animation events are needed.
    /// </summary>
    [Serializable]
    public class ComboStep
    {
        [Tooltip("Animator state on the Combat Layer to play for this step")]
        public string stateName = "Slash1";

        [Tooltip("Multiplies the weapon's base damage")]
        public float damageMultiplier = 1f;

        [Tooltip("Multiplies the weapon's base knockback distance")]
        public float knockbackMultiplier = 1f;

        [Tooltip("Extra playback speed on top of the weapon's attack speed")]
        public float speed = 1f;

        [Range(0f, 1f)] public float hitStart = 0.3f;
        [Range(0f, 1f)] public float hitEnd = 0.6f;

        [Tooltip("From this normalised time a buffered press chains into the next step")]
        [Range(0f, 1f)] public float chainStart = 0.5f;

        [Tooltip("The step counts as finished at this normalised time")]
        [Range(0f, 1f)] public float exitTime = 0.9f;

        [Tooltip("Forward distance the player lunges during the swing")]
        public float lungeDistance = 0.5f;

        [Tooltip("How long (seconds) the lunge takes")]
        public float lungeDuration = 0.2f;

        [Tooltip("Camera shake intensity on hit")]
        public float cameraShake = 0.15f;

        [Tooltip("Seconds the enemy is stunned after this hit")]
        public float stunDuration = 0.25f;
    }

    [CreateAssetMenu(menuName = "Expelled/Weapon Data", fileName = "Weapon_New")]
    public class WeaponData : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Stable id used to persist the equipped weapon between scenes")]
        public string id = "sword";
        public string displayName = "Sword";

        [Tooltip("Visual model spawned in the hand and shown on pickups. Leave empty for bare fists.")]
        public GameObject modelPrefab;

        [Header("Stats")]
        public float damage = 1f;
        [Tooltip("Playback speed multiplier for all attack animations")]
        public float attackSpeed = 1f;
        [Tooltip("Length of the hit box in front of the player")]
        public float reach = 1.3f;
        [Tooltip("Hits before the weapon breaks. 0 or less = never breaks.")]
        public float maxDurability = 12f;
        public float durabilityPerHit = 1f;
        [Tooltip("Base knockback distance applied to enemies")]
        public float knockback = 0.6f;

        [Header("Combos")]
        public ComboStep[] lightCombo = new ComboStep[0];
        public ComboStep heavyAttack = new ComboStep();

        [Header("Audio")]
        public AudioClip swingClip;
        public AudioClip hitClip;
        public AudioClip breakClip;

        [Header("HUD")]
        public Color barColor = new Color(0.95f, 0.75f, 0.25f, 1f);

        public bool IsIndestructible => maxDurability <= 0f;
        public bool HasModel => modelPrefab != null;
    }
}
