using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed class MirecapPresentation : MonoBehaviour
{
    const string ModelPath = "MirecapUpdate/Mirecap";
    Animator animator;
    AnimationClip death;
    RuntimeAnimatorController controller;
    Material surface;
    PlayableGraph graph;

    static string ActionName(string name) => name.Substring(name.LastIndexOf('|') + 1);

    public static Animator Replace(Animator original)
    {
        var source = Resources.Load<GameObject>(ModelPath);
        var atlas = Resources.Load<Texture2D>("MirecapUpdate/Atlas");
        if (!original || !original.runtimeAnimatorController || !source || !atlas) return original;
        var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in Resources.LoadAll<AnimationClip>(ModelPath))
            if (!clip.legacy && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                clips[ActionName(clip.name)] = clip;
        foreach (string action in new[] { "Idle", "Run", "Attack", "Hit", "Death" })
            if (!clips.ContainsKey(action))
            {
                Debug.LogWarning("Mirecap update is missing " + action, original);
                return original;
            }

        var replacement = Instantiate(source, original.transform.parent, false);
        replacement.transform.SetLocalPositionAndRotation(original.transform.localPosition, original.transform.localRotation);
        replacement.transform.localScale = original.transform.localScale;
        var oldSkin = original.GetComponentInChildren<SkinnedMeshRenderer>();
        var newSkin = replacement.GetComponentInChildren<SkinnedMeshRenderer>();
        if (!oldSkin || !newSkin || !oldSkin.sharedMaterial)
        {
            Destroy(replacement);
            return original;
        }
        float height = newSkin.bounds.size.y;
        if (height > .001f) replacement.transform.localScale *= oldSkin.bounds.size.y / height;
        var state = replacement.AddComponent<MirecapPresentation>();
        state.surface = new Material(oldSkin.sharedMaterial);
        state.surface.SetTexture("_BaseMap", atlas);
        newSkin.sharedMaterial = state.surface;
        var overrides = new AnimatorOverrideController(original.runtimeAnimatorController);
        var entries = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        overrides.GetOverrides(entries);
        for (int i = 0; i < entries.Count; i++)
        {
            var key = entries[i].Key;
            if (!clips.TryGetValue(ActionName(key.name), out var clip)) continue;
            if (ActionName(key.name) is "Idle" or "Walk" or "Run")
            {
                clip = Instantiate(clip);
                clip.wrapMode = WrapMode.Loop;
                state.loopingClips.Add(clip);
            }
            entries[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, clip);
        }
        overrides.ApplyOverrides(entries);
        state.controller = overrides;
        state.animator = replacement.GetComponent<Animator>();
        if (!state.animator) state.animator = replacement.AddComponent<Animator>();
        state.animator.runtimeAnimatorController = overrides;
        state.animator.applyRootMotion = false;
        state.death = clips["Death"];
        original.gameObject.SetActive(false);
        return state.animator;
    }

    readonly List<AnimationClip> loopingClips = new();

    public void PlayDeath()
    {
        transform.SetParent(null, true);
        animator.runtimeAnimatorController = null;
        graph = PlayableGraph.Create("Mirecap Death");
        var clip = AnimationClipPlayable.Create(graph, death);
        AnimationPlayableOutput.Create(graph, "Death", animator).SetSourcePlayable(clip);
        graph.Play();
        Destroy(gameObject, death.length);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        Destroy(controller);
        Destroy(surface);
        foreach (var clip in loopingClips) Destroy(clip);
    }
}
