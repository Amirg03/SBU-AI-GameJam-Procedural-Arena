using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum ArenaCue
{
    Grass, Dirt, Roll, Shot, Flesh, Crit, Rock, Wood, Soil, Hurt, Low, PlayerDeath,
    Groan, MireStep, Brute, Runner, Warn, Swing, Contact, Flinch, Death, Crate, Break,
    Drop, Collect, Ignite, Flame, Extinguish, WaveEnd, WaveStart, Level, Forest,
    Pond, Shore, Falls, Splash, UIFocus, UISelect, UIBack, Calm, Combat
}

public sealed class ArenaSound : MonoBehaviour
{
    public static ArenaSound Current { get; private set; }
    readonly System.Random random = new();
    readonly Dictionary<ArenaCue, AudioClip[]> clips = new();
    readonly Dictionary<AudioClip[], int> last = new();
    readonly Dictionary<(EnemyController.VoiceKind, ArenaCue), AudioClip[]> vocalBanks = new();
    readonly Dictionary<ArenaCue, float> next = new();
    readonly List<Voice> voices = new();
    readonly Dictionary<ArenaCue, AudioSource> beds = new();
    Transform player, listener;
    PlayerHealth health;
    ArenaGroundscape ground;
    GameObject selected;
    bool settings, combat, dead;
    float duckUntil;
    float nearbyEnemyUntil = -1f;
    int lowPulses;
    float effects, music, ambient, ui, nextPulse, nextWater, waterDistance, pondDistance, fallsDistance;
    Vector3 pond, shore, falls;
    public ArenaCue Surface { get; private set; } = ArenaCue.Grass;

    sealed class Voice
    {
        public AudioSource source;
        public ArenaCue cue;
        public Vector3 position;
        public bool spatial;
        public int rank;
        public float gain;
    }

    void Awake()
    {
        Current = this;
        effects = PlayerPrefs.GetFloat("ArenaAudio.effects", .82f);
        music = PlayerPrefs.GetFloat("ArenaAudio.music", .45f);
        ambient = PlayerPrefs.GetFloat("ArenaAudio.ambient", .65f);
        ui = PlayerPrefs.GetFloat("ArenaAudio.ui", .70f);
        foreach (ArenaCue cue in Enum.GetValues(typeof(ArenaCue)))
        {
            clips[cue] = Resources.LoadAll<AudioClip>("ArenaSound/" + cue);
            if (clips[cue].Length == 0) Debug.LogError("Missing Arena audio: " + cue);
        }
        foreach (EnemyController.VoiceKind kind in Enum.GetValues(typeof(EnemyController.VoiceKind)))
        {
            if (kind == EnemyController.VoiceKind.Regular) continue;
            foreach (var cue in new[] { ArenaCue.Groan, ArenaCue.Warn, ArenaCue.Flinch, ArenaCue.Death })
                vocalBanks[(kind, cue)] = Resources.LoadAll<AudioClip>($"ArenaVoices/{kind}/{cue}");
        }
        for (int i = 0; i < 12; i++) voices.Add(new Voice { source = MakeSource("SFX " + i) });
    }

    void Start()
    {
        var actor = GameObject.FindGameObjectWithTag("Player");
        player = actor ? actor.transform : null;
        health = actor ? actor.GetComponent<PlayerHealth>() : null;
        if (actor && !actor.GetComponent<ArenaFootsteps>()) actor.AddComponent<ArenaFootsteps>();
        foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            button.onClick.AddListener(ConfirmUI);
        var ears = FindAnyObjectByType<AudioListener>();
        listener = ears ? ears.transform : null;
        ground = FindAnyObjectByType<ArenaGroundscape>();
        foreach (var cue in new[]{ ArenaCue.Forest, ArenaCue.Pond, ArenaCue.Shore, ArenaCue.Falls, ArenaCue.Calm, ArenaCue.Combat })
        {
            var source = MakeSource(cue.ToString());
            source.loop = true;
            source.volume = 0;
            source.clip = clips[cue][0];
            source.Play();
            beds.Add(cue, source);
        }
    }

