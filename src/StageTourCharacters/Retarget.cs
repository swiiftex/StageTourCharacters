using System;
using System.Collections.Generic;
using UnityEngine;

namespace StageTourCharacters;

/// <summary>
/// Copies a Stage Tour rig's pose onto a humanoid model, bone by bone. The game's rigs are generic (not Unity
/// humanoids), rest in an A-pose and use their own bone names; the model rests in a T-pose. So each model bone is
/// first turned, in its rest pose, to point the same way as the game bone it follows; after that it takes on the game
/// bone's rotation away from its own rest pose, every frame.
/// </summary>
internal sealed class Retarget
{
    private readonly struct Link
    {
        public Link(string source, HumanBodyBones target, string? sourceChild, HumanBodyBones? targetChild)
        {
            Source = source;
            Target = target;
            SourceChild = sourceChild;
            TargetChild = targetChild;
        }

        public string Source { get; }
        public HumanBodyBones Target { get; }
        public string? SourceChild { get; }
        public HumanBodyBones? TargetChild { get; }
    }

    private sealed class Bone
    {
        public Transform Source = null!;
        public Transform Target = null!;
        public Quaternion SourceRestInverse;
        public Quaternion TargetAlignedRest;
    }

    private readonly List<Bone> _bones = new();
    private readonly Transform _sourceRoot;
    private readonly Transform _targetRoot;
    private readonly Transform? _sourceHips;
    private readonly Transform? _targetHips;

    private Retarget(Transform sourceRoot, Transform targetRoot, Transform? sourceHips, Transform? targetHips)
    {
        _sourceRoot = sourceRoot;
        _targetRoot = targetRoot;
        _sourceHips = sourceHips;
        _targetHips = targetHips;
    }

    public int BoneCount => _bones.Count;

    /// <summary>The model's scale that gives it the game rig's hip height.</summary>
    public float Scale { get; private set; } = 1f;

    public List<string> Missing { get; } = new();

    // Parents before children, so setting world rotations in this order is stable.
    private static IEnumerable<Link> Links()
    {
        yield return new Link("Root_M", HumanBodyBones.Hips, null, null);
        yield return new Link("Spine1_M", HumanBodyBones.Spine, "Spine3_M", HumanBodyBones.Chest);
        yield return new Link("Spine3_M", HumanBodyBones.Chest, "Chest_M", HumanBodyBones.UpperChest);
        yield return new Link("Chest_M", HumanBodyBones.UpperChest, "Neck_M", HumanBodyBones.Neck);
        yield return new Link("Neck_M", HumanBodyBones.Neck, "Head_M", HumanBodyBones.Head);
        yield return new Link("Head_M", HumanBodyBones.Head, null, null);
        foreach (var left in new[] { true, false })
        {
            var s = left ? "_L" : "_R";
            HumanBodyBones B(HumanBodyBones l, HumanBodyBones r) => left ? l : r;
            yield return new Link("Hip" + s, B(HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg), "Knee" + s, B(HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg));
            yield return new Link("Knee" + s, B(HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg), "Ankle" + s, B(HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot));
            yield return new Link("Ankle" + s, B(HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot), "Toes" + s, B(HumanBodyBones.LeftToes, HumanBodyBones.RightToes));
            yield return new Link("Toes" + s, B(HumanBodyBones.LeftToes, HumanBodyBones.RightToes), null, null);
            yield return new Link("Scapula" + s, B(HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder), "Shoulder" + s, B(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm));
            yield return new Link("Shoulder" + s, B(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm), "Elbow" + s, B(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm));
            yield return new Link("Elbow" + s, B(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm), "Wrist" + s, B(HumanBodyBones.LeftHand, HumanBodyBones.RightHand));
            yield return new Link("Wrist" + s, B(HumanBodyBones.LeftHand, HumanBodyBones.RightHand), "MiddleFinger1" + s, B(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal));

            var fingers = new (string Game, HumanBodyBones L1, HumanBodyBones R1)[]
            {
                ("Thumb", HumanBodyBones.LeftThumbProximal, HumanBodyBones.RightThumbProximal),
                ("Index", HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal),
                ("Middle", HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal),
                ("Ring", HumanBodyBones.LeftRingProximal, HumanBodyBones.RightRingProximal),
                ("Pinky", HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal),
            };
            foreach (var (game, l1, r1) in fingers)
            {
                var first = left ? l1 : r1; // proximal, intermediate and distal follow each other in the enum
                for (var joint = 0; joint < 3; joint++)
                {
                    var target = first + joint;
                    var hasChild = joint < 2;
                    yield return new Link($"{game}Finger{joint + 1}{s}", target, hasChild ? $"{game}Finger{joint + 2}{s}" : null, hasChild ? target + 1 : null);
                }
            }
        }
    }

