using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StageTourCharacters;

/// <summary>One band member wearing the custom model: the model copies the hidden game character's pose each frame.</summary>
internal sealed class Swap : IDisposable
{
    // Fallback for rigs without a Geometry node: renderers under these names belong to the instrument or microphone,
    // not the body, so they stay visible.
    private static readonly string[] PropWords = { "guitar", "bass", "drum", "stick", "mic", "pick", "strap", "cymbal", "pedal", "instrument", "stand", "throne" };

    private readonly Animator _source;
    private readonly GameObject _model;
    private readonly Retarget _retarget;
    private readonly float _scale;
    private readonly List<Renderer> _hidden;

    private Swap(string name, Animator source, GameObject model, Retarget retarget, List<Renderer> hidden)
    {
        Name = name;
        _source = source;
        _model = model;
        _retarget = retarget;
        _scale = retarget.Scale;
        _hidden = hidden;
    }

    public string Name { get; }

    public static Swap? Create(GameObject prefab, Animator source, string name, MelonLogger.Instance log)
    {
        var sourceRoot = source.transform;
        var model = Object.Instantiate(prefab, sourceRoot.parent);
        model.name = "StageTourCharacters_" + name;
        var modelAnimator = model.GetComponentInChildren<Animator>(true);
        if (modelAnimator == null || modelAnimator.avatar == null || !modelAnimator.avatar.isHuman)
        {
            log.Error("The model has no humanoid Animator, so it cannot follow the band's animations.");
            Object.Destroy(model);
            return null;
        }

        // Read the model's bones while it is still in the pose it was loaded in, then stop its own animation:
        // from now on it only takes the game character's pose.
        var retarget = Retarget.Create(sourceRoot, modelAnimator, bone => ModelBone(modelAnimator, bone));
        modelAnimator.enabled = false;
        if (retarget.BoneCount < 10)
        {
            log.Error($"Only {retarget.BoneCount} bones of the model could be matched to the game's rig (missing: {string.Join(", ", retarget.Missing)}).");
            Object.Destroy(model);
            return null;
        }

        if (retarget.Missing.Count > 0) log.Msg($"Bones not matched: {string.Join(", ", retarget.Missing)}");

        var hidden = new List<Renderer>();
        var kept = new List<string>();
        var layer = -1;
        var renderers = sourceRoot.GetComponentsInChildren<Renderer>(true);
        // The game keeps a character's own meshes under <Name>_Rig/Geometry; instruments hang elsewhere.
        var hasGeometry = false;
        foreach (var renderer in renderers) hasGeometry |= InGeometry(renderer.transform, sourceRoot);
        foreach (var renderer in renderers)
        {
            var body = renderer.name == "ShadowSphere" || (hasGeometry ? InGeometry(renderer.transform, sourceRoot) : !IsProp(renderer.transform, sourceRoot));
            if (!body || renderer.TryCast<SkinnedMeshRenderer>() == null && renderer.TryCast<MeshRenderer>() == null)
            {
                kept.Add(renderer.name);
                continue;
            }

            if (layer < 0) layer = renderer.gameObject.layer;
            renderer.enabled = false;
            hidden.Add(renderer);
        }

        if (layer >= 0)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        var swap = new Swap(name, source, model, retarget, hidden);
        swap.Follow();
        log.Msg($"'{name}' is now wearing the model. Hidden: {string.Join(", ", hidden.ConvertAll(r => r.name))}. Kept: {string.Join(", ", kept)}");
        return swap;
    }

    /// <summary>Copies the pose; false once the game character is gone.</summary>
    public bool Follow()
    {
        if (_source == null || _model == null) return false;
        var sourceRoot = _source.transform;
        var modelRoot = _model.transform;
        modelRoot.SetPositionAndRotation(sourceRoot.position, sourceRoot.rotation);
        modelRoot.localScale = sourceRoot.localScale * _scale;
        _model.SetActive(_source.gameObject.activeInHierarchy);

        foreach (var renderer in _hidden)
        {
            if (renderer != null && renderer.enabled) renderer.enabled = false; // the game turns some back on
        }

        _retarget.Apply();
        return true;
    }

    public void Dispose()
    {
        if (_model != null) Object.Destroy(_model);
        foreach (var renderer in _hidden)
        {
            if (renderer != null) renderer.enabled = true;
        }
    }

    private static Transform? ModelBone(Animator animator, HumanBodyBones bone)
    {
        try
        {
            return animator.GetBoneTransform(bone);
        }
        catch
        {
            return null;
        }
    }

    private static bool InGeometry(Transform? at, Transform root)
    {
        for (; at != null && at != root; at = at.parent)
        {
            if (at.name == "Geometry" && at.parent != null && at.parent.name.EndsWith("_Rig", System.StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static bool IsProp(Transform at, Transform root)
    {
        for (; at != null && at != root; at = at.parent)
        {
            var name = at.name.ToLowerInvariant();
            foreach (var word in PropWords)
            {
                if (name.Contains(word)) return true;
            }
        }

        return false;
    }
}
