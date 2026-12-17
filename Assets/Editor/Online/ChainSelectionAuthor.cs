using System;
using System.IO;
using System.Linq;
using Game.App;
using Game.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Game.Editor.Online
{
    /// <summary>从静态素材生成选人预制体。头像由联机会话按角色配置填充。</summary>
    public static class ChainSelectionAuthor
    {
        private const string Content = "Assets/Content/";
        private const string Icons = Content + "Source/RawArtAssets/UI/Sprite/";
        private const string Art = Icons + "ChainAttack/";
        private const string Panel = Content + "Unity/Prefab/UI/PanelView/ChainAttack/ChainSelection.prefab";
        private const string Settings = Content + "Unity/Serializations/ScriptableObjects/Common/OnlinePartySettings.asset";

        [MenuItem("Tools/UI/重建连携选人界面")]
        public static void Build()
        {
            if (!Application.isBatchMode && File.Exists(Panel) &&
                !EditorUtility.DisplayDialog("重建连携选人", "将按脚本重新生成选人预制体，覆盖该面板内的手工布局。", "重建", "取消")) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Panel));
            AssetDatabase.Refresh();
            foreach (string file in Directory.GetFiles(Art, "*.png"))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                if (Path.GetFileName(file) == "Charge.png")
                {
                    importer.spritePixelsPerUnit = 200f;
                    importer.spriteBorder = new Vector4(14, 0, 14, 0);
                }
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                var options = new TextureImporterSettings();
                importer.ReadTextureSettings(options);
                options.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(options);
                importer.SaveAndReimport();
            }

            var root = new GameObject("ChainSelection", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            try
            {
                root.layer = LayerMask.NameToLayer("UI");
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 4000;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1152, 720);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                var view = root.AddComponent<ChainSelectionView>();
                view.Fade = root.AddComponent<CanvasGroup>();
                view.Fade.interactable = view.Fade.blocksRaycasts = false;
                view.SilhouetteShader = Load<Shader>(Content + "Unity/Shaders/ChainAttack/ChainSilhouette.shader");
                view.SwitchShader = Load<Shader>(Content + "Unity/Shaders/ChainAttack/ChainSwitch.shader");
                view.Word = Picture(root.transform, "Switch", "Switch", 0, 18, 1080, 210);
                view.Word.rectTransform.anchorMin = new Vector2(.03125f, .5f);
                view.Word.rectTransform.anchorMax = new Vector2(.96875f, .5f);
                view.Word.rectTransform.sizeDelta = new Vector2(0, 210);
                view.Word.rectTransform.anchoredPosition = new Vector2(0, 18);
                Picture(root.transform, "Track", "Track", 0, 126, 424, 18);
                view.Charge = Picture(root.transform, "Charge", "Charge", 0, 126, 420, 14);
                view.Charge.type = Image.Type.Sliced;
                Picture(root.transform, "ChainAttack", "Lettering", 0, 126, 288, 10);

                view.Portraits = new Image[2];
                view.Rings = new Image[2];
                view.Flashes = new Image[2];
                for (int i = 0; i < 2; i++)
                {
                    string side = i == 0 ? "Left" : "Right";
                    float x = i == 0 ? -253 : 253;
                    var disc = Picture(root.transform, side + "Crop", "Disc", x, 126, 61, 61);
                    disc.color = new Color(.09f, .07f, .08f);
                    disc.gameObject.AddComponent<Mask>();
                    view.Portraits[i] = Picture(disc.transform, side + "Portrait", null, 0, 30.5f, 61, 61);
                    view.Flashes[i] = Picture(disc.transform, side + "Flash", "Disc", 0, 30.5f, 61, 61);
                    view.Flashes[i].color = Color.clear;
                    view.Rings[i] = Picture(root.transform, side + "Ring", "Ring", x, 126, 72, 72);
                    Picture(root.transform, side + "Button", side, x, 77, 18, 20);
                }
                var sprites = AssetDatabase.LoadAllAssetsAtPath(Icons + "Icon/RoleStatus/Party/HealthDigits.png").OfType<Sprite>().ToArray();
                view.Digits = Enumerable.Range(0, 10).Select(n => sprites.Single(s => s.name == "Health_" + n)).ToArray();
                view.Places = new Image[6];
                for (int i = 0; i < 6; i++)
                {
                    var digit = Picture(root.transform, "Digit" + i, null, -51 + i * 18 + i / 2 * 8, 92, 20, 30);
                    digit.sprite = view.Digits[0];
                    digit.color = new Color(1f, 1f, 1f, .78f);
                    view.Places[i] = digit;
                }
                for (int i = 0; i < 2; i++)
                    Picture(root.transform, "Colon" + i, "Colon", -20 + i * 44, 92, 8, 30).color = view.Places[0].color;
                Picture(root.transform, "Cancel", "Cancel", 0, 54, 100, 20).color = new Color(1f, 1f, 1f, .65f);
                Picture(root.transform, "MiddleButton", "Middle", 0, 54, 18, 20);

                var settings = Load<OnlinePartySettings>(Settings);
                foreach (var entry in settings.Characters)
                    if (entry.ChainAttackAction && !entry.Role.UIConfig.RoleIconCircle)
                        throw new InvalidDataException("缺少候选头像 " + entry.CharacterDefinitionId);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, Panel);
                settings.ChainSelection = prefab.GetComponent<ChainSelectionView>();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssetIfDirty(settings);
                Debug.Log("已装配连携选人界面 " + Panel);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static T Load<T>(string path) where T : Object
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!value) throw new InvalidDataException(path);
            return value;
        }

        private static Image Picture(Transform parent, string name, string sprite, float x, float y, float w, float h)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Image));
            node.layer = parent.gameObject.layer;
            var image = node.GetComponent<Image>();
            image.raycastTarget = false;
            if (sprite != null) image.sprite = Load<Sprite>(Art + sprite + ".png");
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0f);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            return image;
        }
    }
}
