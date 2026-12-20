using System;
using UMA;
using UnityEngine;

// Shoulders follow the sleeves. Only the three loose back panels lag the torso.
[DefaultExecutionOrder(105)]
public sealed class AdmiralCapeMotion : MonoBehaviour
{
    readonly Transform[] joints = new Transform[9];
    readonly Quaternion[] rest = new Quaternion[9];
    readonly Vector3[] previous = new Vector3[3];
    readonly Vector2[] angle = new Vector2[3], velocity = new Vector2[3];
    readonly Transform[] shoulder = new Transform[2], elbow = new Transform[2];
    readonly int[] reach = new int[2];
    SkinnedMeshRenderer cloth;
    Vector3 localForward;
    UMAData owner;
    bool initialized;

    public void Bind(UMAData data)
    {
        Unbind();
        var slot = Array.Find(data.umaRecipe.slotDataList, AdmiralCapeSetup.IsCape);
        if (slot == null) return;
        for (int i = 0; i < joints.Length; ++i)
        {
            var panel = i < 3 ? "Left" : i < 6 ? "Back" : "Right";
            string name = slot.slotName + "Outer" + panel + (i % 3 + 1);
            var definition = Array.Find(slot.asset.meshData.umaBones, b => b.name == name);
            joints[i] = data.skeleton.GetBoneTransform(name);
            if (!joints[i] || definition == null) return;
            rest[i] = definition.rotation;
        }
        cloth = data.GetRenderer(slot.skinnedMeshRenderer);
        var mesh = slot.asset.meshData;
        int spine = Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash("Spine1"));
        localForward = mesh.bindPoses[spine].MultiplyVector(Vector3.down).normalized;
        for (int side = 0; side < 2; side++)
        {
            string name = side == 0 ? "Left" : "Right";
            shoulder[side] = data.skeleton.GetBoneTransform(name + "Arm");
            elbow[side] = data.skeleton.GetBoneTransform(name + "ForeArm");
            reach[side] = cloth.sharedMesh.GetBlendShapeIndex("AdmiralReach" + name);
        }
        owner = data;
        owner.OnCharacterBegun += BeforeRebuild;
        initialized = false;
        enabled = true;
    }

    void BeforeRebuild(UMAData data) => Unbind();
    void OnDestroy() => Unbind();
    void OnEnable() => initialized = false;

    void Unbind()
    {
        if (owner)
        {
            owner.OnCharacterBegun -= BeforeRebuild;
            for (int i = 0; i < joints.Length; ++i)
                if (joints[i]) joints[i].localRotation = rest[i];
        }
        cloth = null;
        owner = null;
        enabled = false;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!owner || !joints[0] || dt <= 0) return;

        // Measure forward reach in chest space so a bow or turn alone leaves the cape closed.
        var forward = joints[0].parent.TransformDirection(localForward);
        for (int side = 0; side < 2; side++)
        {
            if (!cloth || reach[side] < 0 || !elbow[side] || !shoulder[side]) continue;
            var direction = (elbow[side].position - shoulder[side].position).normalized;
            float amount = Mathf.InverseLerp(.60f, .93f, Vector3.Dot(direction, forward));
            cloth.SetBlendShapeWeight(reach[side], Mathf.SmoothStep(0, 100, amount));
        }

        for (int i = 0; i < 3; i++)
        {
            int first = 3 * i;
            if (!joints[first]) continue;
            var pos = joints[first].position;
            var delta = pos - previous[i];
            previous[i] = pos;
            if (!initialized || dt > .15f || delta.sqrMagnitude > .16f)
                angle[i] = velocity[i] = Vector2.zero;
            else
            {
                // Cap the outward swing and lateral sway even on fast turns.
                var speed = transform.InverseTransformVector(delta / dt);
                var target = new Vector2(Mathf.Clamp(speed.z * 5, -1, 9), Mathf.Clamp(-speed.x * 4, -5, 5));
                angle[i] = Vector2.SmoothDamp(angle[i], target, ref velocity[i], .14f, Mathf.Infinity, dt);
            }
            for (int k = 0; k < 3; k++)
            {
                var joint = joints[first + k];
                if (!joint) continue;
                joint.localRotation = rest[first + k];
                float weight = .25f + .085f * k;
                joint.rotation = Quaternion.AngleAxis(weight * angle[i].x, transform.right)
                               * Quaternion.AngleAxis(weight * angle[i].y, transform.forward) * joint.rotation;
            }
        }
        initialized = true;
    }
}
