using System.Linq;
using MouseGame.Net;
using MouseGame.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MouseGame.EditorTools
{
    public static class UIBaker
    {
        const string SceneDir = "Assets/Scenes/";
        const string UiDir = "Assets/Game/UI";
        const string SpriteDir = UiDir + "/Resources/UI";
        const string HudPrefabPath = UiDir + "/HUD.prefab";

        [MenuItem("Tools/UI/Bake UI Into Scenes")]
        public static void BakeMissing() => BakeAll(false);

        [MenuItem("Tools/UI/Rebuild UI From Code (overwrites manual edits)")]
        static void Rebuild()
        {
            if (!EditorUtility.DisplayDialog("Rebuild UI", "This deletes the current UI in MainMenu, Lobby and the HUD prefab and builds it again from code. Manual edits will be lost.", "Rebuild", "Cancel")) return;
            BakeAll(true);
        }

        public static void BakeAll(bool force)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SetupSprites();
            BakeScene(SceneDir + GameConfig.MenuScene + ".unity", typeof(MainMenuUI), "MainMenuUI", force);
            BakeScene(SceneDir + GameConfig.LobbyScene + ".unity", typeof(LobbyUI), "LobbyUI", force);
            bool hudBuilt = false;
            foreach (var map in GameConfig.Maps)
            {
                var scene = EditorSceneManager.OpenScene(SceneDir + map.Scene + ".unity", OpenSceneMode.Single);
                if (!hudBuilt) { BakeHudPrefab(force); hudBuilt = true; }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
                bool hasInstance = false;
                foreach (var hud in Object.FindObjectsByType<GameHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var src = PrefabUtility.GetCorrespondingObjectFromSource(hud.gameObject);
                    if (src == prefab && !force) hasInstance = true;
                    else Object.DestroyImmediate(PrefabUtility.IsPartOfPrefabInstance(hud.gameObject) ? PrefabUtility.GetOutermostPrefabInstanceRoot(hud.gameObject) : hud.gameObject);
                }
                if (!hasInstance) PrefabUtility.InstantiatePrefab(prefab, scene);
                EnsureEventSystem();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(SceneDir + GameConfig.MenuScene + ".unity", OpenSceneMode.Single);
            Debug.Log("[UI] UI is now in the scenes: MainMenu, Lobby and " + HudPrefabPath + " (used by every level).");
        }

        static void BakeScene(string path, System.Type type, string objectName, bool force)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var existing = Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<MonoBehaviour>().ToArray();
            MonoBehaviour ui = existing.FirstOrDefault();
            if (ui != null && !force && ui.GetComponent<Canvas>() != null && ui.transform.childCount > 0)
            {
                EnsureEventSystem();
                EditorSceneManager.SaveScene(scene);
                return;
            }
            foreach (var e in existing)
            {
                bool shared = e.GetComponents<MonoBehaviour>().Any(m => m != null && m != e && !(m is UnityEngine.UI.CanvasScaler) && !(m is UnityEngine.UI.GraphicRaycaster));
                if (shared) Object.DestroyImmediate(e);
                else Object.DestroyImmediate(e.gameObject);
            }
            var go = new GameObject(objectName, typeof(RectTransform));
            ui = (MonoBehaviour)go.AddComponent(type);
            type.GetMethod("BuildLayout").Invoke(ui, null);
            EnsureEventSystem();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static void BakeHudPrefab(bool force)
        {
            if (!force && AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath) != null) return;
            EnsureFolder(UiDir);
            var go = new GameObject("HUD", typeof(RectTransform));
            var hud = go.AddComponent<GameHUD>();
            hud.BuildLayout();
            PrefabUtility.SaveAsPrefabAsset(go, HudPrefabPath);
            Object.DestroyImmediate(go);
        }

        static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        static void SetupSprites()
        {
            EnsureFolder(SpriteDir);
            Configure(SpriteDir + "/Round.png", new Vector4(31, 31, 31, 31));
            Configure(SpriteDir + "/Arrow.png", Vector4.zero);
        }

        static void Configure(string path, Vector4 border)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { Debug.LogWarning("[UI] missing sprite " + path); return; }
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = border;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(settings);
            imp.SaveAndReimport();
        }

        static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
