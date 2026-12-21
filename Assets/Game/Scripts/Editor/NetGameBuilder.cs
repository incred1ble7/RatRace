using System.Collections.Generic;
using MouseGame.Net;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MouseGame.EditorTools
{
    public static class NetGameBuilder
    {
        const string Root = "Assets/Game/";
        const string PrefabDir = Root + "Prefabs/Net/";
        const string MatDir = Root + "Materials/";
        const string SceneDir = "Assets/Scenes/";

        [MenuItem("Tools/Net/Build Everything")]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Ensure(PrefabDir); Ensure(MatDir); Ensure(SceneDir);

            var ringMats = new Material[4];
            for (int i = 0; i < 4; i++) ringMats[i] = Mat("Ring_" + (i + 1), GameConfig.SlotColors[i], unlit: true);

            var session = BuildSession();
            var player = BuildPlayer(ringMats);
            var food = BuildFood();
            var trap = BuildTrap(ringMats);
            var match = BuildMatch();

            BuildBootScene(session, match, player, food, trap);
            BuildMenuScene(GameConfig.MenuScene, typeof(UI.MainMenuUI));
            BuildMenuScene(GameConfig.LobbyScene, typeof(UI.LobbyUI));
            BuildLevel(GameConfig.Maps[0].Scene, night: false);
            BuildLevel(GameConfig.Maps[1].Scene, night: true);
            BuildParkourLevel(GameConfig.Maps[2].Scene);

            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(SceneDir + GameConfig.BootScene + ".unity", true),
                new EditorBuildSettingsScene(SceneDir + GameConfig.MenuScene + ".unity", true),
                new EditorBuildSettingsScene(SceneDir + GameConfig.LobbyScene + ".unity", true),
            };
            foreach (var m in GameConfig.Maps) scenes.Add(new EditorBuildSettingsScene(SceneDir + m.Scene + ".unity", true));
            EditorBuildSettings.scenes = scenes.ToArray();

            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(SceneDir + GameConfig.BootScene + ".unity");
            UIBaker.BakeAll(false);
            Debug.Log("[Net] Everything built. Press Play in the Boot scene.");
        }

        [MenuItem("Tools/Net/Build Parkour Map")]
        public static void BuildParkourOnly()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Ensure(MatDir); Ensure(SceneDir);
            BuildParkourLevel(GameConfig.Maps[2].Scene);
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(SceneDir + GameConfig.BootScene + ".unity", true),
                new EditorBuildSettingsScene(SceneDir + GameConfig.MenuScene + ".unity", true),
                new EditorBuildSettingsScene(SceneDir + GameConfig.LobbyScene + ".unity", true),
            };
            foreach (var m in GameConfig.Maps) scenes.Add(new EditorBuildSettingsScene(SceneDir + m.Scene + ".unity", true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            UIBaker.BakeAll(false);
        }

        const float Water = 0.12f;

        static void BuildParkourLevel(string name)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Bootstrap").AddComponent<Bootstrap>();

            var kitchen = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Map/Prefabs/Kitchen.prefab"));
            PrefabUtility.UnpackPrefabInstance(kitchen, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            kitchen.name = "FloodedKitchen";
            var map = kitchen.GetComponent<KitchenMap>();

            foreach (var off in new[] { "Ramp_L", "Ramp_R", "CatBowl", "Crate", "FridgeDoor" })
            {
                var t = Find(kitchen.transform, off);
                if (t != null) t.gameObject.SetActive(false);
            }
            var markers = Find(kitchen.transform, "Markers");
            foreach (var fp in markers.GetComponentsInChildren<FoodSpawnPoint>(true))
                if (fp.tier < 3) Object.DestroyImmediate(fp.gameObject);
            foreach (var sp in markers.GetComponentsInChildren<SpawnPoint>(true))
            {
                var p = sp.transform.position;
                sp.transform.position = new Vector3(Mathf.Sign(p.x) * 10.0f, 0.32f, p.z);
            }

            var crate = Find(kitchen.transform, "Crate").gameObject;
            var bowl = Find(kitchen.transform, "CatBowl").gameObject;
            var wood = Mat("M_TrapWood", new Color(0.78f, 0.58f, 0.36f));
            var dark = Mat("M_DockWood", new Color(0.55f, 0.38f, 0.22f));
            var water = Mat("M_Water", new Color(0.16f, 0.48f, 0.78f, 0.8f), unlit: true, transparent: true);

            var course = new GameObject("Course").transform;
            course.SetParent(kitchen.transform, false);
            var food = new GameObject("ParkourFood").transform;
            food.SetParent(markers, true);

            int foodN = 0;
            System.Action<float, float, float, int> Food = (x, y, z, tier) =>
            {
                var go = new GameObject("FOOD_" + tier + "_P" + (++foodN));
                go.transform.SetParent(food, false);
                go.transform.position = new Vector3(x, y, z);
                go.AddComponent<FoodSpawnPoint>().tier = tier;
            };

            for (int side = -1; side <= 1; side += 2)
            {
                float s = side;
                string tag = side < 0 ? "L" : "R";
                Plank(course, "Dock1_" + tag, s * 10.2f, -5.0f, 1.6f, 1.8f, 0.3f, 0.2f, dark);
                Plank(course, "Dock2_" + tag, s * 10.2f, 2.5f, 1.6f, 1.8f, 0.3f, 0.2f, dark);
                Plank(course, "StairsDock_" + tag, s * 10.25f, 0f, 1.4f, 1.4f, 0.3f, 0.2f, dark);
                Fit(bowl, course, "Bowl_Link_" + tag, s * 10.15f, -3.2f, 1.0f, 1.0f, 0f, 0.3f);
                Plank(course, "Raft_Link_" + tag, s * 10.35f, -1.75f, 0.8f, 0.8f, 0.3f, 0.12f, wood);
                Plank(course, "Raft_Link2_" + tag, s * 10.15f, 1.15f, 0.7f, 0.6f, 0.3f, 0.12f, wood);
                Food(s * 10.15f, 0.3f, -3.2f, 1);
                Food(s * 7.8f, 0.8f, 0f, 1);

                Plank(course, "Raft_Front_" + tag, s * 8.75f, -5.6f, 0.7f, 0.7f, 0.3f, 0.12f, wood);
                Fit(bowl, course, "Bowl_Front_" + tag, s * 7.2f, -6.2f, 1.6f, 1.6f, 0f, 0.45f);
                Food(s * 7.2f, 0.45f, -6.2f, 1);
                Stack(crate, course, "Crate_A_" + tag, s * 5.85f, -6.0f, 0.9f, 0.9f);
                Food(s * 5.85f, 0.9f, -6.0f, 1);
                Stack(crate, course, "Crate_B_" + tag, s * 4.85f, -5.3f, 0.9f, 1.35f);
                Stack(crate, course, "Crate_C_" + tag, s * 3.85f, -4.2f, 0.8f, 1.8f);
                Seat(course, "Seat_" + tag, s * 2.2f);
                Food(s * 2.2f, 2.2f, -4.0f, 2);

                Stack(crate, course, "Crate_Books_" + tag, s * 4.6f, 0f, 0.8f, 3.05f, 2.55f);

                Stack(crate, course, "Tower_1_" + tag, s * 4.55f, 3.15f, 0.9f, 3.85f);
                Stack(crate, course, "Tower_2_" + tag, s * 5.4f, 4.1f, 0.9f, 4.2f);
                Stack(crate, course, "Tower_3_" + tag, s * 6.2f, 5.05f, 0.9f, 4.5f);
                Food(s * 7.6f, 4.5f, 7.0f, 3);
                Food(s * 9.8f, 4.5f, 6.6f, 3);

                Fit(bowl, course, "Bowl_Island_" + tag, s * 8.3f, 4.3f, 1.2f, 1.2f, 0f, 0.35f);
                Food(s * 8.3f, 0.35f, 4.3f, 2);
            }
            Plank(course, "Beam", 0f, -4.1f, 2.4f, 0.4f, 2.2f, 0.1f, wood);
            Food(0f, 2.2f, -4.1f, 3);

            var plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plane.name = "Water";
            Object.DestroyImmediate(plane.GetComponent<Collider>());
            plane.transform.SetParent(kitchen.transform, false);
            plane.transform.position = new Vector3(0f, Water, 0f);
            plane.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            plane.transform.localScale = new Vector3(22.5f, 18.5f, 1f);
            var pr = plane.GetComponent<Renderer>();
            pr.sharedMaterial = water;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;

            map.SetWater(Water);
            map.Collect();
            EditorUtility.SetDirty(map);

            var lightGo = new GameObject("Sun");
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.7f;
            sun.intensity = 1.0f;
            sun.color = new Color(0.95f, 0.97f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(55f, 320f, 0f);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.50f, 0.55f, 0.60f);
            RenderSettings.fog = false;
            new GameObject("ToonLighting").AddComponent<ToonSceneLighting>().shadeColor = new Color(0.58f, 0.64f, 0.72f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.75f, 0.9f);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CameraFollow>();
            camGo.transform.position = new Vector3(0, 12, -16);
            camGo.transform.LookAt(new Vector3(0, 1, 0));

            new GameObject("HUD").AddComponent<GameHUD>();
            EditorSceneManager.SaveScene(scene, SceneDir + name + ".unity");
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static GameObject Fit(GameObject src, Transform parent, string name, float x, float z, float sx, float sz, float bottom, float top)
        {
            var wrap = new GameObject(name).transform;
            wrap.SetParent(parent, false);
            var c = Object.Instantiate(src, wrap, true);
            c.name = src.name;
            c.SetActive(true);
            var b = c.GetComponent<Renderer>().bounds;
            c.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            wrap.position = new Vector3(x, bottom, z);
            wrap.localScale = new Vector3(sx / b.size.x, (top - bottom) / b.size.y, sz / b.size.z);
            foreach (var r in c.GetComponentsInChildren<Renderer>()) r.lightProbeUsage = LightProbeUsage.Off;
            return wrap.gameObject;
        }

        static void Stack(GameObject crate, Transform parent, string name, float x, float z, float size, float top, float bottom = 0f)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            int n = Mathf.Max(1, Mathf.RoundToInt((top - bottom) / 0.85f));
            float h = (top - bottom) / n;
            for (int i = 0; i < n; i++)
            {
                float jitter = (i % 2 == 0 ? 1f : -1f) * 0.03f;
                var c = Fit(crate, group, "Crate" + (i + 1), x + jitter, z - jitter, size, size, bottom + i * h, bottom + (i + 1) * h);
                c.transform.rotation = Quaternion.Euler(0f, i % 2 == 0 ? 0f : 90f, 0f);
            }
        }

        static void Plank(Transform parent, string name, float x, float z, float sx, float sz, float top, float thick, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.position = new Vector3(x, top - thick * 0.5f, z);
            g.transform.localScale = new Vector3(sx, thick, sz);
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (top < 0.5f)
            {
                var under = GameObject.CreatePrimitive(PrimitiveType.Cube);
                under.name = "Float";
                Object.DestroyImmediate(under.GetComponent<Collider>());
                under.transform.SetParent(g.transform, false);
                under.transform.localPosition = new Vector3(0f, -0.5f - (top - thick - 0.02f) / thick * 0.5f, 0f);
                under.transform.localScale = new Vector3(0.9f, (top - thick - 0.02f) / thick, 0.9f);
                var ur = under.GetComponent<Renderer>();
                ur.sharedMaterial = m;
                ur.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static void Seat(Transform parent, string name, float x)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = new Vector3(x, 2.1f, -4.1f);
            var bc = g.AddComponent<BoxCollider>();
            bc.size = new Vector3(2.2f, 0.2f, 2.0f);
        }

        static GameObject BuildSession()
        {
            var go = new GameObject("Session");
            go.AddComponent<NetworkObject>();
            go.AddComponent<SessionManager>();
            return Save(go, "Session");
        }

        static GameObject BuildPlayer(Material[] ringMats)
        {
            var mouse = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Mouse/Prefabs/Mouse.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(mouse);
            go.name = "Player";
            var no = go.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = false;
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            nt.SyncPositionX = nt.SyncPositionY = nt.SyncPositionZ = true;
            nt.SyncRotAngleX = false; nt.SyncRotAngleY = true; nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;
            nt.UseHalfFloatPrecision = true;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 0.24f; cc.radius = 0.11f; cc.center = new Vector3(0f, 0.13f, 0f);
            cc.stepOffset = 0.05f; cc.skinWidth = 0.01f; cc.minMoveDistance = 0f; cc.slopeLimit = 45f;
            var nm = go.AddComponent<NetMouse>();
            var so = new SerializedObject(nm);
            so.FindProperty("visual").objectReferenceValue = go.GetComponent<MouseVisual>();
            so.FindProperty("carryVisualPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Mouse/Prefabs/Cheese.prefab");
            var arr = so.FindProperty("ringMaterials");
            arr.arraySize = ringMats.Length;
            for (int i = 0; i < ringMats.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = ringMats[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            var vso = new SerializedObject(go.GetComponent<MouseVisual>());
            vso.FindProperty("referenceRunSpeed").floatValue = 0.9f;
            vso.ApplyModifiedPropertiesWithoutUndo();
            return Save(go, "Player");
        }

        static GameObject BuildFood()
        {
            var go = new GameObject("Food");
            go.AddComponent<NetworkObject>();
            var f = go.AddComponent<FoodItem>();
            var cheese = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Mouse/Prefabs/Cheese.prefab"), go.transform);
            cheese.name = "Visual";
            var so = new SerializedObject(f);
            so.FindProperty("visualRoot").objectReferenceValue = cheese.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(go, "Food");
        }

        static GameObject BuildTrap(Material[] ringMats)
        {
            var wood = Mat("M_TrapWood", new Color(0.78f, 0.58f, 0.36f));
            var metal = Mat("M_Metal", new Color(0.72f, 0.74f, 0.78f));
            var go = new GameObject("Trap");
            go.AddComponent<NetworkObject>();
            var t = go.AddComponent<Trap>();
            Box(go.transform, "Base", new Vector3(0f, 0.015f, 0f), new Vector3(0.34f, 0.03f, 0.22f), wood);
            var tint = Box(go.transform, "Tint", new Vector3(0f, 0.032f, 0.07f), new Vector3(0.06f, 0.006f, 0.06f), ringMats[0]);
            var pivot = new GameObject("BarPivot").transform;
            pivot.SetParent(go.transform, false);
            pivot.localPosition = new Vector3(0f, 0.035f, -0.02f);
            Box(pivot, "Bar", new Vector3(0f, 0f, 0.09f), new Vector3(0.28f, 0.012f, 0.012f), metal);
            Box(pivot, "BarL", new Vector3(-0.135f, 0f, 0.045f), new Vector3(0.012f, 0.012f, 0.09f), metal);
            Box(pivot, "BarR", new Vector3(0.135f, 0f, 0.045f), new Vector3(0.012f, 0.012f, 0.09f), metal);
            go.transform.localScale = Vector3.one * 1.6f;
            var so = new SerializedObject(t);
            so.FindProperty("bar").objectReferenceValue = pivot;
            so.FindProperty("tint").objectReferenceValue = tint.GetComponent<Renderer>();
            var arr = so.FindProperty("slotMaterials");
            arr.arraySize = ringMats.Length;
            for (int i = 0; i < ringMats.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = ringMats[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(go, "Trap");
        }

        static GameObject BuildMatch()
        {
            var fur = Mat("M_CatFur", new Color(0.93f, 0.60f, 0.30f));
            var dark = Mat("M_CatDark", new Color(0.55f, 0.33f, 0.16f));
            var light = Mat("M_CatLight", new Color(0.98f, 0.92f, 0.82f));
            var pink = Mat("M_CatPink", new Color(0.95f, 0.62f, 0.68f));
            var eye = Mat("M_CatEye", new Color(0.25f, 0.75f, 0.30f));
            var warn = Mat("M_Warning", new Color(1f, 0.15f, 0.1f, 0.45f), unlit: true, transparent: true);

            var go = new GameObject("Match");
            go.AddComponent<NetworkObject>();
            var mm = go.AddComponent<MatchManager>();

            var cat = new GameObject("CatBody").transform;
            cat.SetParent(go.transform, false);
            Prim(PrimitiveType.Capsule, cat, "Body", new Vector3(0, 2.0f, 0.3f), new Vector3(2.4f, 2.2f, 2.0f), fur);
            Prim(PrimitiveType.Sphere, cat, "Chest", new Vector3(0, 2.3f, -0.45f), new Vector3(1.5f, 2.0f, 1.0f), light);
            Prim(PrimitiveType.Sphere, cat, "Head", new Vector3(0, 4.7f, -0.2f), new Vector3(2.0f, 1.8f, 1.8f), fur);
            Prim(PrimitiveType.Sphere, cat, "Muzzle", new Vector3(0, 4.45f, -1.0f), new Vector3(0.9f, 0.6f, 0.5f), light);
            Prim(PrimitiveType.Sphere, cat, "Nose", new Vector3(0, 4.62f, -1.22f), new Vector3(0.18f, 0.12f, 0.12f), pink);
            Prim(PrimitiveType.Sphere, cat, "EyeL", new Vector3(-0.45f, 4.95f, -0.98f), new Vector3(0.3f, 0.36f, 0.15f), eye);
            Prim(PrimitiveType.Sphere, cat, "EyeR", new Vector3(0.45f, 4.95f, -0.98f), new Vector3(0.3f, 0.36f, 0.15f), eye);
            var earL = Prim(PrimitiveType.Cube, cat, "EarL", new Vector3(-0.62f, 5.65f, -0.1f), new Vector3(0.55f, 0.75f, 0.2f), dark);
            earL.transform.localRotation = Quaternion.Euler(0, 0, 20);
            var earR = Prim(PrimitiveType.Cube, cat, "EarR", new Vector3(0.62f, 5.65f, -0.1f), new Vector3(0.55f, 0.75f, 0.2f), dark);
            earR.transform.localRotation = Quaternion.Euler(0, 0, -20);
            var tail = Prim(PrimitiveType.Capsule, cat, "Tail", new Vector3(1.5f, 0.5f, 0.9f), new Vector3(0.45f, 1.6f, 0.45f), dark);
            tail.transform.localRotation = Quaternion.Euler(0, 0, 70);
            var body = cat.gameObject.AddComponent<CapsuleCollider>();
            body.direction = 1;
            body.center = new Vector3(0f, 2.2f, 0.3f);
            body.radius = 1.2f;
            body.height = 4.4f;
            tail.AddComponent<CapsuleCollider>();

            var paw = new GameObject("Paw").transform;
            paw.SetParent(go.transform, false);
            Prim(PrimitiveType.Sphere, paw, "Pad", new Vector3(0, 0.45f, 0), new Vector3(1.5f, 0.9f, 1.6f), fur);
            Prim(PrimitiveType.Capsule, paw, "Arm", new Vector3(0, 2.6f, 0.25f), new Vector3(1.0f, 2.2f, 1.0f), fur);
            for (int i = -1; i <= 1; i++)
                Prim(PrimitiveType.Sphere, paw, "Toe", new Vector3(i * 0.45f, 0.18f, -0.55f), new Vector3(0.38f, 0.3f, 0.38f), pink);

            var disc = Prim(PrimitiveType.Cylinder, go.transform, "Warning", Vector3.zero, new Vector3(2.2f, 0.01f, 2.2f), warn);
            var dr = disc.GetComponent<Renderer>();
            dr.shadowCastingMode = ShadowCastingMode.Off;
            dr.receiveShadows = false;

            var so = new SerializedObject(mm);
            so.FindProperty("catBody").objectReferenceValue = cat;
            so.FindProperty("paw").objectReferenceValue = paw;
            so.FindProperty("warningDisc").objectReferenceValue = dr;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(go, "Match");
        }

        static void BuildBootScene(GameObject session, GameObject match, GameObject player, GameObject food, GameObject trap)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("NetworkManager");
            var nm = go.AddComponent<NetworkManager>();
            var utp = go.AddComponent<UnityTransport>();
            nm.NetworkConfig = new NetworkConfig { NetworkTransport = utp, ConnectionApproval = true, EnableSceneManagement = true, TickRate = 30 };
            go.AddComponent<OnlineLobby>();
            var cm = go.AddComponent<ConnectionManager>();
            var so = new SerializedObject(cm);
            so.FindProperty("sessionPrefab").objectReferenceValue = session;
            so.FindProperty("matchPrefab").objectReferenceValue = match;
            so.FindProperty("playerPrefab").objectReferenceValue = player;
            so.FindProperty("foodPrefab").objectReferenceValue = food;
            so.FindProperty("trapPrefab").objectReferenceValue = trap;
            so.ApplyModifiedPropertiesWithoutUndo();

            var boot = new GameObject("Bootstrap").AddComponent<Bootstrap>();
            var bso = new SerializedObject(boot);
            bso.FindProperty("isBootScene").boolValue = true;
            bso.ApplyModifiedPropertiesWithoutUndo();
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.12f, 0.10f);
            EditorSceneManager.SaveScene(scene, SceneDir + GameConfig.BootScene + ".unity");
        }

        static void BuildMenuScene(string name, System.Type ui)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.12f, 0.10f);
            cam.cullingMask = 0;
            var go = new GameObject("UI");
            go.AddComponent<Bootstrap>();
            go.AddComponent(ui);
            EditorSceneManager.SaveScene(scene, SceneDir + name + ".unity");
        }

        static void BuildLevel(string name, bool night)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Bootstrap").AddComponent<Bootstrap>();

            var kitchen = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Map/Prefabs/Kitchen.prefab"));
            kitchen.name = "Kitchen";

            var lightGo = new GameObject("Sun");
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = night ? 0.5f : 0.75f;
            sun.intensity = night ? 0.7f : 1.0f;
            sun.color = night ? new Color(0.55f, 0.65f, 1f) : new Color(1f, 0.96f, 0.88f);
            lightGo.transform.rotation = Quaternion.Euler(night ? 60f : 50f, night ? 200f : 330f, 0f);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = night ? new Color(0.13f, 0.15f, 0.25f) : new Color(0.55f, 0.52f, 0.50f);
            RenderSettings.fog = false;
            new GameObject("ToonLighting").AddComponent<ToonSceneLighting>().shadeColor =
                night ? new Color(0.22f, 0.26f, 0.46f) : new Color(0.68f, 0.60f, 0.64f);

            if (night)
            {
                var fl = new GameObject("FridgeLight").AddComponent<Light>();
                fl.type = LightType.Point;
                fl.range = 12f;
                fl.intensity = 6f;
                fl.color = new Color(0.85f, 0.95f, 1f);
                fl.shadows = LightShadows.None;
                fl.transform.position = new Vector3(0f, 3f, 5.5f);
            }

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = night ? new Color(0.04f, 0.05f, 0.09f) : new Color(0.55f, 0.75f, 0.9f);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<CameraFollow>();
            camGo.transform.position = new Vector3(0, 12, -16);
            camGo.transform.LookAt(new Vector3(0, 1, 0));

            new GameObject("HUD").AddComponent<GameHUD>();
            EditorSceneManager.SaveScene(scene, SceneDir + name + ".unity");
        }

        static GameObject Save(GameObject go, string name)
        {
            var path = PrefabDir + name + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return g;
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = Prim(PrimitiveType.Cube, parent, name, pos, size, m);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return g;
        }

        static Material Mat(string name, Color c, bool unlit = false, bool transparent = false)
        {
            string path = MatDir + name + ".mat";
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "MouseGame/Toon");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            if (m.HasProperty("_OutlineFromTangent")) m.SetFloat("_OutlineFromTangent", 0f);
            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Ensure(string path)
        {
            path = path.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            Ensure(path.Substring(0, i));
            AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
        }
    }
}
