using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The original prefab owns movement, collision, damage timing and voice selection.
internal sealed class ArenaMireMotion : IDisposable
{
    const int Idle = 0, Walk = 1, Run = 2, Attack = 3, Hit = 4, Death = 5;
    static readonly string[] Names = { "Idle", "Walk", "Run", "Attack", "Hit", "Death" };
    readonly AnimationClip[] clips;
    readonly AnimationClipPlayable[] tracks = new AnimationClipPlayable[Names.Length];
    readonly AnimationMixerPlayable mixer;
    readonly Transform actor;
    readonly Transform visual;
    readonly Transform spine, hips;
    readonly Transform[] hitBones;
    readonly Quaternion[] hitRest, hitDeltas;
    Vector3 hitRestPosition;
    float impactStart;
    readonly float strideScale;
    PlayableGraph graph;
    float phase;
    float attackTime;

    static AnimationClip FindClip(AnimationClip[] source, string action)
    {
        foreach (AnimationClip clip in source)
            if (!clip.legacy && (clip.name == action || clip.name.EndsWith("|" + action, StringComparison.Ordinal)))
                return clip;
        return null;
    }

    public static ArenaMireMotion TryCreate(Transform parent, string model, float scale)
    {
        string path = "ArenaMire/" + model;
        var source = Resources.Load<GameObject>(path);
        if (!source) return null;
        var material = Resources.Load<Material>(path + "_Surface");
        AnimationClip[] files = Resources.LoadAll<AnimationClip>(path);
        var actions = new AnimationClip[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            actions[i] = FindClip(files, Names[i]);
            if (actions[i] && material) continue;
            Debug.LogWarning("Check Generic FBX import, clips and material for " + path + ". Using the original model.", parent);
            return null;
        }
        var instance = UnityEngine.Object.Instantiate(source, parent, false);
        instance.transform.localScale *= scale;
        foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            renderer.sharedMaterial = material;
        float unit = model == "MireRunner" ? .873f : model == "MireBrute" ? .89f : .88f;
        return new ArenaMireMotion(parent, instance, actions, unit * scale * Mathf.Abs(parent.lossyScale.x));
    }

    ArenaMireMotion(Transform parent, GameObject instance, AnimationClip[] actions, float scale)
    {
        actor = parent;
        visual = instance.transform;
        clips = actions;
        strideScale = Mathf.Max(.01f, scale);
        var upperBody = new System.Collections.Generic.List<Transform>();
        foreach (var bone in instance.GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == "Hips") hips = bone;
            if (bone.name == "Spine") spine = bone;
            if (bone.name is "Hips" or "Spine" or "Head" or "ArmL" or "ArmR" or
                "ElbowL" or "ElbowR" or "WristL" or "WristR")
                upperBody.Add(bone);
        }
        hitBones = upperBody.ToArray();
        hitRest = new Quaternion[hitBones.Length];
        hitDeltas = new Quaternion[hitBones.Length];
        var animator = instance.GetComponent<Animator>();
        if (!animator) animator = instance.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        graph = PlayableGraph.Create(instance.name);
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        for (int i = 0; i < clips.Length; i++)
        {
            tracks[i] = AnimationClipPlayable.Create(graph, clips[i]);
            tracks[i].SetApplyFootIK(false);
            graph.Connect(tracks[i], 0, mixer, i);
        }
        AnimationPlayableOutput.Create(graph, "Body", animator).SetSourcePlayable(mixer);
        graph.Play();
        Track(Hit, 0f, 1f);
        graph.Evaluate(0f);
        for (int i = 0; i < hitBones.Length; i++) hitRest[i] = hitBones[i].localRotation;
        if (hips) hitRestPosition = hips.localPosition;
        Reset();
    }

    public void Reset()
    {
        phase = 0f;
        impactStart = float.NegativeInfinity;
        attackTime = float.NegativeInfinity;
        Sample(0f, 0f, Vector3.zero);
    }

    public void React()
    {
        if (Time.time - impactStart >= clips[Hit].length) impactStart = Time.time;
    }

    public void Swipe() { attackTime = Time.time; }
    public void DetachForDeath()
    {
        visual.SetParent(null, true);
        var playback = visual.gameObject.AddComponent<ArenaMireDeath>();
        playback.Initialize(this, clips[Death].length);
    }

    public void SampleDeath(float elapsed)
    {
        for (int i = 0; i < Death; i++) mixer.SetInputWeight(i, 0f);
        Track(Death, elapsed, 1f);
        graph.Evaluate(0f);
    }
    public void Dispose() { if (graph.IsValid()) graph.Destroy(); }

    void Track(int index, float seconds, float weight)
    {
        mixer.SetInputWeight(index, weight);
        if (weight > 0f) tracks[index].SetTime(Mathf.Min(seconds, clips[index].length - .0001f));
    }

    float Pulse(int index, float elapsed)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.Min(elapsed / .085f, (clips[index].length - elapsed) / .12f));
    }

    public void Sample(float speed, float dt, Vector3 recoil)
    {
        float now = Time.time;
        float pace = speed / strideScale;
        float walkRate = 1.16f / clips[Walk].length;
        float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(walkRate * 1.3f, walkRate * 2.15f, pace));
        float move = Mathf.SmoothStep(0f, 1f, pace / (walkRate * .62f));
        phase = Mathf.Repeat(phase + pace * dt / Mathf.Lerp(1.16f, 2.64f, run), 1f);

        float hitTime = now - impactStart;
        bool reacting = hitTime >= 0f && hitTime < clips[Hit].length;
        Vector3 hitTranslation = Vector3.zero;
        if (reacting)
        {
            for (int i = 0; i < clips.Length; i++) mixer.SetInputWeight(i, 0f);
            Track(Hit, hitTime, 1f);
            graph.Evaluate(0f);
            for (int i = 0; i < hitBones.Length; i++)
                hitDeltas[i] = Quaternion.Inverse(hitRest[i]) * hitBones[i].localRotation;
            if (hips) hitTranslation = hips.localPosition - hitRestPosition;
        }

        Track(Hit, 0f, 0f);
        float attack = Pulse(Attack, now - attackTime);
        float locomotion = 1f - attack;
        Track(Idle, Mathf.Repeat(now, clips[Idle].length), locomotion * (1f - move));
        Track(Walk, phase * clips[Walk].length, locomotion * move * (1f - run));
        Track(Run, phase * clips[Run].length, locomotion * move * run);
        Track(Attack, now - attackTime, attack);
        graph.Evaluate(0f);
        if (reacting)
        {
            float weight = (1f - .72f * attack) *
                Mathf.Clamp01((clips[Hit].length - hitTime) / .06f);
            for (int i = 0; i < hitBones.Length; i++)
                hitBones[i].localRotation *= Quaternion.Slerp(Quaternion.identity, hitDeltas[i], weight);
            if (hips) hips.localPosition += hitTranslation * weight;
        }
        if (spine && recoil.sqrMagnitude > .0001f)
        {
            Quaternion offset = Quaternion.Euler(recoil);
            spine.rotation = actor.rotation * offset * Quaternion.Inverse(actor.rotation) * spine.rotation;
        }
    }
}