    /// <summary>
    /// Builds the bone links. The game rig's rest pose comes from its skins' bind poses; the model's from its pose
    /// as it was loaded (a T-pose for VRM models). Call before the model is moved or scaled.
    /// </summary>
    public static Retarget Create(Transform sourceRoot, Animator model, Func<HumanBodyBones, Transform?> modelBone)
    {
        var sourceBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (var t in sourceRoot.GetComponentsInChildren<Transform>(true)) sourceBones.TryAdd(t.name, t);
        var sourceRest = SourceRest(sourceRoot);
        var targetRoot = model.transform;

        Transform? Src(string? name) => name != null && sourceBones.TryGetValue(name, out var t) ? t : null;
        (Vector3 Pos, Quaternion Rot) SrcRest(Transform t) => sourceRest.TryGetValue(t.name, out var r) ? r : (sourceRoot.InverseTransformPoint(t.position), Quaternion.Inverse(sourceRoot.rotation) * t.rotation);
        (Vector3 Pos, Quaternion Rot) DstRest(Transform t) => (targetRoot.InverseTransformPoint(t.position), Quaternion.Inverse(targetRoot.rotation) * t.rotation);

        var retarget = new Retarget(sourceRoot, targetRoot, Src("Root_M"), modelBone(HumanBodyBones.Hips));
        var aligns = new Dictionary<HumanBodyBones, Quaternion>();

        var hasUpperChest = modelBone(HumanBodyBones.UpperChest) != null;
        foreach (var original in Links())
        {
            // Models without an upper chest bone: the game's chest drives the model's chest instead.
            var link = original;
            if (!hasUpperChest && link.Target == HumanBodyBones.UpperChest) continue;
            if (!hasUpperChest && link.Target == HumanBodyBones.Chest) link = new Link("Chest_M", HumanBodyBones.Chest, "Neck_M", HumanBodyBones.Neck);
            var source = Src(link.Source);
            var target = modelBone(link.Target);
            if (source == null || target == null)
            {
                retarget.Missing.Add($"{link.Source}->{link.Target}");
                continue;
            }

            var srcRest = SrcRest(source);
            var dstRest = DstRest(target);

            // Turn the model bone to point where the game bone points in its rest pose. Bones with no child to aim
            // at keep the turn of the bone above them.
            var align = Quaternion.identity;
            var sourceChild = Src(link.SourceChild);
            var targetChild = link.TargetChild.HasValue ? modelBone(link.TargetChild.Value) : null;
            if (sourceChild != null && targetChild != null)
            {
                var srcDir = SrcRest(sourceChild).Pos - srcRest.Pos;
                var dstDir = DstRest(targetChild).Pos - dstRest.Pos;
                if (srcDir.sqrMagnitude > 1e-8f && dstDir.sqrMagnitude > 1e-8f) align = Quaternion.FromToRotation(dstDir, srcDir);
            }
            else if (target.parent != null && TryParentAlign(link.Target, aligns, out var inherited))
            {
                align = inherited;
            }

            aligns[link.Target] = align;
            retarget._bones.Add(new Bone
            {
                Source = source,
                Target = target,
                SourceRestInverse = Quaternion.Inverse(srcRest.Rot),
                TargetAlignedRest = align * dstRest.Rot,
            });
        }

        if (retarget._sourceHips != null && retarget._targetHips != null)
        {
            var sourceHeight = SrcRest(retarget._sourceHips).Pos.y;
            var targetHeight = DstRest(retarget._targetHips).Pos.y;
            if (sourceHeight > 0.01f && targetHeight > 0.01f) retarget.Scale = sourceHeight / targetHeight;
        }

        return retarget;
    }

    public void Apply()
    {
        var sourceRoot = Quaternion.Inverse(_sourceRoot.rotation);
        var targetRoot = _targetRoot.rotation;
        foreach (var bone in _bones)
        {
            var now = sourceRoot * bone.Source.rotation;
            bone.Target.rotation = targetRoot * (now * bone.SourceRestInverse * bone.TargetAlignedRest);
        }

        if (_sourceHips != null && _targetHips != null) _targetHips.position = _sourceHips.position;
    }

    private static bool TryParentAlign(HumanBodyBones bone, Dictionary<HumanBodyBones, Quaternion> aligns, out Quaternion align)
    {
        var parent = bone switch
        {
            HumanBodyBones.Head => HumanBodyBones.Neck,
            HumanBodyBones.LeftToes => HumanBodyBones.LeftFoot,
            HumanBodyBones.RightToes => HumanBodyBones.RightFoot,
            _ when bone is >= HumanBodyBones.LeftThumbProximal and <= HumanBodyBones.RightLittleDistal => bone - 1,
            _ => (HumanBodyBones?)null,
        };
        align = Quaternion.identity;
        return parent.HasValue && aligns.TryGetValue(parent.Value, out align);
    }

    // Each skinned bone's rest pose, relative to the rig root, from the inverse of its bind pose.
    private static Dictionary<string, (Vector3 Pos, Quaternion Rot)> SourceRest(Transform root)
    {
        var rest = new Dictionary<string, (Vector3, Quaternion)>(StringComparer.Ordinal);
        var toRoot = root.worldToLocalMatrix;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) continue;
            var bones = smr.bones;
            var bind = mesh.bindposes;
            var meshToRoot = toRoot * smr.transform.localToWorldMatrix;
            for (var i = 0; i < Math.Min(bones.Length, bind.Length); i++)
            {
                var bone = bones[i];
                if (bone == null || rest.ContainsKey(bone.name)) continue;
                var m = meshToRoot * bind[i].inverse;
                rest[bone.name] = (m.GetColumn(3), m.rotation);
            }
        }

        return rest;
    }
}
