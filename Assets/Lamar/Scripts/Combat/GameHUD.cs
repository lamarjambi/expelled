using TMPro;
using UnityEngine;
using UnityEngine.UI;
using StarterAssets;
using Expelled.Player;

namespace Expelled.Combat
{
    /// <summary>
    /// In-game HUD: stage title, run timer, enemies left, segmented health bar, weapon durability,
    /// ability slots with key caps, and pickup / goal prompts. Lives on the GameHUD prefab.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        public static GameHUD Instance { get; private set; }

        [Header("Stage")]
        [SerializeField] string stageTitle = "THE DUNGEON";
        [SerializeField] string stageSubtitle = "STAGE 1";
        [Tooltip("Seconds the stage name stays on screen before fading out (0 = always visible)")]
        [SerializeField] float stageShowSeconds = 4f;
        [SerializeField] CanvasGroup stageGroup;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text subtitleText;
        [SerializeField] TMP_Text goalText;
        [SerializeField] CanvasGroup goalGroup;

        [Header("Top bar")]
        [SerializeField] TMP_Text enemyCountText;
        [SerializeField] string enemyCountFormat = "{0} REMAINING";
        [SerializeField] TMP_Text timerText;

        [Header("Health")]
        [SerializeField] RectTransform healthFill;
        [SerializeField] Image healthImage;
        [SerializeField] TMP_Text healthText;

        [Header("Weapon")]
        [SerializeField] TMP_Text weaponNameText;
        [SerializeField] GameObject durabilityBar;
        [SerializeField] RectTransform durabilityFill;
        [SerializeField] Image durabilityImage;
        [SerializeField] float lowDurabilityFraction = 0.25f;

        [Header("Prompt")]
        [SerializeField] TMP_Text promptText;
        [SerializeField] CanvasGroup promptGroup;

        [Header("Ability slots")]
        [SerializeField] RectTransform lightSlot;
        [SerializeField] RectTransform heavySlot;
        [SerializeField] RectTransform sprintSlot;
        [SerializeField] Image sprintFrame;
        [SerializeField] CanvasGroup interactGroup;

        HealthSystem _health;
        EquipmentSystem _equipment;
        PlayerCombat _combat;
        StarterAssetsInputs _input;
        EnemyManager _enemies;

