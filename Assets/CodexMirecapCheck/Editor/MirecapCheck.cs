using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
[InitializeOnLoad]
static class MirecapCheck
{
    const string Result = @"C:/Users/amirg/Documents/Codex/2026-12-12/new-chat/work/mirecap-update-result.txt";
    const string Started = "MirecapCheck.Started";
    static double ready;
    static float phase;
    static EnemyController enemy;
    static MirecapPresentation skin;
    static Animator anim;
    static MirecapCheck() => EditorApplication.update += Tick;
    static void Tick()
    {
        if (File.Exists(Result) || EditorApplication.isUpdating || EditorApplication.isCompiling ||
            SceneManager.GetActiveScene().name != "Amir's Scene(haha)") return;
        try
        {
            if (!EditorApplication.isPlaying)
            {
                if (SessionState.GetBool(Started,false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
                const string path = "Assets/1_Amir/Resources/MirecapUpdate/Mirecap.fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer.clipAnimations.Length == 0)
                {
                    var clips = importer.defaultClipAnimations;
                    foreach (var clip in clips)
                        clip.loopTime = new[]{"Idle","Walk","Run"}.Contains(clip.name.Split('|').Last());
                    importer.clipAnimations = clips;
                    importer.SaveAndReimport();
                }
                SessionState.SetBool(Started,true);
                EditorApplication.EnterPlaymode();
                return;
            }
            if (!SessionState.GetBool(Started,false)) return;
            if (ready==0){ready=EditorApplication.timeSinceStartup + 1;return;}
            if (EditorApplication.timeSinceStartup<ready) return;
            if (phase==0)
            {
                enemy=UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)
                    .First(a=>a.voiceKind==EnemyController.VoiceKind.Mirecap);
                skin=enemy.GetComponentInChildren<MirecapPresentation>();
                if (!skin) throw new Exception("No replacement. Clips: "+string.Join(",",Resources.LoadAll<AnimationClip>("MirecapUpdate/Mirecap").Select(a=>a.name)));
                anim=skin.GetComponent<Animator>();
                var clips=anim.runtimeAnimatorController.animationClips;
                if (!clips.Any(a=>a.name.EndsWith("Hit") && a.length<.51f)) throw new Exception("Hit override missing");
                enemy.PlayHitAnimation();
                if(!enemy.GetComponent<NavMeshAgent>().enabled) throw new Exception("Navigation disabled");
                ready=EditorApplication.timeSinceStartup+.12;phase=1;return;
            }
            if (phase==1)
            {
                if (!anim.GetCurrentAnimatorStateInfo(0).IsName("Hit") &&
                    !anim.GetNextAnimatorStateInfo(0).IsName("Hit")) throw new Exception("Hit state did not play");
                enemy.GetComponent<Health>().TakeDamage(10000f);
                if (skin.transform.parent) throw new Exception("Death visual still attached");
                ready=EditorApplication.timeSinceStartup+.22;phase=2;return;
            }
            if (!skin || enemy) throw new Exception("Death did not preserve the visual independently");
            End("PASS opening Mirecap updated; Hit entered while NavMeshAgent enabled; Death visual persisted after actor destruction.");
        }
        catch(Exception ex){End(ex.ToString());}
    }
    static void End(string text)
    {
        File.WriteAllText(Result,text);
        if(SessionState.GetBool(Started,false)){SessionState.EraseBool(Started);EditorApplication.ExitPlaymode();}
    }
}
