using System.IO;
using MelonLoader;
using UnityEngine;

namespace StageTourCharacters;

/// <summary>One YARG character file (.yargchar, a Unity asset bundle holding assets/_character.prefab).</summary>
internal sealed class Model
{
    private const string PrefabPath = "assets/_character.prefab";

    private readonly MelonLogger.Instance _log;
    private AssetBundle? _bundle;
    private GameObject? _prefab;
    private bool _failed;

    public Model(string path, MelonLogger.Instance log)
    {
        Path = path;
        _log = log;
    }

    public string Path { get; }

    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>The model's prefab, loaded on first use; null if the file cannot be read.</summary>
    public GameObject? Prefab()
    {
        if (_prefab != null && !_prefab.WasCollected) return _prefab;
        if (_failed) return null;

        // The bundle stays open for the whole session. If the game freed the prefab anyway (scene changes unload
        // unused assets), it is read from the open bundle again: Unity refuses to open the same file twice.
        if (_bundle == null || _bundle.WasCollected)
        {
            if (!File.Exists(Path))
            {
                return Fail($"{Path} is gone");
            }

            _bundle = Bundles.LoadFromFile(Path);
            if (_bundle == null)
            {
                return Fail($"{Path} is not a Unity asset bundle this game can read. Unity said: {string.Join(" | ", Bundles.Messages)}");
            }
        }

        _prefab = Bundles.LoadAsset(_bundle, PrefabPath)?.TryCast<GameObject>();
        if (_prefab == null)
        {
            return Fail($"{Path} has no {PrefabPath}");
        }

        _prefab.hideFlags |= HideFlags.DontUnloadUnusedAsset; // keep it through scene changes
        _log.Msg($"Loaded {Name}");
        return _prefab;
    }

    private GameObject? Fail(string message)
    {
        _log.Error(message);
        _failed = true;
        return null;
    }
}
