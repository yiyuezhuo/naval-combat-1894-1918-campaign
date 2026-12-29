using System;
using System.Collections.Generic;
using UMA;
using UnityEngine;

// The animated legs supply the gross pose (including seated knees). Each sector
// can lag and bend away from contact around that pose without collapsing the bell.
internal sealed class OuterSkirtMotion
{
    static readonly string[] BodyBones = { "Hips", "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg" };
    readonly Transform[] body = new Transform[5];
    readonly Matrix4x4[] bind = new Matrix4x4[5], skin = new Matrix4x4[5];
    readonly Chain[] chains;
    Probe[] probes;
    readonly List<Transform> probeBones = new List<Transform>();
    readonly List<Matrix4x4> probeBind = new List<Matrix4x4>();
    Matrix4x4[] probePose;
    readonly Support[] contacts;
    readonly Transform[] feet = new Transform[2], toes = new Transform[2];
    readonly bool wardrobe, splitDress, closedCivilian, overTrousers;
    readonly Matrix4x4[] footBind = new Matrix4x4[2];
    readonly Matrix4x4[] toeBind = new Matrix4x4[2];
    readonly Bounds[] toeBoxes = new Bounds[2];
    readonly bool[] hasToeBox = new bool[2];
    readonly Bounds[] heels = new Bounds[2];
    readonly bool[] hasHeel = new bool[2];
    readonly Vector3[] restKnees = new Vector3[2], restAnkles = new Vector3[2];
    bool initialized;
    Vector3 previousHip;

    sealed class Joint
    {
        public Transform bone;
        public Vector3 localPosition, restPoint, restUp, restForward, radial, motionNormal;
        public Quaternion localRotation, poseRotation;
        public float push, footPush, lap, frontDrape, stride, lapTurn;
        public bool broadBack, ribbon;
        public Vector3 guide, outward, contactNormal, point;
        public readonly float[] weights = new float[5];

        public void Sample(Matrix4x4[] pose)
        {
            Vector3 up = Vector3.zero, forward = Vector3.zero;
            guide = outward = Vector3.zero;
            for (int i = 0; i < weights.Length; i++)
            {
                float w = weights[i];
                if (w <= 0) continue;
                guide += w * pose[i].MultiplyPoint3x4(restPoint);
                up += w * pose[i].MultiplyVector(restUp);
                forward += w * pose[i].MultiplyVector(restForward);
                outward += w * pose[i].MultiplyVector(radial);
            }
            outward.Normalize();
            poseRotation = Quaternion.LookRotation(forward, up);
        }
    }

    sealed class Chain
    {
        public readonly Joint[] joints = new Joint[4];
    }

    sealed class Probe
    {
        public Vector3 rest;
        public Joint[] drivers;
        public BoneWeight1[] weights;
        public float[,] restClearance;
    }

    struct Support
    {
        public Vector3 start, axis;
        public float inverseLengthSq, r0, r1, fullness;

        public Support(Vector3 a, Vector3 b, float top, float middle, float bottom)
        {
            start = a;
            axis = b-a;
            inverseLengthSq = axis.sqrMagnitude > 1e-8f ? 1/axis.sqrMagnitude : 0;
            r0 = top;
            r1 = bottom;
            fullness = middle-(top+bottom)*.5f;
        }

        public float Clearance(Vector3 point, Vector3 normal)
        {
            // Intersect a ray along the fold normal, including after the leg has
            // crossed the sheet. The old inside-volume test misses that case.
            Vector3 offset = point-start;
            Vector3 projectedAxis = Vector3.ProjectOnPlane(axis,normal);
            float d = projectedAxis.sqrMagnitude;
            float t = d > 1e-8f ? Mathf.Clamp01(Vector3.Dot(offset,projectedAxis)/d) : 0;
            Vector3 delta = offset-t*axis;
            float depth = Vector3.Dot(delta,normal);
            float radius = 1.12f*(Mathf.Lerp(r0,r1,t)+4*t*(1-t)*fullness);
            float square = radius*radius-(delta-depth*normal).sqrMagnitude;
            return square > 0 ? Mathf.Max(0,Mathf.Sqrt(square)-depth) : 0;
        }

        public float Penetration(Vector3 point, Vector3 normal, Vector3 lateral, float width)
        {
            float t = Mathf.Clamp01(Vector3.Dot(point-start, axis)*inverseLengthSq);
            Vector3 delta = point-(start+axis*t);
            delta -= lateral * Mathf.Clamp(Vector3.Dot(delta, lateral), -width, width);
            float radius = .95f*(Mathf.Lerp(r0,r1,t)+4*t*(1-t)*fullness);
            float sq = radius*radius-delta.sqrMagnitude;
            if (sq <= 0) return 0;
            float depth = Vector3.Dot(delta, normal);
            return Mathf.Sqrt(sq+depth*depth)-depth;
        }

