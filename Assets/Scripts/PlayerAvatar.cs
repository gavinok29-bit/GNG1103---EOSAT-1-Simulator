using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

// =====================================================================================
//  PlayerAvatar — an astronaut that is you, for the mirror.
//
//  With a rigged model (MissionControl.avatarPrefab: the Low-Poly Sci-Fi Pack's astronaut) the
//  model stands under your head, its helmet turns with your head, and its arms reach to your
//  controllers (two-bone IK on upper_arm / forearm). Without one it builds a simple astronaut
//  from primitives, as below.
//
//  Helmet (with a gold visor) follows your head; the body stands under it and turns the way
//  you face; arms reach to your controllers, which are shown in its hands. Without a headset
//  (desktop) the hands rest at its sides.
//  It is on its own layer (AvatarLayer), which the player's camera doesn't draw (so it never
//  blocks your view) but the mirror does. Built from Unity primitives, so no assets needed.
//  MissionControl creates it together with the mirror.
// =====================================================================================

public class PlayerAvatar : MonoBehaviour
{
    public const int AvatarLayer = 24;

    public Transform head;                   // the player's head camera
    public Transform leftHand, rightHand;    // tracked controllers (may be null)
    public Transform floor;                  // the XR Origin: its height is the floor
    /// <summary>The trailer recorder steers the right hand with this (a wave in the mirror); null = the real controller.</summary>
    public static Transform VideoRightHand;
    /// <summary>The trailer recorder holds the left hand here (relaxed at the side); null = the real controller.</summary>
    public static Transform VideoLeftHand;

    public Color suitColor = new Color(0.92f, 0.93f, 0.95f);
    public Color trimColor = new Color(0.20f, 0.45f, 0.85f);
    public Color visorColor = new Color(0.85f, 0.62f, 0.18f);
    public Color darkColor = new Color(0.12f, 0.13f, 0.16f);

    Transform helmet, visor, torso, pack, patch, hips;
    Transform armL, armR, legL, legR, handL, handR;
    readonly System.Collections.Generic.List<Material> mats = new System.Collections.Generic.List<Material>();

    public static PlayerAvatar Create(Transform head, Transform leftHand, Transform rightHand, Transform floor,
                                      GameObject riggedModel = null)
    {
        var go = new GameObject("Player Avatar (mirror only)");
        go.layer = AvatarLayer;
        var a = go.AddComponent<PlayerAvatar>();
        a.head = head; a.leftHand = leftHand; a.rightHand = rightHand; a.floor = floor;
        if (riggedModel == null || !a.BuildRigged(riggedModel)) a.Build();
        return a;
    }

    // ---- rigged model -------------------------------------------------------------------

    Transform model, headBone, upperL, foreL, handBoneL, upperR, foreR, handBoneR;
    readonly System.Collections.Generic.Dictionary<Transform, Quaternion> rest =
        new System.Collections.Generic.Dictionary<Transform, Quaternion>();
    Quaternion modelFacing = Quaternion.identity;   // turns the model's own forward onto +Z
    Quaternion headRestRel;                          // head bone's rest rotation in the model's frame
    float eyeHeight = 1.6f;                          // model's eye height at scale 1
    Transform gloveL, gloveR;                        // controller models in its hands

    bool BuildRigged(GameObject prefab)
    {
        model = Instantiate(prefab, transform, false).transform;
        model.name = "Astronaut Model";
        SetLayer(model, AvatarLayer);
        foreach (Behaviour b in model.GetComponentsInChildren<Behaviour>(true))
            if (b is MonoBehaviour || b is Animator) b.enabled = false;      // we pose it ourselves
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (SkinnedMeshRenderer s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            s.updateWhenOffscreen = true;            // the mirror camera must always see it
            s.shadowCastingMode = ShadowCastingMode.Off;
        }

        headBone = Bone("spine.006") ?? Bone("spine.005") ?? Bone("head");
        upperL = Bone("upper_arm.L"); foreL = Bone("forearm.L"); handBoneL = Bone("hand.L");
        upperR = Bone("upper_arm.R"); foreR = Bone("forearm.R"); handBoneR = Bone("hand.R");
        if (headBone == null || upperL == null || foreL == null || handBoneL == null ||
            upperR == null || foreR == null || handBoneR == null)
        {
            Debug.LogWarning("PlayerAvatar: the avatar model isn't the expected rig; using the simple astronaut.");
            Destroy(model.gameObject);
            model = null;
            return false;
        }
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) rest[t] = t.localRotation;

