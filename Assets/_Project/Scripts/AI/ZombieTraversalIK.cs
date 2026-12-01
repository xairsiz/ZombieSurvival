using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Rework 3 (ZOM006): puts a crossing zombie's hands on the wall top and its lead foot on it (Animator IK on the
    /// humanoid model, the IK pass of the controller's base layer). The authored clip gives the pose; this makes the
    /// contact exact whatever the wall's height. Added by ZombieMecanim on the Animator's object and only enabled while
    /// the zombie is crossing something.
    /// </summary>
    [DisallowMultipleComponent]
    public class ZombieTraversalIK : MonoBehaviour
    {
        public Zombie zombie;
        Animator an;

        void Awake() => an = GetComponent<Animator>();

        void OnAnimatorIK(int layer)
        {
            if (!an || !zombie || zombie.IsDead) return;
            float hw = zombie.Traversal != TraverseKind.None ? zombie.HandWeight : 0f;
            float fw = zombie.Traversal != TraverseKind.None ? zombie.FootWeight : 0f;
            an.SetIKPositionWeight(AvatarIKGoal.LeftHand, hw);
            an.SetIKPositionWeight(AvatarIKGoal.RightHand, hw);
            if (hw > 0f)
            {
                an.SetIKPosition(AvatarIKGoal.LeftHand, zombie.HandTargetL);
                an.SetIKPosition(AvatarIKGoal.RightHand, zombie.HandTargetR);
                // elbows out and back, as arms that push down on a wall
                Vector3 back = -zombie.transform.forward, right = zombie.transform.right, up = Vector3.up;
                an.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, hw * 0.6f);
                an.SetIKHintPositionWeight(AvatarIKHint.RightElbow, hw * 0.6f);
                an.SetIKHintPosition(AvatarIKHint.LeftElbow, zombie.HandTargetL + (back * 0.3f - right * 0.35f + up * 0.35f));
                an.SetIKHintPosition(AvatarIKHint.RightElbow, zombie.HandTargetR + (back * 0.3f + right * 0.35f + up * 0.35f));
            }
            var lead = zombie.FootLeft ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;
            var trail = zombie.FootLeft ? AvatarIKGoal.RightFoot : AvatarIKGoal.LeftFoot;
            an.SetIKPositionWeight(lead, fw);
            an.SetIKPositionWeight(trail, 0f);
            // feet kept on the ground where the plan says so (retargeted crouches lift them on some bodies)
            int down = zombie.Traversal != TraverseKind.None ? zombie.FeetDown : 0;
            if (down >= 1) Ground(trail);
            if (down >= 2 && fw < 0.01f) Ground(lead);
            if (fw > 0f)
            {
                an.SetIKPosition(lead, zombie.FootTarget);
                // the knee forward and up, over the foot
                var knee = zombie.FootLeft ? AvatarIKHint.LeftKnee : AvatarIKHint.RightKnee;
                an.SetIKHintPositionWeight(knee, fw * 0.7f);
                an.SetIKHintPosition(knee, zombie.FootTarget + zombie.transform.forward * 0.25f + Vector3.up * 0.45f);
            }
        }

        /// <summary>The foot where the animation has it, brought down onto the ground under it (sole on the surface).</summary>
        void Ground(AvatarIKGoal goal)
        {
            Vector3 p = an.GetIKPosition(goal);
            float root = zombie.transform.position.y;
            if (!Physics.Raycast(new Vector3(p.x, root + 0.6f, p.z), Vector3.down, out var hit, 1.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return;
            if (Mathf.Abs(hit.point.y - root) > 0.3f) return;           // not the ground it stands on (a step, the wall)
            float sole = goal == AvatarIKGoal.LeftFoot ? an.leftFeetBottomHeight : an.rightFeetBottomHeight;
            an.SetIKPositionWeight(goal, 1f);
            an.SetIKPosition(goal, new Vector3(p.x, hit.point.y + sole, p.z));
        }
    }
}
