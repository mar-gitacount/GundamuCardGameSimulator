using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Google Play Age Signals API（起動時に年齢帯をリクエスト）。
/// シグナルは年齢に応じた体験のためだけに使い、広告・分析には使わない。
/// </summary>
public sealed class PlayAgeSignalsService : MonoBehaviour
{
    public const string GameObjectName = nameof(PlayAgeSignalsService);

    public static PlayAgeSignalsService Instance { get; private set; }

    public static string AccessStatus { get; private set; } = "NOT_REQUESTED";
    public static bool MandatorySharing { get; private set; }
    public static int? AgeLower { get; private set; }
    public static int? AgeUpper { get; private set; }
    public static string LastError { get; private set; }

    /// <summary>共有済みで下限が分かっているとき、その年齢以上か。</summary>
    public static bool IsAtLeast(int age)
    {
        return AgeLower.HasValue && AgeLower.Value >= age;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        EnsureInstanceExists();
#endif
    }

    private static void EnsureInstanceExists()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject(GameObjectName);
        DontDestroyOnLoad(go);
        go.AddComponent<PlayAgeSignalsService>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        name = GameObjectName;
    }

    private void Start()
    {
        RequestAgeSignals();
    }

    public void RequestAgeSignals()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaClass bridge = new AndroidJavaClass("com.gcgonline.agesignals.PlayAgeSignalsBridge"))
            {
                bridge.CallStatic("requestAgeSignals", activity, GameObjectName);
            }
        }
        catch (Exception e)
        {
            LastError = e.Message;
            AccessStatus = "ERROR";
            Debug.LogWarning("[PlayAgeSignals] リクエスト失敗: " + e.Message);
        }
#else
        AccessStatus = "UNSUPPORTED_PLATFORM";
#endif
    }

    /// <summary>Java の UnitySendMessage から呼ばれる。</summary>
    public void OnAgeSignalsNativeResult(string payload)
    {
        ParsePayload(payload);
        Debug.Log(
            "[PlayAgeSignals] status=" + AccessStatus
            + " mandatory=" + MandatorySharing
            + " age=" + FormatAgeRange()
            + (string.IsNullOrEmpty(LastError) ? string.Empty : " error=" + LastError));

        if (AccessStatus == "VERIFICATION_REQUIRED")
        {
            ShowVerificationRequiredDialog();
        }
    }

    public static string FormatAgeRange()
    {
        if (!AgeLower.HasValue)
        {
            return "-";
        }

        if (!AgeUpper.HasValue)
        {
            return AgeLower.Value + "+";
        }

        return AgeLower.Value + "-" + AgeUpper.Value;
    }

    private static void ParsePayload(string payload)
    {
        Dictionary<string, string> map = SplitPayload(payload);
        AccessStatus = Get(map, "status", "UNKNOWN");
        MandatorySharing = Get(map, "mandatory", "0") == "1";
        AgeLower = ParseNullableInt(Get(map, "ageLower", string.Empty));
        AgeUpper = ParseNullableInt(Get(map, "ageUpper", string.Empty));
        LastError = Get(map, "error", string.Empty);
    }

    private static Dictionary<string, string> SplitPayload(string payload)
    {
        Dictionary<string, string> map = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(payload))
        {
            return map;
        }

        string[] parts = payload.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            int eq = parts[i].IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            map[parts[i].Substring(0, eq)] = parts[i].Substring(eq + 1);
        }

        return map;
    }

    private static string Get(Dictionary<string, string> map, string key, string fallback)
    {
        string value;
        return map.TryGetValue(key, out value) ? value : fallback;
    }

    private static int? ParseNullableInt(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        int parsed;
        return int.TryParse(raw, out parsed) ? parsed : (int?)null;
    }

    private void ShowVerificationRequiredDialog()
    {
        if (transform.Find("AgeSignalsVerifyPanel") != null)
        {
            return;
        }

        GameObject canvasGo = new GameObject(
            "AgeSignalsVerifyPanel",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        Image dim = CreateUiImage(canvasGo.transform, "Dim", new Color(0f, 0f, 0f, 0.65f));
        StretchFull(dim.rectTransform);

        Image panel = CreateUiImage(canvasGo.transform, "Panel", new Color(0.12f, 0.14f, 0.18f, 0.96f));
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(720f, 360f);

        TextMeshProUGUI body = CreateTmp(panel.transform, "Body", 28);
        body.text = GameLocale.T(
            "この地域では年齢確認が必要です。Google Play ストアで確認を完了してください。",
            "Age verification is required in your region. Complete it in the Google Play Store.");
        RectTransform bodyRt = body.rectTransform;
        bodyRt.anchorMin = new Vector2(0.06f, 0.38f);
        bodyRt.anchorMax = new Vector2(0.94f, 0.92f);
        bodyRt.offsetMin = Vector2.zero;
        bodyRt.offsetMax = Vector2.zero;

        CreateDialogButton(
            panel.transform,
            "OpenStore",
            GameLocale.T("ストアを開く", "Open Play Store"),
            new Vector2(-160f, 40f),
            OpenPlayStore);

        CreateDialogButton(
            panel.transform,
            "Later",
            GameLocale.T("あとで", "Later"),
            new Vector2(160f, 40f),
            () => Destroy(canvasGo));
    }

    private static void CreateDialogButton(
        Transform parent,
        string name,
        string label,
        Vector2 anchoredPosition,
        Action onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = new Vector2(260f, 64f);
        go.GetComponent<Image>().color = new Color(0.22f, 0.45f, 0.85f, 1f);
        Button button = go.GetComponent<Button>();
        button.onClick.AddListener(() => onClick?.Invoke());

        TextMeshProUGUI text = CreateTmp(go.transform, "Label", 26);
        text.text = label;
        StretchFull(text.rectTransform);
    }

    private static Image CreateUiImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;
        return image;
    }

    private static TextMeshProUGUI CreateTmp(Transform parent, string name, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = false;
        GameLocale.ApplyFont(tmp);
        return tmp;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void OpenPlayStore()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaClass bridge = new AndroidJavaClass("com.gcgonline.agesignals.PlayAgeSignalsBridge"))
            {
                bridge.CallStatic("openPlayStore", activity);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[PlayAgeSignals] Play ストア起動失敗: " + e.Message);
        }
#endif
    }
}
