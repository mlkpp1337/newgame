using System;
using UnityEngine;

namespace GameAudio
{
    // Player volume settings (0..1) kept in PlayerPrefs. The settings menu binds its sliders here;
    // AudioRig reads the values every frame, so a change is heard at once.
    public static class AudioSettingsStore
    {
        public const string MasterKey = "audio.master", MusicKey = "audio.music", SfxKey = "audio.sfx";
        public const float DefaultMaster = 1, DefaultMusic = .8f, DefaultSfx = 1;

        // Raised after any value changed.
        public static event Action Changed;

        public static float Master
        {
            get => Read(MasterKey, DefaultMaster);
            set => Write(MasterKey, value);
        }

        public static float Music
        {
            get => Read(MusicKey, DefaultMusic);
            set => Write(MusicKey, value);
        }

        public static float Sfx
        {
            get => Read(SfxKey, DefaultSfx);
            set => Write(SfxKey, value);
        }

        public static void ResetToDefaults()
        {
            PlayerPrefs.SetFloat(MasterKey, DefaultMaster);
            PlayerPrefs.SetFloat(MusicKey, DefaultMusic);
            PlayerPrefs.SetFloat(SfxKey, DefaultSfx);
            Changed?.Invoke();
        }

        // Unity also saves PlayerPrefs on quit; call this when the settings menu closes.
        public static void Save() => PlayerPrefs.Save();

        static float Read(string key, float fallback) => Mathf.Clamp01(PlayerPrefs.GetFloat(key, fallback));

        static void Write(string key, float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(PlayerPrefs.GetFloat(key, -1), value)) return;
            PlayerPrefs.SetFloat(key, value);
            Changed?.Invoke();
        }
    }
}
