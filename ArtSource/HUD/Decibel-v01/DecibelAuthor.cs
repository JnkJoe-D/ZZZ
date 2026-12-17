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
public static class DecibelAuthor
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

    private const string Atlas = Art + "Decibel.png";
    [Serializable] private class Sheet { public int width, height; public Slice[] slices; }
    [Serializable] private class Slice { public string name; public int x, y, width, height; }

    private static void Import()
    {
        var path = Path.Combine(Environment.GetEnvironmentVariable("STATUS_OUT"), "..", "Decibel.json");
        var sheet = JsonUtility.FromJson<Sheet>(File.ReadAllText(path));
        var importer = (TextureImporter)AssetImporter.GetAtPath(Atlas);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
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
        importer.SaveAndReimport();
        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var provider = factory.GetSpriteEditorDataProviderFromObject(AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas));
        provider.InitSpriteEditorDataProvider();
        var old = provider.GetSpriteRects().ToDictionary(r => r.name);
        var slices = sheet.slices.Select(s =>
        {
            string key = s.name == "UPROAR" || s.name == "MAXIMUM" || s.name == "BLASTING" ? "Label_" + s.name : s.name;
            return new SpriteRect
            {
                name = key,
                spriteID = old.TryGetValue(key, out var saved) ? saved.spriteID : GUID.Generate(),
                rect = new Rect(s.x, sheet.height - s.y - s.height, s.width, s.height),
                alignment = SpriteAlignment.Center, pivot = Vector2.one * .5f
            };
        }).ToArray();
        provider.SetSpriteRects(slices);
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(
            slices.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)).ToArray());
        provider.Apply();
        importer.SaveAndReimport();
    }

    private static void Author(GameObject panel)
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Atlas).OfType<Sprite>().ToDictionary(s => s.name);
        if (sprites.Count != 27) throw new InvalidDataException("喧响切片缺失");
        var root = Place(panel.transform.Find("View/Content"), "DecibelReadout", 10, 142, 485, 100);
        var readout = root.GetComponent<DecibelReadout>() ?? root.gameObject.AddComponent<DecibelReadout>();
        var so = new SerializedObject(readout);
        void List(string field, params string[] names)
        {
            var a = so.FindProperty(field);
            a.arraySize = names.Length;
            for (int i = 0; i < names.Length; ++i) a.GetArrayElementAtIndex(i).objectReferenceValue = sprites[names[i]];
        }
        List("_numbers", Enumerable.Range(0,10).Select(i => i.ToString()).ToArray());
        List("_ranks","Uproar","Blasting","Maximum");
        List("_english","Label_UPROAR","Label_BLASTING","Label_MAXIMUM");
        so.FindProperty("_chain").objectReferenceValue = sprites["Chain"];
        so.FindProperty("_assist").objectReferenceValue = sprites["Assist"];
        so.FindProperty("_break").objectReferenceValue = sprites["Break"];
        so.FindProperty("_anomaly").objectReferenceValue = sprites["Anomaly"];
        so.ApplyModifiedPropertiesWithoutUndo();
        void Add(string name, string key, float x, float y, float w, float h, bool ink=false, bool visible=false, Color? color=null)
        {
            var rect = Place(root,name,x*.72f,y*.72f,w*.72f,h*.72f);
            var im = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
            im.sprite = sprites[key];
            im.color = color ?? Color.white;
            im.raycastTarget = false;
            if (ink && !im.GetComponent<DecibelInk>()) im.gameObject.AddComponent<DecibelInk>();
            im.gameObject.SetActive(visible);
        }
        Add("RankPlate","RankPlate",0,0,270,138);
        Add("PointsPlate","PointsPlate",235,0,438,96,visible:true);
        Add("LabelPlate","LabelPlate",218,88,240,50);
        Add("Rank","Uproar",13,12,243,113,true);
        for (int i=0; i<4; ++i) Add("Digit"+i,"0",249+65*i,13,85,70,true,true);
        Add("PTS","PTS",510,40,143,43,true,true);
        Add("Label","Label_UPROAR",228,96,158,28,true);
        Add("Times","Times",293,104,24,20,true);
        Add("Count","2",316,96,29,29,true);
        Add("Cutout","Star",102,48,33,33,color:Color.black);
        Add("Glow","Glow",510,-30,70,70,color:new Color(1,.85f,0,.72f));
        Add("Star","Star",524,-16,42,42,color:new Color(1,1,.25f));
        Add("Core","Star",531,-9,28,28);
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

    private static void Render(int count, bool swapped, int width, int pts, Game.GamePlay.DecibelFeedback feedback = Game.GamePlay.DecibelFeedback.None)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(width, Mathf.RoundToInt(width / 4f), 24, RenderTextureFormat.ARGB32);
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
                data.MaxDecibel = 3000; data.CurrentDecibel = i == 0 ? pts : new[] {2520,1560,450}[member];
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
            view.Decibel.ShowFeedback(feedback, 2);
            var obj = EditorUtility.CreateGameObjectWithHideFlags("HUD Camera", HideFlags.HideAndDontSave, typeof(Camera));
            SceneManager.MoveGameObjectToScene(obj,scene);
            var cam = obj.GetComponent<Camera>();
            cam.enabled = false;
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = 150;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(77, 106, 120, 255);
            cam.allowHDR = false;
            cam.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            cam.transform.position = root.TransformPoint(new Vector3(root.rect.xMin + 600, root.rect.yMax - 150, -100));
            cam.Render();
            RenderTexture.active = target;
            var tex = new Texture2D(width,target.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,width,target.height),0,0);
            tex.Apply();
            string file = "HUD-" + pts + "-" + feedback + "-" + width + ".png";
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
        Render(1,false,1200,340);
        Render(2,false,1200,1000);
        Render(3,false,1200,2000);
        Render(2,true,1200,3000);
        Render(2,false,1200,3000,Game.GamePlay.DecibelFeedback.Chain);
        Render(2,true,1200,149,Game.GamePlay.DecibelFeedback.Assist);
        Render(2,false,800,2015,Game.GamePlay.DecibelFeedback.Break);
        Render(2,true,800,1830,Game.GamePlay.DecibelFeedback.Anomaly);
        Debug.Log("DECIBEL_AUTHORED");
    }
}
