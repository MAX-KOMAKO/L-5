using Assets._Project.Develop.Runtime.Gameplay.EntitiesCore;
using Assets._Project.Develop.Runtime.Gameplay.EntitiesCore.Systems;
using Assets._Project.Develop.Runtime.Utilities.Conditions;
using Assets._Project.Develop.Runtime.Utilities.Reactive;
using System;
using UnityEngine;

namespace Assets._Project.Develop.Runtime.Gameplay.Features.TeleportFeature
{
    public class TeleportSystem : IInitializableSystem, IDisposableSystem
    {
        private const string InvalidParameterMessage = "Значение должно быть конечным и неотрицательным.";
        private const string InvalidDestinationMessage = "Координаты назначения телепортации вышли за допустимый диапазон.";

        private Rigidbody _rigidbody;

        private ReactiveVariable<float> _currentEnergy;
        private ReactiveVariable<float> _energyCost;
        private ReactiveVariable<float> _teleportRadius;

        private ICompositeCondition _canTeleport;

        private ReactiveEvent<Vector3> _teleportEvent;
        private IDisposable _teleportRequestSubscription;

        public void OnInit(Entity entity)
        {
            _rigidbody = entity.Rigidbody;
            _currentEnergy = entity.CurrentEnergy;
            _energyCost = entity.TeleportEnergyCost;
            _teleportRadius = entity.TeleportRadius;
            _canTeleport = entity.CanTeleport;
            _teleportEvent = entity.TeleportEvent;
            _teleportRequestSubscription = entity.TeleportRequest.Subscribe(OnTeleportRequest);
        }

        public void OnDispose()
        {
            _teleportRequestSubscription.Dispose();
        }

        private void OnTeleportRequest()
        {
            float teleportRadius = _teleportRadius.Value;
            float energyCost = _energyCost.Value;
            float currentEnergy = _currentEnergy.Value;

            ValidateNonNegative(teleportRadius, nameof(Entity.TeleportRadius));
            ValidateNonNegative(energyCost, nameof(Entity.TeleportEnergyCost));
            ValidateNonNegative(currentEnergy, nameof(Entity.CurrentEnergy));

            if (_canTeleport.Evaluate() == false)
                return;

            Vector3 position = _rigidbody.position;
            Vector2 offset = UnityEngine.Random.insideUnitCircle * teleportRadius;
            Vector3 destination = position + new Vector3(offset.x, 0, offset.y);

            if (float.IsFinite(destination.x) == false || float.IsFinite(destination.z) == false)
                throw new InvalidOperationException(InvalidDestinationMessage);

            _currentEnergy.Value = currentEnergy - energyCost;
            _rigidbody.position = destination;

            _teleportEvent.Invoke(_rigidbody.position);
        }

        private static void ValidateNonNegative(float value, string parameterName)
        {
            if (float.IsFinite(value) == false || value < 0)
                throw new ArgumentOutOfRangeException(parameterName, value, InvalidParameterMessage);
        }
    }
}
