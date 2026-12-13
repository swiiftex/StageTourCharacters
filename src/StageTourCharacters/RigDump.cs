using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace StageTourCharacters;

/// <summary>Writes a rig's bones (hierarchy, current pose and skin bind poses) to a text file, for building bone maps.</summary>
internal static class RigDump
{
    private static readonly HashSet<string> Done = new();

    public static string? Write(string dir, string name, Transform root)
    {
        if (!Done.Add(name)) return null;
        var sb = new StringBuilder();
        sb.AppendLine($"# {name} at {CharacterSwap.PathOf(root)}");
        sb.AppendLine("# depth name | localPos | localRot(xyzw) | worldPos(rel root) | worldRot(rel root, xyzw)");
        Walk(sb, root, root, 0);

        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = smr.sharedMesh;
            sb.AppendLine($"## skin {smr.name} rootBone={(smr.rootBone != null ? smr.rootBone.name : "-")} verts={(mesh != null ? mesh.vertexCount : 0)} mats={string.Join(",", MaterialNames(smr))}");
            var bones = smr.bones;
            var bind = mesh != null ? mesh.bindposes : null;
            for (var i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                var line = $"bone {i} {(bone != null ? bone.name : "-")}";
                if (bind != null && i < bind.Length)
                {
                    // The bind pose is the inverse of the bone's rest matrix relative to the mesh.
                    var rest = bind[i].inverse;
                    line += $" restPos {V(rest.GetColumn(3))} restRot {Q(rest.rotation)}";
                }

                sb.AppendLine(line);
            }
        }

        var path = Path.Combine(dir, "rig-" + Safe(name) + ".txt");
        File.WriteAllText(path, sb.ToString());
        return path;
    }

    private static void Walk(StringBuilder sb, Transform t, Transform root, int depth)
    {
        var rel = root.worldToLocalMatrix * t.localToWorldMatrix;
        var relRot = Quaternion.Inverse(root.rotation) * t.rotation;
        sb.AppendLine($"{new string(' ', depth)}{depth} {t.name} | {V(t.localPosition)} | {Q(t.localRotation)} | {V(rel.GetColumn(3))} | {Q(relRot)}");
        for (var i = 0; i < t.childCount; i++) Walk(sb, t.GetChild(i), root, depth + 1);
    }

    private static IEnumerable<string> MaterialNames(Renderer r)
    {
        foreach (var m in r.sharedMaterials) yield return m == null ? "-" : $"{m.name}[{(m.shader != null ? m.shader.name : "-")}]";
    }

    private static string V(Vector4 v) => string.Create(CultureInfo.InvariantCulture, $"{v.x:0.####},{v.y:0.####},{v.z:0.####}");
    private static string Q(Quaternion q) => string.Create(CultureInfo.InvariantCulture, $"{q.x:0.####},{q.y:0.####},{q.z:0.####},{q.w:0.####}");

    private static string Safe(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }
}
