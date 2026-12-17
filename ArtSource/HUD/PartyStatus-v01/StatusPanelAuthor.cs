using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEditor.SceneManagement;
using Game.UI;

// 仅在现有隔离工程中执行。输出正式面板和独立预览，不操作正在编辑的场景。
public static class StatusPanelAuthor
{
    private const string Icons = "Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/";
    private const string Art = Icons + "RoleStatus/Party/";
    private const string Panels = "Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/";
    private const string Panel = Panels + "StatusPanel.prefab";
    private static readonly Vector2 Top = new Vector2(0, 1);

    private static Sprite SpriteAt(string file)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(file + ".png");
        return sprite ? sprite : throw new InvalidDataException(file);
    }

    private static void Import()
    {
        foreach (string png in Directory.GetFiles(Art, "*.png"))
        {
            string path = png.Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(path);
            if (name == "Decibel") continue; // 多精灵喧响图集由 DecibelAuthor 维护。
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spritePixelsPerUnit = 100;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.spriteImportMode = name == "HealthDigits" ? SpriteImportMode.Multiple : SpriteImportMode.Single;
            if (name == "PartyPlate") importer.spriteBorder = new Vector4(386, 0, 48, 0);
            if (name == "HealthDigits")
            {
                importer.SaveAndReimport();
                var factory = new SpriteDataProviderFactories();
                factory.Init();
                var provider = factory.GetSpriteEditorDataProviderFromObject(AssetDatabase.LoadAssetAtPath<Texture2D>(path));
                provider.InitSpriteEditorDataProvider();
                var existing = provider.GetSpriteRects().ToDictionary(r => r.name);
                var slices = Enumerable.Range(0,11).Select(i =>
                {
                    string key = "Health_" + (i == 10 ? "Slash" : i.ToString());
                    return new SpriteRect
                    {
                        name = key,
                        spriteID = existing.TryGetValue(key, out var old) ? old.spriteID : GUID.Generate(),
                        rect = new Rect(i % 6 * 48, i < 6 ? 64 : 0, 48, 64),
                        alignment = SpriteAlignment.Center,
                        pivot = Vector2.one * 0.5f
                    };
                }).ToArray();
                provider.SetSpriteRects(slices);
                provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(
                    slices.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)).ToArray());
                provider.Apply();
            }
            importer.SaveAndReimport();
        }
    }

    private static RectTransform Place(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = (RectTransform)parent.Find(name);
        if (!rect)
        {
            rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
        }
        rect.anchorMin = rect.anchorMax = rect.pivot = Top;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        rect.localScale = Vector3.one;
        return rect;
    }

    private static Image Pic(RectTransform rect, string sprite = null)
    {
        var im = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
        if (sprite != null)
        {
            im.sprite = SpriteAt(Art + sprite);
            im.color = Color.white;
            im.type = Image.Type.Simple;
        }
        im.raycastTarget = false;
        im.preserveAspect = false;
        return im;
    }

    private static void Author(GameObject go)
    {
        var content = Place(go.transform.Find("View"), "Content", 24, 30, 1156, 82);
        Pic(content, "PartyPlate").type = Image.Type.Sliced;
        var pause = Pic(Place(content, "Pause", 9, 9, 78, 64), "Pause");
        pause.raycastTarget = true;
        var btn = pause.GetComponent<Button>() ?? pause.gameObject.AddComponent<Button>();
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        btn.targetGraphic = pause;
        var colors = btn.colors;
        colors.highlightedColor = new Color(1.32f,1.32f,1.32f);
        colors.pressedColor = new Color(.68f,.68f,.68f);
        btn.colors = colors;
        var glyphs = AssetDatabase.LoadAllAssetsAtPath(Art+"HealthDigits.png").OfType<Sprite>()
            .OrderBy(s => s.name, StringComparer.Ordinal).ToArray();
        if (glyphs.Length != 11) throw new Exception("生命数字切片数错误");
        var serialized = new SerializedObject(go.GetComponent<StatusPanelView>());
        var field = serialized.FindProperty("_healthGlyphs");
        field.arraySize = glyphs.Length;
        for (int i=0;i<glyphs.Length;i++) field.GetArrayElementAtIndex(i).objectReferenceValue = glyphs[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();

        for (int i = 0; i < 3; i++)
        {
            bool front = i == 0;
            string suffix = "0" + (i + 1);
            string name = "Role" + suffix;
            string style = front ? "Front" : "Reserve";
            var slot = Place(content, name, front ? 0 : 680 + (i - 1)*238, 0, front ? 680 : 238, 82);
            var icon = Place(slot, name, front ? 74 : -19, 9, front ? 180 : 104, front ? 64 : 38);
            Pic(icon);
            var anchor = (RectTransform)icon.Find("MechanicAnchor");
            anchor.localScale = Vector3.one * (front ? 1f : 0.58f);
            anchor.anchoredPosition = front ? new Vector2(-16, -10) : new Vector2(-9, -10);
            float x = front ? 256 : 93;
            float w = front ? 408 : 128;
            float h = front ? 38 : 14;
            Pic(Place(slot,"HpBg" + suffix,x,9,w,h),style+"HealthTrack");
            var hp = Pic(Place(slot,"HpFill" + suffix,x,9,w,h),style+"Health");
            x = front ? 408 : 133;
            w = front ? 244 : 78;
            Pic(Place(slot,"SPBg" + suffix,x,31,w,16),style+"EnergyTrack");
            var energy = Pic(Place(slot,"SPFill" + suffix,x,31,w,16),style+"Energy");
            foreach (string marker in new[] {"SPPointGray","SPPoint"})
            {
                var point = Place(energy.transform,marker+suffix,w/3f,8,19,23);
                point.pivot = Vector2.one * .5f;
                Pic(point);
            }
            if (!front)
            {
                Pic(Place(slot,"DecibelBg"+suffix,82,31,46,16),"ReserveDecibelTrack");
                Pic(Place(slot,"DecibelFill"+suffix,82,31,46,16),"ReserveDecibel").material = hp.material;
                continue;
            }
            var readout = Place(slot,"HealthReadout",241,53,111,23);
            for(int j=0;j<21;j++)
            {
                var cell = Place(readout,"Glyph"+j.ToString("00"),0,0,15.3f,21.33f);
                cell.anchorMin = cell.anchorMax = new Vector2(0, .5f);
                cell.pivot = Vector2.one * .5f;
                var image = Pic(cell);
                image.enabled = false;
            }
        }
    }
    private static void Render(int count, bool swapped, int width)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(width, Mathf.RoundToInt(width / 7.5f), 24, RenderTextureFormat.ARGB32);
        var old = RenderTexture.active;
        try
        {
            var panel = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Panel), scene);
            panel.GetComponent<CanvasScaler>().enabled = false;
            var canvas = panel.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var root = (RectTransform)panel.transform;
            root.localScale = Vector3.one;
            root.sizeDelta = new Vector2(1920, 1080);
            var view = panel.GetComponent<StatusPanelView>();
            view.Model = new StatusPanelModel();
            view.OnInit();
            view.UpdateSlotsVisibility(0);
            if (view.Content.gameObject.activeSelf) throw new Exception("空队未隐藏");
            view.UpdateSlotsVisibility(count);
            if (view.Content.rectTransform.rect.width != 680 + 238*(count-1)) throw new Exception("底板宽度错误");
            for (int i = 0; i < 3; i++)
            {
                if (view.GetRoleSlot(i).activeSelf != (i < count)) throw new Exception("槽位错误");
                if (i >= count) continue;
                var data = view.Model.RoleData[i];
                int member = swapped && i < 2 ? 1-i : i;
                data.RoleIcon = SpriteAt(Icons + "RoleGeneral/IconRoleGeneral" + new[] {"21","29","13"}[member]);
                data.MaxHp = swapped || count == 1 ? 12000 : 9761;
                data.CurrentHp = i == 0 && swapped ? 10682 : count == 1 ? 3286 : data.MaxHp;
                data.EnergyPercent = new[] {.62f,.47f,.71f}[member];
                if (count == 1) data.EnergyPercent = .16f;
                data.EnergyThresholdPercent = 1f/3;
                data.MaxDecibel = 3000;
                data.CurrentDecibel = new[] {2520,1560,450}[member];
                view.UpdateRoleIcon(i);
                view.UpdateHp(i);
                view.UpdateEnergy(i);
                view.UpdateDecibel(i);
                if (member > 1) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Panels + (member == 0 ? "EllenFlashFreeze" : "QingYiVoltage") + ".prefab");
                var mechanic = UnityEngine.Object.Instantiate(prefab,view.GetRoleAnchor(i),false).GetComponent<BaseMechanicView>();
                mechanic.OnInit();
                if (mechanic is QingYiVoltageView qi) qi.Preview(swapped ? .83f : .62f, 1, -10);
                if (mechanic is EllenFlashFreezeView el) el.PreviewGain(i, 4, 4, 1);
            }
            var obj = EditorUtility.CreateGameObjectWithHideFlags("HUD Camera", HideFlags.HideAndDontSave, typeof(Camera));
            SceneManager.MoveGameObjectToScene(obj,scene);
            var cam = obj.GetComponent<Camera>();
            cam.enabled = false;
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = 80;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(77, 106, 120, 255);
            cam.allowHDR = false;
            cam.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            cam.transform.position = root.TransformPoint(new Vector3(root.rect.xMin + 600, root.rect.yMax - 80, -100));
            cam.Render();
            RenderTexture.active = target;
            var tex = new Texture2D(width,target.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,width,target.height),0,0);
            tex.Apply();
            string file = "Party-" + count + (swapped ? "-swap" : "") + "-" + width + ".png";
            File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("STATUS_OUT"),file),tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            Debug.Log("StatusPanel preview " + file);
        }
        finally
        {
            RenderTexture.active = old;
            UnityEngine.Object.DestroyImmediate(target);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    public static void Run()
    {
        Import();
        var panel = PrefabUtility.LoadPrefabContents(Panel);
        try
        {
            Author(panel);
            PrefabUtility.SaveAsPrefabAsset(panel,Panel,out bool saved);
            if (!saved) throw new Exception("面板保存失败");
        }
        finally { PrefabUtility.UnloadPrefabContents(panel); }
        AssetDatabase.SaveAssets();
        for (int i=1; i<=3; i++) Render(i,false,1200);
        Render(2,true,1200);
        Render(3,false,800);
        Debug.Log("STATUS_PANEL_AUTHORED");
    }
}

