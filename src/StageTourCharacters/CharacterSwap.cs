using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppRebirthClient.Common.Cosmetics;
using Il2CppRebirthClient.Common.Cosmetics.Templates;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

[assembly: MelonInfo(typeof(StageTourCharacters.CharacterSwap), "Stage Tour Characters", "0.1.0", "swiiftex")]
[assembly: MelonGame("RedOctane Games", "Stage Tour")]

namespace StageTourCharacters;

/// <summary>
/// Puts custom humanoid models (YARG .yargchar bundles) on Stage Tour characters: each model file in
/// UserData\StageTourCharacters takes one character from the game's character list, in order. Whoever has that
/// character, you or another player, shows the model. The game's own character keeps playing every animation,
/// hidden; each frame the custom model copies its pose bone by bone. Only what this computer draws changes: nothing
/// is saved and nothing is sent, so other players see the normal character.
/// </summary>
public sealed class CharacterSwap : MelonMod
{
    private const float ScanSeconds = 0.5f;
    private const float GiveUpSeconds = 15f;

    // What each persona template was last seen wearing, by animator instance.
    private sealed class Tracked
    {
        public string? CosmeticId;
        public Swap? Swap;
        public float FirstSeen;
    }

    private readonly Dictionary<int, Tracked> _tracked = new();
    private readonly List<Model> _models = new();
    private MelonPreferences_Entry<bool> _dumpRigs = null!;
    private string _dataDir = string.Empty;
    private Roster? _roster;
    private float _nextScan;

    public override void OnInitializeMelon()
    {
        var prefs = MelonPreferences.CreateCategory("StageTourCharacters", "Stage Tour Characters");
        _dumpRigs = prefs.CreateEntry("DumpRigs", false, description: "Write each rig's skeleton to a text file in UserData\\StageTourCharacters, for fixing bone matching");
        _dataDir = Path.Combine(MelonEnvironment.UserDataDirectory, "StageTourCharacters");
        Directory.CreateDirectory(_dataDir);
        foreach (var file in Directory.GetFiles(_dataDir, "*.yargchar").OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
        {
            _models.Add(new Model(file, LoggerInstance));
        }

        LoggerInstance.Msg(_models.Count == 0
            ? $"No .yargchar models in {_dataDir}"
            : $"{_models.Count} model(s): {string.Join(", ", _models.Select(m => m.Name))}");
    }

    public override void OnUpdate()
    {
        if (_models.Count == 0 || Time.unscaledTime < _nextScan) return;
        _nextScan = Time.unscaledTime + ScanSeconds;
        try
        {
            _roster ??= Roster.TryBuild(_models, Path.Combine(_dataDir, "assignments.txt"), LoggerInstance);
            if (_roster != null) Scan(_roster);
        }
        catch (Exception e)
        {
            LoggerInstance.Error($"Scan failed: {e}");
        }
    }

    public override void OnLateUpdate()
    {
        foreach (var tracked in _tracked.Values)
        {
            var swap = tracked.Swap;
            if (swap == null) continue;
            bool alive;
            try
            {
                alive = swap.Follow();
            }
            catch (Exception e)
            {
                LoggerInstance.Error($"Lost {swap.Name}: {e.Message}");
                alive = false;
            }

            if (!alive)
            {
                swap.Dispose();
                tracked.Swap = null;
            }
        }
    }

    private void Scan(Roster roster)
    {
        var present = new HashSet<int>();
        foreach (var type in new[]
                 {
                     Il2CppType.Of<GuitaristPersonaTemplate>(), Il2CppType.Of<DrummerPersonaTemplate>(),
                     Il2CppType.Of<VocalistPersonaTemplate>(), Il2CppType.Of<CharacterSelectionPersonaTemplate>(),
                 })
        {
            foreach (var found in Object.FindObjectsByType(type, FindObjectsSortMode.None))
            {
                var template = found.TryCast<MonoBehaviour>();
                if (template == null) continue;
                var animator = AnimatorOf(template);
                if (animator == null || animator.avatar == null) continue; // still loading
                var key = animator.GetInstanceID();
                present.Add(key);
                if (!_tracked.TryGetValue(key, out var tracked))
                {
                    tracked = new Tracked { FirstSeen = Time.unscaledTime };
                    _tracked[key] = tracked;
                }

                Update(roster, template, animator, tracked);
            }
        }

        // Forget characters that are gone.
        foreach (var key in _tracked.Keys.Where(k => !present.Contains(k)).ToList())
        {
            _tracked[key].Swap?.Dispose();
            _tracked.Remove(key);
        }
    }

    private void Update(Roster roster, MonoBehaviour template, Animator animator, Tracked tracked)
    {
        var id = CharacterIdOf(template, roster);
        if (id == null)
        {
            // The game tags the character a moment after spawning it; stop asking once it is clearly never coming.
            if (tracked.CosmeticId == null && Time.unscaledTime - tracked.FirstSeen > GiveUpSeconds) tracked.CosmeticId = string.Empty;
            return;
        }

        if (id == tracked.CosmeticId) return;

        // A new character, or this template changed to another one (the character select screens do that).
        tracked.Swap?.Dispose();
        tracked.Swap = null;
        tracked.CosmeticId = id;

        var model = roster.ModelFor(id);
        if (model == null) return;
        var prefab = model.Prefab();
        if (_dumpRigs.Value) Dump(animator, model, prefab);
        if (prefab == null) return;
        tracked.Swap = Swap.Create(prefab, animator, id, LoggerInstance);
    }

    // The game puts a CosmeticInstance holding the cosmetic id on everything it spawns: the character and the instrument.
    private static string? CharacterIdOf(MonoBehaviour template, Roster roster)
    {
        foreach (var instance in template.GetComponentsInChildren<CosmeticInstance>(true))
        {
            var id = instance._id;
            if (!string.IsNullOrEmpty(id) && roster.IsCharacter(id)) return id;
        }

        return null;
    }

    private void Dump(Animator animator, Model model, GameObject? prefab)
    {
        var avatar = animator.avatar;
        var dump = RigDump.Write(_dataDir, avatar.name, animator.transform);
        if (dump != null) LoggerInstance.Msg($"Wrote the {avatar.name} skeleton to {dump}");
        var modelAnimator = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
        var modelDump = modelAnimator != null ? RigDump.Write(_dataDir, "model-" + model.Name, modelAnimator.transform) : null;
        if (modelDump != null) LoggerInstance.Msg($"Wrote the model skeleton to {modelDump}");
    }

    private static Animator? AnimatorOf(MonoBehaviour template)
    {
        var guitarist = template.TryCast<GuitaristPersonaTemplate>();
        if (guitarist != null) return guitarist.Animator;
        var drummer = template.TryCast<DrummerPersonaTemplate>();
        if (drummer != null) return drummer.Animator;
        var vocalist = template.TryCast<VocalistPersonaTemplate>();
        if (vocalist != null) return vocalist.Animator;
        return template.TryCast<CharacterSelectionPersonaTemplate>()?.Animator;
    }

    internal static string PathOf(Transform t)
    {
        var parts = new List<string>();
        for (var at = t; at != null; at = at.parent) parts.Add(at.name);
        parts.Reverse();
        return string.Join("/", parts);
    }
}
