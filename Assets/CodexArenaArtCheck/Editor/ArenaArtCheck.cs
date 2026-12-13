using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;

[InitializeOnLoad]
static class ArenaArtCheck
{
    const string Result = @"C:/Users/amirg/Documents/Codex/2026-12-12/new-chat/work/arena-art-result.txt";
    const string Key = "ArenaArtCheck.Play";
    static double ready;
    static ArenaArtCheck() => EditorApplication.update += Check;
    static void Check()
    {
        if (File.Exists(Result) || EditorApplication.isUpdating || EditorApplication.isCompiling ||
            SceneManager.GetActiveScene().name != "Amir's Scene(haha)") return;
        if (!EditorApplication.isPlaying)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Key,false)) return;
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
            return;
        }
        if (!SessionState.GetBool(Key,false)) return;
        if (ready==0) { ready=EditorApplication.timeSinceStartup+2; return; }
        if (EditorApplication.timeSinceStartup<ready) return;
        var results = new System.Collections.Generic.List<string>();
        try
        {
            foreach(var name in new[]{"Enemy","MireBrute","MireRunner"})
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/1_Amir/"+name+".prefab");
                var actor=UnityEngine.Object.Instantiate(prefab);
                var model=actor.GetComponent<MireWardenVisual>();
                var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                if (!skin || skin.bones.Length<14 || !skin.sharedMaterial.GetTexture("_BaseMap"))
                    throw new Exception(name+" missing model/rig/material; clips: "+string.Join(",",Resources.LoadAll<AnimationClip>("ArenaMire/"+(name=="Enemy"?"MireWarden":name)).Select(c=>c.name)));
                var motion=typeof(MireWardenVisual).GetField("motion",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(model);
                var type=motion.GetType();
                var clips=(AnimationClip[])type.GetField("clips",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(motion);
                if (clips.Length!=6) throw new Exception(name+" clips");
                var sample=type.GetMethod("Sample");
                var hip=skin.bones.First(b=>b.name=="Hips");
                var start=hip.localRotation;
                for(int i=0;i<12;i++)sample.Invoke(motion,new object[]{2.7f,.033f,Vector3.zero});
                if(Quaternion.Angle(start,hip.localRotation)<.1f) throw new Exception(name+" static gait");
                model.BeginSwipe();
                type.GetField("attackTime",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(motion,Time.time-.32f);
                sample.Invoke(motion,new object[]{0f,0f,Vector3.zero});
                var head=skin.bones.First(b=>b.name=="Head");
                var before=head.localRotation;
                var origin=actor.transform.position;
                model.ReactToShot(origin,Vector3.forward,false);
                type.GetField("impactStart",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(motion,Time.time-clips[4].length*.34f);
                sample.Invoke(motion,new object[]{0f,0f,Vector3.zero});
                if (Quaternion.Angle(before,head.localRotation)<.1f || actor.transform.position!=origin || !actor.GetComponent<NavMeshAgent>().enabled)
                    throw new Exception(name+" hit motion/agent");
                model.BeginDeath();
                var death=skin.GetComponentInParent<ArenaMireDeath>();
                if(!death || death.transform.parent) throw new Exception(name+" death handoff");
                type.GetMethod("SampleDeath").Invoke(motion,new object[]{clips[5].length*.8f});
                UnityEngine.Object.Destroy(actor);
                UnityEngine.Object.Destroy(death.gameObject);
                results.Add(name+" "+string.Join(", ",clips.Select(c=>c.name))+"; skin, atlas, gait, hit, death OK");
            }
            results.Insert(0,"PASS");
        }
        catch(Exception ex){results.Add(ex.ToString());}
        File.WriteAllLines(Result,results);
        SessionState.EraseBool(Key);
        EditorApplication.ExitPlaymode();
    }
}
