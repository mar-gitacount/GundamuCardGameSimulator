using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// keyword_effect_master.json からキーワード一覧を引くレジストリ。
/// 「キーワード効果を持つ」判定は、ここに載っている keywordKey だけを見る。
/// </summary>
public static class KeywordEffectRegistry
{
    private static bool loaded;
    private static readonly List<KeywordEffectJsonEntry> ordered = new List<KeywordEffectJsonEntry>();
    private static readonly Dictionary<string, KeywordEffectJsonEntry> byKey =
        new Dictionary<string, KeywordEffectJsonEntry>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<int, KeywordEffectJsonEntry> byId =
        new Dictionary<int, KeywordEffectJsonEntry>();

    public static void Reload(string jsonResourcePath = KeywordEffectCatalog.DefaultJsonResourcePath)
    {
        loaded = false;
        ordered.Clear();
        byKey.Clear();
        byId.Clear();
        EnsureLoaded(jsonResourcePath);
    }

    public static void EnsureLoaded(string jsonResourcePath = KeywordEffectCatalog.DefaultJsonResourcePath)
    {
        if (loaded)
        {
            return;
        }

        ordered.Clear();
        byKey.Clear();
        byId.Clear();

        if (!KeywordEffectCatalog.TryLoadMaster(out KeywordEffectMasterJson master, jsonResourcePath))
        {
            Debug.LogWarning(
                $"[KeywordEffectRegistry] Resources/{jsonResourcePath}.json が見つかりません。");
            loaded = true;
            return;
        }

        for (int i = 0; i < master.keywords.Length; i++)
        {
            Register(master.keywords[i]);
        }

        loaded = true;
        Debug.Log($"[KeywordEffectRegistry] Loaded {ordered.Count} keywords from Resources/{jsonResourcePath}.json");
    }

    public static IReadOnlyList<KeywordEffectJsonEntry> GetAll(
        string jsonResourcePath = KeywordEffectCatalog.DefaultJsonResourcePath)
    {
        EnsureLoaded(jsonResourcePath);
        return ordered;
    }

    public static KeywordEffectJsonEntry GetByKey(
        string keywordKey,
        string jsonResourcePath = KeywordEffectCatalog.DefaultJsonResourcePath)
    {
        if (string.IsNullOrWhiteSpace(keywordKey))
        {
            return null;
        }

        EnsureLoaded(jsonResourcePath);
        return byKey.TryGetValue(keywordKey.Trim(), out KeywordEffectJsonEntry entry) ? entry : null;
    }

    public static KeywordEffectJsonEntry GetById(
        int id,
        string jsonResourcePath = KeywordEffectCatalog.DefaultJsonResourcePath)
    {
        EnsureLoaded(jsonResourcePath);
        return byId.TryGetValue(id, out KeywordEffectJsonEntry entry) ? entry : null;
    }

    /// <summary>登録済みキーワードのいずれかを、いまのユニットが持つか。</summary>
    public static bool UnitHasAnyRegisteredKeyword(CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        EnsureLoaded();
        for (int i = 0; i < ordered.Count; i++)
        {
            KeywordEffectJsonEntry entry = ordered[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.keywordKey))
            {
                continue;
            }

            if (CardKeywordEffectExtensions.HasKeywordEffect(unit, entry.keywordKey))
            {
                return true;
            }
        }

        return false;
    }

    private static void Register(KeywordEffectJsonEntry entry)
    {
        if (entry == null || string.IsNullOrWhiteSpace(entry.keywordKey))
        {
            return;
        }

        string key = entry.keywordKey.Trim();
        entry.keywordKey = key;

        if (byKey.ContainsKey(key))
        {
            Debug.LogWarning(
                $"[KeywordEffectRegistry] Duplicate keywordKey '{key}': id {entry.id} vs {byKey[key].id}");
            return;
        }

        if (entry.id > 0 && byId.ContainsKey(entry.id))
        {
            Debug.LogWarning(
                $"[KeywordEffectRegistry] Duplicate keyword id {entry.id}: '{key}' vs '{byId[entry.id].keywordKey}'");
        }
        else if (entry.id > 0)
        {
            byId[entry.id] = entry;
        }

        byKey[key] = entry;
        ordered.Add(entry);

        if (!CardKeywordEffectExtensions.HasDetector(key))
        {
            Debug.LogWarning(
                $"[KeywordEffectRegistry] keywordKey '{key}' の検出器が未登録です。"
                + " CardKeywordEffectExtensions.RegisterDetector で追加してください。");
        }
    }
}
