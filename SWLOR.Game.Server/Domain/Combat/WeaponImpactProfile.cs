using System;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Explicit impact source; never changes equipment or another hand's captured values. The current source of each actor
    /// is state of the ability impact store (<see cref="IAbilityImpactState"/>), which the scope's creator passes in; readers
    /// ask the store (<see cref="IAbilityImpactState.GetWeaponImpactProfile"/>).
    /// </summary>
    public sealed class WeaponImpactProfile : IDisposable
    {
        private readonly IAbilityImpactState _impactState;
        private readonly uint _actor;
        private readonly WeaponImpactProfile _previous;
        public WeaponShotProfile Weapon { get; }
        public WeaponImpactActivation Activation { get; }
        public int AccuracyAdjustment { get; }
        public int VolleyIndex { get; }
        public int VolleyCount { get; }

        public WeaponImpactProfile(IAbilityImpactState impactState, uint actor, WeaponShotProfile weapon, WeaponImpactActivation activation,
            int accuracyAdjustment = 0, int volleyIndex = 0, int volleyCount = 1)
        {
            _impactState = impactState;
            _actor = actor;
            _previous = _impactState.GetWeaponImpactProfile(actor);
            Weapon = weapon;
            Activation = activation;
            AccuracyAdjustment = accuracyAdjustment;
            VolleyIndex = volleyIndex;
            VolleyCount = volleyCount;
            _impactState.SetWeaponImpactProfile(actor, this);
        }

        public void Dispose()
        {
            if (_previous != null) _impactState.SetWeaponImpactProfile(_actor, _previous);
            else _impactState.RemoveWeaponImpactProfile(_actor);
        }
    }
}
