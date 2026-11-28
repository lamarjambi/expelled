using System;
using UnityEngine;
using Expelled.Combat;

namespace Expelled.Player
{
    /// <summary>
    /// Holds the player's current weapon, its durability, and handles breaking, pickups and swaps.
    /// The equipped weapon persists between game scenes through PlayerPrefs, like health does.
    /// </summary>
    public class EquipmentSystem : MonoBehaviour
    {
        const string PrefWeaponId = "PlayerWeaponId";
        const string PrefWeaponDurability = "PlayerWeaponDurability";

        [SerializeField] GameObject weaponHolder;
        [SerializeField] GameObject weaponSheath;

        [Header("Weapons")]
        [SerializeField] WeaponData startingWeapon;
        [Tooltip("Fallback weapon when the equipped one breaks (bare fists)")]
        [SerializeField] WeaponData fists;
        [Tooltip("Every weapon that can be restored from a saved id")]
        [SerializeField] WeaponData[] knownWeapons;
        [Tooltip("Spawned when a weapon is dropped on swap")]
        [SerializeField] GameObject pickupPrefab;

        [Header("Audio")]
        [SerializeField] AudioClip pickupClip;

        GameObject _currentModel;
        AudioSource _audio;
        StarterAssets.StarterAssetsInputs _input;
        WeaponPickup _nearbyPickup;

        public WeaponData CurrentWeapon { get; private set; }
        public float Durability { get; private set; }
        public WeaponPickup NearbyPickup => _nearbyPickup;
        public bool IsUnarmed => CurrentWeapon == null || !CurrentWeapon.HasModel;

        public event Action<WeaponData, float> WeaponChanged;
        public event Action<float> DurabilityChanged;
        public event Action<WeaponData> WeaponBroke;
        public event Action<WeaponPickup> NearbyPickupChanged;

        void Awake()
        {
            _input = GetComponent<StarterAssets.StarterAssetsInputs>();
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
        }

        void Start()
        {
            // :desc: restore the weapon saved by the previous scene, otherwise draw the starting weapon
            WeaponData restored = null;
            float restoredDurability = -1f;
            string savedId = PlayerPrefs.GetString(PrefWeaponId, string.Empty);
            if (!string.IsNullOrEmpty(savedId))
            {
                restored = FindWeapon(savedId);
                restoredDurability = PlayerPrefs.GetFloat(PrefWeaponDurability, -1f);
            }

            if (restored != null) Equip(restored, restoredDurability);
            else if (startingWeapon != null) Equip(startingWeapon, -1f);
            else if (fists != null) Equip(fists, -1f);
        }

        void Update()
        {
            // :desc: unarmed players grab a nearby weapon automatically; armed players swap with E
            if (_nearbyPickup == null || _nearbyPickup.Weapon == null)
            {
                if (_input != null) _input.interact = false;
                return;
            }

            if (IsUnarmed)
            {
                TakePickup(_nearbyPickup);
            }
            else if (_input != null && _input.interact)
            {
                _input.interact = false;
                SwapWithPickup(_nearbyPickup);
            }
        }

        void OnDestroy()
        {
            // :desc: persist the equipped weapon for the next game scene
            if (CurrentWeapon == null) return;
            PlayerPrefs.SetString(PrefWeaponId, CurrentWeapon.id);
            PlayerPrefs.SetFloat(PrefWeaponDurability, Durability);
            PlayerPrefs.Save();
            PlayerState.WeaponId = CurrentWeapon.id;
            PlayerState.WeaponDurability = Durability;
        }

        public WeaponData FindWeapon(string id)
        {
            if (knownWeapons != null)
                foreach (var w in knownWeapons)
                    if (w != null && w.id == id) return w;
            if (startingWeapon != null && startingWeapon.id == id) return startingWeapon;
            if (fists != null && fists.id == id) return fists;
            return null;
        }

