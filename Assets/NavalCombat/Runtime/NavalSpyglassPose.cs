using UnityEngine;

namespace NavalCombat.Unity
{
    // The clip supplies breathing, gaze and finger curls. Humanoid IK adapts the
    // wrists to this officer's proportions and to the two sockets on the prop.
    [RequireComponent(typeof(Animator))]
    public sealed class NavalSpyglassPose : MonoBehaviour
    {
        sealed class Grip
        {
            public Transform wrist;
            public Vector3 localCenter;
            public Quaternion localFrame;
            public Quaternion rotation;
            public Vector3 socket;

            public static Grip FromHand(Animator animator, bool right, Transform socket)
            {
                var wrist = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                var index = animator.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                var little = animator.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                if (!wrist || !index || !little) return null;

                var knuckles = (index.position + little.position) * .5f;
                var across = (index.position - little.position).normalized;
                var palm = Vector3.Cross(knuckles - wrist.position, across).normalized * (right ? 1 : -1);
                var center = knuckles + palm * (right ? .021f : .029f);
                return new Grip
                {
                    wrist = wrist,
                    localCenter = Quaternion.Inverse(wrist.rotation) * (center - wrist.position),
                    localFrame = Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(across, palm),
                    socket = socket.localPosition
                };
            }

            public void Place(Animator animator, AvatarIKGoal goal, Vector3 center, Quaternion frame)
            {
                rotation = frame * Quaternion.Inverse(localFrame);
                animator.SetIKPositionWeight(goal, 1);
                animator.SetIKPosition(goal, center - rotation * localCenter);
            }
        }

        Animator animator;
        Transform hips, leftShoulder, rightShoulder, head, leftEye, rightEye, instrument;
        Grip left, right;
        Quaternion instrumentRotation;
        bool posed;
        bool useSpyglass, observing;

        public void Bind(Animator source,bool useSpyglass,bool observing=false)
        {
            animator = source;
            this.observing=observing;
            if (!animator.isHuman) return;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);

            if (!instrument || this.useSpyglass != useSpyglass)
            {
                if (instrument)
                {
                    instrument.gameObject.SetActive(false);
                    Destroy(instrument.gameObject);
                }
                instrument = Instantiate(Resources.Load<GameObject>(useSpyglass?"Naval/Spyglass":"Naval/Binoculars"), transform).transform;
                foreach (var child in instrument.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = gameObject.layer;
            }
            this.useSpyglass=useSpyglass;
            right = Grip.FromHand(animator, true, instrument.Find("Right grip"));
            left = Grip.FromHand(animator, false, instrument.Find("Left grip"));
            posed = false;
            instrument.gameObject.SetActive(false);
            if (right != null) instrument.SetParent(right.wrist, true);
        }

        void OnDisable()
        {
            posed=false;
            if (instrument) instrument.gameObject.SetActive(false);
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (!enabled || left == null || right == null || !hips) return;
            var shoulders = (leftShoulder.position + rightShoulder.position) * .5f;
            var up = (shoulders - hips.position).normalized;
            var across = (rightShoulder.position - leftShoulder.position).normalized;
            var forward = Vector3.Cross(across, up).normalized;
            float torso = Vector3.Distance(hips.position, shoulders);
            var center = Vector3.Lerp(hips.position, shoulders, useSpyglass ? .36f : .70f) + forward * (.47f * torso);
            var axis = useSpyglass ? (up + across * .47f - forward * .10f).normalized : (up - forward * .23f).normalized;
            var gripForward=forward;
            if (observing)
            {
                // Both props have their eyepiece at the positive local Y end.
                var eye = rightEye && leftEye
                    ? (useSpyglass ? rightEye.position : (rightEye.position + leftEye.position) * .5f)
                    : head.position + up * (.20f * torso) + forward * (.15f * torso)
                        + (useSpyglass ? across * .032f : Vector3.zero);
                axis=-forward;
                gripForward=up;
                center=eye+forward*(useSpyglass ? .36f : .09f);
            }
            instrumentRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(gripForward, axis), axis);

            right.Place(animator, AvatarIKGoal.RightHand, center + instrumentRotation * right.socket,
                Quaternion.LookRotation(axis, useSpyglass ? -gripForward - across * .38f : -across - gripForward * .30f));
            left.Place(animator, AvatarIKGoal.LeftHand, center + instrumentRotation * left.socket,
                Quaternion.LookRotation(axis, useSpyglass ? -gripForward + across * .38f : across - gripForward * .30f));
            var elbowLevel = shoulders - up * ((observing ? .30f : .64f) * torso);
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 1);
            animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 1);
            animator.SetIKHintPosition(AvatarIKHint.RightElbow, elbowLevel + across * (.61f * torso));
            animator.SetIKHintPosition(AvatarIKHint.LeftElbow, elbowLevel - across * (.61f * torso));
            posed = true;
        }

        void LateUpdate()
        {
            if (!posed) return;
            // Align the actual UMA palm bones after Mecanim solves the elbows.
            right.wrist.rotation = right.rotation;
            left.wrist.rotation = left.rotation;
            var grip = right.wrist.position + right.rotation * right.localCenter;
            instrument.SetPositionAndRotation(grip - instrumentRotation * right.socket, instrumentRotation);
            if (!instrument.gameObject.activeSelf) instrument.gameObject.SetActive(true);
        }
    }
}
