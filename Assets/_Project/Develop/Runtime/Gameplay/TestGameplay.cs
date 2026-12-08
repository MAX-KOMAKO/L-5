using Assets._Project.Develop.Runtime.Gameplay.Common;
using Assets._Project.Develop.Runtime.Gameplay.EntitiesCore;
using Assets._Project.Develop.Runtime.Gameplay.Features.ApplyDamage;
using Assets._Project.Develop.Runtime.Gameplay.Features.LifeCycle;
using Assets._Project.Develop.Runtime.Infrastructure.DI;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Assets._Project.Develop.Runtime.Gameplay
{
    public class TestGameplay : MonoBehaviour
    {
        private const KeyCode DamageHeroKey = KeyCode.Space;
        private const KeyCode AttackKey = KeyCode.E;
        private const KeyCode TeleportKey = KeyCode.T;
        private const KeyCode DamageTeleporterKey = KeyCode.Y;
        private const string HorizontalAxis = "Horizontal";
        private const string VerticalAxis = "Vertical";

        private const float TestDamage = 50f;

        private const string CloneSuffix = "(Clone)";
        private const string UnnamedEntity = "Entity";
        private const string TargetSeparator = ", ";
        private const string NoTargets = "нет";
        private const string TeleportConditionsNotMet = "условия телепортации не выполнены";
        private const string TeleporterDead = "персонаж погиб";
        private const string InsufficientEnergyFormat = "недостаточно энергии (нужно {0:0.##})";

        private const string EnergyValuesFormat = "{0:0.##}/{1:0.##}";
        private const string EnergyFormat = "[{0}] Энергия {1}.";
        private const string EnergyRecoveryFormat = "[{0}] Восстановление энергии +{1:0.##}. Энергия {2}.";
        private const string TeleportFormat = "[{0}] Телепортация {1:F2} → {2:F2}. Расход {3:0.##}. " +
                                              "Энергия {4}. Цели урона по области — {5}.";
        private const string TeleportRefusalFormat = "[{0}] Телепортация отклонена — {1}. Энергия {2}.";
        private const string AreaDamageSourceFormat = " по области от {0}";
        private const string DamageFormat = "[{0}] Получен урон{1} ({2:0.##}). Здоровье {3:0.##}/{4:0.##}.";
        private const string DeathFormat = "[{0}] Смерть. Уничтожение через {1:0.##} с.";
        private const string DestructionFormat = "[{0}] Объект уничтожен.";

        private static readonly Vector3 _ghostSpawnPosition = new Vector3(0, 0, 5);
        private static readonly Vector3 _teleporterSpawnPosition = new Vector3(3, 0, 2);

        private readonly Dictionary<Entity, List<IDisposable>> _diagnosticSubscriptions = new();

        private EntitiesFactory _entitiesFactory;
        private EntitiesLifeContext _entitiesLifeContext;

        private Entity _hero;
        private Entity _teleporter;
        private bool _isRunning;

        private string _teleporterName;
        private Vector3? _teleportDestination;
        private List<string> _teleportTargets;

        public void Initialize(DIContainer container)
        {
            _entitiesFactory = container.Resolve<EntitiesFactory>();
            _entitiesLifeContext = container.Resolve<EntitiesLifeContext>();

            _entitiesLifeContext.Added += OnEntityAdded;
            _entitiesLifeContext.Released += OnEntityReleased;
        }

        public void Run()
        {
            _hero = _entitiesFactory.CreateHero(Vector3.zero);
            _entitiesFactory.CreateGhost(_ghostSpawnPosition);
            _teleporter = _entitiesFactory.CreateTeleporter(_teleporterSpawnPosition);

            ObserveTeleporter();

            _isRunning = true;
        }

        private void Update()
        {
            if (_isRunning == false)
                return;

            if (_hero != null)
                ProcessHeroInput();

            if (_teleporter == null)
                return;

            if (Input.GetKeyDown(TeleportKey))
                RequestTeleport();

            if (Input.GetKeyDown(DamageTeleporterKey))
                _teleporter.TakeDamageRequest.Invoke(TestDamage);
        }

        private void OnDestroy()
        {
            if (_entitiesLifeContext != null)
            {
                _entitiesLifeContext.Added -= OnEntityAdded;
                _entitiesLifeContext.Released -= OnEntityReleased;
            }

            foreach (List<IDisposable> subscriptions in _diagnosticSubscriptions.Values)
                DisposeSubscriptions(subscriptions);

            _diagnosticSubscriptions.Clear();
        }

        private void ProcessHeroInput()
        {
            if (Input.GetKeyDown(DamageHeroKey))
                _hero.TakeDamageRequest.Invoke(TestDamage);

            if (Input.GetKeyDown(AttackKey))
                _hero.StartAttackRequest.Invoke();

            float horizontalInput = Input.GetAxisRaw(HorizontalAxis);
            float verticalInput = Input.GetAxisRaw(VerticalAxis);
            Vector3 direction = new Vector3(horizontalInput, 0, verticalInput);

            _hero.MoveDirection.Value = direction;
            _hero.RotationDirection.Value = direction;
        }

        private void OnEntityAdded(Entity entity)
        {
            if (entity.HasComponent<TakeDamageEvent>() == false ||
                entity.HasComponent<CurrentHealth>() == false ||
                entity.HasComponent<MaxHealth>() == false)
                return;

            string characterName = GetCharacterName(entity);
            _diagnosticSubscriptions.Add(entity, new List<IDisposable>
            {
                entity.TakeDamageEvent.Subscribe(damage => OnCharacterDamaged(entity, characterName, damage))
            });
        }

        private void OnEntityReleased(Entity entity)
        {
            if (_diagnosticSubscriptions.Remove(entity, out List<IDisposable> subscriptions))
                DisposeSubscriptions(subscriptions);

            if (entity == _hero)
                _hero = null;

            if (entity == _teleporter)
            {
                StartCoroutine(LogTeleporterDestroyed(_teleporter.Rigidbody.gameObject, _teleporterName));
                _teleporter = null;
            }
        }

        private void ObserveTeleporter()
        {
            Entity teleporter = _teleporter;
            string characterName = GetCharacterName(teleporter);
            _teleporterName = characterName;
            List<IDisposable> subscriptions = _diagnosticSubscriptions[teleporter];

            subscriptions.Add(teleporter.TeleportEvent.Subscribe(position => _teleportDestination = position));
            subscriptions.Add(teleporter.CurrentEnergy.Subscribe((previousEnergy, currentEnergy) =>
                LogEnergyRecovery(teleporter, characterName, previousEnergy, currentEnergy)));
            subscriptions.Add(teleporter.IsDead.Subscribe((_, isDead) =>
                LogTeleporterDeath(teleporter, characterName, isDead)));

            string energy = string.Format(EnergyValuesFormat, teleporter.CurrentEnergy.Value, teleporter.MaxEnergy.Value);
            string message = string.Format(EnergyFormat, characterName, energy);
            Debug.Log(message);
        }

        private void RequestTeleport()
        {
            Entity teleporter = _teleporter;
            Vector3 previousPosition = teleporter.Rigidbody.position;
            float previousEnergy = teleporter.CurrentEnergy.Value;
            List<string> targets = new();

            _teleportDestination = null;
            _teleportTargets = targets;

            try
            {
                teleporter.TeleportRequest.Invoke();
            }
            finally
            {
                _teleportTargets = null;
            }

            string message = FormatTeleportResult(teleporter, previousPosition, previousEnergy, targets);
            Debug.Log(message);
        }

        private string FormatTeleportResult(
            Entity teleporter,
            Vector3 previousPosition,
            float previousEnergy,
            List<string> targets)
        {
            float currentEnergy = teleporter.CurrentEnergy.Value;
            string energy = string.Format(EnergyValuesFormat, currentEnergy, teleporter.MaxEnergy.Value);

            if (_teleportDestination is not Vector3 destination)
            {
                string reason = GetTeleportRefusalReason(teleporter, currentEnergy);
                return string.Format(TeleportRefusalFormat, _teleporterName, reason, energy);
            }

            float spentEnergy = previousEnergy - currentEnergy;
            string targetNames = targets.Count > 0 ? string.Join(TargetSeparator, targets) : NoTargets;

            return string.Format(TeleportFormat, _teleporterName, previousPosition, destination, spentEnergy, energy, targetNames);
        }

        private static string GetTeleportRefusalReason(Entity teleporter, float currentEnergy)
        {
            if (teleporter.IsDead.Value || teleporter.MustDie.Evaluate())
                return TeleporterDead;

            float requiredEnergy = teleporter.TeleportEnergyCost.Value;

            if (currentEnergy < requiredEnergy)
                return string.Format(InsufficientEnergyFormat, requiredEnergy);

            return TeleportConditionsNotMet;
        }

        private static void LogEnergyRecovery(Entity teleporter, string characterName, float previousEnergy, float currentEnergy)
        {
            if (float.IsFinite(previousEnergy) == false || float.IsFinite(currentEnergy) == false ||
                currentEnergy <= previousEnergy)
                return;

            float recoveredEnergy = currentEnergy - previousEnergy;
            string energy = string.Format(EnergyValuesFormat, currentEnergy, teleporter.MaxEnergy.Value);
            string message = string.Format(EnergyRecoveryFormat, characterName, recoveredEnergy, energy);

            Debug.Log(message);
        }

        private static void LogTeleporterDeath(Entity teleporter, string characterName, bool isDead)
        {
            if (isDead == false)
                return;

            float deathDuration = teleporter.DeathProcessInitialTime.Value;
            string message = string.Format(DeathFormat, characterName, deathDuration);

            Debug.Log(message);
        }

        private void OnCharacterDamaged(Entity entity, string characterName, float damage)
        {
            bool isAreaDamage = _teleportTargets != null && entity != _teleporter;

            if (isAreaDamage)
                _teleportTargets.Add(characterName);

            string source = isAreaDamage ? string.Format(AreaDamageSourceFormat, _teleporterName) : string.Empty;
            float currentHealth = entity.CurrentHealth.Value;
            float maxHealth = entity.MaxHealth.Value;
            string message = string.Format(DamageFormat, characterName, source, damage, currentHealth, maxHealth);

            Debug.Log(message);
        }

        private IEnumerator LogTeleporterDestroyed(GameObject character, string characterName)
        {
            yield return null;

            if (character != null)
                yield break;

            string message = string.Format(DestructionFormat, characterName);
            Debug.Log(message);
        }

        private static string GetCharacterName(Entity entity)
        {
            if (entity.HasComponent<RigidbodyComponent>() == false)
                return UnnamedEntity;

            return entity.Rigidbody.name.Replace(CloneSuffix, string.Empty);
        }

        private static void DisposeSubscriptions(List<IDisposable> subscriptions)
        {
            foreach (IDisposable subscription in subscriptions)
                subscription.Dispose();
        }
    }
}
