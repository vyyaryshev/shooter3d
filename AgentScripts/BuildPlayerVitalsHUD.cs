using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public static class BuildPlayerVitalsHUD
{
    private const string Folder = "Assets/Resources/UI";
    private const string PrefabPath = Folder + "/PlayerVitalsHUD.prefab";
    private static readonly Color Panel = new Color32(17, 22, 30, 245);
    private static readonly Color Edge = new Color32(53, 64, 80, 255);
    private static readonly Color Red = new Color32(235, 78, 91, 255);
    private static readonly Color Muted = new Color32(154, 167, 183, 255);
    private static TMP_FontAsset font;
    private static Sprite sprite;

    public static string Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Build the player HUD outside Play Mode.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "UI");
        font = Font();
        sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        if (sprite == null) throw new Exception("Missing built-in uGUI sprite.");
        Scene original = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var root = new GameObject("PlayerVitalsHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.GetComponent<Canvas>().sortingOrder = 80;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var hud = root.AddComponent<PlayerVitalsHUD>();
            RectTransform card = Rect("VitalsCard", root.transform, new Vector2(40, 40), new Vector2(396, 128));
            Image("Shadow", card, new Vector2(0, -5), new Vector2(396, 128), new Color(0,0,0,.5f));
            Image("Border", card, Vector2.zero, new Vector2(396, 128), Edge);
            Image("Surface", card, new Vector2(1,1), new Vector2(394,126), Panel);
            var accent = Image("Accent", card, new Vector2(0,20), new Vector2(3,88), Red);
            Image("IconSurface", card, new Vector2(20,65), new Vector2(42,42), new Color32(58,28,38,255));
            Image("CrossHorizontal", card, new Vector2(30,84), new Vector2(22,4), Red);
            Image("CrossVertical", card, new Vector2(39,75), new Vector2(4,22), Red);
            Label("Caption", card, new Vector2(76,91), new Vector2(130,22), "СОСТОЯНИЕ", 14, Muted);
            Label("Title", card, new Vector2(76,65), new Vector2(145,26), "ЗДОРОВЬЕ", 20, Color.white, FontStyles.Bold);
            var amount = Label("Amount", card, new Vector2(212,67), new Vector2(162,38), "1000 / 1000", 30, Color.white, FontStyles.Bold, TextAlignmentOptions.Right);
            Image("Track", card, new Vector2(22,38), new Vector2(352,14), new Color32(5,8,13,255));
            var trail = Image("DamageTrail", card, new Vector2(22,38), new Vector2(352,14), new Color32(255,176,100,255));
            var fill = Image("HealthFill", card, new Vector2(22,38), new Vector2(352,14), Red);
            foreach (var image in new[]{trail,fill}) { image.type = UnityEngine.UI.Image.Type.Filled; image.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal; image.fillOrigin = 0; }
            for (int i=1;i<10;i++) Image("Tick"+i,card,new Vector2(22+352*i/10f,38),new Vector2(2,14),new Color(0,0,0,.22f));
            var status = Label("Status", card, new Vector2(22,12), new Vector2(250,22), "СТАБИЛЬНО", 14, Muted);
            Label("SystemMark",card,new Vector2(288,12),new Vector2(86,22),"VITAL / 01",14,new Color32(117,131,150,255),FontStyles.Normal,TextAlignmentOptions.Right);

            RectTransform death = Rect("DeathOverlay", root.transform, Vector2.zero, Vector2.zero);
            Stretch(death);
            var group = death.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; group.interactable = group.blocksRaycasts = false;
            var dim = Image("Dim",death,Vector2.zero,Vector2.zero,new Color(0.015f,.02f,.03f,.88f)); Stretch(dim.rectTransform);
            var content = Rect("DeathContent",death,Vector2.zero,new Vector2(760,380));
            content.anchorMin=content.anchorMax=content.pivot=new Vector2(.5f,.5f);
            Label("DeathCaption",content,new Vector2(0,308),new Vector2(760,28),"СИГНАЛ ПОТЕРЯН",18,Red,FontStyles.Bold,TextAlignmentOptions.Center);
            Label("DeathTitle",content,new Vector2(0,224),new Vector2(760,80),"ВЫ ПОГИБЛИ",64,Color.white,FontStyles.Bold,TextAlignmentOptions.Center);
            Image("DeathRule",content,new Vector2(310,200),new Vector2(140,3),Red);
            Label("DeathDescription",content,new Vector2(0,144),new Vector2(760,36),"Здоровье исчерпано",22,Muted,FontStyles.Normal,TextAlignmentOptions.Center);
            var buttonImage=Image("RestartButton",content,new Vector2(220,56),new Vector2(320,58),new Color32(95,32,45,255));
            buttonImage.raycastTarget=true;var button=buttonImage.gameObject.AddComponent<Button>();button.targetGraphic=buttonImage;
            ColorBlock colors=button.colors;colors.normalColor=Color.white;colors.highlightedColor=new Color(1.4f,1.4f,1.4f);colors.selectedColor=colors.highlightedColor;colors.pressedColor=new Color(.6f,.6f,.6f);colors.fadeDuration=.12f;button.colors=colors;
            Label("RestartLabel",button.transform,new Vector2(0,0),new Vector2(320,58),"НАЧАТЬ ЗАНОВО",20,Color.white,FontStyles.Bold,TextAlignmentOptions.Center);
            Label("RestartKey",content,new Vector2(0,8),new Vector2(760,28),"R — повторить",16,Muted,FontStyles.Normal,TextAlignmentOptions.Center);

            var serialized = new SerializedObject(hud);
            Assign(serialized,"fill",fill);Assign(serialized,"damageTrail",trail);Assign(serialized,"accent",accent);
            Assign(serialized,"amount",amount);Assign(serialized,"status",status);Assign(serialized,"death",group);Assign(serialized,"restart",button);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(scene,true); }
        return "Built " + PrefabPath + " with Cyrillic font, animated health state, death screen and restart button. Original scene unchanged.";
    }

    private static TMP_FontAsset Font()
    {
        string path=Folder+"/PlayerVitalsFont.asset";
        var asset=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);if(asset!=null)return asset;
        var source=AssetDatabase.LoadAssetAtPath<UnityEngine.Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        asset=TMP_FontAsset.CreateFontAsset(source,48,6,GlyphRenderMode.SDFAA,1024,1024,AtlasPopulationMode.Dynamic,true);
        asset.name="PlayerVitalsFont";
        string characters="СОСТОЯНИЕ ЗДОРОВЬЕ СТАБИЛЬНО КРИТИЧЕСКОЕ СИГНАЛ ПОТЕРЯН ВЫ ПОГИБЛИ Здоровье исчерпано НАЧАТЬ ЗАНОВО R — повторить VITAL / 0123456789";
        if(!asset.TryAddCharacters(characters,out string missing))throw new Exception("Missing HUD glyphs: "+missing);
        AssetDatabase.CreateAsset(asset,path);AssetDatabase.AddObjectToAsset(asset.material,asset);
        foreach(var atlas in asset.atlasTextures)AssetDatabase.AddObjectToAsset(atlas,asset);
        EditorUtility.SetDirty(asset);AssetDatabase.SaveAssetIfDirty(asset);return asset;
    }
    private static RectTransform Rect(string name,Transform parent,Vector2 position,Vector2 size)
    {
        var go=new GameObject(name,typeof(RectTransform));var rect=(RectTransform)go.transform;rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.zero;rect.anchoredPosition=position;rect.sizeDelta=size;return rect;
    }
    private static UnityEngine.UI.Image Image(string name,Transform parent,Vector2 position,Vector2 size,Color color)
    {
        var rect=Rect(name,parent,position,size);var image=rect.gameObject.AddComponent<UnityEngine.UI.Image>();
        image.sprite=sprite;image.type=UnityEngine.UI.Image.Type.Sliced;image.color=color;image.raycastTarget=false;return image;
    }
    private static TextMeshProUGUI Label(string name,Transform parent,Vector2 position,Vector2 size,string text,int fontSize,Color color,FontStyles style=FontStyles.Normal,TextAlignmentOptions alignment=TextAlignmentOptions.Left)
    {
        var rect=Rect(name,parent,position,size);var label=rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font=font;label.fontSize=fontSize;label.fontStyle=style;label.text=text;label.color=color;label.alignment=alignment;label.raycastTarget=false;
        label.textWrappingMode=TextWrappingModes.NoWrap;return label;
    }
    private static void Stretch(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.pivot=new Vector2(.5f,.5f);rect.offsetMin=rect.offsetMax=Vector2.zero;}
    private static void Assign(SerializedObject serialized,string field,UnityEngine.Object value){serialized.FindProperty(field).objectReferenceValue=value;}
}
