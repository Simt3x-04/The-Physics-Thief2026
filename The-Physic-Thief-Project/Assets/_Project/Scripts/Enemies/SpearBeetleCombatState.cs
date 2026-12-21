namespace PhysicsThief.Enemies
{
    /// <summary>The normal combat (chase, stop, attack), but the beetle does not walk while it is ramming.</summary>
    public class SpearBeetleCombatState : IEnemyState
    {
        private readonly CombatState combat = new CombatState();
        private readonly SpearBeetleAnimator animator;

        public SpearBeetleCombatState(SpearBeetleAnimator animator)
        {
            this.animator = animator;
        }

        public void Enter(EnemyBase owner) => combat.Enter(owner);

        public void Tick(EnemyBase owner)
        {
            if (animator != null && animator.IsRamming)
            {
                owner.Stop();
                // It aims while it leans back; the ram itself goes straight, so the player can step aside.
                if (animator.IsWindingUp) owner.FaceTarget(owner.Data.TurnSpeed);
                return;
            }
            combat.Tick(owner);
        }

        public void Exit(EnemyBase owner) => combat.Exit(owner);
    }
}
