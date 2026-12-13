using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppRebirthClient.Common.Cosmetics;
using MelonLoader;
using UnityEngine;

namespace StageTourCharacters;

/// <summary>
/// Gives each model file a Stage Tour character: the first model (by file name) goes to the first character in the
/// game's character list, the second to the second, and so on. Every outfit of a character gets that character's model.
/// </summary>
internal sealed class Roster
{
    private readonly Dictionary<string, Model> _byCosmeticId = new(StringComparer.Ordinal);
    private readonly HashSet<string> _characterIds = new(StringComparer.Ordinal);

    private Roster()
    {
    }

    public int Assigned => _byCosmeticId.Values.Distinct().Count();

    /// <summary>Builds the roster once the game's cosmetics catalogue is loaded; null until then.</summary>
    public static Roster? TryBuild(IReadOnlyList<Model> models, string reportPath, MelonLogger.Instance log)
    {
        CosmeticsConfig? config = null;
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<CosmeticsConfig>()))
        {
            config = found.TryCast<CosmeticsConfig>();
            if (config != null) break;
        }

        var list = config?._characters;
        if (list == null || list.Count == 0) return null;

        // The catalogue lists outfits; the character list shows each character once, in the order of their first outfit.
        var characters = new List<(string Name, List<string> Ids)>();
        var roster = new Roster();
        for (var i = 0; i < list.Count; i++)
        {
            var cosmetic = list[i];
            if (cosmetic == null) continue;
            var id = cosmetic.Id;
            if (string.IsNullOrEmpty(id)) continue;
            roster._characterIds.Add(id);
            var name = CharacterIdUtility.ExtractCharacterName(id);
            if (string.IsNullOrEmpty(name)) name = id;
            var entry = characters.FindIndex(c => c.Name == name);
            if (entry < 0) characters.Add((name, new List<string> { id }));
            else characters[entry].Ids.Add(id);
        }

        var report = new StringBuilder();
        report.AppendLine("# Which Stage Tour character each model replaces (models sorted by file name, characters in the game's list order)");
        for (var i = 0; i < characters.Count; i++)
        {
            var (name, ids) = characters[i];
            var model = i < models.Count ? models[i] : null;
            if (model != null)
            {
                foreach (var id in ids) roster._byCosmeticId[id] = model;
                log.Msg($"{model.Name} replaces {name} ({ids.Count} outfit{(ids.Count == 1 ? "" : "s")})");
            }

            report.AppendLine($"{i + 1,3}. {name,-24} {(model != null ? model.Name : "-")}    outfits: {string.Join(", ", ids)}");
        }

        if (models.Count > characters.Count)
        {
            log.Warning($"There are more models ({models.Count}) than characters ({characters.Count}); the extra ones are unused.");
        }

        try
        {
            File.WriteAllText(reportPath, report.ToString());
        }
        catch (IOException e)
        {
            log.Warning($"Could not write {reportPath}: {e.Message}");
        }

        return roster;
    }

    public bool IsCharacter(string id) => _characterIds.Contains(id);

    public Model? ModelFor(string cosmeticId) => _byCosmeticId.TryGetValue(cosmeticId, out var model) ? model : null;
}
