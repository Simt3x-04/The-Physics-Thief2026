namespace PhysicsThief.Core
{
    /// <summary>Any entity that can take damage (players, enemies).</summary>
    public interface IDamageable
    {
        void TakeDamage(float amount);
    }

    /// <summary>
    /// A target that keeps moving and slips out of the crosshair (a flying bird): the scanner holds on to it for a few
    /// moments and gently drags the view after it.
    /// </summary>
    public interface ISlipperyScanTarget
    {
        bool IsSlippery { get; }
    }

    /// <summary>Objects that LevelManager/PuzzleRoom can reset to their initial state.</summary>
    public interface IResettable
    {
        void ResetState();
    }
}
