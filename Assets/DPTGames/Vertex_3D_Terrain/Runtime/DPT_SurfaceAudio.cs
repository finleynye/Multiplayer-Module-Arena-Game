using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [Serializable]
    public sealed class DPT_SurfaceAudioSettings
    {
        public bool enabled;
        public AudioClip[] clips = Array.Empty<AudioClip>();
        [Range(0, 1)] public float volume = .5f;
        public Vector2 pitch = new(.95f, 1.05f);
        [Min(.01f)] public float minimumDistance = 1;
        [Min(.01f)] public float maximumDistance = 25;
        public bool HasClips
        {
            get { if (!enabled || clips == null) { return false; } foreach (AudioClip clip in clips) { if (clip != null) { return true; } } return false; }
        }
    }
    internal sealed class DPT_SurfaceAudioPool : IDisposable
    {
        private sealed class Voice
        { internal AudioSource source; internal int key = -1; internal bool used; internal Vector2 pitchRange; }
        private readonly List<Voice> voices = new();
        private readonly Transform owner;
        private int limit;
        private uint random = 24681357;
        public int SourceCount => voices.Count;
        public int PlayingCount { get { int count = 0; foreach (Voice voice in voices) { if (voice.source != null && voice.source.isPlaying) { count++; } } return count; } }
        internal DPT_SurfaceAudioPool(Transform owner, int limit) { this.owner = owner; SetLimit(limit); }
        internal bool PrewarmNextVoice()
        {
            if (voices.Count >= limit)
            {
                return false;
            }

            _ = Create(); return true;
        }
        internal static void PreloadClip(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                _ = clip.LoadAudioData();
            }
        }
        internal void SetLimit(int value)
        {
            limit = Mathf.Clamp(value, 0, 64);
            while (voices.Count > limit) { voices[^1].source.Stop(); Destroy(voices[^1].source.gameObject); voices.RemoveAt(voices.Count - 1); }
        }
        private Voice Create()
        {
            var go = new GameObject("DPT Surface Audio") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(owner, false);
            var voice = new Voice { source = go.AddComponent<AudioSource>() };
            voice.source.playOnAwake = false; voice.source.spatialBlend = 1; voice.source.dopplerLevel = 0;
            voice.source.rolloffMode = AudioRolloffMode.Linear; voices.Add(voice); return voice;
        }
        private AudioClip Clip(DPT_SurfaceAudioSettings settings)
        {
            int count = 0; foreach (AudioClip clip in settings.clips)
            {
                if (clip != null)
                {
                    count++;
                }
            }

            if (count == 0)
            {
                return null;
            }

            int selected = Mathf.Min(count - 1, (int)(DPT_ScatterSampling.Random01(ref random) * count));
            foreach (AudioClip clip in settings.clips)
            {
                if (clip != null && selected-- == 0)
                {
                    return clip;
                }
            }

            return null;
        }
        private void Configure(Voice voice, Vector3 position, DPT_SurfaceAudioSettings settings, float weight)
        {
            voice.source.transform.position = position;
            voice.source.volume = Mathf.Clamp01(settings.volume * weight);
            voice.source.minDistance = Mathf.Max(.01f, settings.minimumDistance);
            voice.source.maxDistance = Mathf.Max(voice.source.minDistance, settings.maximumDistance);
        }
        internal bool Play(Vector3 position, DPT_SurfaceAudioSettings settings, float weight = 1)
        {
            if (limit <= 0 || settings == null || !settings.HasClips || weight <= 0 || settings.volume <= 0)
            {
                return false;
            }

            Voice available = null;
            foreach (Voice voice in voices)
            {
                if (!voice.source.isPlaying) { available = voice; break; }
            }

            if (available == null && voices.Count < limit)
            {
                available = Create();
            }

            if (available == null)
            {
                return false;
            }

            available.key = -1; available.source.loop = false; available.source.clip = Clip(settings);
            available.source.pitch = Mathf.Clamp(Mathf.Lerp(Mathf.Min(settings.pitch.x, settings.pitch.y), Mathf.Max(settings.pitch.x, settings.pitch.y),
                DPT_ScatterSampling.Random01(ref random)), .1f, 3f);
            Configure(available, position, settings, weight); available.source.Play(); return true;
        }
        internal void BeginLoops()
        {
            foreach (Voice voice in voices)
            {
                voice.used = false;
            }
        }
        internal void Loop(int key, Vector3 position, DPT_SurfaceAudioSettings settings, float weight)
        {
            if (limit <= 0 || !settings.HasClips || weight <= 0 || settings.volume <= 0)
            {
                return;
            }

            Voice selected = null;
            foreach (Voice voice in voices)
            {
                if (voice.key == key) { selected = voice; break; }
            }

            if (selected == null)
            {
                foreach (Voice voice in voices)
                {
                    if (!voice.used && !voice.source.isPlaying) { selected = voice; break; }
                }
            }

            if (selected == null && voices.Count < limit)
            {
                selected = Create();
            }

            if (selected == null)
            {
                return;
            }

            selected.used = true; selected.key = key;
            Configure(selected, position, settings, weight);
            bool assigned = selected.source.clip != null && Array.IndexOf(settings.clips, selected.source.clip) >= 0;
            if (!selected.source.isPlaying || !selected.source.loop || !assigned)
            {
                selected.source.Stop(); selected.source.clip = Clip(settings); selected.source.loop = true;
                SetPitch(selected, settings);
                selected.source.Play();
            }
            else if (selected.pitchRange != settings.pitch)
            {
                SetPitch(selected, settings);
            }
        }
        private void SetPitch(Voice voice, DPT_SurfaceAudioSettings settings)
        {
            voice.pitchRange = settings.pitch;
            voice.source.pitch = Mathf.Clamp(Mathf.Lerp(Mathf.Min(settings.pitch.x, settings.pitch.y), Mathf.Max(settings.pitch.x, settings.pitch.y),
                DPT_ScatterSampling.Random01(ref random)), .1f, 3f);
        }
        internal void EndLoops()
        {
            foreach (Voice voice in voices)
            {
                if (!voice.used) { voice.source.Stop(); voice.key = -1; }
            }
        }
        internal void Stop() { foreach (Voice voice in voices) { voice.source.Stop(); voice.key = -1; } }
        public void Dispose() { foreach (Voice voice in voices) { if (voice.source != null) { voice.source.Stop(); Destroy(voice.source.gameObject); } } voices.Clear(); }
        private static void Destroy(GameObject go)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(go);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