        /// <param name="durability">Remaining durability, or a negative value for full.</param>
        public void Equip(WeaponData data, float durability)
        {
            // :desc: swap the model in the hand and reset durability
            if (data == null) return;

            if (_currentModel != null) Destroy(_currentModel);
            _currentModel = null;

            CurrentWeapon = data;
            Durability = data.IsIndestructible ? 0f : (durability < 0f ? data.maxDurability : Mathf.Min(durability, data.maxDurability));

            if (data.modelPrefab != null && weaponHolder != null)
            {
                _currentModel = Instantiate(data.modelPrefab, weaponHolder.transform);
                _currentModel.transform.localPosition = Vector3.zero;
                _currentModel.transform.localRotation = Quaternion.identity;
                foreach (var col in _currentModel.GetComponentsInChildren<Collider>()) col.enabled = false;
            }

            WeaponChanged?.Invoke(CurrentWeapon, Durability);
            DurabilityChanged?.Invoke(Durability);
        }

        public void ConsumeDurability(float amount)
        {
            // :desc: wear the weapon down; break it at zero
            if (CurrentWeapon == null || CurrentWeapon.IsIndestructible) return;
            Durability = Mathf.Max(0f, Durability - amount);
            DurabilityChanged?.Invoke(Durability);
            if (Durability <= 0f) Break();
        }

        void Break()
        {
            // :desc: fling the model away, play the break sound and fall back to fists
            WeaponData broken = CurrentWeapon;

            if (_currentModel != null)
            {
                GameObject debris = _currentModel;
                _currentModel = null;
                debris.transform.SetParent(null, true);
                var rb = debris.AddComponent<Rigidbody>();
                rb.mass = 1f;
                rb.AddForce((transform.forward * 2f + Vector3.up * 4f + transform.right * UnityEngine.Random.Range(-1.5f, 1.5f)), ForceMode.Impulse);
                rb.AddTorque(UnityEngine.Random.insideUnitSphere * 10f, ForceMode.Impulse);
                Destroy(debris, 2.5f);
            }

            if (broken != null && broken.breakClip != null) _audio.PlayOneShot(broken.breakClip);
            WeaponBroke?.Invoke(broken);

            if (fists != null) Equip(fists, -1f);
            else { CurrentWeapon = null; WeaponChanged?.Invoke(null, 0f); }
        }

        public void SetNearbyPickup(WeaponPickup pickup, bool inRange)
        {
            // :desc: called by pickups when the player enters or leaves their trigger
            if (inRange)
            {
                _nearbyPickup = pickup;
            }
            else if (_nearbyPickup == pickup)
            {
                _nearbyPickup = null;
            }
            NearbyPickupChanged?.Invoke(_nearbyPickup);
        }

        void TakePickup(WeaponPickup pickup)
        {
            WeaponData data = pickup.Weapon;
            float durability = pickup.Durability;
            pickup.Consume();
            _nearbyPickup = null;
            Equip(data, durability);
            if (pickupClip != null) _audio.PlayOneShot(pickupClip);
            NearbyPickupChanged?.Invoke(null);
        }

        void SwapWithPickup(WeaponPickup pickup)
        {
            // :desc: drop the current weapon into the pickup and take what was there
            WeaponData oldWeapon = CurrentWeapon;
            float oldDurability = Durability;
            WeaponData newWeapon = pickup.Weapon;
            float newDurability = pickup.Durability;

            Equip(newWeapon, newDurability);
            pickup.SetContents(oldWeapon, oldDurability);
            if (pickupClip != null) _audio.PlayOneShot(pickupClip);
            NearbyPickupChanged?.Invoke(_nearbyPickup);
        }

        public void SheathWeapon()
        {
            // :desc: kept for the old sheath animation hook; moves the model to the sheath holder
            if (_currentModel == null || weaponSheath == null) return;
            _currentModel.transform.SetParent(weaponSheath.transform, false);
            _currentModel.transform.localPosition = Vector3.zero;
            _currentModel.transform.localRotation = Quaternion.identity;
        }

        // Animation events on the old PlayerAttack clip still call these; damage timing now lives in PlayerCombat.
        public void StartDealDamage() { }
        public void EndDealDamage() { }
    }
}
