using System;
using UMA;
using UnityEngine;

// Run after the animator so the support volumes follow this frame's legs.
[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class VesperPanelMotion : MonoBehaviour
{
    const int Links = 4;
    readonly Transform[] links = new Transform[Links];
    readonly Quaternion[] rest = new Quaternion[Links];
    readonly Vector3[] points = new Vector3[Links + 1];
    readonly Vector3[] neutral = new Vector3[Links + 1];
    readonly Transform[] upper = new Transform[2], knee = new Transform[2], foot = new Transform[2];
    const int Samples = 9;
    readonly Vector3[] supports = new Vector3[4 * Samples + 1];
    readonly float[] radii = new float[4 * Samples + 1];
    UMAData owner;
    bool initialized;
    OuterSkirtMotion outerSkirt;
    // A long kimono sleeve hangs from the arm. Its lower panels follow the
    // elbow and wrist positions without inheriting forearm twist.
    (Transform bone, Quaternion localRest, Quaternion meshRest)[] sleevePanels;
    float referenceSpan, panelHalfWidth, skirtClearance;
    bool importedPanel, hasPanel;
    Transform licyHips;
    Matrix4x4 licyHipBind, worldToLicyMesh;
    readonly Vector3[] lining = new Vector3[Links];
    readonly Transform[] liningBones = new Transform[Links];

    public void Bind(UMAData data)
    {
        Unbind();
        var slot = Array.Find(data.umaRecipe.slotDataList, s => s != null && VesperPanelSetup.SupportsSlot(s.slotName));
        if (slot == null) return;
        bool vesper = slot.slotName == "VesperHabit";
        string prefix = VesperPanelSetup.PanelPrefix(slot.slotName);
        hasPanel = prefix != null;
        bool chapel = slot.slotName == "CrimsonChapel" || slot.slotName == "RoseChapel";
        importedPanel = !vesper && !chapel;
        panelHalfWidth = slot.slotName switch
        {
            "WhiteWolfDogDress" => .136f,
            "HighPriestWhite" => .157f,
            "Licy_Filtered_OriginalClothing" => .090f,
            "VesperHabit" => .085f,
            "RoseChapel" => .076f,
            _ => .065f
        };
        skirtClearance = chapel ? .024f : 0;
        if (slot.slotName == "Licy_Filtered_OriginalClothing")
        {
            int index = Array.IndexOf(slot.asset.meshData.boneNameHashes, UMAUtils.StringToHash("Hips"));
            if (index < 0) return;
            licyHips = data.skeleton.GetBoneTransform("Hips");
            licyHipBind = slot.asset.meshData.bindPoses[index];
            for (int i = 0; i < Links; i++)
                liningBones[i] = data.skeleton.GetBoneTransform(slot.slotName + "OuterBack" + (i + 1));
        }
        for (int i = 0; hasPanel && i < Links; i++)
        {
            string name = prefix + (i + 1);
            links[i] = data.skeleton.GetBoneTransform(name);
            var definition = Array.Find(slot.asset.meshData.umaBones, b => b.name == name);
            if (!links[i] || definition == null) return;
            rest[i] = definition.rotation;
            if (i == Links - 1) referenceSpan = vesper ? .275f : definition.position.magnitude;
        }
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            upper[i] = data.skeleton.GetBoneTransform(side + "UpLeg");
            knee[i] = data.skeleton.GetBoneTransform(side + "Leg");
            foot[i] = data.skeleton.GetBoneTransform(side + "Foot");
            if (!upper[i] || !knee[i] || !foot[i]) return;
        }
        if (!hasPanel)
        {
            var mesh = slot.asset.meshData;
            Vector3 BindPoint(string n) => mesh.bindPoses[Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash(n))].inverse.GetColumn(3);
            referenceSpan = Vector3.Distance(BindPoint("LeftUpLeg"), BindPoint("LeftLeg"));
        }
        owner = data;
        var skirt = !chapel ? slot : Array.Find(data.umaRecipe.slotDataList, s => s != null && s.slotName == slot.slotName + "Skirt");
        outerSkirt = OuterSkirtMotion.Create(data, skirt, vesper, importedPanel);
        if (slot.slotName == "GalleryYukiOutfit" || VesperPanelSetup.Kimono(slot.slotName))
        {
            var mesh = slot.asset.meshData;
            sleevePanels = new (Transform, Quaternion, Quaternion)[8];
            for (int i = 0; i < sleevePanels.Length; ++i)
            {
                string side = i < 4 ? "Left" : "Right";
                string name = slot.slotName + "Outer" + side + "Sleeve" + (1 + i % 4);
                var bone = data.skeleton.GetBoneTransform(name);
                int index = Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash(name));
                if (bone && index >= 0)
                    sleevePanels[i] = (bone, bone.localRotation, mesh.bindPoses[index].inverse.rotation);
            }
        }
        owner.OnCharacterBegun += BeforeRebuild;
        initialized = false;
        enabled = true;
    }

    void BeforeRebuild(UMAData data) => Unbind();

    void Unbind()
    {
        if (sleevePanels != null)
        {
            foreach (var panel in sleevePanels)
                if (panel.bone) panel.bone.localRotation = panel.localRest;
            sleevePanels = null;
        }
        outerSkirt?.Reset();
        outerSkirt = null;
        if (owner)
        {
            owner.OnCharacterBegun -= BeforeRebuild;
            for (int i = 0; hasPanel && i < Links; i++)
                if (links[i]) links[i].localRotation = rest[i];
        }
        owner = null;
        licyHips = null;
        enabled = false;
    }

    void OnDestroy() => Unbind();
    void OnEnable() => initialized = false;

    void LateUpdate()
    {
        if (!owner || (hasPanel && !links[0])) return;
        if (sleevePanels != null)
        {
            // In UMA mesh space Z is up and -Y faces forward.
            var frame = Quaternion.LookRotation(transform.up, -transform.forward);
            foreach (var panel in sleevePanels)
                if (panel.bone) panel.bone.rotation = frame * panel.meshRest;
        }
        for (int i = 0; hasPanel && i < Links; i++)
        {
            links[i].localRotation = rest[i];
            neutral[i] = links[i].position;
        }
        // Last two authored sections have equal length. Blender bones point along local Y.
        if (hasPanel) neutral[Links] = links[Links-1].TransformPoint(links[Links-1].localPosition.magnitude * Vector3.up);
        float scale = (hasPanel ? Vector3.Distance(neutral[2], neutral[3]) : Vector3.Distance(upper[0].position, knee[0].position)) / referenceSpan;
        Vector3 right = (upper[1].position - upper[0].position).normalized;
        Vector3 down = (neutral[3] - neutral[2]).normalized;
        Vector3 front = Vector3.Cross(down, right).normalized;
        for (int i = 0; i < 2; i++)
        {
            // These exposed tabards meet the legs through an open skirt.
            float thigh = importedPanel ? .120f : .177f;
            float shin = importedPanel ? .080f : .114f;
            SampleLeg(2*i, upper[i], knee[i], thigh, shin, importedPanel ? .024f : .045f, scale);
            SampleLeg(2*i+1, knee[i], foot[i], shin, importedPanel ? .050f : .071f, .014f, scale);
        }
        supports[4 * Samples] = (upper[0].position + upper[1].position) * .5f;
        radii[4 * Samples] = (importedPanel ? .115f : .152f) * scale;
        outerSkirt?.Update(Time.deltaTime, scale, supports, radii);
        if (!hasPanel) return;
        if (!initialized || Vector3.Distance(points[0], neutral[0]) > .6f * scale)
        {
            Array.Copy(neutral, points, points.Length);
            initialized = true;
        }
        if (licyHips && liningBones[0])
        {
            worldToLicyMesh = (licyHips.localToWorldMatrix * licyHipBind).inverse;
            for (int i = 0; i < Links; i++)
                lining[i] = worldToLicyMesh.MultiplyPoint3x4(liningBones[i].position);
        }
        Step(Time.deltaTime, right, front, scale);
        for (int i = 0; i < Links; i++)
        {
            var bone = links[i];
            bone.rotation = Quaternion.FromToRotation(bone.up, points[i+1] - points[i]) * bone.rotation;
        }
    }

    void Step(float dt, Vector3 right, Vector3 front, float scale)
    {
        points[0] = neutral[0];
        float follow = 1 - Mathf.Exp(-16 * dt);
        for (int i = 1; i <= Links; i++)
        {
            Vector3 anchor = points[i-1];
            Vector3 bind = neutral[i] - neutral[i-1];
            float length = bind.magnitude;
            // Gravity bends each segment relative to its cut. The retained world
            // direction supplies lag, without feeding collision impulses back as velocity.
            Vector3 target = (bind.normalized + Physics.gravity * .095f).normalized;
            target = Vector3.RotateTowards(bind.normalized, target, 1.05f, 0);
            Vector3 previous = points[i] - anchor;
            Vector3 direction = previous.sqrMagnitude > 1e-8f
                ? Vector3.Slerp(previous.normalized, target, follow).normalized : target;
            // Also sample the middle of each link so a raised knee can lift it between joints.
            for (int pass = 0; pass < 3; pass++)
            {
                Vector3 span = direction * length;
                float lift = Mathf.Max(Contact(anchor + .5f * span, right, front, scale) * 2,
                                       Contact(anchor + span, right, front, scale));
                if (lift <= .0001f * scale) break;
                direction = (span + front * lift).normalized;
            }
            points[i] = anchor + length * direction;
        }
    }

    // Front surface of tapered leg capsules under the panel's width, in the
    // animated pelvis frame. One-sided projection also recovers after a pose cut.
    void SampleLeg(int section, Transform from, Transform to, float r0, float r1, float fullness, float scale)
    {
        for (int j = 0; j < Samples; j++)
        {
            float t = j / (Samples - 1f);
            int i = section * Samples + j;
            supports[i] = Vector3.Lerp(from.position, to.position, t);
            radii[i] = scale * (Mathf.Lerp(r0, r1, t) + 4 * t * (1-t) * fullness);
        }
    }

    float Contact(Vector3 p, Vector3 right, Vector3 front, float scale)
    {
        float push = 0;
        for (int i = 0; i < supports.Length; i++)
        {
            Vector3 delta = p - supports[i];
            delta -= right * Mathf.Clamp(Vector3.Dot(delta, right), -panelHalfWidth * scale, panelHalfWidth * scale);
            float depth = Vector3.Dot(delta, front);
            float radius = radii[i] + skirtClearance * scale;
            float square = radius * radius - (delta - depth * front).sqrMagnitude;
            if (square > 0) push = Mathf.Max(push, Mathf.Sqrt(square) - depth);
        }
        if (licyHips && liningBones[0])
        {
            Vector3 pLocal = worldToLicyMesh.MultiplyPoint3x4(p);
            float outward = -worldToLicyMesh.MultiplyVector(front).y;
            for (int i = 1; i < Links && outward > .01f; i++)
            {
                var a = lining[i-1];
                var b = lining[i];
                if (pLocal.z < Mathf.Min(a.z,b.z) || pLocal.z > Mathf.Max(a.z,b.z)) continue;
                Vector3 edge = Vector3.Lerp(a,b,Mathf.InverseLerp(a.z,b.z,pLocal.z));
                if (Mathf.Abs(pLocal.x-edge.x) < .18f)
                    push = Mathf.Max(push, (pLocal.y+.012f-edge.y)/outward);
            }
        }
        return push;
    }
}
