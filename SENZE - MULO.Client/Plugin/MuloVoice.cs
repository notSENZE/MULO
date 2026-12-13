using EFT;
using UnityEngine;

namespace Senze.Mulo.Client
{
    internal static class MuloVoice
    {
        private static bool _pending;
        private static int _failures;
        private static BaseSpeaker _requestedSpeaker;

        internal static bool IsRequested(BaseSpeaker speaker) => ReferenceEquals(_requestedSpeaker, speaker);
        public static void ResetRaid() { _pending = false; _failures = 0; _requestedSpeaker = null; }
        public static void Dispose() { ResetRaid(); }

        public static bool TryPlay(Player player)
        {
            if (_pending || _failures >= 3 || MuloRaid.VoicePlayed) return false;
            var speaker = player.Speaker;
            if (speaker == null || speaker.PlayerVoice != "MULO") { Complete(false); return false; }
            _pending = true;
            TagBank bank;
            _requestedSpeaker = speaker;
            try { bank = speaker.Play(EPhraseTrigger.MumblePhrase, player.HealthStatus | speaker.SideTag, true); }
            finally { _requestedSpeaker = null; }
            var clip = speaker.Clip?.Clip;
            if (bank == null || clip == null) { Complete(false); return false; }
            Plugin.LogEncounter("Mulo encounter voice requested.");
            var confirmation = new GameObject("Mulo.VoicePlaybackCheck").AddComponent<MuloVoicePlaybackCheck>();
            confirmation.Initialize(player.SpeechSource.source1, clip, player);
            return true;
        }

        internal static void Complete(bool progressed)
        {
            _pending = false;
            if (progressed) MuloRaid.VoicePlayed = true;
            else _failures++;
            if (!progressed) Plugin.LogVoiceUnavailable();
        }
    }

    internal sealed class MuloVoicePlaybackCheck : MonoBehaviour
    {
        private AudioSource _source;
        private AudioClip _clip;
        private float _started;
        private Player _speaker;

        public void Initialize(AudioSource source, AudioClip clip, Player speaker)
        {
            _source = source;
            _clip = clip;
            _speaker = speaker;
            _started = Time.realtimeSinceStartup;
        }

        private void Update()
        {
            if (_source == null || _speaker == null)
            {
                MuloVoice.Complete(false);
                Destroy(gameObject);
                return;
            }
            if (Time.realtimeSinceStartup - _started < 1f) return;
            MuloVoice.Complete(_source.clip == _clip && _source.timeSamples > 0);
            Destroy(gameObject);
        }
    }
}