        float _goalTimer;
        float _flashTimer;
        float _stageTimer;
        float _durabilityFraction = 1f;
        float _lightPunch, _heavyPunch;
        Color _sprintBase = Color.white;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_health != null) _health.HealthChanged -= OnHealthChanged;
            if (_equipment != null)
            {
                _equipment.WeaponChanged -= OnWeaponChanged;
                _equipment.DurabilityChanged -= OnDurabilityChanged;
                _equipment.WeaponBroke -= OnWeaponBroke;
                _equipment.NearbyPickupChanged -= OnNearbyPickupChanged;
            }
            if (_combat != null) _combat.AttackStarted -= OnAttackStarted;
            if (_enemies != null) _enemies.EnemyCountChanged -= OnEnemyCountChanged;
        }

        void Start()
        {
            // :desc: hook into the player's systems and the enemy manager, then paint the initial state
            if (titleText != null) titleText.text = stageTitle;
            if (subtitleText != null) subtitleText.text = stageSubtitle;
            if (goalGroup != null) goalGroup.alpha = 0f;
            if (promptGroup != null) promptGroup.alpha = 0f;
            _stageTimer = stageShowSeconds;
            if (stageGroup != null) stageGroup.alpha = 1f;
            if (sprintFrame != null) _sprintBase = sprintFrame.color;
            if (interactGroup != null) interactGroup.alpha = 0.35f;

            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                _health = player.GetComponent<HealthSystem>();
                _equipment = player.GetComponent<EquipmentSystem>();
                _combat = player.GetComponent<PlayerCombat>();
                _input = player.GetComponent<StarterAssetsInputs>();
            }

            if (_health != null)
            {
                _health.HealthChanged += OnHealthChanged;
                OnHealthChanged(_health.GetHealth(), _health.MaxHealth);
            }
            if (_equipment != null)
            {
                _equipment.WeaponChanged += OnWeaponChanged;
                _equipment.DurabilityChanged += OnDurabilityChanged;
                _equipment.WeaponBroke += OnWeaponBroke;
                _equipment.NearbyPickupChanged += OnNearbyPickupChanged;
                if (_equipment.CurrentWeapon != null) OnWeaponChanged(_equipment.CurrentWeapon, _equipment.Durability);
            }
            if (_combat != null) _combat.AttackStarted += OnAttackStarted;

            _enemies = EnemyManager.Instance;
            if (_enemies != null)
            {
                _enemies.EnemyCountChanged += OnEnemyCountChanged;
                OnEnemyCountChanged(_enemies.EnemyCount);
            }
        }

        void Update()
        {
            // timer (carries across the game scenes through PlayerState)
            PlayerState.RunTime += Time.deltaTime;
            if (timerText != null)
            {
                int total = Mathf.FloorToInt(PlayerState.RunTime);
                timerText.text = string.Format("{0:00}:{1:00}", total / 60, total % 60);
            }

            // stage name fades out after a few seconds
            if (stageGroup != null && stageShowSeconds > 0f)
            {
                _stageTimer -= Time.deltaTime;
                if (_stageTimer <= 0f) stageGroup.alpha = Mathf.MoveTowards(stageGroup.alpha, 0f, Time.deltaTime * 1.5f);
            }

            // goal fade
            if (goalGroup != null)
            {
                if (_goalTimer > 0f)
                {
                    _goalTimer -= Time.deltaTime;
                    goalGroup.alpha = Mathf.MoveTowards(goalGroup.alpha, _goalTimer < 0.6f ? 0f : 1f, Time.deltaTime * 3f);
                }
                else goalGroup.alpha = Mathf.MoveTowards(goalGroup.alpha, 0f, Time.deltaTime * 3f);
            }

            // prompt flash timeout
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f && _equipment != null) OnNearbyPickupChanged(_equipment.NearbyPickup);
            }

            // durability tint + low warning blink
            if (durabilityImage != null && _equipment != null && _equipment.CurrentWeapon != null && !_equipment.CurrentWeapon.IsIndestructible)
            {
                Color c = Color.Lerp(new Color(0.85f, 0.3f, 0.25f), new Color(0.8f, 0.8f, 0.78f), Mathf.Clamp01(_durabilityFraction / 0.6f));
                if (_durabilityFraction <= lowDurabilityFraction)
                    c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 6f));
                durabilityImage.color = c;
            }

            // slot feedback
            Punch(lightSlot, ref _lightPunch);
            Punch(heavySlot, ref _heavyPunch);
            if (sprintFrame != null)
            {
                bool sprinting = _input != null && _input.sprint;
                sprintFrame.color = Color.Lerp(sprintFrame.color, sprinting ? Color.white : _sprintBase, Time.deltaTime * 12f);
            }
        }

        static void Punch(RectTransform slot, ref float timer)
        {
            // :desc: quick scale pop on an ability slot when it is used
            if (slot == null) return;
            if (timer > 0f)
            {
                timer -= Time.deltaTime;
                float s = 1f + 0.06f * Mathf.Clamp01(timer / 0.18f);
                slot.localScale = Vector3.one * s;
            }
            else if (slot.localScale != Vector3.one)
            {
                slot.localScale = Vector3.one;
            }
        }

        // ---------------------------------------------------------------- public API

        public void ShowGoal(string message, float seconds)
        {
            // :desc: show a goal line under the stage title for a few seconds
            if (goalText != null) goalText.text = message;
            _goalTimer = Mathf.Max(0.1f, seconds);
        }

        public void Flash(string message, float seconds)
        {
            if (promptText == null) return;
            promptText.text = message;
            if (promptGroup != null) promptGroup.alpha = 1f;
            _flashTimer = seconds;
        }

        // ---------------------------------------------------------------- callbacks

        void OnHealthChanged(float current, float max)
        {
            float f = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (healthFill != null) healthFill.anchorMax = new Vector2(f, 1f);
            if (healthText != null) healthText.text = Mathf.CeilToInt(current) + "/" + Mathf.CeilToInt(max);
            if (healthImage != null) healthImage.color = Color.Lerp(new Color(0.85f, 0.3f, 0.25f), new Color(0.92f, 0.92f, 0.9f), Mathf.Clamp01(f / 0.5f));
        }

        void OnEnemyCountChanged(int count)
        {
            if (enemyCountText != null) enemyCountText.text = string.Format(enemyCountFormat, count);
        }

        void OnWeaponChanged(WeaponData weapon, float durability)
        {
            if (weaponNameText != null) weaponNameText.text = weapon != null ? weapon.displayName.ToUpper() : string.Empty;
            bool showBar = weapon != null && !weapon.IsIndestructible;
            if (durabilityBar != null) durabilityBar.SetActive(showBar);
            OnDurabilityChanged(durability);
        }

        void OnDurabilityChanged(float durability)
        {
            if (_equipment == null || _equipment.CurrentWeapon == null) return;
            var w = _equipment.CurrentWeapon;
            _durabilityFraction = w.IsIndestructible ? 1f : Mathf.Clamp01(durability / w.maxDurability);
            if (durabilityFill != null) durabilityFill.anchorMax = new Vector2(_durabilityFraction, 1f);
        }

        void OnWeaponBroke(WeaponData weapon)
        {
            Flash(weapon.displayName.ToUpper() + " BROKE  -  FIND ANOTHER WEAPON", 2.5f);
        }

        void OnNearbyPickupChanged(WeaponPickup pickup)
        {
            bool near = pickup != null && pickup.Weapon != null;
            if (interactGroup != null) interactGroup.alpha = near ? 1f : 0.35f;
            if (promptText == null || _flashTimer > 0f) return;

            if (!near)
            {
                if (promptGroup != null) promptGroup.alpha = 0f;
                return;
            }

            bool unarmed = _equipment == null || _equipment.IsUnarmed;
            promptText.text = unarmed
                ? "PICKING UP " + pickup.Weapon.displayName.ToUpper()
                : "[E]  SWAP FOR " + pickup.Weapon.displayName.ToUpper();
            if (promptGroup != null) promptGroup.alpha = 1f;
        }

        void OnAttackStarted(bool heavy)
        {
            if (heavy) _heavyPunch = 0.18f;
            else _lightPunch = 0.18f;
        }
    }
}
