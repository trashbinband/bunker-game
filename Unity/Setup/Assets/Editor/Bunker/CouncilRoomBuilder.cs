using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bunker.DebugTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Bunker.EditorTools
{
    /// <summary>
    /// Собирает черновую сцену «зал совета» из моделей пакета com.bunker.art (папка Art/ репозитория).
    /// Меню: Bunker → Scene → Build Council Room. Из MCP/кода: CouncilRoomBuilder.Build(true).
    /// Оси: X — вдоль стола, Z — поперёк, Y — вверх. Во главе стола (−X) сидит камера, напротив (+X) — гермодверь.
    /// </summary>
    public static class CouncilRoomBuilder
    {
        public const string ScenePath = "Assets/Scenes/CouncilRoom.unity";
        const string ArtRoot = "Packages/com.bunker.art";
        const string MaterialDir = "Assets/Art/Materials";

        // размеры комнаты (как в Tools/Blender/gen_table_chairs.py: X −3.4…4.4, ширина 6, высота 3)
        const float RoomX0 = -3.4f, RoomX1 = 4.4f, RoomHalfZ = 3f, RoomH = 3f;
        const float TableLength = 3.2f, TableWidth = 1.1f;
        const float SideChairOffset = 0.85f;   // от оси стола до центра стула
        const float EndChairX = 1.95f;
        const float SeatedEyeHeight = 1.18f;

        [MenuItem("Bunker/Scene/Build Council Room")]
        static void BuildMenu()
        {
            bool overwrite = true;
            if (File.Exists(ScenePath) && !Application.isBatchMode)
                overwrite = EditorUtility.DisplayDialog("Council Room",
                    $"{ScenePath} уже существует. Пересобрать сцену заново (ручные правки пропадут)?", "Пересобрать", "Отмена");
            if (overwrite) Build(true);
        }

        public static bool Build(bool overwrite)
        {
            if (File.Exists(ScenePath) && !overwrite) { Debug.LogWarning($"[CouncilRoom] {ScenePath} уже есть"); return false; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            var table = LoadModel("Table_Planks");
            var chairs = new[] { LoadModel("Chair_Wood"), LoadModel("Chair_Metal"), LoadModel("Chair_Metal_Painted") };
            if (table == null || chairs.Any(c => c == null)) return false;

            var mTable = TexturedMaterial("M_Table_Planks", "Table_Planks_Albedo");
            var mChairs = new[]
            {
                TexturedMaterial("M_Chair_Wood", "Chair_Wood_Albedo"),
                TexturedMaterial("M_Chair_Metal", "Chair_Metal_Albedo"),
                TexturedMaterial("M_Chair_Metal_Painted", "Chair_Metal_Painted_Albedo"),
            };

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- комната ---
            var room = new GameObject("Room").transform;
            var concrete = ColorMaterial("M_Concrete_Floor", "#4a4641", 0.08f);
            var wall = ColorMaterial("M_Concrete_Wall", "#6e6a62", 0.05f);
            var ceiling = ColorMaterial("M_Concrete_Ceiling", "#5e5a52", 0.05f);
            var green = ColorMaterial("M_Wall_Green", "#4c6a57", 0.12f);
            float cx = (RoomX0 + RoomX1) / 2, lx = RoomX1 - RoomX0;
            Box("Floor", room, new Vector3(cx, -0.05f, 0), new Vector3(lx, 0.1f, RoomHalfZ * 2), concrete);
            Box("Ceiling", room, new Vector3(cx, RoomH + 0.05f, 0), new Vector3(lx, 0.1f, RoomHalfZ * 2), ceiling);
            foreach (int s in new[] { -1, 1 })
            {
                Box("Wall", room, new Vector3(cx, RoomH / 2, s * (RoomHalfZ + 0.1f)), new Vector3(lx, RoomH, 0.2f), wall);
                Box("WallGreen", room, new Vector3(cx, 0.625f, s * (RoomHalfZ - 0.02f)), new Vector3(lx, 1.25f, 0.04f), green);
            }
            Box("WallEnd", room, new Vector3(RoomX0 - 0.1f, RoomH / 2, 0), new Vector3(0.2f, RoomH, RoomHalfZ * 2), wall);
            Box("WallEndGreen", room, new Vector3(RoomX0 + 0.02f, 0.625f, 0), new Vector3(0.04f, 1.25f, RoomHalfZ * 2), green);
            Box("WallDoor", room, new Vector3(RoomX1 + 0.1f, RoomH / 2, 0), new Vector3(0.2f, RoomH, RoomHalfZ * 2), wall);
            // заглушка гермодвери, пока нет модели
            var doorMat = ColorMaterial("M_Door_Placeholder", "#5c6460", 0.3f, 0.6f);
            var door = Primitive(PrimitiveType.Cylinder, "HatchDoor_Placeholder", room,
                new Vector3(RoomX1 - 0.02f, 1.15f, 0), new Vector3(1.6f, 0.04f, 1.6f), doorMat);
            door.transform.rotation = Quaternion.Euler(0, 0, 90);

            // --- стол ---
            var furniture = new GameObject("Furniture").transform;
            var tableGo = Place(table, furniture, Vector3.zero, 0, mTable);
            AlignLongAxisToX(tableGo);
            var tb = GetBounds(tableGo);
            if (Mathf.Abs(tb.size.x - TableLength) > 0.15f || Mathf.Abs(tb.size.z - TableWidth) > 0.15f)
                Debug.LogWarning($"[CouncilRoom] Стол {tb.size.x:F2}×{tb.size.z:F2} м, ожидалось {TableLength}×{TableWidth} — проверьте масштаб импорта FBX.");

            // --- 10 стульев, спинками от стола ---
            var rnd = new System.Random(7);   // детерминированный разброс, чтобы пересборка давала ту же сцену
            var seats = new List<(Vector3 pos, Vector3 away)>();
            foreach (float x in new[] { -1.2f, -0.4f, 0.4f, 1.2f })
            {
                seats.Add((new Vector3(x, 0, -SideChairOffset), Vector3.back));
                seats.Add((new Vector3(x, 0, SideChairOffset), Vector3.forward));
            }
            seats.Insert(0, (new Vector3(-EndChairX, 0, 0), Vector3.left));   // место 0 — во главе стола, там камера
            seats.Add((new Vector3(EndChairX, 0, 0), Vector3.right));
            var seatsRoot = new GameObject("Seats").transform;
            seatsRoot.SetParent(furniture, false);
            for (int i = 0; i < seats.Count; i++)
            {
                int kind = i % chairs.Length;
                var (pos, away) = seats[i];
                pos += new Vector3((float)(rnd.NextDouble() - 0.5) * 0.08f, 0, (float)(rnd.NextDouble() - 0.5) * 0.06f);
                var chair = Place(chairs[kind], seatsRoot, pos, 0, mChairs[kind]);
                chair.name = $"Seat_{i:00}_{chairs[kind].name}";
                Vector3 back = LocalBackDirection(chairs[kind]);
                float yaw = Vector3.SignedAngle(back, away, Vector3.up) + (float)(rnd.NextDouble() - 0.5) * 12f;
                chair.transform.rotation = Quaternion.Euler(0, yaw, 0);
            }

            // --- свет ---
            var lighting = new GameObject("Lighting").transform;
            var lampShadeMat = ColorMaterial("M_Lamp_Shade", "#3f4a40", 0.35f, 0.2f);
            var bulbMat = ColorMaterial("M_Lamp_Bulb", "#ffb35a", 0.5f);
            bulbMat.EnableKeyword("_EMISSION");
            bulbMat.SetColor("_EmissionColor", new Color(1f, 0.6f, 0.25f) * 6f);
            bulbMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(bulbMat);
            var lamp = new GameObject("HangingLamp").transform;
            lamp.SetParent(lighting, false);
            Primitive(PrimitiveType.Cylinder, "Cord", lamp, new Vector3(0, 2.62f, 0), new Vector3(0.012f, 0.38f, 0.012f), lampShadeMat);
            Primitive(PrimitiveType.Cylinder, "Shade", lamp, new Vector3(0, 2.2f, 0), new Vector3(0.6f, 0.04f, 0.6f), lampShadeMat);
            Primitive(PrimitiveType.Sphere, "Bulb", lamp, new Vector3(0, 2.12f, 0), Vector3.one * 0.11f, bulbMat);

            var warm = new GameObject("Lamp_Amber").AddComponent<Light>();
            warm.transform.SetParent(lamp, false);
            warm.transform.localPosition = new Vector3(0, 2.0f, 0);
            warm.transform.rotation = Quaternion.Euler(90, 0, 0);
            warm.type = LightType.Spot;
            warm.spotAngle = 140; warm.innerSpotAngle = 70;
            warm.range = 7; warm.intensity = 6f;
            warm.color = new Color(1f, 0.66f, 0.34f);
            warm.shadows = LightShadows.Soft;

            var warmBounce = new GameObject("Lamp_Amber_Bounce").AddComponent<Light>();
            warmBounce.transform.SetParent(lamp, false);
            warmBounce.transform.localPosition = new Vector3(0, 2.05f, 0);
            warmBounce.type = LightType.Point;
            warmBounce.range = 5.5f; warmBounce.intensity = 0.8f;
            warmBounce.color = new Color(1f, 0.6f, 0.3f);
            warmBounce.shadows = LightShadows.None;

            var fill = new GameObject("Fill_Cold").AddComponent<Light>();
            fill.transform.SetParent(lighting, false);
            fill.transform.rotation = Quaternion.Euler(35, -60, 0);
            fill.type = LightType.Directional;
            fill.intensity = 0.12f;
            fill.color = new Color(0.55f, 0.66f, 0.85f);
            fill.shadows = LightShadows.None;   // иначе потолок и стены закроют его целиком

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.08f, 0.1f);
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.04f;
            RenderSettings.fogColor = new Color(0.05f, 0.05f, 0.06f);

            // --- камера во главе стола ---
            var head = seats[0].pos;
            var camGo = new GameObject("PlayerCamera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 60;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(head.x + 0.05f, SeatedEyeHeight, head.z);
            camGo.transform.rotation = Quaternion.Euler(14, 90, 0);   // смотрит вдоль стола на +X, чуть вниз

            // --- проверка ядра ---
            new GameObject("MatchDebug").AddComponent<MatchDebug>();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CouncilRoom] Сцена собрана: {ScenePath} (стол {tb.size.x:F2}×{tb.size.z:F2} м, {seats.Count} стульев)");
            return true;
        }

        // ---------- помощники ----------

        static GameObject LoadModel(string name)
        {
            string path = $"{ArtRoot}/Models/{name}.fbx";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) Debug.LogError($"[CouncilRoom] Не найдена модель {path}. Подключён ли пакет com.bunker.art в manifest.json?");
            return go;
        }

        static Shader LitShader() =>
            Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        static Material GetOrCreateMaterial(string name)
        {
            Directory.CreateDirectory(MaterialDir);
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(LitShader()) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            return m;
        }

        static Material TexturedMaterial(string name, string texture)
        {
            var m = GetOrCreateMaterial(name);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtRoot}/Textures/{texture}.png");
            if (tex == null) Debug.LogWarning($"[CouncilRoom] Нет текстуры {texture}.png — материал {name} без текстуры");
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material ColorMaterial(string name, string hex, float smoothness, float metallic = 0)
        {
            var m = GetOrCreateMaterial(name);
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw, Material mat)
        {
            // Обёртка: свой поворот/масштаб корня FBX (оси экспорта) не трогаем, двигаем только обёртку.
            var holder = new GameObject(prefab.name).transform;
            holder.SetParent(parent, false);
            holder.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
            return holder.gameObject;
        }

        static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static void Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, pos, size, mat);
            go.isStatic = true;
        }

        static Bounds GetBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Длинная сторона стола — вдоль X (на случай, если модель экспортирована поперёк).</summary>
        static void AlignLongAxisToX(GameObject go)
        {
            var b = GetBounds(go);
            if (b.size.z > b.size.x) go.transform.rotation = Quaternion.Euler(0, 90, 0) * go.transform.rotation;
        }

        /// <summary>
        /// Куда смотрит спинка стула в координатах обёртки: центр вершин верхней четверти по высоте
        /// (там только спинка) относительно центра стула. Не зависит от осей экспорта FBX.
        /// </summary>
        static Vector3 LocalBackDirection(GameObject prefab)
        {
            var pts = new List<Vector3>();
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                // у ассета корень без родителя: localToWorld = координаты обёртки в Place()
                var toRoot = mf.transform.localToWorldMatrix;
                pts.AddRange(mesh.vertices.Select(v => toRoot.MultiplyPoint3x4(v)));
            }
            if (pts.Count == 0) return Vector3.forward;
            float minY = pts.Min(p => p.y), maxY = pts.Max(p => p.y);
            float cut = Mathf.Lerp(minY, maxY, 0.75f);
            var all = new Vector3(pts.Average(p => p.x), 0, pts.Average(p => p.z));
            var top = pts.Where(p => p.y >= cut).ToList();
            var topC = new Vector3(top.Average(p => p.x), 0, top.Average(p => p.z));
            var dir = topC - all;
            if (dir.sqrMagnitude < 1e-6f) return Vector3.forward;
            // спинка всегда вдоль одной из осей модели — прилипаем к ближайшей
            return Mathf.Abs(dir.x) > Mathf.Abs(dir.z)
                ? new Vector3(Mathf.Sign(dir.x), 0, 0)
                : new Vector3(0, 0, Mathf.Sign(dir.z));
        }

        static void AddToBuildSettings(string path)
        {
            var list = EditorBuildSettings.scenes.ToList();
            if (list.Any(s => s.path == path)) return;
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
