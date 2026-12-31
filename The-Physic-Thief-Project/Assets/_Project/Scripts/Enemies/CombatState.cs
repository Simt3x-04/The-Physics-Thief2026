using UnityEngine;

namespace PhysicsThief.Enemies{
    public class CombatState : IEnemyState{
        private const float RunUpTo = 1.5f;             // meters outside the attack range
        private const float ShooterRange = 4f;          // enemies that reach farther than this shoot
        private const float ShooterCloseness = 0.6f;    // of their range

        private float loseSightTimer;

        public void Enter(EnemyBase owner){
            loseSightTimer = 0f;
        }

        public void Tick(EnemyBase owner){
            EnemyData d = owner.Data;
            Transform target = owner.Target;

            if(target == null || !owner.IsHunting && owner.DistanceToTarget()>d.LoseTargetRange){
                GiveUp(owner);
                return;
            }

            bool canSee = owner.HasLineOfSight();
            if(canSee){
                loseSightTimer = 0f;
            }else{
                loseSightTimer += Time.deltaTime;
                if(!owner.IsHunting && loseSightTimer >= d.LoseSightTime){
                    GiveUp(owner);
                    return;
                }
            }

            float distance = owner.DistanceToTarget();
            if(!canSee || distance > d.AttackRange){
                // A hunter runs until it is almost there, then it fights at its own pace
                if(owner.IsHunting) owner.ChaseTarget(!canSee || distance > d.AttackRange + RunUpTo ? d.HuntSpeed : d.MoveSpeed);
                else owner.MoveTowards(target.position, d.MoveSpeed);
            }else if(owner.IsHunting && d.AttackRange > ShooterRange && distance > d.AttackRange*ShooterCloseness){
                // A shooter keeps coming closer while it shoots
                owner.ChaseTarget(d.MoveSpeed);
                owner.TryAttack();
            }else{
                owner.Stop();
                owner.FaceTarget(d.TurnSpeed);
                owner.TryAttack();
            }
        }

        public void Exit(EnemyBase owner){
            owner.Stop();
        }

        public void GiveUp(EnemyBase owner){
            owner.StateMachine.ChangeState(owner.CreateIdleState(), owner);
        }
    }
}
