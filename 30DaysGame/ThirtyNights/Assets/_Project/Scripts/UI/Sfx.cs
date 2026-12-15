using System.Collections.Generic;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 音效：一次性的声音（按钮、广播、敲门、打中）和循环的声音（雨、心跳）。
    /// 声音文件在 Resources/Audio。可以在背包页关掉。
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx inst;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        AudioSource one, rain, heart;
        public static bool On
        {
            get => PlayerPrefs.GetInt("sfx_on", 1) == 1;
            set { PlayerPrefs.SetInt("sfx_on", value ? 1 : 0); PlayerPrefs.Save(); if (!value) StopLoops(); }
        }

        public static void Init(GameObject host)
        {
            if (inst != null) return;
            inst = host.AddComponent<Sfx>();
            inst.one = host.AddComponent<AudioSource>(); inst.one.playOnAwake = false;
            inst.rain = host.AddComponent<AudioSource>(); inst.rain.loop = true; inst.rain.playOnAwake = false; inst.rain.volume = 0f;
            inst.heart = host.AddComponent<AudioSource>(); inst.heart.loop = true; inst.heart.playOnAwake = false; inst.heart.volume = 0f;
        }

        AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out var c)) { c = Resources.Load<AudioClip>("Audio/" + name); clips[name] = c; }
            return c;
        }

        public static void Play(string name, float vol = 1f)
        {
            if (inst == null || !On) return;
            var c = inst.Clip(name); if (c != null) inst.one.PlayOneShot(c, vol);
        }

        float rainTarget, heartTarget;
        public static void SetRain(bool on) { if (inst != null) inst.rainTarget = on && On ? 0.35f : 0f; }
        public static void SetHeart(bool on) { if (inst != null) inst.heartTarget = on && On ? 0.8f : 0f; }
        static void StopLoops() { if (inst == null) return; inst.rainTarget = inst.heartTarget = 0f; }

        void Update()
        {
            Fade(rain, "rain_loop", rainTarget);
            Fade(heart, "heartbeat", heartTarget);
        }

        void Fade(AudioSource s, string clip, float target)
        {
            if (target > 0 && !s.isPlaying) { s.clip = Clip(clip); if (s.clip != null) s.Play(); }
            s.volume = Mathf.MoveTowards(s.volume, target, Time.unscaledDeltaTime * 0.5f);
            if (target <= 0 && s.volume <= 0.001f && s.isPlaying) s.Stop();
        }
    }
}