        // which way it faces: from heel to toe; its eye height: the head bone, at scale 1
        model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one;
        Transform toe = Bone("toe.L"), heel = Bone("heel.02.L");
        Vector3 fwd = toe != null && heel != null ? toe.position - heel.position : Vector3.forward;
        fwd = Vector3.ProjectOnPlane(transform.InverseTransformDirection(fwd), Vector3.up);
        if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
        modelFacing = Quaternion.Inverse(Quaternion.LookRotation(fwd.normalized, Vector3.up));
        float footY = float.MaxValue;
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) footY = Mathf.Min(footY, t.position.y);
        // the head bone sits at the neck: the eyes are a little under halfway up to the helmet's top
        float topY = headBone.position.y;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true)) topY = Mathf.Max(topY, r.bounds.max.y);
        float baseY = Mathf.Min(footY, transform.position.y);
        float eyeY = headBone.position.y + 0.45f * (topY - headBone.position.y);
        eyeHeight = Mathf.Max(0.2f, eyeY - baseY);
        headRestRel = Quaternion.Inverse(model.rotation) * headBone.rotation;

        // the controllers in its hands
        var prefabCtl = Resources.Load<GameObject>(ControllerVisuals.ModelResource);
        if (MetaControllerModel.Available)
        {
            gloveL = MetaControllerModel.Create(false, transform);   // the Meta Quest Touch Plus pair
            gloveR = MetaControllerModel.Create(true, transform);
            SetLayer(gloveL, AvatarLayer); SetLayer(gloveR, AvatarLayer);
        }
        else if (prefabCtl != null)
        {
            gloveL = Instantiate(prefabCtl, transform, false).transform;
            gloveR = Instantiate(prefabCtl, transform, false).transform;
            SetLayer(gloveL, AvatarLayer); SetLayer(gloveR, AvatarLayer);
        }
        return true;
    }

    Transform Bone(string name)
    {
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    void PoseRigged()
    {
        foreach (var kv in rest) if (kv.Key != null) kv.Key.localRotation = kv.Value;   // start from the rest pose

        Vector3 hp = head.position;
        float floorY = floor != null ? floor.position.y : 0f;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
        Quaternion yaw = Quaternion.LookRotation(fwd.normalized, Vector3.up);

        // stand under the head, as tall as you (eyes at your eye height)
        float scale = Mathf.Max(0.3f, hp.y - floorY) / eyeHeight;
        model.localScale = Vector3.one * scale;
        model.rotation = yaw * modelFacing;
        model.position = new Vector3(hp.x, floorY, hp.z) - fwd.normalized * 0.08f * scale;

        // helmet follows the head's tilt (relative to the body)
        headBone.rotation = head.rotation * Quaternion.Inverse(yaw) * model.rotation * headRestRel;

        bool xr = XRSettings.isDeviceActive;
        Vector3 down = Vector3.down, side = yaw * Vector3.right;
        Reach(upperL, foreL, handBoneL, VideoLeftHand != null ? VideoLeftHand : (xr && Tracked(leftHand) ? leftHand : null), down - side * 0.5f, gloveL);
        Reach(upperR, foreR, handBoneR, VideoRightHand != null ? VideoRightHand : (xr && Tracked(rightHand) ? rightHand : null), down + side * 0.5f, gloveR);
    }

    // Two-bone IK: bend the elbow (toward `pole`) so the hand reaches the controller.
    static void Reach(Transform upper, Transform fore, Transform hand, Transform target, Vector3 pole, Transform glove)
    {
        if (glove != null) glove.gameObject.SetActive(target != null);
        if (target == null) return;                          // arms stay in the model's own pose
        Vector3 a = upper.position, b = fore.position, c = hand.position, t = target.position;
        float la = (b - a).magnitude, lb = (c - b).magnitude;
        Vector3 toT = t - a;
        float dist = Mathf.Clamp(toT.magnitude, 0.01f, (la + lb) * 0.999f);
        Vector3 dir = toT.normalized;
        float cosA = Mathf.Clamp((la * la + dist * dist - lb * lb) / (2f * la * dist), -1f, 1f);
        Vector3 bend = Vector3.ProjectOnPlane(pole, dir);
        if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
        Vector3 elbow = a + dir * la * cosA + bend.normalized * la * Mathf.Sqrt(1f - cosA * cosA);

        upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
        b = fore.position; c = hand.position;
        fore.rotation = Quaternion.FromToRotation(c - b, t - b) * fore.rotation;
        if (glove != null) glove.SetPositionAndRotation(target.position, target.rotation);
    }

    void Build()
    {
        Material suit = Mat(suitColor, 0.1f, 0.45f), trim = Mat(trimColor, 0.2f, 0.5f);
        Material gold = Mat(visorColor, 0.9f, 0.9f), dark = Mat(darkColor, 0.3f, 0.4f);

        helmet = Part(PrimitiveType.Sphere, "Helmet", transform, suit);
        visor = Part(PrimitiveType.Sphere, "Visor", helmet, gold);
        visor.localPosition = new Vector3(0f, -0.02f, 0.2f);
        visor.localScale = new Vector3(0.8f, 0.55f, 0.65f);

        torso = Part(PrimitiveType.Capsule, "Torso", transform, suit);
        pack = Part(PrimitiveType.Cube, "Backpack", torso, dark);
        pack.localPosition = new Vector3(0f, 0.05f, -0.55f);
        pack.localScale = new Vector3(0.8f, 0.6f, 0.45f);
        patch = Part(PrimitiveType.Cube, "Mission Patch", torso, trim);
        patch.localPosition = new Vector3(0.22f, 0.22f, 0.47f);
        patch.localScale = new Vector3(0.22f, 0.12f, 0.05f);
        hips = Part(PrimitiveType.Cube, "Belt", torso, trim);
        hips.localPosition = new Vector3(0f, -0.42f, 0f);
        hips.localScale = new Vector3(1.02f, 0.08f, 1.02f);

        armL = Part(PrimitiveType.Capsule, "Arm L", transform, suit);
        armR = Part(PrimitiveType.Capsule, "Arm R", transform, suit);
        legL = Part(PrimitiveType.Capsule, "Leg L", transform, suit);
        legR = Part(PrimitiveType.Capsule, "Leg R", transform, suit);
        handL = Part(PrimitiveType.Sphere, "Glove L", transform, dark);
        handR = Part(PrimitiveType.Sphere, "Glove R", transform, dark);
        handL.localScale = handR.localScale = Vector3.one * 0.1f;

        // the same controller model as in the simulator, in each glove
        var prefab = Resources.Load<GameObject>(ControllerVisuals.ModelResource);
        if (prefab != null || MetaControllerModel.Available)
            foreach (Transform h in new[] { handL, handR })
            {
                Transform m = MetaControllerModel.Available ? MetaControllerModel.Create(h == handR, h)
                                                            : Instantiate(prefab, h, false).transform;
                m.localScale = Vector3.one * 10f;                // undo the glove's 0.1 scale
                SetLayer(m, AvatarLayer);
            }
    }

    Transform Part(PrimitiveType type, string name, Transform parent, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        g.layer = AvatarLayer;
        g.transform.SetParent(parent, false);
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return g.transform;
    }

    Material Mat(Color c, float metallic, float smooth)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c); m.color = c;
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        mats.Add(m);
        return m;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    void OnDestroy() { foreach (Material m in mats) if (m != null) Destroy(m); }

    void LateUpdate() { Pose(); }
    void OnEnable() { Application.onBeforeRender += Pose; }
    void OnDisable() { Application.onBeforeRender -= Pose; }

    void Pose()
    {
        if (head == null) return;
        if (model != null) { PoseRigged(); return; }
        if (helmet == null) return;
        Vector3 hp = head.position;
        float floorY = floor != null ? floor.position.y : 0f;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
        Quaternion yaw = Quaternion.LookRotation(fwd.normalized, Vector3.up);
        Vector3 right = yaw * Vector3.right;

        float headH = Mathf.Max(1.0f, hp.y - floorY);
        float scale = headH / 1.65f;                              // grows / shrinks with your height

        helmet.SetPositionAndRotation(hp - head.forward * 0.04f, head.rotation);
        helmet.localScale = Vector3.one * 0.32f * scale;

        // body under the head, a little behind it (the eyes are at the front of the head)
        Vector3 neck = hp - Vector3.up * 0.2f * scale - fwd.normalized * 0.06f;
        Vector3 chest = neck - Vector3.up * 0.3f * scale;
        torso.SetPositionAndRotation(chest, yaw);
        torso.localScale = new Vector3(0.42f, 0.32f, 0.28f) * scale;

        Vector3 hip = chest - Vector3.up * 0.32f * scale;
        Vector3 shoulderL = neck - Vector3.up * 0.06f * scale - right * 0.22f * scale;
        Vector3 shoulderR = neck - Vector3.up * 0.06f * scale + right * 0.22f * scale;

        bool xr = XRSettings.isDeviceActive;
        Vector3 restL = shoulderL - Vector3.up * 0.55f * scale + fwd.normalized * 0.12f * scale;
        Vector3 restR = shoulderR - Vector3.up * 0.55f * scale + fwd.normalized * 0.12f * scale;
        Vector3 hl = VideoLeftHand != null ? VideoLeftHand.position : xr && Tracked(leftHand) ? leftHand.position : restL;
        Vector3 hr = VideoRightHand != null ? VideoRightHand.position : xr && Tracked(rightHand) ? rightHand.position : restR;
        Quaternion rl = VideoLeftHand != null ? VideoLeftHand.rotation : xr && Tracked(leftHand) ? leftHand.rotation : yaw;
        Quaternion rr = VideoRightHand != null ? VideoRightHand.rotation : xr && Tracked(rightHand) ? rightHand.rotation : yaw;

        Limb(armL, shoulderL, hl, 0.11f * scale);
        Limb(armR, shoulderR, hr, 0.11f * scale);
        handL.SetPositionAndRotation(hl, rl);
        handR.SetPositionAndRotation(hr, rr);

        Vector3 footL = new Vector3(hip.x, floorY, hip.z) - right * 0.11f * scale;
        Vector3 footR = new Vector3(hip.x, floorY, hip.z) + right * 0.11f * scale;
        Limb(legL, hip - right * 0.11f * scale, footL, 0.15f * scale);
        Limb(legR, hip + right * 0.11f * scale, footR, 0.15f * scale);
    }

    // A controller that isn't tracked sits at the tracking origin: treat that as "not tracked".
    bool Tracked(Transform t)
    {
        return t != null && t.gameObject.activeInHierarchy && t.localPosition.sqrMagnitude > 1e-4f;
    }

    // A capsule from a to b (Unity's capsule is 2 units tall along Y).
    static void Limb(Transform limb, Vector3 a, Vector3 b, float thickness)
    {
        Vector3 d = b - a;
        float len = Mathf.Max(0.05f, d.magnitude);
        limb.position = (a + b) * 0.5f;
        limb.rotation = d.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, d) : Quaternion.identity;
        limb.localScale = new Vector3(thickness, len * 0.5f, thickness);
    }
}
