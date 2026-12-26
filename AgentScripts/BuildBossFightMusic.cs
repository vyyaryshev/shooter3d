using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class BuildBossFightMusic
{
    public const string Folder="Assets/Resources/BossFightMusic";
    public const string PrefabPath=Folder+"/BossFightMusicController.prefab";
    public static string Build()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Stop Play before preparing the music prefab.");
        const string source="K:/Downloads/audioknap-chase-scene-631615.mp3";
        const string audioPath=Folder+"/BossFightTheme.mp3";
        if(!File.Exists(source))throw new FileNotFoundException("The downloaded boss fight music was not found.",source);
        if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Resources","BossFightMusic");
        if(!File.Exists(audioPath))File.Copy(source,audioPath);
        AssetDatabase.ImportAsset(audioPath,ImportAssetOptions.ForceSynchronousImport);
        var importer=(AudioImporter)AssetImporter.GetAtPath(audioPath);
        var settings=importer.defaultSampleSettings;
        settings.loadType=AudioClipLoadType.Streaming;settings.compressionFormat=AudioCompressionFormat.Vorbis;settings.quality=.8f;
        importer.defaultSampleSettings=settings;importer.forceToMono=false;importer.SaveAndReimport();
        var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(audioPath);
        if(clip==null)throw new InvalidOperationException("Unity could not import the downloaded music.");
        var root=new GameObject("BossFightMusicController");
        try
        {
            var sourceComponent=root.AddComponent<AudioSource>();sourceComponent.playOnAwake=false;sourceComponent.loop=true;sourceComponent.spatialBlend=0f;sourceComponent.volume=0f;sourceComponent.clip=clip;
            var controller=root.AddComponent<BossFightMusicController>();var values=new SerializedObject(controller);
            values.FindProperty("music").objectReferenceValue=clip;values.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        return "Ready music controller prefab, 2D stereo, streaming, looping, .75s fade, no autoplay; OnCutsceneFinished starts the downloaded track. Clip duration="+clip.length.ToString("F1")+"s. Scene and future cutscene unchanged.";
    }
}
