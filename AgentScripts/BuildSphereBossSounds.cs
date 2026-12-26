using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class BuildSphereBossSounds
{
    public static string Build()
    {
        const string folder="Assets/Resources/SphereBossSounds";
        if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/Resources","SphereBossSounds");
        string[] fields={"movement","grab","pull","damage","death","roar"};
        string[] sources={"Assets/SFX/Mutant/ШАГИ МОНСТРА.wav","Assets/SFX/Mutant/МОНСТР_УДИВЛЕНИЕ.mp3",
            "Assets/Vefects/Trails VFX URP/Sounds/WAV/Vefects_SFX_Trail_Dark.wav","Assets/SFX/Mutant/ПОВРЕЖДЕНИЕ МОНСТРА.wav",
            "Assets/SFX/Mutant/МОНСТР_СМЕРТЬ.wav","Assets/SFX/Mutant/МОНСТР_УДИВЛЕНИЕ.mp3"};
        var profile=AssetDatabase.LoadAssetAtPath<SphereBossSoundProfile>(folder+"/DefaultProfile.asset");
        if(profile==null){profile=ScriptableObject.CreateInstance<SphereBossSoundProfile>();AssetDatabase.CreateAsset(profile,folder+"/DefaultProfile.asset");}
        var values=new SerializedObject(profile);
        for(int i=0;i<fields.Length;i++)
        {
            string path=folder+"/"+fields[i]+Path.GetExtension(sources[i]);
            if(!File.Exists(path))File.Copy(sources[i],path);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if(clip==null)throw new InvalidOperationException("Cannot load sound: "+path);
            var cue=values.FindProperty(fields[i]);
            if(cue.FindPropertyRelative("clip").objectReferenceValue==null)cue.FindPropertyRelative("clip").objectReferenceValue=clip;
        }
        values.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssetIfDirty(profile);
        return "Ready boss sound profile: movement loop, grab, pull, damage, death and optional roar; existing project clips copied without changing their originals. Scene and music untouched.";
    }
}
