#if UNITY_EDITOR
using System;
using System.IO;
using Game.App;
using Game.GamePlay.Online;
using Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 仅供隔离工程导入并生成同帧多段样张，临时置于 Online UI 同一程序集。
public static class DamageNumberAuthor
{
    private const string Settings = "Assets/Content/Unity/Serializations/ScriptableObjects/Common/OnlinePartySettings.asset";

    private static void RenderGauge(Scene scene, Camera camera, RenderTexture target, DamageNumberAtlas atlas)
    {
        var host = new GameObject("World Gauge Preview");
        SceneManager.MoveGameObjectToScene(host, scene);
        var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Content/Unity/Fonts/NotoSansSC-Regular SDF.asset");
        if (!font || !font.HasCharacter('物')) throw new InvalidDataException("缺少物理字形");
        var gauge = OnlineEnemyGauge.Create(host.transform, font);
        gauge.AttachBuildup(atlas);
        var label = gauge.GetComponentInChildren<EnemyBuildupReadout>(true);
        var physical = label.GetComponentInChildren<TMPro.TMP_Text>(true);
        // 正式浮标依赖 URP 的附加相机数据注册专用遮挡通道。
        camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        camera.orthographicSize = 1.35f;
        camera.backgroundColor = new Color32(52,70,87,255);
        var sheet = new Texture2D(680, 400, TextureFormat.RGB24, false);
        try
        {
            void Frame(int index, int element, float ice, float electric, int active, int vertices)
            {
                gauge.Present(camera, new Vector3(-.79f, -.26f, 0), 0, .82f, .47f, false, true,
                    ice, electric, active, (cfg.ZZZ.ElementType)element);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                if (element == 0)
                {
                    if (label.gameObject.activeSelf) throw new InvalidDataException("无命中时仍有读数");
                    return;
                }
                var mesh = label.canvasRenderer.GetMesh();
                if (!mesh || mesh.vertexCount != vertices || physical.gameObject.activeSelf != (element == 1))
                    throw new InvalidDataException($"属性读数错误 {element}，顶点 {mesh?.vertexCount}");
                if (index >= 0)
                {
                    RenderTexture.active = target;
                    sheet.ReadPixels(new Rect(770, 490, 680, 100), 0, (3-index)*100);
                }
            }
            Frame(-1, 0, 0, 0, 0, 0);
            Frame(-1, 1, 0, 0, 0, 4);
            Frame(0, 4, .36f, .11f, 0, 12);
            Frame(1, 3, 0, .11f, 3, 16);
            Frame(2, 3, .18f, .11f, 3, 12);
            Frame(3, 1, .18f, .11f, 3, 4);
            Frame(-1, 4, 0, .999f, 0, 12);
            Frame(-1, 4, 0, 1, 0, 16);
            Frame(-1, 0, 0, 0, 0, 0);
            sheet.Apply();
            // 网格存在不代表相机实际绘制了专用层。四行右端都应有亮色字形。
            var pixels = sheet.GetPixels32();
            for (int row = 0; row < 4; row++)
            {
                int bright = 0;
                for (int y = row * 100 + 24; y < row * 100 + 76; y++)
                for (int x = 430; x < 550; x++)
                {
                    var pixel = pixels[y * sheet.width + x];
                    if (pixel.r > 160 || pixel.b > 160) bright++;
                }
                if (bright < 120) throw new InvalidDataException($"第 {4-row} 行异常读数未渲染");
            }
            File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("DAMAGE_OUT"), "Gauge.png"),sheet.EncodeToPNG());
            Debug.Log("DAMAGE_GAUGE_OK");
        }
        finally
        {
            Object.DestroyImmediate(sheet);
            Object.DestroyImmediate(host);
        }
    }

    public static void Run()
    {
        var settings = AssetDatabase.LoadAssetAtPath<OnlinePartySettings>(Settings);
        if (!settings.DamageAtlas || !settings.DamageMetrics) throw new InvalidDataException("跳字引用丢失");
        var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(settings.DamageAtlas));
        importer.textureType = TextureImporterType.Default;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();

        var scene = EditorSceneManager.NewPreviewScene();
        var old = RenderTexture.active;
        var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
        var sheet = new Texture2D(960, 600, TextureFormat.RGB24, false);
        try
        {
            var root = new GameObject("Damage Preview", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(root, scene);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(1920, 1080);
            var cameraObject = new GameObject("Preview Camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = true;
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.allowHDR = false;
            camera.orthographic = true;
            camera.orthographicSize = 540;
            camera.transform.position = new Vector3(0,0,-100);
            camera.targetTexture = target;
            canvas.worldCamera = camera;
            var layer = DamageNumberGraphic.Create(rect, settings.DamageAtlas, settings.DamageMetrics);
            if (!layer) throw new InvalidDataException("跳字载入失败");

            // 入场修订 5，致死段先到，6 重发，随后 7 补齐；旧目标不能产生第四组。
            var enemy = new OnlineCombatTarget(99, 0, 0, 0, 1, 1, 537, 537, 5);
            int count = 0;
            void Feed(long id, ulong revision, float hp)
            {
                var hit = new OnlineCombatHit(1,1,1,"preview",id,1,179,hp,revision,1,0);
                if (!enemy.Apply(hit)) return;
                layer.Show(Vector3.zero, hit.Damage, true, 0f);
                count++;
            }
            Feed(99,5,537);
            Feed(99,8,0);
            Feed(99,6,358);
            Feed(99,6,358);
            Feed(99,7,179);
            Feed(98,9,0);
            if (count != 3 || enemy.Hp != 0) throw new InvalidDataException("样例的逐段结果不符");
            int index = 0;
            foreach (float time in new[] { .04f,.13f,.21f,.42f,.675f,.80f })
            {
                camera.backgroundColor = index % 2 == 0 ? new Color32(47,69,83,255) : new Color32(38,56,69,255);
                layer.Present(camera,time,true);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                sheet.ReadPixels(new Rect(800,430,320,300),index%3*320,(1-index/3)*300);
                int vertices = layer.canvasRenderer.GetMesh()?.vertexCount ?? 0;
                Debug.Log($"DAMAGE_FRAME {time} vertices={vertices}");
                if ((index == 3 && vertices != 72) || (index == 5 && vertices != 0))
                    throw new InvalidDataException("跳字数量或回收错误");
                index++;
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("DAMAGE_OUT"),"Stages.png"),sheet.EncodeToPNG());
            // 额外采样远端开关、屏外、队列满载、遮挡层隐藏后的复用。
            int Vertices(float time, bool remote = true)
            {
                layer.Present(camera, time, remote);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                return layer.canvasRenderer.GetMesh()?.vertexCount ?? 0;
            }
            layer.Show(Vector3.zero, 179, false, 1f);
            layer.Show(Vector3.zero, 179, true, 1f);
            layer.Show(new Vector3(2000,0,0), 179, true, 1f);
            layer.Show(new Vector3(0,0,-200), 179, true, 1f);
            if (Vertices(1.4f) != 48 || Vertices(1.4f, false) != 24)
                throw new InvalidDataException("远端或屏外过滤错误");
            layer.Clear();
            for (int i=0;i<25;i++) layer.Show(Vector3.zero, 179, true, 2f);
            if (Vertices(2.4f) != 24*24) throw new InvalidDataException("池上限错误");
            for (int i = 0; i < 24; i++)
            {
                var offset = DamageNumberGraphic.BubbleOffset(i, .4f);
                if (Mathf.Abs(offset.x) > 90 || offset.y < -60 || offset.y > 125)
                    throw new InvalidDataException("飘字超出范围");
                for (int j = 0; j < i; j++)
                    if ((offset - DamageNumberGraphic.BubbleOffset(j, .4f)).sqrMagnitude < 1)
                        throw new InvalidDataException("同帧字组重合");
            }
            Debug.Log("DAMAGE_BUBBLE_OK");
            layer.gameObject.SetActive(false);
            layer.gameObject.SetActive(true);
            layer.Show(Vector3.zero, 7, true, 3f);
            if (Vertices(3.4f) != 8) throw new InvalidDataException("回收后有残留");
            Debug.Log("DAMAGE_FILTER_POOL_OK");
            layer.Clear();
            layer.Show(Vector3.zero, 535, true, 4f, cfg.ZZZ.ElementType.Physical, true);
            layer.Show(Vector3.zero, 131, true, 4f, cfg.ZZZ.ElementType.Electric, true);
            layer.Show(Vector3.zero, 120, true, 4f, cfg.ZZZ.ElementType.Ice);
            if (Vertices(4.4f) != (5 + 5 + 3) * 8) throw new InvalidDataException("属性或暴击标点数量不符");
            Debug.Log("DAMAGE_CRIT_GLYPHS_OK");
            layer.Clear();
            layer.Show(Vector3.zero, 607, true, 4f, cfg.ZZZ.ElementType.Ice, false, DamageTitle.Freeze);
            layer.Show(Vector3.zero, 3036, true, 4f, cfg.ZZZ.ElementType.Ice, false, DamageTitle.Shatter);
            layer.Show(Vector3.zero, 911, true, 4f, cfg.ZZZ.ElementType.Electric, true, DamageTitle.Shock);
            layer.Show(Vector3.zero, 4125, true, 4f, cfg.ZZZ.ElementType.Electric, false, DamageTitle.Disorder);
            if (Vertices(4.4f) != (3 + 4 + 5 + 4 + 4) * 8 || Vertices(4.9f) != 0)
                throw new InvalidDataException("异常标题、独立暴击标点或回收错误");
            Debug.Log("DAMAGE_ANOMALY_TITLES_OK");
            string fixtures = Environment.GetEnvironmentVariable("ZZZ_DAMAGE_FIXTURES");
            if (!string.IsNullOrEmpty(fixtures))
            {
                // 回放服务端的逐击消息，绕过网络传输，经过正式数据包解析和角色属性映射。
                var endpoint = new OnlineWorldEndpoint("127.0.0.1", 1, "", 20, 40, 1200,
                    OnlineWorldCompatibility.ForParty(settings.Catalog));
                using var handler = new WorldNetHandler(endpoint);
                var receive = typeof(WorldNetHandler).GetMethod("Receive",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var colors = new Texture2D(660, 200, TextureFormat.RGB24, false);
                int delivered = 0;
                OnlineCombatHit hit = default;
                handler.CombatHit += message => { hit = message; delivered++; };
                try
                {
                    int[] elements = { 1, 4, 3 };
                    for (int i = 0; i < elements.Length; i++)
                    {
                        int element = elements[i];
                        var body = File.ReadAllBytes(Path.Combine(fixtures, $"element-{element}.bin"));
                        var packet = Game.Framework.PacketCodec.Encode((ushort)Game.Online.Protocol.MessageId.WorldCombatHit, 0, body);
                        receive.Invoke(handler, new object[] { new ArraySegment<byte>(packet), true });
                        if (delivered != i + 1 || (int)hit.DamageElement != element || !hit.Critical ||
                            hit.Damage != 911 || hit.RemainingHp != 89 || hit.SourceRoleId != (element == 4 ? 2 : 1))
                            throw new InvalidDataException("逐击消息回放不符");
                        for (int row = 0; row < 2; row++)
                        {
                            // 上排仅作同值普通字样对照，下排使用服务端的暴击标记。
                            layer.Clear();
                            layer.Show(Vector3.zero, hit.Damage, true, 5f, hit.DamageElement, row == 1 && hit.Critical);
                            camera.backgroundColor = (i + row) % 2 == 0 ? new Color32(47,69,83,255) : new Color32(38,56,69,255);
                            if (Vertices(5.4f) != (row == 1 ? 40 : 24)) throw new InvalidDataException("数字数量不符");
                            var mesh = layer.canvasRenderer.GetMesh();
                            var c = mesh.colors32;
                            if (element == 3 && (!c[c.Length - 4].Equals(new Color32(159,221,255,255)) ||
                                !c[c.Length - 3].Equals(new Color32(245,253,255,255))))
                                throw new InvalidDataException("冰伤渐变不符");
                            RenderTexture.active = target;
                            colors.ReadPixels(new Rect(850 + Mathf.RoundToInt(mesh.bounds.center.x),490 + Mathf.RoundToInt(mesh.bounds.center.y),220,100),
                                i * 220, (1 - row) * 100);
                        }
                    }
                    colors.Apply();
                    File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("DAMAGE_OUT"), "Elements.png"),
                        colors.EncodeToPNG());
                    Debug.Log("DAMAGE_PROTOCOL_COLORS_OK");
                    var clock = Game.Online.Protocol.WorldEnemyClock.Parser.ParseFrom(
                        File.ReadAllBytes(Path.Combine(fixtures, "frozen-clock.bin")));
                    if (!clock.Frozen || clock.ActiveAnomaly != 3 || clock.LastDamageElement != 3 || clock.IceBuildup != 0)
                        throw new InvalidDataException("冻结快照读数不符");
                    foreach (string name in new[] { "freeze", "shatter" })
                    {
                        var packet = Game.Framework.PacketCodec.Encode((ushort)Game.Online.Protocol.MessageId.WorldCombatHit,
                            0, File.ReadAllBytes(Path.Combine(fixtures, name + ".bin")));
                        int before = delivered;
                        receive.Invoke(handler, new object[] { new ArraySegment<byte>(packet), true });
                        bool shatter = name == "shatter";
                        if (delivered != before + 1 || (int)hit.DamageElement != 3 || hit.AppliedAnomaly == shatter ||
                            hit.Damage != (shatter ? 393 : 607) ||
                            (hit.AnomalyKind == Game.Online.Protocol.AnomalyDamageKind.Shatter) != shatter)
                            throw new InvalidDataException("冻结或碎冰事件回放不符");
                    }
                    Debug.Log("DAMAGE_PROTOCOL_ANOMALY_OK");
                }
                finally { Object.DestroyImmediate(colors); }
            }
            layer.Clear();
            RenderGauge(scene, camera, target, layer.Atlas);
            camera.targetTexture = null;
            Debug.Log("DAMAGE_AUTHORED");
        }
        finally
        {
            RenderTexture.active = old;
            Object.DestroyImmediate(sheet);
            Object.DestroyImmediate(target);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
#endif