    AudioSource MakeSource(string label)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.dopplerLevel = 0;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2;
        source.maxDistance = 24;
        return source;
    }

    // The top-down camera sits above the arena. Use player-relative distances
    // and the listener's actual orientation for stereo direction.
    Vector3 SoundPosition(Vector3 world) =>
        player && listener ? listener.position + world - player.position : world;

    public static void Play(ArenaCue cue, Vector3 position, float gain = .42f, float gap = .09f, int rank = 1, bool spatial = true)
    {
        if (Current) Current.Emit(cue, position, gain, gap, rank, spatial);
    }

    public static void Signal(ArenaCue cue, float gain = .36f) =>
        Play(cue, Vector3.zero, gain, .24f, 3, false);

    public static void Vocal(EnemyController actor, ArenaCue cue, float gain, float gap, int rank)
    {
        if (!Current || !actor) return;
        Current.vocalBanks.TryGetValue((actor.voiceKind, cue), out var bank);
        Current.Emit(cue, actor.transform.position, gain, gap, rank, true, bank);
    }

    void Emit(ArenaCue cue, Vector3 position, float gain, float gap, int rank, bool spatial, AudioClip[] bank = null)
    {
        float now = Time.unscaledTime;
        if (next.TryGetValue(cue, out float allowed) && now < allowed) return;
        if (spatial && player && (position-player.position).sqrMagnitude > 24f*24f) return;
        var options = bank != null && bank.Length > 0 ? bank : clips[cue];
        if (options.Length == 0) return;
        Voice slot = null;
        int same = 0;
        foreach (var v in voices)
        {
            if (!v.source.isPlaying) { if (slot == null || slot.source.isPlaying) slot = v; continue; }
            if (v.cue == cue) same++;
            if (v.rank < rank && (slot == null || (slot.source.isPlaying && v.rank < slot.rank))) slot = v;
        }
        if (slot == null || same >= 2) return;
        if (cue == ArenaCue.Warn || cue == ArenaCue.Hurt || cue == ArenaCue.PlayerDeath)
            duckUntil = now + .65f;
        int index = random.Next(options.Length);
        if (options.Length > 1 && last.TryGetValue(options, out int prior) && index == prior)
            index = (index + 1 + random.Next(options.Length - 1)) % options.Length;
        last[options] = index;
        next[cue] = now + gap;
        slot.cue = cue;
        slot.position = position;
        slot.spatial = spatial;
        slot.rank = rank;
        slot.gain = gain * (.93f + (float)random.NextDouble()*.07f);
        var source = slot.source;
        source.Stop();
        source.transform.position = SoundPosition(position);
        source.spatialBlend = spatial ? 1f : 0f;
        source.volume = slot.gain * Category(cue);
        source.priority = 160 - rank*30;
        source.pitch = .97f + (float)random.NextDouble()*.06f;
        source.clip = options[index];
        source.Play();
    }

    float Category(ArenaCue cue) => cue == ArenaCue.UIFocus || cue == ArenaCue.UISelect || cue == ArenaCue.UIBack ? ui : effects;
    public float EffectsVolume => effects;
    public AudioClip FlameLoop => clips[ArenaCue.Flame][0];
    public bool NearPlayer(Vector3 point) => player && (point-player.position).sqrMagnitude < 22f*22f;

    public void HearEnemy(Vector3 point)
    {
        if (player && (point-player.position).sqrMagnitude <= 12f*12f)
            nearbyEnemyUntil = Time.time + 4f;
    }

    public static void Wave(bool started)
    {
        if (!Current) return;
        Current.combat = started;
        Signal(started ? ArenaCue.WaveStart : ArenaCue.WaveEnd, .32f);
    }

    public static void PlayerDied()
    {
        if (!Current) return;
        Current.dead = true;
        Signal(ArenaCue.PlayerDeath,.46f);
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame) ToggleSettings();
        if (EventSystem.current && selected != EventSystem.current.currentSelectedGameObject)
        {
            selected = EventSystem.current.currentSelectedGameObject;
            if (selected && selected.GetComponent<Selectable>()) Signal(ArenaCue.UIFocus,.17f);
        }
        if (player && Time.time >= nextWater)
        {
            nextWater = Time.time + .16f;
            if (ground) Surface = ground.AudioSurface(player.position, out pond, out shore, out falls,
                out pondDistance, out waterDistance, out fallsDistance);
        }
        bool lowHealth = health && !health.IsDead && health.currentHealth <= health.MaxHealth * .25f;
        if (!lowHealth) { lowPulses = 0; nextPulse = 0f; }
        if (lowHealth && Time.time >= nextPulse)
        {
            Signal(ArenaCue.Low,.22f);
            lowPulses++;
            nextPulse = Time.time + (lowPulses < 3 ? 4f : 15f);
        }
        foreach (var v in voices)
        {
            if (!v.source.isPlaying) continue;
            v.source.volume = v.gain * Category(v.cue);
            if (v.spatial) v.source.transform.position = SoundPosition(v.position);
        }
        float room = dead ? .35f : 1f;
        Bed(ArenaCue.Forest, ambient*.24f*room);
        bool danger = combat && !dead && Time.time < nearbyEnemyUntil;
        Bed(ArenaCue.Calm, music*(danger ? .015f : .28f));
        Bed(ArenaCue.Combat, music*(danger ? .24f : 0f));
        WaterBed(ArenaCue.Pond, pond, pondDistance, 10f, .20f);
        WaterBed(ArenaCue.Shore, shore, waterDistance, 14f, .27f);
        WaterBed(ArenaCue.Falls, falls, fallsDistance, 20f, .34f);
    }

    void WaterBed(ArenaCue cue, Vector3 position, float distance, float reach, float level)
    {
        if (!beds.TryGetValue(cue, out var source)) return;
        if (distance < reach)
        {
            source.transform.position = SoundPosition(position);
            source.spatialBlend = .68f;
        }
        Bed(cue, ground && player ? Mathf.Clamp01(1-distance/reach)*level*ambient : 0);
    }

    void Bed(ArenaCue cue, float target)
    {
        if (Time.unscaledTime < duckUntil) target *= .65f;
        if (beds.TryGetValue(cue, out var source))
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime*.18f);
    }

    static void ConfirmUI() => Signal(ArenaCue.UISelect,.24f);

    void ToggleSettings()
    {
        settings = !settings;
        Signal(settings ? ArenaCue.UISelect : ArenaCue.UIBack,.26f);
        if (!settings) PlayerPrefs.Save();
    }

    void OnGUI()
    {
        if (!settings) return;
        GUILayout.BeginArea(new Rect(18,18,265,280),GUI.skin.box);
        GUILayout.Label("Arena audio");
        Slider("Effects", "effects", ref effects);
        Slider("Music", "music", ref music);
        Slider("Environment", "ambient", ref ambient);
        Slider("Interface", "ui", ref ui);
        if (GUILayout.Button("Close  (F8)")) ToggleSettings();
        GUILayout.EndArea();
    }

    void Slider(string label, string key, ref float value)
    {
        GUILayout.Label(label + "  " + Mathf.RoundToInt(value*100) + "%");
        float adjusted = GUILayout.HorizontalSlider(value,0,1);
        if (Mathf.Approximately(adjusted,value)) return;
        value = adjusted;
        PlayerPrefs.SetFloat("ArenaAudio."+key,value);
        Play(ArenaCue.UIFocus, Vector3.zero,.18f,.32f,2,false);
    }

    public static void Impact(Collider other, Vector3 point)
    {
        string label = other.gameObject.name;
        bool Match(string word) => label.IndexOf(word,StringComparison.OrdinalIgnoreCase) >= 0;
        ArenaCue cue = Match("rock") || Match("stone") || Match("boulder") ? ArenaCue.Rock :
            Match("tree") || Match("trunk") || Match("wood") || Match("log") ? ArenaCue.Wood : ArenaCue.Soil;
        Play(cue,point,.38f);
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
    }
}
