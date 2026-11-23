using FireDemo.Audio;
using FireDemo.Core;
using FireDemo.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Музика й субтитри в сцені (крок <see cref="GameSetupStepAttribute"/> 600): <see cref="MusicPlayer"/> на <c>[Network]</c>
    /// з треками <c>Audio/Music/</c> (генерує <c>tools/audio/music.py</c>), <see cref="SubtitlesView"/> на полотні <c>UI</c>
    /// (поза HUD — видно й у катсценах). Ідемпотентно.
    /// </summary>
    public static class AudioUiSetup
    {
        const string MusicFolder = "Assets/_Project/Audio/Music";

        static readonly (MusicTrack track, string file, float volume)[] Tracks =
        {
            (MusicTrack.MenuAmbient, "menu_ambient", 0.8f),
            (MusicTrack.Action, "action", 0.55f),
            (MusicTrack.Tension, "tension", 0.6f),
            (MusicTrack.Victory, "victory", 0.75f),
        };

        [GameSetupStep(600)]
        static void Setup(GameSetupContext ctx)
        {
            SetupMusic(ctx);
            SetupSubtitles(ctx);
        }

        static void SetupMusic(GameSetupContext ctx)
        {
            if (ctx.Network == null) return;
            var player = ctx.Network.GetComponent<MusicPlayer>();
            if (player == null) player = ctx.Network.AddComponent<MusicPlayer>();
            var so = new SerializedObject(player);
            so.FindProperty("_context").objectReferenceValue = ctx.Context;
            var list = so.FindProperty("_tracks");
            list.arraySize = Tracks.Length;
            for (int i = 0; i < Tracks.Length; i++)
            {
                var (track, file, volume) = Tracks[i];
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicFolder}/{file}.ogg");
                if (clip == null) Debug.LogWarning($"[Audio] Music {file}.ogg missing — run tools/audio/music.py");
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("Track").enumValueIndex = (int)track;
                e.FindPropertyRelative("Clip").objectReferenceValue = clip;
                e.FindPropertyRelative("Volume").floatValue = volume;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetupSubtitles(GameSetupContext ctx)
        {
            var canvas = GameObject.Find("UI");
            if (canvas == null)
            {
                Debug.LogError("[UI] Subtitles: canvas UI not found");
                return;
            }
            var old = canvas.transform.Find("Subtitles");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var root = new GameObject("Subtitles", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = new Vector2(0.15f, 0f);
            root.anchorMax = new Vector2(0.85f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, 120f);
            root.sizeDelta = new Vector2(0f, 90f);
            var group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var backing = new GameObject("Backing", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            backing.transform.SetParent(root, false);
            backing.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            backing.type = Image.Type.Sliced;
            backing.color = new Color(0f, 0f, 0f, 0.55f);
            backing.raycastTarget = false;
            var br = backing.rectTransform;
            br.anchorMin = Vector2.zero;
            br.anchorMax = Vector2.one;
            br.offsetMin = br.offsetMax = Vector2.zero;

            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(root, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var tr = text.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(24f, 8f);
            tr.offsetMax = new Vector2(-24f, -8f);
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -2f);

            // Над HUD і меню (але під лічильником FPS).
            root.SetAsLastSibling();
            var fps = canvas.transform.Find("FpsCounter");
            if (fps != null) fps.SetAsLastSibling();

            var view = root.gameObject.AddComponent<SubtitlesView>();
            var so = new SerializedObject(view);
            so.FindProperty("_context").objectReferenceValue = ctx.Context;
            so.FindProperty("_group").objectReferenceValue = group;
            so.FindProperty("_text").objectReferenceValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
