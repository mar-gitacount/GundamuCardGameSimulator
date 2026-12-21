using System;
using UnityEngine;

/// <summary>
/// Resources/Data/Json/keyword_effect_master.json の読み込み。
/// keywords 配列へ追記するだけで、後からキーワードを増やせる。
/// </summary>
public static class KeywordEffectCatalog
{
    public const string DefaultJsonResourcePath = "Data/Json/keyword_effect_master";

    public static bool TryLoadMaster(
        out KeywordEffectMasterJson master,
        string jsonResourcePath = DefaultJsonResourcePath)
    {
        master = null;
        TextAsset jsonAsset = Resources.Load<TextAsset>(jsonResourcePath);
        if (jsonAsset == null)
        {
            return false;
        }

        master = JsonUtility.FromJson<KeywordEffectMasterJson>(jsonAsset.text);
        if (master == null)
        {
            master = new KeywordEffectMasterJson();
        }

        if (master.keywords == null)
        {
            master.keywords = Array.Empty<KeywordEffectJsonEntry>();
        }

        return true;
    }
}

/// <summary>keyword_effect_master.json のルート。</summary>
[Serializable]
public class KeywordEffectMasterJson
{
    public KeywordEffectJsonEntry[] keywords;
}

/// <summary>
/// キーワード1件。id と keywordKey は追加後も変えない。
/// 新しいキーワードは配列の末尾へ足す。
/// </summary>
[Serializable]
public class KeywordEffectJsonEntry
{
    public int id;
    public string keywordKey;
    public string displayNameJa;
    public string displayNameEn;
    public string symbol;
}