        public float SweptClearance(Vector3 point, Vector3 normal)
        {
            // The foremost surface of a bent thigh can lie well beyond the
            // axis point nearest the panel in projection. Test the whole limb.
            Vector3 delta = point-start;
            float depth = Vector3.Dot(delta,normal), dz = Vector3.Dot(axis,normal);
            Vector3 transverse = delta-depth*normal, step = (axis-dz*normal)/8;
            float push = 0;
            for (int i=0; i<=8; i++)
            {
                float t = i*.125f;
                float r = 1.12f*(Mathf.Lerp(r0,r1,t)+4*t*(1-t)*fullness);
                float square = r*r-transverse.sqrMagnitude;
                if (square>0) push = Mathf.Max(push,t*dz-depth+Mathf.Sqrt(square));
                transverse -= step;
            }
            return push;
        }
    }

    public static OuterSkirtMotion Create(UMAData data, SlotData slot, bool vesper, bool wardrobe)
    {
        if (slot == null) return null;

        var mesh = slot.asset.meshData;
        int Index(string name) => Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash(name));
        string[] sectors = vesper ? new[] { "LeftEdge", "Back", "RightEdge" } :
            new[] { "LeftEdge", "LeftSide", "Back", "RightSide", "RightEdge" };
        if (wardrobe)
        {
            var layout = new List<string> { "LeftEdge", "LeftSide", "LeftRear", "Back", "RightRear", "RightSide", "RightEdge" };
            if (Index(slot.slotName + "OuterFront1") >= 0) layout.Add("Front");
            if (Index(slot.slotName + "OuterLeftRibbon1") >= 0) layout.AddRange(new[]{"LeftRibbon","RightRibbon"});
            sectors = layout.ToArray();
        }
        bool closed = VesperPanelSetup.CivilianSkirt(slot.slotName);
        var solver = new OuterSkirtMotion(sectors.Length, wardrobe, closed, VesperPanelSetup.CivilianCoat(slot.slotName), slot.slotName is "MeijiKomon" or "MeijiFurisode" or "MeijiMarshalFurisode" ||
            VesperPanelSetup.GalleryOutfit(slot.slotName) || slot.slotName is "QingAdmiralQipao" or "NoirOutfit" or "RedHighPriestRobe" or "WhiteHighPriestRobe" or
            "StarHealerOutfit" or "LaurelHealerOutfit" or "CrownHealerOutfit" or "GPTGirlGown");
        for (int i = 0; i < BodyBones.Length; i++)
        {
            int index = Index(BodyBones[i]);
            solver.body[i] = data.skeleton.GetBoneTransform(BodyBones[i]);
            if (index < 0 || !solver.body[i]) return null;
            solver.bind[i] = mesh.bindPoses[index];
        }
        if (wardrobe)
        {
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "Left" : "Right";
                solver.feet[i] = data.skeleton.GetBoneTransform(side + "Foot");
                solver.footBind[i] = mesh.bindPoses[Index(side+"Foot")];
                solver.restKnees[i] = mesh.bindPoses[Index(side+"Leg")].inverse.GetColumn(3);
                solver.restAnkles[i] = mesh.bindPoses[Index(side+"Foot")].inverse.GetColumn(3);
                solver.toes[i] = data.skeleton.GetBoneTransform(side + "ToeBase");
                int toe = Index(side+"ToeBase");
                if (toe >= 0) solver.toeBind[i] = mesh.bindPoses[toe];
            }
        }
        if (wardrobe) solver.MeasureHeels(data,slot);
        var drivers = new Dictionary<int, Joint>();
        for (int c = 0; c < sectors.Length; c++)
        {
            var chain = solver.chains[c] = new Chain();
            for (int j = 0; j < chain.joints.Length; j++)
            {
                string name = slot.slotName + "Outer" + sectors[c] + (j + 1);
                int index = Index(name);
                Transform bone = data.skeleton.GetBoneTransform(name);
                if (index < 0 || !bone) return null;
                var definition = Array.Find(mesh.umaBones, b => b.hash == mesh.boneNameHashes[index]);
                var basis = mesh.bindPoses[index].inverse;
                var joint = chain.joints[j] = new Joint {
                    bone = bone, localPosition = definition.position, localRotation = definition.rotation,
                    broadBack = vesper && sectors[c] == "Back",
                    ribbon = sectors[c].EndsWith("Ribbon", StringComparison.Ordinal),
                    restPoint = basis.GetColumn(3), restUp = basis.GetColumn(1), restForward = basis.GetColumn(2)
                };
                drivers.Add(index, joint);
                Vector3 p = joint.restPoint; // Slot coordinates are Z-up, Y points towards the back.
                joint.radial = new Vector3(p.x, p.y - .018f, 0).normalized;
                joint.motionNormal = joint.radial;
                if (solver.splitDress || closed)
                {
                    if (sectors[c] == "Front" || sectors[c].EndsWith("Edge",StringComparison.Ordinal))
                    {
                        joint.frontDrape = 1;
                        joint.motionNormal = Vector3.down;
                    }
                    // A raised heel moves the rear folds backwards together.
                    else if (sectors[c] == "Back" || sectors[c].EndsWith("Rear",StringComparison.Ordinal))
                        joint.motionNormal = Vector3.up;
                }
                float left = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.075f, -.075f, p.x));
                float leg = .8f * Mathf.SmoothStep(0, 1, (1.205f-p.z)/.34f);
                float shin = .82f * Mathf.SmoothStep(0, 1, (.75f-p.z)/.27f);
                if (slot.slotName == "RoseChapelSkirt")
                {
                    float wing = Mathf.SmoothStep(0, 1, (-p.y-.035f)/.11f) * Mathf.SmoothStep(0, 1, (1.18f-p.z)/.20f);
                    leg = Mathf.Lerp(leg, 1, wing);
                }
                if (wardrobe)
                {
                    leg = joint.ribbon ? 0 : Mathf.SmoothStep(0,1,(1.20f-p.z)/.31f);
                    shin = Mathf.SmoothStep(0,1,(.75f-p.z)/.25f);
                }
                joint.weights[0] = 1-leg;
                joint.weights[1] = leg*left*(1-shin);
                joint.weights[2] = leg*left*shin;
                joint.weights[3] = leg*(1-left)*(1-shin);
                joint.weights[4] = leg*(1-left)*shin;
            }
        }
        // These short closed skirts end above the knee in bind pose. Reserve
        // the last segment for the turn over the knees when both thighs rise.
        bool shortSkirt = solver.overTrousers || slot.slotName is "RedcoatSkirt" or "RedcoatDress" or "MeijiSkirt" or "AdmiralSkirt"
            or "JapaneseSailorSkirt" or "JapaneseSailorNavySkirt" or "JapaneseSailorDress" or "RanNanjouSkirt"
            or "AustrianGeneralSkirt" or "AustrianGeneralDress" or "USGeneralSkirt" or "MeijiMarshalBellDress"
            or "RussianAdmiralSkirt" or "RussianAdmiralDress" or "QingAdmiralSkirt" or "QingAdmiralDress";
        if (shortSkirt)
            foreach (var chain in solver.chains)
                foreach (var joint in chain.joints)
                    joint.lapTurn = chain.joints[chain.joints.Length - 2].restPoint.z;
        solver.BuildProbes(data, mesh, drivers);
        if (shortSkirt || closed || VesperPanelSetup.Kimono(slot.slotName) || VesperPanelSetup.GalleryOutfit(slot.slotName) || slot.slotName is "MeijiMarshalTailcoat" or "MeijiHakama" or "AdmiralDress" or "RussianAdmiralWinterDress" or "USGeneralCoat" or "QingAdmiralMamian" or "QingAdmiralQipao" or
            "GMOutfit" or "ROCFloralOutfit" or "ROCStudentOutfit" or
            "MagicSchoolOutfit" or "EnglandSchoolOutfit" or "FrenchSchoolOutfit" or "ManorMaidOutfit" or
            "SeifukuOutfit" or "AcademyBlazerOutfit" or "WingedValkyrieOutfit" or "KunoichiOutfit" or
            "IvoryKnightOutfit" or "AzureKnightOutfit" or
            "ReimuOutfit" or "AliceMargatroidOutfit" or "KoishiOutfit" or "DaiyouseiOutfit" or
            "YukineOutfit" or "SayuriOutfit" or "PearlKnightOutfit" or "NoirOutfit" or
            "RedHighPriestRobe" or "WhiteHighPriestRobe" or "IWS2000Outfit" or "KyudoSkirt" or "ChapelClericOutfit" or "MitredClericOutfit" or "LunaciaOutfit" or "ElysiaOutfit" or
            "StarHealerOutfit" or "LaurelHealerOutfit" or "CrownHealerOutfit" or "GPTGirlGown")
            solver.MeasureRestClearance();
        return solver;
    }

    OuterSkirtMotion(int count, bool wardrobe, bool closedCivilian, bool overTrousers, bool splitDress)
    {
        this.closedCivilian = closedCivilian;
        this.overTrousers = overTrousers;
        this.wardrobe = wardrobe;
        this.splitDress = splitDress;
        chains = new Chain[count];
        contacts = new Support[wardrobe ? 9 : 5];
    }

    // The rig runs down the middle of the folds. Sample the actual cloth between
    // bones, including the split edges, when checking thighs and calves.
    void BuildProbes(UMAData data, UMAMeshData mesh, Dictionary<int, Joint> drivers)
    {
        int columns = wardrobe ? 36 : 20, rows = wardrobe ? 15 : 10;
        var selected = new int[columns*rows];
        var offsets = new int[selected.Length];
        Array.Fill(selected, -1);
        var best = new float[selected.Length];
        Array.Fill(best, float.PositiveInfinity);
        var used = new Dictionary<int, int>();
        int offset = 0;
        for (int i = 0; i < mesh.vertexCount; i++)
        {
            int start = offset, count = mesh.ManagedBonesPerVertex[i];
            offset += count;
            if (count == 0) continue;
            float skirtWeight = 0;
            for (int w = 0; w < count; w++)
            {
                var bw = mesh.ManagedBoneWeights[start+w];
                if (drivers.ContainsKey(bw.boneIndex)) skirtWeight += bw.weight;
            }
            if (skirtWeight < .2f) continue;
            Vector3 p = mesh.vertices[i];
            float col = (Mathf.Atan2(p.x, .018f-p.y) / (2*Mathf.PI) + .5f) * columns;
            float row = Mathf.Clamp(p.z / 1.14f * rows, 0, rows-.001f);
            int x = Mathf.Min((int)col, columns-1), y = (int)row, cell = columns*y+x;
            // Prefer the inner surface within each small patch.
            float score = new Vector2(p.x,p.y-.018f).magnitude +
                .04f*(Mathf.Abs(col-x-.5f)+Mathf.Abs(row-y-.5f));
            if (score >= best[cell]) continue;
            best[cell] = score;
            selected[cell] = i;
            offsets[cell] = start;
        }
        var samples = new List<Probe>();
        for (int cell = 0; cell < selected.Length; cell++)
        {
            int i = selected[cell];
            if (i < 0) continue;
            int count = mesh.ManagedBonesPerVertex[i];
            var sample = new Probe { rest = mesh.vertices[i], drivers = new Joint[count], weights = new BoneWeight1[count] };
            for (int w = 0; w < count; w++)
            {
                var bw = mesh.ManagedBoneWeights[offsets[cell]+w];
                drivers.TryGetValue(bw.boneIndex, out sample.drivers[w]);
                if (!used.TryGetValue(bw.boneIndex, out int index))
                {
                    index = probeBones.Count;
                    used.Add(bw.boneIndex, index);
                    probeBones.Add(data.skeleton.GetBoneTransform(mesh.boneNameHashes[bw.boneIndex]));
                    probeBind.Add(mesh.bindPoses[bw.boneIndex]);
                }
                bw.boneIndex = index;
                sample.weights[w] = bw;
            }
            samples.Add(sample);
        }
        probes = samples.ToArray();
        probePose = new Matrix4x4[probeBones.Count];
    }

    // These fitted skirts already follow the thighs in their bind pose.
    // Subtract that existing overlap with the broad collision capsules, so only
    // additional contact from a moving leg can expand the garment.
    void MeasureRestClearance()
    {
        var rests = new Support[5];
        Vector3 leftHip = bind[1].inverse.GetColumn(3), rightHip = bind[3].inverse.GetColumn(3);
        for (int i = 0; i < 2; i++)
        {
            rests[2*i] = ThighSupport(i == 0 ? leftHip : rightHip, restKnees[i], 1);
            rests[2*i+1] = ShinSupport(restKnees[i], restAnkles[i], 1);
        }
        Vector3 center = (leftHip+rightHip)*.5f;
        rests[4] = new Support(center,center,.115f,.115f,.115f);
        foreach (var probe in probes)
        {
            probe.restClearance = new float[probe.drivers.Length, rests.Length];
            for (int w = 0; w < probe.drivers.Length; w++)
            {
                var joint = probe.drivers[w];
                if (joint == null) continue;
                Vector3 normal = joint.motionNormal;
                for (int c=0; c<rests.Length; c++)
                    probe.restClearance[w,c] = splitDress && c<4 ? rests[c].SweptClearance(probe.rest,normal) : rests[c].Clearance(probe.rest,normal);
            }
        }
    }

    static Support ThighSupport(Vector3 hip, Vector3 knee, float scale) =>
        new Support(hip,knee,.17f*scale,.157f*scale,.107f*scale);

    static Support ShinSupport(Vector3 knee, Vector3 ankle, float scale) =>
        new Support(knee,ankle,.107f*scale,.093f*scale,.067f*scale);

    public void Reset()
    {
        initialized = false;
        foreach (var chain in chains)
            foreach (var j in chain.joints)
                if (j.bone) j.bone.SetLocalPositionAndRotation(j.localPosition, j.localRotation);
    }

    void MeasureHeels(UMAData data, SlotData dress)
    {
        // Include the actual equipped shoe sole as well as bare feet. A capsule
        // from ankle to toe misses the back of the heel when the foot pitches up.
        foreach (var part in data.umaRecipe.slotDataList)
        {
            if (part == null || part == dress) continue;
            var mesh = part.asset.meshData;
            if (mesh == null || mesh.ManagedBoneWeights == null || mesh.ManagedBonesPerVertex == null || mesh.ManagedBonesPerVertex.Length != mesh.vertexCount) continue;
            int left = Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash("LeftFoot"));
            int right = Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash("RightFoot"));
            int leftToe = splitDress ? Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash("LeftToeBase")) : -1;
            int rightToe = splitDress ? Array.IndexOf(mesh.boneNameHashes, UMAUtils.StringToHash("RightToeBase")) : -1;
            float leftBall = leftToe < 0 ? float.NegativeInfinity : mesh.bindPoses[leftToe].inverse.GetColumn(3).y;
            float rightBall = rightToe < 0 ? float.NegativeInfinity : mesh.bindPoses[rightToe].inverse.GetColumn(3).y;
            if (left < 0 && right < 0) continue;
            int offset = 0;
            for (int i=0; i<mesh.vertexCount; i++)
            {
                int start = offset;
                offset += mesh.ManagedBonesPerVertex[i];
                Vector3 p = mesh.vertices[i];
                if (p.z > Mathf.Max(restAnkles[0].z,restAnkles[1].z)+.04f) continue;
                for (int k=start; k<offset; k++)
                {
                    var w = mesh.ManagedBoneWeights[k];
                    if (w.weight < .25f) continue;
                    bool isFoot = w.boneIndex == left || w.boneIndex == right;
                    if (!isFoot && (!splitDress || (w.boneIndex != leftToe && w.boneIndex != rightToe))) continue;
                    int side = w.boneIndex == left || w.boneIndex == leftToe ? 0 : 1;
                    if (splitDress && p.y < (side==0 ? leftBall : rightBall))
                    {
                        if (!hasToeBox[side]) toeBoxes[side] = new Bounds(p,Vector3.zero);
                        toeBoxes[side].Encapsulate(p);
                        hasToeBox[side] = true;
                        break;
                    }
                    if (!isFoot) continue;
                    if (p.y < restAnkles[side].y-.05f) continue;
                    if (!hasHeel[side]) heels[side] = new Bounds(p,Vector3.zero);
                    heels[side].Encapsulate(p);
                    hasHeel[side] = true;
                    break;
                }
            }
        }
    }

    void GuideWardrobe(Joint j, Vector3 waist, Vector3 up, float scale, float upright, Vector3 pitchDrift)
    {
        Matrix4x4 hip = skin[0];
        j.guide = hip.MultiplyPoint3x4(j.restPoint);
        // Split-dress panels follow a swinging leg fore/aft. Sweeping their
        // corners diagonally widens the hem while leaving the knee exposed.
        j.outward = hip.MultiplyVector(j.motionNormal).normalized;
        j.poseRotation = Quaternion.LookRotation(hip.MultiplyVector(j.restForward),hip.MultiplyVector(j.restUp));
        j.contactNormal = j.outward;
        if (j.ribbon) return;
        float free = Mathf.SmoothStep(0,1,(1.17f-j.restPoint.z)/.30f);
        float advance = 0, lift = 0, seated = 0, bothKneesRaised = 1, kneeAdvance = 0;
        for (int side=0; side<2; side++)
        {
            Vector3 knee = body[2+side*2].position - hip.MultiplyPoint3x4(restKnees[side]);
            Vector3 ankle = feet[side].position - hip.MultiplyPoint3x4(restAnkles[side]);
            float low = Mathf.InverseLerp(restKnees[side].z,restAnkles[side].z,j.restPoint.z);
            Vector3 move = Vector3.Lerp(knee,ankle,low);
            // Each side yields to its own leg. The back spans both and uses the
            // trailing leg. Twisting a flared panel with the shin folds it in half.
            float across = Mathf.InverseLerp(-.17f,.03f,(side==0?-1:1)*j.restPoint.x);
            float outward = Vector3.Dot(move,j.outward);
            advance = Mathf.Max(advance,across*outward);
            float facing = Mathf.Clamp01(outward/(.22f*scale));
            float kneeRise = Vector3.Dot(knee,up);
            float raised = Mathf.InverseLerp(.13f,.33f,kneeRise/scale);
            bothKneesRaised = Mathf.Min(bothKneesRaised,raised);
            kneeAdvance = Mathf.Max(kneeAdvance,across*Vector3.Dot(knee,j.outward)/scale);
            lift = Mathf.Max(lift,across*facing*(kneeRise + low*.27f*Mathf.Max(0,Vector3.Dot(ankle-knee,up))));
            seated = Mathf.Max(seated,across*raised);
        }
        // A slit front hangs from the waistband. Remove the forward swing
        // caused by pelvic pitch while upright; the probes still displace
        // each section where an advancing knee or shoe reaches the cloth.
        // A single raised knee carries the front through a stride. Only
        // settle it across a lap when both knees are raised.
        seated = Mathf.Lerp(seated,bothKneesRaised,j.frontDrape);
        float stride = Mathf.InverseLerp(.075f,.24f,kneeAdvance);
        j.stride = stride;
        float drape = closedCivilian ? 0 : j.frontDrape*upright*(1-seated)*(1-stride);
        j.guide += .8f*drape*(waist.z-j.restPoint.z)*pitchDrift;
        float follow = splitDress && Mathf.Abs(j.motionNormal.y)<.1f ? .22f : Mathf.Lerp(1,.24f,drape);
        // A closed, ankle-length skirt already encloses a sizeable part of
        // the stride. Let the contact probes take up that ease before lifting it.
        if (closedCivilian && j.motionNormal.y < .99f)
            follow *= Mathf.Lerp(.34f + .20f * stride, .73f, Mathf.InverseLerp(.75f, .18f, j.restPoint.z));
        j.guide += free*follow*(j.outward*advance*.84f + up*lift*.76f);
        float lap = seated * Mathf.SmoothStep(0,1,(-j.radial.y+.33f)/.73f);
        if (lap > 0)
        {
            // Trace the top of the lap from the waistband to the knee, then
            // hang from the knee. Rotating the full flare around the thigh
            // projects its radius upwards and leaves a tent above a seated lap.
            float left = Mathf.InverseLerp(.10f,-.10f,j.restPoint.x);
            Vector3 knee = Vector3.Lerp(body[4].position,body[2].position,left);
            Vector3 ankle = Vector3.Lerp(feet[1].position,feet[0].position,left);
            Vector3 front = hip.MultiplyVector(Vector3.down).normalized;
            Vector3 lateral = hip.MultiplyVector(Vector3.right).normalized;
            Vector3 edge = knee + front*(.095f*scale) + up*(.124f*scale);
            float kneeHeight = Mathf.Lerp(restKnees[1].z,restKnees[0].z,left);
            if (j.lapTurn > kneeHeight)
                kneeHeight = Mathf.Lerp(kneeHeight, j.lapTurn, bothKneesRaised);
            float along = Mathf.InverseLerp(waist.z,kneeHeight,j.restPoint.z);
            Vector3 lapPoint = Vector3.Lerp(hip.MultiplyPoint3x4(waist),edge,along);
            lapPoint += (ankle-knee).normalized * (Mathf.Max(0,kneeHeight-j.restPoint.z)*scale);
            lapPoint += lateral*Vector3.Dot(hip.MultiplyPoint3x4(j.restPoint)-lapPoint,lateral);
            j.guide = Vector3.Lerp(j.guide,lapPoint,lap);
            float upper = Mathf.SmoothStep(0,1,(j.restPoint.z-.55f)/.24f);
            j.contactNormal = Vector3.Slerp(j.outward,up,.94f*lap*upper).normalized;
        }
        j.lap = lap;
    }

    public void Update(float dt, float scale, Vector3[] supports, float[] radii)
    {
        bool snap = !initialized || (body[0].position-previousHip).sqrMagnitude > .25f*scale*scale;
        previousHip = body[0].position;
        initialized = true;
        for (int i = 0; i < body.Length; i++) skin[i] = body[i].localToWorldMatrix * bind[i];
        Vector3 gravity = Physics.gravity;
        Vector3 down = gravity.normalized;
        Vector3 pelvisUp = skin[0].MultiplyVector(Vector3.forward).normalized;
        Vector3 pelvisForward = skin[0].MultiplyVector(Vector3.down).normalized;
        Vector3 pitchDrift = pelvisForward*(Vector3.Dot(down,pelvisForward)*skin[0].MultiplyVector(Vector3.forward).magnitude);
        float upright = Mathf.InverseLerp(.55f,.90f,Vector3.Dot(pelvisUp,-down));
        float tilt = Vector3.Cross(pelvisUp, down).magnitude;
        foreach (var chain in chains)
        {
            var joints = chain.joints;
            foreach (var j in joints)
            {
                if (wardrobe) GuideWardrobe(j,joints[0].restPoint,pelvisUp,scale,upright,pitchDrift);
                else j.Sample(skin);
            }
            joints[0].point = joints[0].guide;
            for (int i = 1; i < joints.Length; i++)
            {
                var j = joints[i];
                var parent = joints[i-1];
                Vector3 span = j.guide-parent.guide;
                // The wider, decorated hems retain their cut. Gravity and delayed
                // response increase towards the free edge.
                Vector3 target = parent.guide + .5f * (parent.point-parent.guide) +
                    (span.normalized + Physics.gravity * (.004f*i)).normalized * span.magnitude;
                if (wardrobe)
                {
                    // Let raised flanks drop towards the legs as the pelvis rolls back.
                    // Upright skirts retain their authored flare. Sash tails hang freely.
                    float exposure = Mathf.Clamp01(.5f - .5f*Vector3.Dot(j.outward,down));
                    float pull = j.ribbon ? .10f : .043f*tilt*exposure;
                    Vector3 falling = (span.normalized + gravity*pull).normalized*span.magnitude;
                    target = parent.point + falling;
                }
                float follow = 1-Mathf.Exp(-(25-3*i)*dt);
                Vector3 next = snap ? target : Vector3.Lerp(j.point, target, follow);
                next = target + Vector3.ClampMagnitude(next-target, .025f*i*scale);
                if ((splitDress || closedCivilian) && Mathf.Abs(j.motionNormal.y)>.99f)
                    next += j.outward*Mathf.Max(0,Vector3.Dot(target-next,j.outward));
                j.point = next;
            }
            for (int i = 0; i < joints.Length; i++)
            {
                var j = joints[i];
                int segment = Mathf.Min(i, joints.Length-2);
                Vector3 direction = joints[segment+1].point-joints[segment].point;
                Vector3 reference = joints[segment+1].guide-joints[segment].guide;
                if (wardrobe)
                    reference = skin[0].MultiplyVector(joints[segment+1].restPoint-joints[segment].restPoint);
                Quaternion bend = Quaternion.FromToRotation(reference, direction);
                if (wardrobe && !j.ribbon) bend = Quaternion.RotateTowards(Quaternion.identity,bend,Mathf.Lerp(32,85,j.lap));
                j.bone.SetPositionAndRotation(j.point,bend*j.poseRotation);
                j.push = j.footPush = 0;
            }
        }
        for (int i = 0; i < probePose.Length; i++)
            probePose[i] = probeBones[i].localToWorldMatrix * probeBind[i];
        int samples = (supports.Length-1)/4;
        for (int c = 0; c < 4; c++)
        {
            int a = c*samples, b = a+samples-1;
            contacts[c] = new Support(supports[a], supports[b], radii[a], radii[(a+b)/2], radii[b]);
        }
        int pelvis = supports.Length-1;
        contacts[4] = new Support(supports[pelvis], supports[pelvis], radii[pelvis], radii[pelvis], radii[pelvis]);
        if (wardrobe)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3 thigh = body[1+2*i].position, knee = body[2+2*i].position;
                Vector3 ankle = feet[i] ? feet[i].position : supports[(2*i+2)*samples-1];
                contacts[2*i] = ThighSupport(thigh,knee,scale);
                contacts[2*i+1] = ShinSupport(knee,ankle,scale);
                // Short coats must clear the trousers over the moving knee.
                if (splitDress || overTrousers)
                {
                    float swing = Vector3.Dot(knee-skin[0].MultiplyPoint3x4(restKnees[i]),pelvisForward)/scale;
                    float ease = (overTrousers ? .04f : .032f)*scale*Mathf.InverseLerp(.10f,.30f,swing);
                    contacts[2*i].r0 += ease;
                    contacts[2*i].r1 += ease;
                    contacts[2*i+1].r0 += ease;
                    contacts[2*i+1].r1 += ease;
                }
                if (hasHeel[i] && feet[i])
                {
                    Matrix4x4 pose = feet[i].localToWorldMatrix*footBind[i];
                    Bounds bounds = heels[i];
                    float radius = (Mathf.Max(bounds.extents.x,bounds.extents.y)+.024f)*scale;
                    Vector3 bottom = new Vector3(bounds.center.x,bounds.center.y,bounds.min.z+.025f);
                    contacts[7+i] = new Support(pose.MultiplyPoint3x4(bottom),pose.MultiplyPoint3x4(bounds.center),radius,radius,radius);
                }
                contacts[5+i] = new Support(ankle,toes[i] ? toes[i].position : ankle,.075f*scale,.072f*scale,.062f*scale);
                if (hasToeBox[i] && toes[i] && toeBind[i].m33 != 0)
                {
                    var box = toeBoxes[i];
                    Vector3 tip = toes[i].TransformPoint(toeBind[i].MultiplyPoint3x4(box.center));
                    float radius = (Mathf.Max(box.extents.x,box.extents.y)+.018f)*scale;
                    contacts[5+i] = new Support(ankle,tip,.075f*scale,.072f*scale,radius);
                }
            }
        }
        Vector3 lateral = (body[3].position-body[1].position).normalized;
        foreach (var probe in probes)
        {
            Vector3 point = Vector3.zero;
            foreach (var w in probe.weights)
                point += w.weight * probePose[w.boneIndex].MultiplyPoint3x4(probe.rest);
            for (int i = 0; i < probe.drivers.Length; i++)
            {
                var j = probe.drivers[i];
                if (j == null || probe.weights[i].weight < .15f) continue;
                for (int c=0; c<contacts.Length; c++)
                {
                    var support = contacts[c];
                    float push = splitDress && c!=4 ? support.SweptClearance(point,j.contactNormal) :
                        wardrobe ? support.Clearance(point,j.contactNormal) :
                        support.Penetration(point,j.outward,lateral,j.broadBack ? .12f*scale : 0);
                    if (probe.restClearance != null && c < probe.restClearance.GetLength(1))
                        push -= scale*probe.restClearance[i,c];
                    j.push = Mathf.Max(j.push,push);
                    if (c >= 5) j.footPush = Mathf.Max(j.footPush, push);
                }
            }
        }
        foreach (var chain in chains)
        {
            var joints = chain.joints;
            for (int i=0; i<joints.Length; i++)
            {
                var j = joints[i];
                float push = j.push;
                if (wardrobe)
                {
                    // Spread a heel or knee contact into the adjacent folds to avoid a sharp kink.
                    if (i>0) push = Mathf.Max(push,.38f*joints[i-1].push);
                    if (i+1<joints.Length) push = Mathf.Max(push,.38f*joints[i+1].push);
                    float cap = scale*Mathf.Lerp(.035f,.23f,Mathf.SmoothStep(0,1,(1.16f-j.restPoint.z)/.22f));
                    if (j.frontDrape > 0)
                    {
                        // During a high stride the knee can reach the first
                        // chain segment, just below the fixed waistband.
                        float upper = Mathf.Lerp(.13f,.37f,j.stride);
                        cap = scale*Mathf.Lerp(upper,.38f,Mathf.InverseLerp(1.19f,.65f,j.restPoint.z));
                    }
                    if ((splitDress || closedCivilian) && j.motionNormal.y>.99f)
                        cap = scale*Mathf.Lerp(.08f,.52f,Mathf.InverseLerp(1.19f,.89f,j.restPoint.z));
                    else if (closedCivilian && j.frontDrape == 0 && j.restPoint.z > .35f)
                        cap = Mathf.Min(cap, scale * .102f);
                    // A long stride can put the shoe across the center line, beyond
                    // the travel allowed for its opposite panel's knee. Allow only
                    // actual heel or toe contact to exceed that limit below the hip.
                    if ((splitDress || closedCivilian) && Mathf.Abs(j.motionNormal.y) > .99f && j.footPush > cap)
                        cap = Mathf.Lerp(cap, Mathf.Min(j.footPush, .75f * scale), Mathf.InverseLerp(1.12f, .90f, j.restPoint.z));
                    cap *= Mathf.Lerp(1,.14f,j.lap);
                    j.bone.position = j.point + j.contactNormal*Mathf.Min(push,cap);
                }
                else j.bone.position = j.point + j.outward*Mathf.Min((j.broadBack ? .12f : .055f)*scale,push);
            }
        }
    }

}
